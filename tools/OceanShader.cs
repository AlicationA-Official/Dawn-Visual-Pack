using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Mono.Cecil;

// Build-time only. Replace one vertex program in the pinned mod resource.
// Keep Unity's material properties, keyword tables, fragment program and other assets.
static class OceanShader
{
    [DllImport("d3dcompiler_47.dll")]
    static extern int D3DCompile(byte[] src, IntPtr size, string name, IntPtr defines, IntPtr includes,
        string entry, string profile, uint flags, uint flags2, out IntPtr code, out IntPtr errors);
    [DllImport("d3dcompiler_47.dll")]
    static extern int D3DStripShader(byte[] src, IntPtr size, uint flags, out IntPtr stripped);
    delegate IntPtr BlobGetter(IntPtr blob);
    static byte[] Take(IntPtr blob)
    {
        if (blob == IntPtr.Zero) return Array.Empty<byte>();
        try
        {
            IntPtr Get(int index) => Marshal.GetDelegateForFunctionPointer<BlobGetter>(
                Marshal.ReadIntPtr(Marshal.ReadIntPtr(blob), index * IntPtr.Size))(blob);
            var bytes = new byte[(int)Get(4)];
            Marshal.Copy(Get(3),bytes,0,bytes.Length);
            return bytes;
        }
        finally { Marshal.Release(blob); }
    }
    static byte[] Compile(string file)
    {
        var src = File.ReadAllBytes(file);
        int hr = D3DCompile(src,(IntPtr)src.Length,"OceanFFT.hlsl",IntPtr.Zero,IntPtr.Zero,
            "main","vs_5_0",1u << 15,0,out var code,out var errors);
        var message = System.Text.Encoding.UTF8.GetString(Take(errors));
        if (hr < 0) throw new InvalidDataException(message);
        var data = Take(code);
        Marshal.ThrowExceptionForHR(D3DStripShader(data,(IntPtr)data.Length,3,out var stripped));
        return Take(stripped);
    }
    static int BE(byte[] b,int p) => BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(p));
    static void Big(byte[] b,int p,int value) => BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(p),value);
    static void Set(byte[] b,int p,int value) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(p),value);
    // Only decode the known, hash-checked UnityFS/LZ4 input below.
    static byte[] Decode(byte[] src,int p,int size)
    {
        int Length(int n) {
            if (n==15) { int k; do { k=src[p++]; n+=k; } while (k==255); }
            return n;
        }
        var dst = new byte[size];
        int i=0;
        while (i<size)
        {
            int token=src[p++], length=Length(token>>4);
            Array.Copy(src,p,dst,i,length);
            i+=length; p+=length;
            if (i==size) break;
            int back=src[p++]+256*src[p++];
            length=Length(token&15)+4;
            while (length-->0) { dst[i]=dst[i-back]; i++; }
        }
        return dst;
    }
    static byte[] Build(byte[] bundle,byte[] vs)
    {
        if (Convert.ToHexString(SHA256.HashData(bundle))!="5A2B78938EAE3E8D78E774A75691F79394649F9947D2A942231BB967172DF86C")
            throw new InvalidDataException("Unexpected ocean bundle. Recheck Unity shader layout.");
        var directory=Decode(bundle,64,163);
        var asset=Decode(bundle,160,BE(directory,20))
            .Concat(Decode(bundle,160+BE(directory,24),BE(directory,30))).ToArray();
        const int blob=0x16d64, oldEnd=0x1a3cc, fileEnd=0x1a3e0;
        var old=Decode(asset,blob,0x105ec);
        // The 38-byte platform prefix counts shader resources and samplers.
        const int start=234, oldSize=10476;
        int delta=vs.Length-oldSize;
        var programs=old[..start].Concat(vs).Concat(old[(start+oldSize)..]).ToArray();
        foreach (int pos in new[]{20,28,40,192}) Set(programs,pos,BitConverter.ToInt32(old,pos)+delta);
        programs[197]=programs[199]=2;
        // A literal LZ4 block keeps the build independent of external compressors.
        using var block=new MemoryStream();
        block.WriteByte(240);
        int n=programs.Length-15;
        while (n>=255) { block.WriteByte(255); n-=255; }
        block.WriteByte((byte)n);
        block.Write(programs);
        var encoded=block.ToArray();
        if (!Decode(encoded,0,programs.Length).SequenceEqual(programs)) throw new InvalidDataException("shader block");

        // Extend the vertex binding table using the pixel stage's existing name
        // indices for _RippleNormal, _OceanWind and _RippleA.
        using var stream=new MemoryStream();
        var writer=new BinaryWriter(stream);
        Set(asset,91668,2);
        Set(asset,91704,10);
        Set(asset,blob-20,encoded.Length);
        Set(asset,blob-8,programs.Length);
        Set(asset,blob-4,encoded.Length);
        stream.Write(asset,0,91688);
        foreach (int v in new[]{18,1,1,512}) writer.Write(v);
        stream.Write(asset,91688,91804-91688);
        foreach (int v in new[]{26,608,0,1024,29,656,0,1024}) writer.Write(v);
        stream.Write(asset,91804,blob-91804);
        stream.Write(encoded);
        while (stream.Position%4!=0) stream.WriteByte(0);
        stream.Write(asset,oldEnd,asset.Length-oldEnd);
        var raw=stream.ToArray();
        int growth=raw.Length-asset.Length;
        Set(raw,0x13d50,0x4ee8+growth);
        Big(raw,28,fileEnd+growth);
        Big(directory,56,fileEnd+growth);
        Big(directory,105,fileEnd+growth);
        // Preserve the two directory entries and their aligned data boundary.
        var header=bundle[..64];
        Big(header,34,240+raw.Length);
        Big(header,38,directory.Length);
        Big(header,46,0x240);
        int first=131072;
        Big(directory,20,first); Big(directory,24,first);
        Big(directory,30,raw.Length-first); Big(directory,34,raw.Length-first);
        directory[29]=directory[39]=0;
        Console.WriteLine($"Ocean shader: VS {vs.Length} bytes, original PS preserved, asset {fileEnd+growth} bytes.");
        return header.Concat(directory).Concat(new byte[240-header.Length-directory.Length]).Concat(raw).ToArray();
    }
    public static void Patch(ModuleDefinition module,string file)
    {
        var r=module.Resources.OfType<EmbeddedResource>().Single(x=>x.Name=="BoscaliSummer.Weather.surfaces.bundle");
        module.Resources[module.Resources.IndexOf(r)]=new EmbeddedResource(r.Name,r.Attributes,Build(r.GetResourceData(),Compile(file)));
    }
}
