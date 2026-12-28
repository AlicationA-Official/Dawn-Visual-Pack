using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Keep the original weather calculations and ownership checks. Filter the
// values before storing Written, which is also what Track and Restore compare.
static class RainAtmosphereEdits
{
    public static void Apply(ModuleDefinition mod, Func<ModuleDefinition, string, TypeDefinition> find)
    {
        var atmosphere = find(mod, "BoscaliSummer.Features.Weather.Visuals.RainAtmosphere")
            ?? throw new InvalidOperationException("RainAtmosphere is missing");
        var scalar = atmosphere.NestedTypes.Single(t => t.Name == "Slot");
        var colour = atmosphere.NestedTypes.Single(t => t.Name == "ColorSlot");
        var apply = atmosphere.Methods.Single(m => m.Name == "Apply");
        var restore = atmosphere.Methods.Single(m => m.Name == "Restore");
        var timer = new FieldDefinition("clearSeconds", FieldAttributes.Private, mod.TypeSystem.Single);
        atmosphere.Fields.Add(timer);

        var body = apply.Body;
        var returning = new VariableDefinition(mod.TypeSystem.Boolean);
        body.InitLocals = true;
        body.Variables.Add(returning);
        var smoothScalar = AddWrite(scalar, 4, apply, returning);
        AddWrite(colour, 5, apply, returning);
        var il = body.GetILProcessor();
        var releases = body.Instructions.Where(i => Equals(i.Operand, restore)).ToArray();
        if (releases.Length != 2 || releases[0].Previous.OpCode != OpCodes.Ldarg_0 ||
            releases[0].Next.OpCode != OpCodes.Ret)
            throw new InvalidOperationException("Unexpected rain atmosphere release paths");

        var clear = releases[0].Previous;
        var track = releases[0].Next.Next;
        var releaseNow = il.Create(OpCodes.Ldarg_0);
        var applied = atmosphere.Fields.Single(f => f.Name == "applied");
        clear.OpCode = OpCodes.Ldarg;
        clear.Operand = apply.Parameters.Single(p => p.Name == "underwater");
        InsertBefore(il, releases[0],
            il.Create(OpCodes.Brtrue, releaseNow),
            il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldfld, applied),
            il.Create(OpCodes.Brfalse, releaseNow),
            il.Create(OpCodes.Ldc_I4_1), il.Create(OpCodes.Stloc, returning),
            il.Create(OpCodes.Br, track), releaseNow);

        var time = mod.GetTypeReferences().Single(t => t.FullName == "UnityEngine.Time");
        var math = mod.GetTypeReferences().Single(t => t.FullName == "UnityEngine.Mathf");
        var elapsed = new MethodReference("get_deltaTime", mod.TypeSystem.Single, time);
        var min = new MethodReference("Min", mod.TypeSystem.Single, math);
        min.Parameters.Add(new ParameterDefinition(mod.TypeSystem.Single));
        min.Parameters.Add(new ParameterDefinition(mod.TypeSystem.Single));
        var end = body.Instructions.Last();
        var fade = il.Create(OpCodes.Ldarg_0);
        InsertBefore(il, end,
            il.Create(OpCodes.Ldloc, returning), il.Create(OpCodes.Brtrue, fade),
            il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldc_R4, 0f), il.Create(OpCodes.Stfld, timer),
            il.Create(OpCodes.Br, end), fade,
            il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldfld, timer),
            il.Create(OpCodes.Call, elapsed), il.Create(OpCodes.Ldc_R4, 0.1f), il.Create(OpCodes.Call, min),
            il.Create(OpCodes.Add), il.Create(OpCodes.Stfld, timer),
            il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldfld, timer), il.Create(OpCodes.Ldc_R4, 4f),
            il.Create(OpCodes.Blt, end), il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, restore));

        var off = restore.Body.GetILProcessor();
        InsertBefore(off, restore.Body.Instructions[0],
            off.Create(OpCodes.Ldarg_0), off.Create(OpCodes.Ldc_R4, 0f), off.Create(OpCodes.Stfld, timer));

        // The sky reads this multiplier separately from the ambient slots.
        var nightLight = atmosphere.Methods.Single(m => m.Name == "get_LastNightLight");
        var setNightLight = apply.Body.Instructions.Single(i =>
            i.Operand is MethodReference method && method.Name == "set_LastNightLight");
        InsertBefore(il, setNightLight.Previous, il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, nightLight));
        il.InsertBefore(setNightLight, il.Create(OpCodes.Call, smoothScalar));

        // Cloud lighting divides out the dimming already applied to the native sun.
        var sun = atmosphere.Fields.Single(f => f.Name == "sunSlot");
        var baseValue = scalar.Fields.Single(f => f.Name == "Base");
        var written = scalar.Fields.Single(f => f.Name == "Written");
        var sunScale = atmosphere.Methods.Single(m => m.Name == "set_CurrentSunScale");
        var setLight = body.Instructions.Single(i =>
            i.Operand is MethodReference method && method.Name == "set_intensity");
        var afterSun = setLight.Next;
        InsertBefore(il, afterSun,
            il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldflda, sun), il.Create(OpCodes.Ldfld, baseValue),
            il.Create(OpCodes.Ldc_R4, 1e-5f), il.Create(OpCodes.Ble, afterSun),
            il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldflda, sun), il.Create(OpCodes.Ldfld, written),
            il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Ldflda, sun), il.Create(OpCodes.Ldfld, baseValue),
            il.Create(OpCodes.Div), il.Create(OpCodes.Call, sunScale));

        foreach (var instruction in body.Instructions)
            instruction.OpCode = Widen(instruction.OpCode);
        Console.WriteLine("pre-edit: rain atmosphere writes, clear-weather release, and the published night-light value are smoothed");
    }

    static MethodDefinition AddWrite(TypeDefinition slot, int expected, MethodDefinition apply, VariableDefinition returning)
    {
        var mod = slot.Module;
        slot.IsNestedAssembly = true;
        var baseline = slot.Fields.Single(f => f.Name == "Base");
        var written = slot.Fields.Single(f => f.Name == "Written");
        var valueType = written.FieldType;
        bool hasHue = slot.Name == "ColorSlot";
        int arguments = hasHue ? 3 : 2;
        var reference = new TypeReference("System", "Func`" + (arguments + 1), mod,
            mod.AssemblyReferences.Single(r => r.Name == "netstandard"));
        var delegateType = new GenericInstanceType(reference);
        for (int i = 0; i <= arguments; i++)
        {
            reference.GenericParameters.Add(new GenericParameter("T" + i, reference));
            delegateType.GenericArguments.Add(valueType);
        }
        var invoke = new MethodReference("Invoke", reference.GenericParameters[arguments], delegateType) { HasThis = true };
        for (int i = 0; i < arguments; i++) invoke.Parameters.Add(new ParameterDefinition(reference.GenericParameters[i]));
        var callback = new FieldDefinition("Blend", FieldAttributes.Assembly | FieldAttributes.Static, delegateType);
        slot.Fields.Add(callback);

        var filter = new MethodDefinition("Filter", MethodAttributes.Assembly | MethodAttributes.Static, valueType);
        slot.Methods.Add(filter);
        for (int i = 0; i < arguments; i++) filter.Parameters.Add(new ParameterDefinition(valueType));
        var fi = filter.Body.GetILProcessor();
        var noFilter = fi.Create(OpCodes.Ldarg, filter.Parameters.Last());
        fi.Append(fi.Create(OpCodes.Ldsfld, callback));
        fi.Append(fi.Create(OpCodes.Brfalse, noFilter));
        fi.Append(fi.Create(OpCodes.Ldsfld, callback));
        foreach (var parameter in filter.Parameters) fi.Append(fi.Create(OpCodes.Ldarg, parameter));
        fi.Append(fi.Create(OpCodes.Callvirt, invoke));
        fi.Append(fi.Create(OpCodes.Ret));
        fi.Append(noFilter);
        fi.Append(fi.Create(OpCodes.Ret));

        var write = new MethodDefinition("WriteWeatherValue", MethodAttributes.Assembly, mod.TypeSystem.Void);
        slot.Methods.Add(write);
        write.Parameters.Add(new ParameterDefinition(valueType));
        write.Parameters.Add(new ParameterDefinition(mod.TypeSystem.Boolean));
        var wi = write.Body.GetILProcessor();
        var target = wi.Create(OpCodes.Ldarg_1);
        var blend = wi.Create(OpCodes.Call, filter);
        foreach (var instruction in new[]
        {
            wi.Create(OpCodes.Ldarg_0),
            wi.Create(OpCodes.Ldarg_0), wi.Create(OpCodes.Ldfld, written)
        }) wi.Append(instruction);
        if (hasHue)
        {
            wi.Append(wi.Create(OpCodes.Ldarg_0));
            wi.Append(wi.Create(OpCodes.Ldfld, baseline));
        }
        foreach (var instruction in new[]
        {
            wi.Create(OpCodes.Ldarg_2), wi.Create(OpCodes.Brfalse, target),
            wi.Create(OpCodes.Ldarg_0), wi.Create(OpCodes.Ldfld, baseline), wi.Create(OpCodes.Br, blend),
            target, blend, wi.Create(OpCodes.Stfld, written), wi.Create(OpCodes.Ret)
        }) wi.Append(instruction);

        // Seed from the live value when acquiring a setting. Keep the last
        // blended output when the game gives us a new native baseline.
        var track = slot.Methods.Single(m => m.Name == "Track");
        var ti = track.Body.GetILProcessor();
        var first = track.Body.Instructions[0];
        InsertBefore(ti, first, ti.Create(OpCodes.Ldarg_2), ti.Create(OpCodes.Brtrue, first),
            ti.Create(OpCodes.Ldarg_0), ti.Create(OpCodes.Ldarg_1), ti.Create(OpCodes.Stfld, written));

        var stores = apply.Body.Instructions.Where(i => i.OpCode == OpCodes.Stfld && Equals(i.Operand, written)).ToArray();
        if (stores.Length != expected) throw new InvalidOperationException("Unexpected number of rain writes to " + slot.Name);
        var ai = apply.Body.GetILProcessor();
        foreach (var store in stores)
        {
            store.OpCode = OpCodes.Ldloc;
            store.Operand = returning;
            ai.InsertAfter(store, ai.Create(OpCodes.Call, write));
        }
        return filter;
    }

    static void InsertBefore(ILProcessor il, Instruction before, params Instruction[] instructions)
    {
        foreach (var instruction in instructions) il.InsertBefore(before, instruction);
    }

    static OpCode Widen(OpCode code) => code.Code switch
    {
        Code.Br_S => OpCodes.Br,
        Code.Brtrue_S => OpCodes.Brtrue,
        Code.Brfalse_S => OpCodes.Brfalse,
        Code.Ble_Un_S => OpCodes.Ble_Un,
        Code.Blt_Un_S => OpCodes.Blt_Un,
        Code.Bgt_Un_S => OpCodes.Bgt_Un,
        Code.Bne_Un_S => OpCodes.Bne_Un,
        _ => code
    };
}
