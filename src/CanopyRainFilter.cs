using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BoscaliSummer.Features.Weather.Domain;
using BoscaliSummer.Features.Weather.Visuals;
using HarmonyLib;
using UnityEngine;

namespace DawnVisualPack
{
    // Filter during discovery, before the resolver caches its eight highest scoring
    // submeshes. Both the flow shader and the particle fallback use this list.
    internal static class CanopyRainFilter
    {
        internal static IEnumerable<CodeInstruction> FilterPanes(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var score = typeof(CanopyScoring).GetMethod(nameof(CanopyScoring.ScoreSurface));
            int index = code.FindIndex(i => i.Calls(score));
            int ctor = code.FindIndex(i => i.opcode == OpCodes.Newobj && i.operand is ConstructorInfo c &&
                c.DeclaringType == typeof(CanopySurface));
            // Reuse the renderer and mesh loads from new CanopySurface(renderer, mesh, slot, score).
            if (index < 0 || ctor < index + 5 || !code[ctor-4].IsLdloc() || !code[ctor-3].IsLdloc() ||
                code[index].labels.Count != 0 || code.FindLastIndex(i => i.Calls(score)) != index)
                throw new InvalidOperationException("Unexpected canopy surface resolver layout");
            var renderer = code[ctor-4];
            var mesh = code[ctor-3];
            code[index].operand = typeof(CanopyRainFilter).GetMethod(nameof(ScorePane), BindingFlags.NonPublic | BindingFlags.Static);
            code.InsertRange(index, new[] { new CodeInstruction(renderer.opcode, renderer.operand),
                new CodeInstruction(mesh.opcode, mesh.operand) });
            return code;
        }

        static int ScorePane(string obj, string mat, string shader, bool transparent, float distance,
            float diameter, MeshRenderer renderer, Mesh mesh)
        {
            int score = CanopyScoring.ScoreSurface(obj, mat, shader, transparent, distance, diameter);
            if (score <= 0 || !ExteriorPane(obj, mesh.name, mat, shader)) return 0;
            // Some aircraft put an anonymous glass child under the actual instrument.
            for (var parent = renderer.transform.parent; parent != null; parent = parent.parent)
            {
                if (Instrument(parent.name)) return 0;
                if (parent.GetComponent<Aircraft>() != null) break;
            }
            return score;
        }

        static bool Has(string name, string part) => name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0;

        static bool Instrument(string name)
        {
            if (Has(name, "screen")) name = name.ToLowerInvariant().Replace("windscreen", "").Replace("wind_screen", "");
            return Has(name, "screen") || Has(name, "display") || Has(name, "mfd") || Has(name, "mfi") ||
                Has(name, "monitor") || Has(name, "instrument") || Has(name, "gauge") || Has(name, "dial") ||
                Has(name, "avionics") || Has(name, "hud") || Has(name, "hmd") || Has(name, "combiner") ||
                Has(name, "sight") || Has(name, "mirror") || Has(name, "reticle") || Has(name, "panel");
        }

        static bool Window(string name) => Has(name, "canopy") || Has(name, "windscreen") ||
            Has(name, "wind_screen") || Has(name, "windshield") || Has(name, "window") ||
            (Has(name, "glass") && (Has(name, "door") || Has(name, "nose") ||
                Has(name, "floor") || Has(name, "cockpit") || Has(name, "cargojet1")));

        internal static bool ExteriorPane(string obj, string mesh, string mat, string shader)
        {
            if (Instrument(obj) || Instrument(mesh) || Instrument(mat) || Instrument(shader)) return false;
            // A shared Glass material or transparent shader alone also matches interior lenses.
            return Window(obj) || Window(mesh) || Window(mat);
        }
    }
}
