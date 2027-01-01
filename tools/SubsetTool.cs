// SubsetTool - static analysis + assembly/resource subsetting for the
// BoscaliSummer 0.2.17.1 baseline. Uses Mono.Cecil only; never loads the
// target assembly into the runtime.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class Program
{
    static int Main(string[] args)
    {
        if (args.Length < 2) { Usage(); return 1; }
        try
        {
            switch (args[0])
            {
                case "sig": return Sig(args[1], args[2], args.Length > 3 ? args[3] : null);
                case "attr": return Attr(args[1]);
                case "resources":
                    using (var assembly = Load(args[1]))
                        foreach (var item in assembly.MainModule.Resources) Console.WriteLine(item.Name);
                    return 0;
                case "info":
                    using (var assembly = Load(args[1]))
                        foreach (var item in assembly.MainModule.AssemblyReferences) Console.WriteLine("ref " + item.Name);
                    return 0;
                case "xref": return Xref(args[1], args[2]);
                case "verify": return Verify(args[1]);
                case "extract": return Extract(args[1], args[2], args[3]);
                case "ocean-shader":
                    using (var asm = Load(args[1], new MemoryStream(File.ReadAllBytes(args[1]))))
                    {
                        OceanShader.Patch(asm.MainModule, args[2]);
                        asm.Write(args[1]);
                    }
                    return 0;
                case "update-shafts": return UpdateShafts(args[1], args[2], args[3]);
                case "ldstr": return LdStr(args[1], args[2]);
                case "generics": return Generics(args[1], args[2]);
                case "external": return External(args[1]);
                case "why": return Why(args[1], args[2], args[3], args.Length > 4 ? args[4] : null);
                case "reswho": return ResWho(args[1], args[2], args[3], args[4]);
                case "closure": return ClosureCmd(args[1], args[2], args[3], args.Length > 4 ? args[4] : null);
                case "trim": return TrimCmd(args[1], args[2], args[3], args[4], args.Length > 5 ? args[5] : null);
                default: Usage(); return 1;
            }
        }
        catch (Exception ex) { Console.Error.WriteLine("ERR " + ex); return 2; }
    }

    static void Usage()
    {
        Console.WriteLine("sig <dll> <regex> [out]");
        Console.WriteLine("attr <dll>");
        Console.WriteLine("xref <dll> <regex>");
        Console.WriteLine("why <dll> <rootsFile> <type> [edits]");
        Console.WriteLine("closure <dll> <rootsFile> <outReport> [edits]");
        Console.WriteLine("trim <dll> <rootsFile> <outDll> <asmName> [keepResourcesFile]");
    }

    static AssemblyDefinition Load(string path, Stream image = null)
    {
        var rp = new ReaderParameters { ReadSymbols = false };
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        var payloads = Environment.GetEnvironmentVariable("BSV_PAYLOADS");
        if (!string.IsNullOrWhiteSpace(payloads)) resolver.AddSearchDirectory(payloads);
        var game = Environment.GetEnvironmentVariable("BSV_GAME");
        if (string.IsNullOrEmpty(game)) throw new InvalidOperationException("Set BSV_GAME to the game directory.");
        foreach (var d in new[] { Path.Combine(game, @"NuclearOption_Data\Managed"), Path.Combine(game, @"BepInEx\core") })
            if (Directory.Exists(d)) resolver.AddSearchDirectory(d);
        rp.AssemblyResolver = resolver;
        return image == null ? AssemblyDefinition.ReadAssembly(path, rp) : AssemblyDefinition.ReadAssembly(image, rp);
    }

    // ---------------------------------------------------------------- sig
    static int Sig(string dll, string pattern, string outFile)
    {
        var re = new Regex(pattern, RegexOptions.IgnoreCase);
        using var asm = Load(dll);
        var sb = new StringBuilder();
        foreach (var t in asm.MainModule.GetTypes())
        {
            if (!re.IsMatch(t.FullName)) continue;
            sb.AppendLine($"TYPE {Vis(t)} {(t.IsInterface ? "interface" : t.IsEnum ? "enum" : t.IsValueType ? "struct" : "class")} {t.FullName}"
                + (t.BaseType != null ? " : " + t.BaseType.FullName : ""));
            foreach (var i in t.Interfaces) sb.AppendLine($"  implements {i.InterfaceType.FullName}");
            foreach (var f in t.Fields) sb.AppendLine($"  field {Vis(f)} {f.FieldType.FullName} {f.Name}");
            foreach (var p in t.Properties) sb.AppendLine($"  prop {p.PropertyType.FullName} {p.Name}");
            foreach (var m in t.Methods)
            {
                if (!m.HasBody && m.IsAbstract && m.IsVirtual && !m.IsConstructor) { }
                sb.AppendLine($"  method {Vis(m)} {m.ReturnType.FullName} {m.Name}({string.Join(", ", m.Parameters.Select(x => x.ParameterType.FullName + " " + x.Name))})"
                    + (m.IsStatic ? " [static]" : "") + (m.IsVirtual ? " [virtual]" : "") + (m.IsAbstract ? " [abstract]" : ""));
            }
        }
        if (outFile != null) File.WriteAllText(outFile, sb.ToString(), new UTF8Encoding(false));
        else Console.Write(sb.ToString());
        return 0;
    }

    static string Vis(TypeDefinition t) => t.IsPublic || t.IsNestedPublic ? "public" : t.IsNestedFamily ? "protected" : "internal";
    static string Vis(MethodDefinition m) => m.IsPublic ? "public" : m.IsFamily ? "protected" : m.IsAssembly ? "internal" : "private";
    static string Vis(FieldDefinition f) => f.IsPublic ? "public" : f.IsFamily ? "protected" : f.IsAssembly ? "internal" : "private";

    // ------------------------------------------------------------- extract
    static int UpdateShafts(string source, string adapterPath, string output)
    {
        // The pinned 0.7.3 trim removed AvBundle.get_Ground but left its property
        // pointing at RID 48, now AvNum.Clock. Detach the orphan in memory before
        // Cecil resolves properties, then discard all nine accessorless properties.
        byte[] image = File.ReadAllBytes(source);
        using (var pe = new System.Reflection.PortableExecutable.PEReader(new MemoryStream(image)))
        {
            var reader = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
            const System.Reflection.Metadata.Ecma335.TableIndex table = System.Reflection.Metadata.Ecma335.TableIndex.MethodSemantics;
            int start = pe.PEHeaders.MetadataStartOffset + System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetTableMetadataOffset(reader, table);
            int row = start + 5 * 6;
            if (System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetTableRowSize(reader, table) != 6 ||
                BitConverter.ToUInt16(image,row) != 2 || BitConverter.ToUInt16(image,row+2) != 48 ||
                BitConverter.ToUInt16(image,row+4) != 7) throw new InvalidDataException("Unexpected 0.7.3 metadata");
            image[row+2] = image[row+3] = 0xff;
        }
        using var asm = Load(source, new MemoryStream(image));
        using var adapter = Load(adapterPath);
        if (asm.Name.Name != "BoscaliSummerVisualPack.Core" || asm.Name.Version != new Version(0,7,3,0))
            throw new InvalidOperationException("Expected the verified 0.7.3 visual core");
        var m = asm.MainModule;
        int removed = 0;
        foreach (string name in new[] { "BoscaliSummer.Ui.AvBundle", "BoscaliSummer.Features.Immersion.Visuals.VisorOverlay" })
        {
            var props = m.GetType(name).Properties;
            foreach (var prop in props.Where(x => x.GetMethod == null && x.SetMethod == null).ToArray())
                if (props.Remove(prop)) removed++;
        }
        if (removed != 9) throw new InvalidDataException("Unexpected orphan count " + removed);
        // The cached baseline predates the removal from roots.txt and edits.txt.
        StripBindBlocks(m, "BoscaliSummer.Features.Immersion.Configuration.ImmersionSettings",
            ".ctor", key => key == "CanopyFrostEnabled", "remove canopy frost");
        foreach (var name in new[] { "CanopyFrost", "VisorOverlay" })
            m.Types.Remove(m.GetType("BoscaliSummer.Features.Immersion.Visuals." + name));
        const string oldWrapper = "BoscaliSummerVisualPack";
        const string wrapper = "DawnVisualPack";
        var unity = m.AssemblyReferences.Single(r => r.Name == oldWrapper + ".Unity6");
        foreach (var type in m.GetTypeReferences())
            if (type.Namespace == oldWrapper + ".Unity6")
                type.Namespace = wrapper + ".Unity6";
        unity.Name = adapter.Name.Name;
        unity.Version = adapter.Name.Version;
        asm.Name.Name = wrapper + ".Core";
        m.Name = asm.Name.Name + ".dll";
        foreach (var attr in asm.CustomAttributes)
        {
            if (attr.AttributeType.FullName != "System.Runtime.CompilerServices.InternalsVisibleToAttribute" ||
                (string)attr.ConstructorArguments[0].Value != oldWrapper) continue;
            attr.ConstructorArguments[0] = new CustomAttributeArgument(m.TypeSystem.String, wrapper);
        }
        asm.Name.Version = adapter.Name.Version;
        Unity6Edits.ApplyVisualSettings(m, adapter.MainModule.GetType("DawnVisualPack.Unity6.Frame"));
        m.Mvid = new Guid("632b0a14-44af-4844-8d30-28420fce62f8");
        asm.Write(output);
        return 0;
    }

    static int Extract(string dll, string name, string outFile)
    {
        using var asm = Load(dll);
        var res = asm.MainModule.Resources.FirstOrDefault(r => r.Name == name);
        if (res == null) { Console.Error.WriteLine("resource not found: " + name); return 1; }
        var data = ((EmbeddedResource)res).GetResourceData();
        File.WriteAllBytes(outFile, data);
        Console.WriteLine($"extracted {name} {data.Length} bytes -> {outFile}");
        return 0;
    }

    // --------------------------------------------------------------- ldstr
    static int LdStr(string dll, string pattern)
    {
        var re = new Regex(pattern, RegexOptions.IgnoreCase);
        using var asm = Load(dll);
        foreach (var t in asm.MainModule.GetTypes())
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                    if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s && re.IsMatch(s))
                        Console.WriteLine(t.FullName + "::" + m.Name + "  \"" + s + "\"");
            }
        return 0;
    }

    // ------------------------------------------------------------- generics
    static int Generics(string dll, string pattern)
    {
        var re = new Regex(pattern, RegexOptions.IgnoreCase);
        using var asm = Load(dll);
        foreach (var t in asm.MainModule.GetTypes())
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                {
                    if (!(ins.Operand is GenericInstanceMethod gim)) continue;
                    var name = gim.DeclaringType.FullName + "::" + gim.Name;
                    if (!re.IsMatch(name)) continue;
                    Console.WriteLine(t.FullName + "::" + m.Name + " -> " + name + "<" +
                        string.Join(", ", gim.GenericArguments.Select(a => a.FullName)) + ">");
                }
            }
        return 0;
    }

    // ------------------------------------------------------------- external
    // Resolves every reference that points outside this module against the local
    // Managed/BepInEx assemblies, so Unity/Nuclear Option/Mirage API drift is visible.
    static int External(string dll)
    {
        using var asm = Load(dll);
        var mod = asm.MainModule;
        int missing = 0, checkedTypes = 0, checkedMembers = 0, skippedSpecs = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Bad(string kind, string what)
        {
            if (!seen.Add(kind + " " + what)) return;
            missing++;
            if (missing <= 40) Console.WriteLine("MISSING-" + kind + " " + what);
        }
        foreach (var tr in mod.GetTypeReferences())
        {
            if (tr.Scope is ModuleDefinition) continue;
            if (tr is TypeSpecification) { skippedSpecs++; continue; }
            checkedTypes++;
            try { if (tr.Resolve() == null) Bad("TYPE", tr.FullName + " [" + tr.Scope + "]"); }
            catch (Exception ex) { Bad("TYPE", tr.FullName + " [" + tr.Scope + "] (" + ex.GetType().Name + ")"); }
        }
        foreach (var mr in mod.GetMemberReferences())
        {
            if (mr.DeclaringType == null || mr.DeclaringType.Scope is ModuleDefinition) continue;
            if (mr.DeclaringType is TypeSpecification) { skippedSpecs++; continue; }
            checkedMembers++;
            try { if (mr.Resolve() == null) Bad("MEMBER", mr.FullName); }
            catch (Exception ex) { Bad("MEMBER", mr.FullName + " (" + ex.GetType().Name + ")"); }
        }
        Console.WriteLine($"external: types {checkedTypes}, members {checkedMembers}, generic-specs skipped {skippedSpecs}, missing {missing}");
        return missing == 0 ? 0 : 6;
    }

    // -------------------------------------------------------------- verify
    static int Verify(string dll)
    {
        using var asm = Load(dll);
        var mod = asm.MainModule;
        int errors = 0, methods = 0, refs = 0;
        void Bad(string what) { errors++; if (errors <= 40) Console.WriteLine("DANGLING " + what); }
        foreach (var t in mod.GetTypes())
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                methods++;
                foreach (var ins in m.Body.Instructions)
                {
                    if (ins.Operand is MethodReference mr)
                    {
                        refs++;
                        if (!SameModule(mr.DeclaringType, mod)) continue;
                        MethodDefinition def = null;
                        try { def = mr.Resolve(); } catch { }
                        if (def == null || def.Module != mod) Bad($"{t.FullName}::{m.Name} -> method {mr.FullName}");
                    }
                    else if (ins.Operand is FieldReference fr)
                    {
                        refs++;
                        if (!SameModule(fr.DeclaringType, mod)) continue;
                        FieldDefinition def = null;
                        try { def = fr.Resolve(); } catch { }
                        if (def == null || def.Module != mod) Bad($"{t.FullName}::{m.Name} -> field {fr.FullName}");
                    }
                    else if (ins.Operand is TypeReference tr)
                    {
                        refs++;
                        if (!SameModule(tr, mod)) continue;
                        TypeDefinition def = null;
                        try { def = tr.Resolve(); } catch { }
                        if (def == null || def.Module != mod) Bad($"{t.FullName}::{m.Name} -> type {tr.FullName}");
                    }
                }
            }
        // resources named by literals must exist
        var names = new HashSet<string>(mod.Resources.Select(r => r.Name), StringComparer.Ordinal);
        int missing = 0;
        foreach (var t in mod.GetTypes())
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                {
                    if (ins.OpCode != OpCodes.Ldstr || !(ins.Operand is string s) || s.Length < 12) continue;
                    if (!s.StartsWith("BoscaliSummer.", StringComparison.Ordinal) && !s.StartsWith("NOAvionics.", StringComparison.Ordinal)) continue;
                    if (s.Contains(' ') || s.Contains('/') && !s.Contains('.')) continue;
                    if (names.Contains(s)) continue;
                    // only report names that look like resources, not log messages
                    if (!(s.EndsWith(".bundle") || s.EndsWith(".png") || s.EndsWith(".wav") || s.EndsWith(".txt") || s.EndsWith(".avss") || s.EndsWith(".fui") || s.EndsWith(".bsmap") || s.EndsWith(".seamodel"))) continue;
                    missing++;
                    if (missing <= 30) Console.WriteLine("MISSING-RESOURCE " + s + " in " + t.FullName + "::" + m.Name);
                }
            }
        Console.WriteLine($"verify: assembly {asm.Name.Name}, methods {methods}, tokens {refs}, dangling {errors}, missing resources {missing}");
        return errors == 0 && missing == 0 ? 0 : 4;
    }

    static bool SameModule(TypeReference tr, ModuleDefinition mod)
    {
        if (tr is GenericParameter) return false;
        if (tr is TypeSpecification) return false; // generic/array spec: element checked through its own tokens
        var scope = tr.Scope;
        if (scope is ModuleDefinition md) return md == mod;
        if (scope is AssemblyNameReference anr) return anr.Name == mod.Assembly.Name.Name;
        return false;
    }

    // ---------------------------------------------------------------- attr
    static int Attr(string dll)
    {
        using var asm = Load(dll);
        Console.WriteLine("== assembly attributes ==");
        foreach (var a in asm.CustomAttributes) Console.WriteLine(Fmt(a));
        foreach (var a in asm.MainModule.CustomAttributes) Console.WriteLine("module: " + Fmt(a));
        Console.WriteLine("== type attributes of interest ==");
        foreach (var t in asm.MainModule.GetTypes())
            foreach (var a in t.CustomAttributes)
            {
                var n = a.AttributeType.FullName;
                if (n.Contains("BepIn") || n.Contains("Harmony") || n.Contains("Plugin"))
                    Console.WriteLine(t.FullName + " : " + Fmt(a));
            }
        return 0;
    }

    static string Fmt(CustomAttribute a)
    {
        var sb = new StringBuilder(a.AttributeType.FullName + "(");
        sb.Append(string.Join(", ", a.ConstructorArguments.Select(Arg)));
        foreach (var f in a.Fields) sb.Append($" {f.Name}={Arg(f.Argument)}");
        foreach (var p in a.Properties) sb.Append($" {p.Name}={Arg(p.Argument)}");
        sb.Append(')');
        return sb.ToString();
    }

    static string Arg(CustomAttributeArgument a)
    {
        if (a.Value is CustomAttributeArgument[] arr) return "[" + string.Join(", ", arr.Select(Arg)) + "]";
        if (a.Value is TypeReference tr) return "typeof(" + tr.FullName + ")";
        return a.Value?.ToString() ?? "null";
    }

    // ---------------------------------------------------------------- xref
    static int Xref(string dll, string pattern)
    {
        var re = new Regex(pattern, RegexOptions.IgnoreCase);
        using var asm = Load(dll);
        var mod = asm.MainModule;
        foreach (var t in mod.GetTypes())
        {
            foreach (var f in t.Fields)
                if (re.IsMatch(f.FieldType.FullName)) Console.WriteLine($"FIELD {t.FullName}::{f.Name} : {f.FieldType.FullName}");
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                {
                    string s = null;
                    if (ins.Operand is MethodReference mr && re.IsMatch(mr.DeclaringType.FullName + "::" + mr.Name)) s = mr.DeclaringType.FullName + "::" + mr.Name;
                    else if (ins.Operand is FieldReference fr && re.IsMatch(fr.DeclaringType.FullName + "::" + fr.Name)) s = fr.DeclaringType.FullName + "::" + fr.Name;
                    else if (ins.Operand is TypeReference tr && re.IsMatch(tr.FullName)) s = "type " + tr.FullName;
                    if (s != null) Console.WriteLine($"IL {t.FullName}::{m.Name} -> {s}");
                }
            }
        }
        return 0;
    }

    // ------------------------------------------------------------- reswho
    static int ResWho(string dll, string rootsFile, string editsFile, string query)
    {
        using var asm = Load(dll);
        var c = new Closure(asm.MainModule) { Edits = Edits.Load(editsFile) };
        ApplyRoots(c, ReadRoots(rootsFile));
        c.Run();
        var re = new Regex(query, RegexOptions.IgnoreCase);
        foreach (var t in c.Kept.Values)
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                {
                    if (ins.OpCode != OpCodes.Ldstr || !(ins.Operand is string s) || s.Length < 8) continue;
                    if (re.IsMatch(s)) Console.WriteLine($"\"{s}\"  in {t.FullName}::{m.Name}");
                }
            }
        return 0;
    }

    // ---------------------------------------------------------------- why
    static int Why(string dll, string rootsFile, string target, string editsFile)
    {
        using var asm = Load(dll);
        var edits = Edits.Load(editsFile);
        ApplyPreEdits(asm.MainModule, edits);
        var c = new Closure(asm.MainModule) { Edits = edits };
        ApplyRoots(c, ReadRoots(rootsFile));
        c.Run();
        var name = target;
        var seen = new HashSet<string>();
        while (name != null && seen.Add(name))
        {
            Console.WriteLine(name);
            if (!c.Because.TryGetValue(name, out var parent) || parent == null) break;
            Console.WriteLine("   <- referenced by " + parent);
            name = parent;
        }
        return 0;
    }

    // ------------------------------------------------------------ closure
    sealed class Closure
    {
        public Dictionary<string, TypeDefinition> Kept = new(StringComparer.Ordinal);
        public Dictionary<string, string> Because = new(StringComparer.Ordinal);
        public Queue<TypeDefinition> Work = new();
        public Edits Edits = new Edits();
        string _cur = "<root>";
        readonly ModuleDefinition _mod;

        public Closure(ModuleDefinition mod)
        {
            _mod = mod;
            // The CLR reserves the first TypeDef row for the global module type.
            var moduleType = mod.Types.FirstOrDefault();
            if (moduleType == null || moduleType.FullName != "<Module>")
                throw new InvalidOperationException("Assembly is missing its first <Module> type definition.");
            Add(moduleType);
        }

        public void AddByName(string fullName)
        {
            foreach (var t in _mod.GetTypes())
                if (t.FullName == fullName) { Add(t); return; }
        }

        public void AddPrefix(string prefix)
        {
            foreach (var t in _mod.GetTypes())
                if (t.FullName.StartsWith(prefix, StringComparison.Ordinal)) Add(t);
        }

        public void Add(TypeDefinition t)
        {
            if (t == null) return;
            if (Kept.ContainsKey(t.FullName)) return;
            Kept[t.FullName] = t;
            Because[t.FullName] = _cur;
            Work.Enqueue(t);
        }

        public void Run()
        {
            while (Work.Count > 0)
            {
                var t = Work.Dequeue();
                _cur = t.FullName;
                if (Edits.InRemovedNested(t)) continue;
                AddTypeRef(t.BaseType);
                foreach (var i in t.Interfaces) AddTypeRef(i.InterfaceType);
                foreach (var g in t.GenericParameters) foreach (var c in g.Constraints) AddTypeRef(c);
                foreach (var f in t.Fields) { if (Edits.SkipsMember(t, f.Name)) continue; AddTypeRef(f.FieldType); AddAttrs(f.CustomAttributes); }
                foreach (var p in t.Properties) { AddTypeRef(p.PropertyType); foreach (var x in p.Parameters) AddTypeRef(x.ParameterType); }
                foreach (var e in t.Events) AddTypeRef(e.EventType);
                AddAttrs(t.CustomAttributes);
                foreach (var m in t.Methods)
                {
                    if (Edits.SkipsMember(t, m.Name)) continue;
                    AddTypeRef(m.ReturnType);
                    foreach (var p in m.Parameters) { AddTypeRef(p.ParameterType); AddAttrs(p.CustomAttributes); }
                    foreach (var g in m.GenericParameters) foreach (var c in g.Constraints) AddTypeRef(c);
                    foreach (var o in m.Overrides) AddMember(o);
                    AddAttrs(m.CustomAttributes);
                    AddAttrs(m.MethodReturnType.CustomAttributes);
                    if (!m.HasBody) continue;
                    foreach (var v in m.Body.Variables) AddTypeRef(v.VariableType);
                    foreach (var h in m.Body.ExceptionHandlers) AddTypeRef(h.CatchType);
                    foreach (var ins in m.Body.Instructions)
                    {
                        switch (ins.Operand)
                        {
                            case TypeReference tr: AddTypeRef(tr); break;
                            case MethodReference mr: AddMember(mr); break;
                            case FieldReference fr: AddMember(fr); break;
                            case CallSite cs:
                                AddTypeRef(cs.ReturnType);
                                foreach (var p in cs.Parameters) AddTypeRef(p.ParameterType);
                                break;
                        }
                    }
                }
            }
        }

        void AddAttrs(IEnumerable<CustomAttribute> attrs)
        {
            foreach (var a in attrs)
            {
                AddTypeRef(a.AttributeType);
                foreach (var arg in a.ConstructorArguments) AddAttrArg(arg);
                foreach (var f in a.Fields) AddAttrArg(f.Argument);
                foreach (var p in a.Properties) AddAttrArg(p.Argument);
            }
        }

        void AddAttrArg(CustomAttributeArgument arg)
        {
            if (arg.Value is TypeReference tr) AddTypeRef(tr);
            else if (arg.Value is CustomAttributeArgument[] arr) foreach (var x in arr) AddAttrArg(x);
        }

        void AddMember(MemberReference mr)
        {
            if (mr == null) return;
            AddTypeRef(mr.DeclaringType);
            if (mr is MethodReference m)
            {
                AddTypeRef(m.ReturnType);
                foreach (var p in m.Parameters) AddTypeRef(p.ParameterType);
                foreach (var g in m.GenericParameters) foreach (var c in g.Constraints) AddTypeRef(c);
                if (m is GenericInstanceMethod gim) foreach (var a in gim.GenericArguments) AddTypeRef(a);
            }
            else if (mr is FieldReference f) AddTypeRef(f.FieldType);
        }

        public void AddTypeRef(TypeReference tr)
        {
            if (tr == null) return;
            switch (tr)
            {
                case GenericParameter _: return;
                case TypeDefinition td: Add(td); return;
                case ArrayType at: AddTypeRef(at.ElementType); return;
                case ByReferenceType bt: AddTypeRef(bt.ElementType); return;
                case PointerType pt: AddTypeRef(pt.ElementType); return;
                case PinnedType pin: AddTypeRef(pin.ElementType); return;
                case SentinelType st: AddTypeRef(st.ElementType); return;
                case OptionalModifierType om: AddTypeRef(om.ElementType); AddTypeRef(om.ModifierType); return;
                case RequiredModifierType rm: AddTypeRef(rm.ElementType); AddTypeRef(rm.ModifierType); return;
                case FunctionPointerType fp:
                    AddTypeRef(fp.ReturnType);
                    foreach (var p in fp.Parameters) AddTypeRef(p.ParameterType);
                    return;
                case GenericInstanceType gi:
                    AddTypeRef(gi.ElementType);
                    foreach (var a in gi.GenericArguments) AddTypeRef(a);
                    return;
                case TypeSpecification spec:
                    AddTypeRef(spec.ElementType); return;
            }
            var scope = tr.Scope;
            bool sameModule = scope is ModuleDefinition md && md == _mod;
            if (!sameModule && scope is AssemblyNameReference anr && anr.Name == _mod.Assembly.Name.Name) sameModule = true;
            if (!sameModule) return;
            TypeDefinition def = null;
            try { def = tr.Resolve(); } catch { }
            if (def != null && def.Module == _mod) Add(def);
        }
    }

    // -------------------------------------------------------------- edits
    sealed class Edits
    {
        public readonly HashSet<string> Skip = new(StringComparer.Ordinal);
        public readonly HashSet<string> RemoveMethods = new(StringComparer.Ordinal);
        public readonly HashSet<string> RemoveFields = new(StringComparer.Ordinal);
        public readonly HashSet<string> RemoveNested = new(StringComparer.Ordinal);
        public readonly HashSet<string> StripAttrs = new(StringComparer.Ordinal);
        public readonly HashSet<string> KeepResources = new(StringComparer.Ordinal);
        public readonly List<string[]> EmptyArrayReturns = new();
        public readonly List<string[]> Renames = new();
        public readonly List<string[]> StripBinds = new();
        public readonly List<string[]> KeepBinds = new();
        public readonly List<string[]> StripCalls = new();
        public readonly List<string[]> KeepMembers = new();
        public readonly List<string[]> EnumLabels = new();
        public readonly HashSet<string> RemoveMethodsEarly = new(StringComparer.Ordinal);
        public readonly HashSet<string> RemoveFieldsEarly = new(StringComparer.Ordinal);
        public readonly HashSet<string> RemovePropertiesEarly = new(StringComparer.Ordinal);
        public bool StripMfdPage;
        public bool StripPluginAttrs;
        public bool StripConsoleHotkey;
        public bool AddCloudShadowToggle;
        public bool SmoothRainAtmosphere;
        public bool HangarVisualPack;

        public bool Skips(string type, string member)
        {
            var k = type + "::" + member;
            if (Skip.Contains(k)) return true;
            foreach (var s in Skip) if (s.EndsWith("*", StringComparison.Ordinal) && k.StartsWith(s.Substring(0, s.Length - 1), StringComparison.Ordinal)) return true;
            return false;
        }

        public bool SkipsMember(TypeDefinition t, string member)
        {
            for (var cur = t; cur != null; cur = cur.DeclaringType)
                if (Skips(cur.FullName, member)) return true;
            return false;
        }

        public bool RemovesMember(HashSet<string> set, TypeDefinition t, string member)
        {
            for (var cur = t; cur != null; cur = cur.DeclaringType)
                if (set.Contains(cur.FullName + "::" + member)) return true;
            return false;
        }

        public bool InRemovedNested(TypeDefinition t)
        {
            for (var cur = t.DeclaringType; cur != null; cur = cur.DeclaringType)
                if (RemoveNested.Contains(cur.FullName)) return true;
            return false;
        }

        public static Edits Load(string path)
        {
            var e = new Edits();
            if (path == null || !File.Exists(path)) return e;
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var p = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                switch (p[0])
                {
                    case "skip-method": e.Skip.Add(p[1] + "::" + p[2]); break;
                    case "skip-field": e.Skip.Add(p[1] + "::" + p[2]); break;
                    case "remove-method": e.RemoveMethods.Add(p[1] + "::" + p[2]); break;
                    case "remove-field": e.RemoveFields.Add(p[1] + "::" + p[2]); break;
                    case "remove-nested": e.RemoveNested.Add(p[1]); break;
                    case "strip-attr": e.StripAttrs.Add(p[1] + "::" + p[2]); break;
                    case "keep-resource": e.KeepResources.Add(p[1]); break;
                    case "empty-array-return": e.EmptyArrayReturns.Add(new[] { p[1], p[2] }); break;
                    case "rename-type": e.Renames.Add(new[] { p[1], p[2] }); break;
                    case "strip-bind": e.StripBinds.Add(new[] { p[1], p[2], p[3] }); break;
                    case "keep-binds": e.KeepBinds.Add(new[] { p[1], p[2], p[3] }); break;
                    case "strip-call": e.StripCalls.Add(new[] { p[1], p[2], p[3] }); break;
                    case "keep-members": e.KeepMembers.Add(new[] { p[1], p[2] }); break;
                    case "enum-label": e.EnumLabels.Add(line.Split(new[] { ' ', '\t' }, 4, StringSplitOptions.RemoveEmptyEntries)); break;
                    case "remove-method-early": e.RemoveMethodsEarly.Add(p[1] + "::" + p[2]); break;
                    case "remove-field-early": e.RemoveFieldsEarly.Add(p[1] + "::" + p[2]); break;
                    case "remove-property-early": e.RemovePropertiesEarly.Add(p[1] + "::" + p[2]); break;
                    case "strip-console-hotkey": e.StripConsoleHotkey = true; break;
                    case "add-cloud-shadow-toggle": e.AddCloudShadowToggle = true; break;
                    case "smooth-rain-atmosphere": e.SmoothRainAtmosphere = true; break;
                    case "hangar-visual-pack": e.HangarVisualPack = true; break;
                    case "strip-mfd-page": e.StripMfdPage = true; break;
                    case "strip-plugin-attrs": e.StripPluginAttrs = true; break;
                    default: throw new ArgumentException("bad edit line: " + line);
                }
            }
            return e;
        }
    }

    static TypeDefinition FindType(ModuleDefinition mod, string fullName)
    {
        foreach (var t in mod.GetTypes()) if (t.FullName == fullName) return t;
        return null;
    }

    // Rewrites that must happen before the dependency closure is computed, so the
    // replacement really removes the unwanted code from the subset.
    static void ApplyPreEdits(ModuleDefinition mod, Edits edits)
    {
        foreach (var pair in edits.EmptyArrayReturns)
        {
            var td = FindType(mod, pair[0]) ?? throw new InvalidOperationException("empty-array-return: type not found " + pair[0]);
            var md = td.Methods.FirstOrDefault(m => m.Name == pair[1] && !m.HasParameters)
                ?? throw new InvalidOperationException("empty-array-return: method not found " + pair[0] + "::" + pair[1]);
            if (!(md.ReturnType is ArrayType arr))
                throw new InvalidOperationException("empty-array-return: return type is not an array: " + md.FullName);
            var body = md.Body;
            body.Instructions.Clear();
            body.ExceptionHandlers.Clear();
            body.Variables.Clear();
            body.InitLocals = false;
            body.MaxStackSize = 1;
            var il = body.GetILProcessor();
            il.Append(il.Create(OpCodes.Ldc_I4_0));
            il.Append(il.Create(OpCodes.Newarr, arr.ElementType));
            il.Append(il.Create(OpCodes.Ret));
            Console.WriteLine("pre-edit: " + md.FullName + " now returns an empty array");
        }

        foreach (var pair in edits.StripBinds)
            StripBindBlocks(mod, pair[0], pair[1], key => key == pair[2], "strip-bind " + pair[2]);

        foreach (var pair in edits.KeepBinds)
        {
            var keep = new HashSet<string>(pair[2].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
            StripBindBlocks(mod, pair[0], pair[1], key => !keep.Contains(key), "keep-binds");
        }

        if (edits.StripConsoleHotkey) StripConsoleHotkey(mod);
        if (edits.HangarVisualPack) HangarEdits.Apply(mod);
        foreach (var pair in edits.KeepMembers) KeepMembers(mod, pair[0], pair[1]);
        foreach (var call in edits.StripCalls) StripCall(mod, call[0], call[1], call[2]);

        if (edits.EnumLabels.Count != 0)
        {
            var scope = mod.AssemblyReferences.FirstOrDefault(r => r.Name == "netstandard") ??
                mod.AssemblyReferences.Single(r => r.Name == "System");
            foreach (var label in edits.EnumLabels)
            {
                var type = FindType(mod, label[1]);
                var field = type?.Fields.SingleOrDefault(f => f.IsLiteral && f.Name == label[2]);
                if (type?.IsEnum != true || field == null)
                    throw new InvalidOperationException($"enum-label: missing {label[1]}.{label[2]}");
                // Configuration Manager reads this attribute when it draws enum choices.
                AddStringAttr(field, mod, scope, "System.ComponentModel", "DescriptionAttribute", label[3]);
            }
        }

        foreach (var pair in edits.RemoveMethodsEarly)
        {
            var parts = pair.Split(new[] { "::" }, StringSplitOptions.None);
            var td = FindType(mod, parts[0]) ?? throw new InvalidOperationException("remove-method-early: type not found " + parts[0]);
            int n = 0;
            for (int i = td.Methods.Count - 1; i >= 0; i--)
                if (td.Methods[i].Name == parts[1]) { td.Methods.RemoveAt(i); n++; }
            if (n == 0) throw new InvalidOperationException("remove-method-early: method not found " + pair);
            Console.WriteLine("pre-edit: removed method " + pair + " (" + n + ")");
        }
        foreach (var pair in edits.RemoveFieldsEarly)
        {
            var parts = pair.Split(new[] { "::" }, StringSplitOptions.None);
            var td = FindType(mod, parts[0]) ?? throw new InvalidOperationException("remove-field-early: type not found " + parts[0]);
            int n = 0;
            for (int i = td.Fields.Count - 1; i >= 0; i--)
                if (td.Fields[i].Name == parts[1]) { td.Fields.RemoveAt(i); n++; }
            if (n == 0) throw new InvalidOperationException("remove-field-early: field not found " + pair);
            Console.WriteLine("pre-edit: removed field " + pair + " (" + n + ")");
        }
        foreach (var pair in edits.RemovePropertiesEarly)
        {
            var parts = pair.Split(new[] { "::" }, StringSplitOptions.None);
            var td = FindType(mod, parts[0]) ?? throw new InvalidOperationException("remove-property-early: type not found " + parts[0]);
            int n = 0;
            for (int i = td.Properties.Count - 1; i >= 0; i--)
                if (td.Properties[i].Name == parts[1]) { td.Properties.RemoveAt(i); n++; }
            if (n == 0) throw new InvalidOperationException("remove-property-early: property not found " + pair);
            Console.WriteLine("pre-edit: removed property " + pair + " (" + n + ")");
        }

        if (edits.AddCloudShadowToggle) AddCloudShadowToggle(mod);
        if (edits.SmoothRainAtmosphere) RainAtmosphereEdits.Apply(mod, FindType);

        if (edits.StripMfdPage) StripMfdPage(mod);

        foreach (var pair in edits.Renames)
        {
            var td = FindType(mod, pair[0]) ?? throw new InvalidOperationException("rename-type: not found " + pair[0]);
            td.Name = pair[1];
            Console.WriteLine("pre-edit: renamed " + pair[0] + " -> " + td.FullName);
        }
    }

    static void StripBindBlocks(ModuleDefinition mod, string typeName, string methodName, Func<string, bool> remove, string label)
    {
        var td = FindType(mod, typeName) ?? throw new InvalidOperationException(label + ": type not found " + typeName);
        var md = td.Methods.FirstOrDefault(m => m.Name == methodName && m.HasBody)
            ?? throw new InvalidOperationException(label + ": method not found " + typeName + "::" + methodName);
        var ins = md.Body.Instructions;

        var blocks = new List<(int Start, int End, string Key)>();
        for (int i = 2; i + 1 < ins.Count; i++)
        {
            if (ins[i].OpCode != OpCodes.Ldstr || !(ins[i].Operand is string section)) continue;
            if (ins[i + 1].OpCode != OpCodes.Ldstr || !(ins[i + 1].Operand is string key)) continue;
            if (ins[i - 2].OpCode != OpCodes.Ldarg_0 || ins[i - 1].OpCode != OpCodes.Ldarg_1) continue;

            int bind = -1;
            for (int j = i + 2; j < Math.Min(ins.Count, i + 40); j++)
            {
                if (ins[j].Operand is MethodReference mr && mr.Name == "Bind" && mr.DeclaringType.FullName == "BepInEx.Configuration.ConfigFile")
                { bind = j; break; }
                if (ins[j].OpCode == OpCodes.Stfld) break;
            }
            if (bind < 0) continue;
            int end = -1;
            for (int j = bind + 1; j < Math.Min(ins.Count, bind + 5); j++)
                if (ins[j].OpCode == OpCodes.Stfld) { end = j; break; }
            if (end < 0) throw new InvalidOperationException(label + ": bind block without stfld for " + key);
            blocks.Add((i - 2, end, key));
            i = end;
        }

        int removed = 0;
        foreach (var b in blocks.OrderByDescending(x => x.Start))
        {
            if (!remove(b.Key)) continue;
            var doomed = new HashSet<Instruction>();
            for (int i = b.Start; i <= b.End; i++) doomed.Add(ins[i]);
            foreach (var inst in ins)
            {
                if (inst.Operand is Instruction target && doomed.Contains(target))
                    throw new InvalidOperationException(label + ": branch target inside removed bind block " + b.Key);
                if (inst.Operand is Instruction[] targets && targets.Any(doomed.Contains))
                    throw new InvalidOperationException(label + ": switch target inside removed bind block " + b.Key);
            }
            var ilp = md.Body.GetILProcessor();
            for (int i = b.End; i >= b.Start; i--) ilp.Remove(ins[i]);
            removed++;
            Console.WriteLine("pre-edit: removed config bind " + b.Key + " from " + typeName + "::" + methodName);
        }
        if (removed == 0) throw new InvalidOperationException(label + ": no config bind block removed in " + typeName + "::" + methodName);
    }

    static void StripConsoleHotkey(ModuleDefinition mod)
    {
        var td = FindType(mod, "BoscaliSummer.Features.Weather.Runtime.WeatherManager")
            ?? throw new InvalidOperationException("strip-console-hotkey: WeatherManager missing");
        var md = td.Methods.First(m => m.Name == "Update" && m.HasBody);
        var ins = md.Body.Instructions;
        int toggle = ins.ToList().FindIndex(x => x.Operand is MethodReference mr && mr.Name == "ToggleConsole");
        if (toggle < 0) throw new InvalidOperationException("strip-console-hotkey: ToggleConsole call not found");
        int start = -1;
        for (int i = toggle - 1; i >= 1; i--)
        {
            if (ins[i].OpCode == OpCodes.Ldarg_0 && ins[i + 1].OpCode == OpCodes.Ldfld
                && ins[i + 1].Operand is FieldReference fr && fr.Name == "settings")
            { start = i; break; }
        }
        if (start < 0) throw new InvalidOperationException("strip-console-hotkey: settings gate not found");
        var doomed = new HashSet<Instruction>();
        for (int i = start; i <= toggle; i++) doomed.Add(ins[i]);
        foreach (var inst in ins)
        {
            if (inst.Operand is Instruction target && doomed.Contains(target))
                throw new InvalidOperationException("strip-console-hotkey: branch target inside removed range");
            if (inst.Operand is Instruction[] targets && targets.Any(doomed.Contains))
                throw new InvalidOperationException("strip-console-hotkey: switch target inside removed range");
        }
        var ilp = md.Body.GetILProcessor();
        for (int i = toggle; i >= start; i--) ilp.Remove(ins[i]);
        Console.WriteLine("pre-edit: removed ConsoleKeyPressed/ToggleConsole path from WeatherManager.Update");
    }

    static void KeepMembers(ModuleDefinition mod, string typeName, string names)
    {
        var td = FindType(mod, typeName) ?? throw new InvalidOperationException("keep-members: type not found " + typeName);
        var keep = new HashSet<string>(names.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
        int removed = 0;
        for (int i = td.Fields.Count - 1; i >= 0; i--)
            if (!keep.Contains(td.Fields[i].Name)) { td.Fields.RemoveAt(i); removed++; }
        for (int i = td.Methods.Count - 1; i >= 0; i--)
            if (!keep.Contains(td.Methods[i].Name)) { td.Methods.RemoveAt(i); removed++; }
        for (int i = td.Properties.Count - 1; i >= 0; i--)
            if (!keep.Contains(td.Properties[i].Name)) { td.Properties.RemoveAt(i); removed++; }
        for (int i = td.Events.Count - 1; i >= 0; i--)
            if (!keep.Contains(td.Events[i].Name)) { td.Events.RemoveAt(i); removed++; }
        Console.WriteLine("pre-edit: " + typeName + " trimmed to " + keep.Count + " named members (removed " + removed + ")");
    }

    static void StripCall(ModuleDefinition mod, string typeName, string methodName, string callee)
    {
        var td = FindType(mod, typeName) ?? throw new InvalidOperationException("strip-call: type not found " + typeName);
        var md = td.Methods.FirstOrDefault(m => m.Name == methodName && m.HasBody)
            ?? throw new InvalidOperationException("strip-call: method not found " + typeName + "::" + methodName);
        var ins = md.Body.Instructions;
        var remove = new List<int>();
        for (int i = 1; i < ins.Count; i++)
        {
            if (ins[i].Operand is MethodReference mr && mr.Name == callee && ins[i - 1].OpCode == OpCodes.Ldarg_0)
            { remove.Add(i - 1); remove.Add(i); }
        }
        if (remove.Count == 0) throw new InvalidOperationException("strip-call: " + callee + " not called from " + typeName + "::" + methodName);
        var ilp = md.Body.GetILProcessor();
        foreach (var i in remove.OrderByDescending(x => x)) ilp.Remove(ins[i]);
        Console.WriteLine("pre-edit: removed " + callee + " call(s) from " + typeName + "::" + methodName);
    }

    static void AddCloudShadowToggle(ModuleDefinition mod)
    {
        var td = FindType(mod, "BoscaliSummer.Features.Weather.Visuals.WeatherCloudShadows")
            ?? throw new InvalidOperationException("add-cloud-shadow-toggle: WeatherCloudShadows missing");
        var field = td.Fields.FirstOrDefault(f => f.Name == "CloudShadowsEnabled");
        if (field == null)
        {
            field = new FieldDefinition("CloudShadowsEnabled", FieldAttributes.Public | FieldAttributes.Static, mod.TypeSystem.Boolean);
            td.Fields.Add(field);
            Console.WriteLine("pre-edit: added WeatherCloudShadows.CloudShadowsEnabled static field (plugin sets it)");
        }
        var md = td.Methods.FirstOrDefault(m => m.Name == "Update" && m.HasBody)
            ?? throw new InvalidOperationException("add-cloud-shadow-toggle: Update missing");
        var hide = td.Methods.FirstOrDefault(m => m.Name == "Hide")
            ?? throw new InvalidOperationException("add-cloud-shadow-toggle: Hide missing");
        var body = md.Body;
        var il = body.GetILProcessor();
        var first = body.Instructions[0];
        var ldsfld = il.Create(OpCodes.Ldsfld, field);
        var brtrue = il.Create(OpCodes.Brtrue, first);
        var ldarg0 = il.Create(OpCodes.Ldarg_0);
        var callHide = il.Create(OpCodes.Call, hide);
        var ret = il.Create(OpCodes.Ret);
        il.InsertBefore(first, ldsfld);
        il.InsertAfter(ldsfld, brtrue);
        il.InsertAfter(brtrue, ldarg0);
        il.InsertAfter(ldarg0, callHide);
        il.InsertAfter(callHide, ret);
        Console.WriteLine("pre-edit: WeatherCloudShadows.Update now honours CloudShadowsEnabled and restores the native light cookie when off");
    }

    static void StripMfdPage(ModuleDefinition mod)
    {
        var td = FindType(mod, "BoscaliSummer.Features.Weather.WeatherModule")
            ?? throw new InvalidOperationException("strip-mfd-page: WeatherModule missing");
        var md = td.Methods.First(m => m.Name == "Install");
        var ins = md.Body.Instructions;
        int idx = -1;
        for (int i = 0; i < ins.Count; i++)
            if (ins[i].OpCode == OpCodes.Newobj && ins[i].Operand is MethodReference mr && mr.DeclaringType.Name == "WeatherMfdPanel")
            { idx = i; break; }
        if (idx < 5) throw new InvalidOperationException("strip-mfd-page: WeatherMfdPanel construction not found");
        int start = idx - 5, end = idx + 2;
        if (end >= ins.Count) throw new InvalidOperationException("strip-mfd-page: call block truncated");
        if (ins[start].OpCode != OpCodes.Ldarg_1 || ins[start + 1].OpCode != OpCodes.Ldarg_1
            || ins[idx + 1].OpCode != OpCodes.Callvirt || !(ins[idx + 1].Operand is MethodReference add) || add.Name != "AddMfdPage"
            || ins[idx + 2].OpCode != OpCodes.Pop)
            throw new InvalidOperationException("strip-mfd-page: unexpected IL pattern");

        var removed = new HashSet<Instruction>();
        for (int i = start; i <= end; i++) removed.Add(ins[i]);
        foreach (var inst in ins)
        {
            if (inst.Operand is Instruction target && removed.Contains(target))
                throw new InvalidOperationException("strip-mfd-page: branch target inside removed block");
            if (inst.Operand is Instruction[] targets && targets.Any(removed.Contains))
                throw new InvalidOperationException("strip-mfd-page: branch target inside removed block");
        }
        var ilp = md.Body.GetILProcessor();
        for (int i = end; i >= start; i--) ilp.Remove(ins[i]);
        Console.WriteLine("pre-edit: removed dead MFD weather page registration from WeatherModule.Install");
    }

    static string[] ReadRoots(string path) =>        File.ReadAllLines(path).Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("#")).ToArray();

    static void ApplyRoots(Closure c, string[] roots)
    {
        foreach (var r in roots)
        {
            if (r.EndsWith(".*", StringComparison.Ordinal)) c.AddPrefix(r.Substring(0, r.Length - 1));
            else if (r.EndsWith("*", StringComparison.Ordinal)) c.AddPrefix(r.Substring(0, r.Length - 1));
            else c.AddByName(r);
        }
    }

    static int ClosureCmd(string dll, string rootsFile, string outReport, string editsFile)
    {
        using var asm = Load(dll);
        var mod = asm.MainModule;
        var edits = Edits.Load(editsFile);
        ApplyPreEdits(mod, edits);
        var c = new Closure(mod) { Edits = edits };
        ApplyRoots(c, ReadRoots(rootsFile));
        c.Run();
        var all = mod.GetTypes().ToList();
        var sb = new StringBuilder();
        sb.AppendLine($"assembly {asm.Name.Name} {asm.Name.Version}");
        sb.AppendLine($"types total {all.Count} kept {c.Kept.Count} dropped {all.Count - c.Kept.Count}");
        sb.AppendLine($"methods total {all.Sum(t => t.Methods.Count)} kept {c.Kept.Values.Sum(t => t.Methods.Count)}");
        sb.AppendLine();
        sb.AppendLine("== kept types ==");
        foreach (var n in c.Kept.Keys.OrderBy(x => x, StringComparer.Ordinal)) sb.AppendLine(n);
        sb.AppendLine();
        sb.AppendLine("== dropped types ==");
        foreach (var t in all.Where(t => !c.Kept.ContainsKey(t.FullName)).Select(t => t.FullName).OrderBy(x => x, StringComparer.Ordinal))
            sb.AppendLine(t);
        // resource reachability + internal reflection strings
        var res = mod.Resources.Select(r => r.Name).ToList();
        var literals = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in c.Kept.Values)
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                    if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s && s.Length > 0) literals.Add(s);
            }
        var keepRes = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var lit in literals)
        {
            foreach (var rn in res)
            {
                if (rn == lit) keepRes.Add(rn);
                else if (lit.Length >= 20 && (lit.EndsWith(".", StringComparison.Ordinal) || lit.EndsWith("/", StringComparison.Ordinal))
                         && rn.StartsWith(lit, StringComparison.Ordinal)) keepRes.Add(rn);
            }
        }
        sb.AppendLine();
        sb.AppendLine("== resources directly named by kept IL ==");
        foreach (var r in keepRes) sb.AppendLine(r);
        sb.AppendLine();
        sb.AppendLine("== kept IL literals that look like internal type names ==");
        foreach (var l in literals.Where(x => x.StartsWith("BoscaliSummer.") && x.Contains('.')).OrderBy(x => x))
            sb.AppendLine(l);
        File.WriteAllText(outReport, sb.ToString(), new UTF8Encoding(false));
        Console.WriteLine($"kept {c.Kept.Count}/{all.Count} types; resources named {keepRes.Count}; report {outReport}");
        return 0;
    }

    static void AddStringAttr(ICustomAttributeProvider target, ModuleDefinition mod, AssemblyNameReference scope,
        string ns, string name, string value)
    {
        var tr = new TypeReference(ns, name, mod, scope, false);
        var mr = new MethodReference(".ctor", mod.TypeSystem.Void, tr) { HasThis = true };
        mr.Parameters.Add(new ParameterDefinition(mod.TypeSystem.String));
        var ca = new CustomAttribute(mr);
        ca.ConstructorArguments.Add(new CustomAttributeArgument(mod.TypeSystem.String, value));
        target.CustomAttributes.Add(ca);
    }

    static string SafeRefName(TypeReference t)
    {
        try { return t.FullName; } catch { return "<" + t.Name + ">"; }
    }

    static string SafeName(TypeDefinition t)
    {
        try { return t.FullName; } catch { return "<" + t.Name + ">"; }
    }

    // --------------------------------------------------------------- trim
    static int TrimCmd(string dll, string rootsFile, string outDll, string asmName, string editsFile)
    {
        using var asm = Load(dll);
        var mod = asm.MainModule;
        var edits = Edits.Load(editsFile);
        ApplyPreEdits(mod, edits);
        var c = new Closure(mod) { Edits = edits };
        ApplyRoots(c, ReadRoots(rootsFile));
        c.Run();

        // resources
        var res = mod.Resources.ToList();
        var keep = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rn in edits.KeepResources) keep.Add(rn);
        var literals = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in c.Kept.Values)
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                    if (ins.OpCode == OpCodes.Ldstr && ins.Operand is string s && s.Length >= 8) literals.Add(s);
            }
        foreach (var rn in res.Select(r => r.Name))
        {
            if (keep.Contains(rn)) continue;
            foreach (var lit in literals)
                if (lit.Length >= 20 && (lit.EndsWith(".", StringComparison.Ordinal) || lit.EndsWith("/", StringComparison.Ordinal))
                    && rn.StartsWith(lit, StringComparison.Ordinal)) { keep.Add(rn); break; }
        }
        long keptBytes = 0;
        Console.WriteLine("trim: filtering resources");
        foreach (var r in res)
        {
            if (!keep.Contains(r.Name)) { mod.Resources.Remove(r); continue; }
            if (r is not EmbeddedResource er) continue;
            var data = er.GetResourceData();
            if (r.Name is "BoscaliSummer.Command.terrain2_map.bmap" or "BoscaliSummer.Command.terrain_naval_map.bmap")
            {
                using var output = new MemoryStream();
                using (var compressor = new DeflateStream(output, CompressionLevel.Optimal, true))
                    compressor.Write(data, 0, data.Length);
                data = output.ToArray();
                mod.Resources[mod.Resources.IndexOf(r)] = new EmbeddedResource(r.Name + ".deflate", r.Attributes, data);
            }
            keptBytes += data.LongLength;
        }

        // types
        int removed = 0;
        Console.WriteLine("trim: filtering types");
        var snapshot = mod.Types.ToList();
        for (int i = 0; i < snapshot.Count; i++)
        {
            var t = snapshot[i];
            if (i % 250 == 0) Console.WriteLine("  type scan " + i + "/" + snapshot.Count);
            try
            {
                string fn = t.FullName;
                if (!c.Kept.ContainsKey(fn)) { mod.Types.Remove(t); removed++; }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("type filter failed at index " + i + " name=" + SafeName(t), ex);
            }
        }

        // Nested types are not part of module.Types; prune the ones the closure dropped
        // (for example compiler-generated closures of removed methods).
        void PruneNested(TypeDefinition parent)
        {
            foreach (var n in parent.NestedTypes.ToList())
            {
                if (!c.Kept.ContainsKey(n.FullName)) parent.NestedTypes.Remove(n);
                else PruneNested(n);
            }
        }
        foreach (var t in mod.Types.ToList()) PruneNested(t);

        // member-level removals declared in the audit edits file
        Console.WriteLine("trim: applying member edits");
        foreach (var t in mod.Types.ToList())
        {
            try
            {
                if (edits.InRemovedNested(t))
                {
                    t.Methods.Clear();
                    t.Fields.Clear();
                    continue;
                }
                foreach (var m in t.Methods.ToList())
                    if (edits.RemovesMember(edits.RemoveMethods, t, m.Name)) t.Methods.Remove(m);
                foreach (var f in t.Fields.ToList())
                    if (edits.RemovesMember(edits.RemoveFields, t, f.Name)) t.Fields.Remove(f);
                if (edits.StripPluginAttrs)
                    for (int i = t.CustomAttributes.Count - 1; i >= 0; i--)
                    {
                        var an = t.CustomAttributes[i].AttributeType.FullName;
                        if (an.StartsWith("BepInEx.BepIn", StringComparison.Ordinal) || an == "BepInEx.BepInPlugin")
                            t.CustomAttributes.RemoveAt(i);
                    }
                foreach (var a in t.CustomAttributes.ToList())
                    if (edits.StripAttrs.Contains(t.FullName + "::" + a.AttributeType.FullName))
                        t.CustomAttributes.Remove(a);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("member edit failed for " + SafeName(t), ex);
            }
        }

        // pre-write dangling member check (removed members still referenced by IL)
        Console.WriteLine("trim: checking member tokens");
        int bad = 0;
        var aliveTypes = new HashSet<string>(mod.GetTypes().Select(x => x.FullName), StringComparer.Ordinal);
        foreach (var t in mod.GetTypes())
        {
            if (!t.HasMethods) continue;
            foreach (var m in t.Methods)
            {
                if (!m.HasBody) continue;
                foreach (var ins in m.Body.Instructions)
                {
                    if (ins.Operand is FieldDefinition fd)
                    {
                        bool alive;
                        try { alive = aliveTypes.Contains(fd.DeclaringType.FullName) && fd.DeclaringType.Fields.Contains(fd); }
                        catch { alive = false; }
                        if (!alive) { bad++; if (bad <= 20) Console.Error.WriteLine("BROKEN-FIELD " + t.FullName + "::" + m.Name + " -> " + fd.FullName); }
                    }
                    else if (ins.Operand is MethodDefinition md)
                    {
                        bool alive;
                        try { alive = aliveTypes.Contains(md.DeclaringType.FullName) && md.DeclaringType.Methods.Contains(md); }
                        catch { alive = false; }
                        if (!alive) { bad++; if (bad <= 20) Console.Error.WriteLine("BROKEN-METHOD " + t.FullName + "::" + m.Name + " -> " + md.FullName); }
                    }
                }
            }
        }
        if (bad > 0) { Console.Error.WriteLine("trim: " + bad + " broken member tokens"); return 5; }

        // verify no dangling same-module type refs
        Console.WriteLine("trim: verifying type references");
        var dangling = mod.GetTypeReferences().Where(tr =>
        {
            if (!(tr.Scope is ModuleDefinition)) return false;
            try { return tr.Resolve() == null; } catch { return true; }
        }).Select(tr => SafeRefName(tr)).Distinct().ToList();
        if (dangling.Count > 0)
        {
            Console.Error.WriteLine("DANGLING TYPE REFS: " + string.Join(", ", dangling.Take(20)));
            return 3;
        }

        // identity
        Console.WriteLine("trim: rewriting identity");
        asm.Name.Name = asmName;
        mod.Name = asmName + ".dll";
        asm.Name.Version = new Version(0, 3, 0, 0);
        Console.WriteLine("trim: identity names set");
        // keep only the assembly attributes the trimmed code actually needs
        var keepAttrs = new List<CustomAttribute>();
        foreach (var attr in asm.CustomAttributes)
        {
            string an = "";
            try { if (attr.AttributeType != null) an = (attr.AttributeType.Namespace ?? "") + "." + (attr.AttributeType.Name ?? ""); }
            catch (Exception ex) { Console.WriteLine("trim: attribute inspect failed: " + ex.Message); }
            if (an == "System.Runtime.CompilerServices.IgnoresAccessChecksToAttribute"
                || an == "System.Runtime.CompilerServices.InternalsVisibleToAttribute"
                || an == "System.Runtime.Versioning.TargetFrameworkAttribute")
                keepAttrs.Add(attr);
        }
        Console.WriteLine("trim: assembly attributes kept " + keepAttrs.Count);
        asm.CustomAttributes.Clear();
        foreach (var a in keepAttrs) asm.CustomAttributes.Add(a);
        Console.WriteLine("trim: assembly attributes filtered");
        mod.CustomAttributes.Clear();

        // internals visible to the wrapper plugin
        var netstd = mod.AssemblyReferences.FirstOrDefault(a => a.Name == "netstandard");
        if (edits.HangarVisualPack)
            AddStringAttr(asm, mod, (AssemblyNameReference)mod.TypeSystem.CoreLibrary,
                "System.Runtime.CompilerServices", "InternalsVisibleToAttribute", "DawnVisualPack");
        if (netstd != null)
        {
            AddStringAttr(asm, mod, netstd, "System.Runtime.CompilerServices", "InternalsVisibleToAttribute", "DawnVisualPack");
            // The original IgnoresAccessChecksTo attribute has an unreadable constructor in
            // Cecil and is preserved verbatim above; only recreate it if it was lost.
            bool hasIgnore = asm.CustomAttributes.Any(a =>
            {
                try { return a.AttributeType != null && a.AttributeType.Name == "IgnoresAccessChecksToAttribute"; }
                catch { return false; }
            });
            if (!hasIgnore)
            {
                // Mono honors any attribute with this name. The baseline assembly defines the
                // attribute itself (that is why it never needed an external assembly reference),
                // so the trimmed assembly keeps that type and points the attribute at it.
                var td = FindType(mod, "System.Runtime.CompilerServices.IgnoresAccessChecksToAttribute")
                    ?? throw new InvalidOperationException("IgnoresAccessChecksToAttribute type missing from subset");
                var ctor = td.Methods.FirstOrDefault(m => m.Name == ".ctor")
                    ?? throw new InvalidOperationException("IgnoresAccessChecksToAttribute..ctor missing");
                var ca = new CustomAttribute(ctor);
                ca.ConstructorArguments.Add(new CustomAttributeArgument(mod.TypeSystem.String, "Assembly-CSharp"));
                asm.CustomAttributes.Add(ca);
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outDll)));
        Unity6Edits.Apply(mod, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outDll)), "DawnVisualPack.Unity6.dll"), edits.HangarVisualPack);
        Console.WriteLine("trim: writing output");
        asm.Write(outDll, new WriterParameters { WriteSymbols = false });
        Console.WriteLine($"trim: types kept {c.Kept.Count} removed {removed}; resources kept {keep.Count}/{res.Count} ({keptBytes} bytes)");
        Console.WriteLine($"wrote {outDll} {new FileInfo(outDll).Length} bytes");
        return 0;
    }
}

