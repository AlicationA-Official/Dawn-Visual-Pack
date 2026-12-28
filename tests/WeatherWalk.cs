// Standalone offline probe. Pass the game root as the only argument.
// This does not run Unity, apply runtime patches or join a network session.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

internal static class WeatherWalk
{
    // Candidate schedule only. No game hooks. One shuffled table per mission cycle.
    static int[] RoundEnds(uint seed, uint cycle)
    {
        uint state = unchecked(seed + 0x9E3779B9u * (cycle + 1));
        if (state == 0) state = 1;
        var table = Enumerable.Range(0, 181).ToArray();
        for (int i = table.Length - 1; i > 0; --i)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            int j = (int)(((ulong)state * (uint)(i + 1)) >> 32);
            (table[i], table[j]) = (table[j], table[i]);
        }
        int end = 0;
        return table.Select(extra => end += 120 + extra).ToArray();
    }

    static void CheckClock()
    {
        const uint seed = 2560971151u;
        var host = RoundEnds(seed, 0);
        var join = RoundEnds(seed, 0);
        var secs = host.Zip(host.Prepend(0), (end, start) => end - start).ToArray();
        if (host.Last() != 38010 || !secs.OrderBy(t => t).SequenceEqual(Enumerable.Range(120,181))
            || host.SequenceEqual(RoundEnds(seed, 1))) throw new Exception("bad duration table");
        int expected = 0;
        for (int t = 0; t < host.Last(); t++)
        {
            if (t == host[expected]) ++expected;
            // Late join from mission time only. No shared random generator or frame counter.
            int index = Array.BinarySearch(join, t);
            if ((index < 0 ? ~index : index + 1) != expected) throw new Exception("late join mismatch");
        }
        Console.WriteLine($"Prototype: {secs.Length} rounds, {host.Last()} mission seconds, " +
                          $"first durations {string.Join(", ", secs.Take(5))}, late join OK");
    }

    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static float F(object v, string n) => (float)v.GetType().GetField(n, All).GetValue(v);
    static object M(Type t, string n, params object[] args) => t.GetMethod(n, All).Invoke(null, args);

    static void Main(string[] args)
    {
        CheckClock();
        string root = Path.GetFullPath(args[0]);
        var pack = Path.Combine(root, "BepInEx", "plugins", "DawnVisualPack", "DawnVisualPack.dll");
        var ctx = AssemblyLoadContext.Default;
        ctx.Resolving += (c, n) => new[] { "NuclearOption_Data/Managed", "BepInEx/core" }
            .Select(x => Path.Combine(root, x, n.Name + ".dll"))
            .Where(File.Exists).Select(p => c.LoadFromAssemblyPath(p)).FirstOrDefault();
        var mod = ctx.LoadFromAssemblyPath(pack);
        var core = (Assembly)M(mod.GetType("DawnVisualPack.EmbeddedCore"), "Initialize");
        Type Domain(string n) => core.GetType("BoscaliSummer.Features.Weather.Domain." + n, true);
        var field = Domain("WeatherField");
        var native = Domain("NativeWeather");
        var signal = mod.GetType("DawnVisualPack.CloudSignal");
        var baseline = Activator.CreateInstance(Domain("NativeBaseline"), All, null,
            new object[] { 0f, 0f, 0f, 0f, .05f, .88f, .5f, 1f }, null);
        var points = (from x in Enumerable.Range(-8, 17) from z in Enumerable.Range(-4, 9)
                      select (x: x * 10000f, z: z * 10000f)).ToArray();
        foreach (var (seed, cls, heading, offset, zmax) in new[] {
            (1678550581u, 0, 18f, 170843f, 40960f), (2560971151u, 1, 357f, 199629f, 81920f) })
        {
            var key = Activator.CreateInstance(Domain("WeatherKey"), All, null, new object[] {
                seed, 0f, true, (byte)cls, (byte)0, (byte)0, false, 0f, 0f, (byte)255, (byte)255,
                0f, heading, offset, 11.475f, 0f, 0f, 0f, (byte)0 }, null);
            var f = Activator.CreateInstance(field, true);
            foreach (float time in new[] { 0f, 120f, 300f, 900f })
            {
                field.GetMethod("Build", All).Invoke(f, new object[] { key, time, 81920f, zmax, 12f, 1f, true });
                var host = M(native, "Server", f, baseline);
                (float sky, float rain, float display, float clientHeight, float clientConditions) Sample(float x, float z)
                {
                    var p = field.GetMethod("Sample", All).Invoke(f, new object[] { x, z });
                    var cl = M(native, "Client", f, x, z, x, z, baseline);
                    float sky = F(p, "SkyCover"), rain = F(p, "RainRate");
                    var s = M(signal, "Sample", F(host, "Conditions"), sky, F(p, "LowCover"), F(p, "Convective"),
                        Math.Clamp(rain / 20, 0, 1), F(p, "CloudTop") - F(p, "CloudBase"), .05f, .88f);
                    return (sky, rain, F(s, "Cover"), F(cl, "CloudHeight"), F(cl, "Conditions"));
                }

                var a = points.Select(p => Sample(p.x, p.z)).ToArray();
                var rev = points.Reverse().Select(p => Sample(p.x, p.z)).Reverse().ToArray();
                if (!host.Equals(M(native, "Server", f, baseline)) || !a.SequenceEqual(rev))
                    throw new Exception("position order changed state");
                Console.WriteLine($"{seed} t={time}, n={a.Length} order=equal host={F(host, "Conditions"):F3} " +
                    $"targetCover={a.Min(p => p.display):F3}-{a.Max(p => p.display):F3} " +
                    $"clientHeight={a.Min(p => p.clientHeight):F0}-{a.Max(p => p.clientHeight):F0}");
            }
        }
    }
}
