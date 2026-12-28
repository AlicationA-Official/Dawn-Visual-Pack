// IL dump helper for static audit of the trimmed core plugin assembly.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;

static class IlDump
{
    static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.WriteLine("ildump <dll> <typeRegex> [methodRegex]");
            return 1;
        }
        var typeRe = new Regex(args[1], RegexOptions.IgnoreCase);
        var methodRe = args.Length > 2 ? new Regex(args[2], RegexOptions.IgnoreCase) : null;
        var rp = new ReaderParameters { ReadSymbols = false };
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0])));
        var game = Environment.GetEnvironmentVariable("BSV_GAME") ?? throw new InvalidOperationException("Set BSV_GAME.");
        foreach (var d in new[] { Path.Combine(game, @"NuclearOption_Data\Managed"), Path.Combine(game, @"BepInEx\core") })
            if (Directory.Exists(d)) resolver.AddSearchDirectory(d);
        rp.AssemblyResolver = resolver;
        using var asm = AssemblyDefinition.ReadAssembly(args[0], rp);
        foreach (var t in asm.MainModule.GetTypes().Where(x => typeRe.IsMatch(x.FullName)))
        {
            Console.WriteLine("TYPE " + t.FullName);
            foreach (var f in t.Fields) Console.WriteLine("  FIELD " + f.FieldType.FullName + " " + f.Name);
            foreach (var p in t.Properties) Console.WriteLine("  PROP " + p.PropertyType.FullName + " " + p.Name);
            foreach (var m in t.Methods)
            {
                if (methodRe != null && !methodRe.IsMatch(m.Name)) continue;
                Console.WriteLine("  METHOD " + m.FullName);
                if (!m.HasBody) { Console.WriteLine("    <no body>"); continue; }
                foreach (var v in m.Body.Variables) Console.WriteLine("    local " + v.Index + " " + v.VariableType.FullName);
                foreach (var ins in m.Body.Instructions)
                    Console.WriteLine("    IL_" + ins.Offset.ToString("X4") + " " + ins.OpCode + " " + Format(ins.Operand));
                foreach (var eh in m.Body.ExceptionHandlers)
                    Console.WriteLine("    EH " + eh.HandlerType + " try " + eh.TryStart?.Offset + "-" + eh.TryEnd?.Offset + " handler " + eh.HandlerStart?.Offset + " filter " + eh.FilterStart?.Offset);
            }
        }
        return 0;
    }

    static string Format(object o)
    {
        if (o == null) return "";
        if (o is string s) return '"' + s.Replace("\r", "\\r").Replace("\n", "\\n") + '"';
        if (o is Instruction i) return "IL_" + i.Offset.ToString("X4");
        if (o is Instruction[] arr) return string.Join(",", arr.Select(x => "IL_" + x.Offset.ToString("X4")));
        if (o is MethodReference mr) return mr.FullName;
        if (o is FieldReference fr) return fr.FullName;
        if (o is TypeReference tr) return tr.FullName;
        if (o is ParameterDefinition pd) return pd.Name;
        if (o is VariableDefinition vd) return "V_" + vd.Index;
        return o.ToString();
    }
}
