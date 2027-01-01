using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Apply only to the two trimmed payloads. Never rewrite the game or the input DLLs.
internal static class Unity6Edits
{
    static void Change(Instruction i, OpCode op, object arg = null)
    {
        i.OpCode = op;
        i.Operand = arg;
    }

    public static void Apply(ModuleDefinition m, string adapterPath, bool hangar)
    {
        using var adapter = ModuleDefinition.ReadModule(adapterPath);
        TypeDefinition Adapter(string name) => adapter.GetType("DawnVisualPack.Unity6." + name);
        MethodReference Api(string name) => m.ImportReference(Adapter("GameApi").Methods.Single(x => x.Name == name));
        TypeDefinition GameType(string name) => m.AssemblyResolver.Resolve(
            m.AssemblyReferences.Single(r => r.Name == "Assembly-CSharp")).MainModule.GetType(name);
        var count = 0;
        foreach (var type in m.GetTypes().ToArray())
        {
            if (!hangar && type.BaseType?.FullName == "UnityEngine.Rendering.Universal.ScriptableRenderPass")
            {
                AdaptPass(m, type, Adapter("VisualPass"), Adapter("Frame"));
                count++;
            }
            if (type.Name == "WeatherManager")
                foreach (string name in new[] { "flightClouds", "targetsReady", "fieldKey", "forcedRainIntensity",
                    "nextLocalSample", "currentConditions", "currentCloudHeight", "targetConditions", "targetCloudHeight" })
                {
                    var field = type.Fields.Single(f => f.Name == name);
                    field.IsAssembly = true;
                }
            foreach (var method in type.Methods.Where(x => x.HasBody))
            {
                if (type.Name == "GameAccess" && method.Name == "SetNightVisionSelected")
                {
                    method.Body = new MethodBody(method);
                    var il = method.Body.GetILProcessor();
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Call, Api("SelectNight"));
                    il.Emit(OpCodes.Ret);
                    continue;
                }
                foreach (var i in method.Body.Instructions)
                {
                    if (type.Name == "WeatherSettings" && (i.Operand as string) == "CinematicCloudsEnabled")
                    {
                        // Old profiles enable CinematicCloudsEnabled by default. Keep the old
                        // value untouched and use a new, explicitly opt-in render choice.
                        i.Operand = "LowSpecClouds";
                        if (i.Next.OpCode != OpCodes.Ldc_I4_1) throw new InvalidOperationException("Cloud defaults changed");
                        Change(i.Next, OpCodes.Ldc_I4_0);
                    }
                    if (!(i.Operand is MemberReference member) || member.DeclaringType == null) continue;
                    switch (member.DeclaringType.FullName + "::" + member.Name)
                    {
                        case "NuclearOption.SavedMission.Loadout::weapons":
                            Change(i, OpCodes.Call, Api("Weapons"));
                            count++;
                            break;
                        case "TMPro.TMP_Asset::material":
                            Change(i, OpCodes.Callvirt, m.ImportReference(member.DeclaringType.Resolve().Methods.Single(x => x.Name == "get_material")));
                            break;
                        case "UnityEngine.SceneManagement.Scene::get_handle":
                            Change(i, OpCodes.Call, m.ImportReference(member.DeclaringType.Resolve().Methods.Single(x => x.Name == "GetHashCode")));
                            break;
                        case "LevelInfo::reflectionProbe":
                            if (method.Name != "ReadLighting") throw new InvalidOperationException(method.FullName);
                            Change(i, OpCodes.Call, Api("SkyTexture"));
                            for (var j = i.Next; j.OpCode != OpCodes.Stloc_1; j = j.Next) Change(j, OpCodes.Nop);
                            break;
                        case "LevelInfo::get_roadNetwork":
                            Change(i, OpCodes.Ldfld, m.ImportReference(GameType("LevelInfo").Fields.Single(x => x.Name == "roadNetwork")));
                            break;
                        case "NightVision::nightVisActive":
                        case "NightVision::nightVisSelected":
                            if (i.OpCode != OpCodes.Ldfld) throw new InvalidOperationException(method.FullName);
                            Change(i, OpCodes.Call, Api("NightEnabled"));
                            break;
                        case "NightVision::postProcessing":
                            Change(i, OpCodes.Call, Api("VolumeOf"));
                            break;
                    }
                }
            }
        }
        if (!hangar)
        {
            foreach (var reference in m.GetTypeReferences().Where(r => r.FullName == "UnityEngine.PhysicMaterial").ToArray())
                reference.Name = "PhysicsMaterial";
        }
        if (count != (hangar ? 4 : 5)) throw new InvalidOperationException("Unexpected Unity 6 adapter count " + count);
        Console.WriteLine("Unity 6 adapter: " + count + (hangar ? " loadout reads" : " render passes"));
    }

    static void AdaptPass(ModuleDefinition m, TypeDefinition pass, TypeDefinition parent, TypeDefinition frame)
    {
        MethodReference FrameMethod(string name) => m.ImportReference(frame.Methods.Single(x => x.Name == name));
        var draw = pass.Methods.Single(x => x.Name == "Execute");
        var signature = parent.Methods.Single(x => x.Name == "Draw");
        pass.BaseType = m.ImportReference(parent);
        var ctor = pass.Methods.Single(x => x.IsConstructor && !x.IsStatic);
        var baseCall = ctor.Body.Instructions.Single(i => i.Operand is MethodReference r &&
            r.DeclaringType.Name == "ScriptableRenderPass" && r.Name == ".ctor");
        baseCall.Operand = m.ImportReference(parent.Methods.Single(x => x.IsConstructor));
        draw.Name = "Draw";
        draw.IsNewSlot = false;
        for (int idx = 0; idx < 2; idx++)
        {
            draw.Parameters[idx].Name = signature.Parameters[idx].Name;
            draw.Parameters[idx].ParameterType = m.ImportReference(signature.Parameters[idx].ParameterType);
        }
        foreach (var v in draw.Body.Variables)
            if (v.VariableType.Name == "ScriptableRenderer") v.VariableType = m.ImportReference(frame);
        int gets = 0, submits = 0, releases = 0;
        foreach (var i in draw.Body.Instructions)
        {
            if (!(i.Operand is MemberReference r) || r.DeclaringType == null) continue;
            switch (r.DeclaringType.Name + "::" + r.Name)
            {
                case "RenderingData::cameraData": Change(i, OpCodes.Nop); break;
                case "CameraData::camera":
                case "CameraData::cameraTargetDescriptor":
                    i.Operand = m.ImportReference(frame.Fields.Single(f => f.Name == r.Name));
                    break;
                case "CameraData::renderer": Change(i, OpCodes.Callvirt, FrameMethod("get_renderer")); break;
                case "CameraData::GetProjectionMatrix":
                case "ScriptableRenderer::get_cameraColorTargetHandle":
                case "ScriptableRenderer::get_cameraDepthTargetHandle":
                    Change(i, OpCodes.Callvirt, FrameMethod(r.Name));
                    break;
                // Unity owns the command buffer. The payload only records commands.
                case "CommandBufferPool::Get":
                    if (i.Previous.OpCode != OpCodes.Ldstr) throw new InvalidOperationException(pass.Name);
                    Change(i.Previous, OpCodes.Nop);
                    Change(i, OpCodes.Ldarg_1);
                    gets++;
                    break;
                case "ScriptableRenderContext::ExecuteCommandBuffer":
                    if (i.Previous.Previous.OpCode != OpCodes.Ldarga_S) throw new InvalidOperationException(pass.Name);
                    Change(i.Previous.Previous, OpCodes.Nop);
                    Change(i, OpCodes.Pop);
                    submits++;
                    break;
                case "CommandBufferPool::Release":
                    Change(i, OpCodes.Pop);
                    releases++;
                    break;
            }
        }
        if (gets != 1 || submits != 1 || releases != 1) throw new InvalidOperationException(pass.Name);
        if (pass.Name == "SunShaftsPass") ApplyVisualSettings(m, frame);
    }

    static void ReduceVisualWork(ModuleDefinition m, TypeDefinition api)
    {
        MethodReference Helper(string name) => m.ImportReference(api.Methods.Single(t => t.Name == name));
        TypeDefinition Type(string name) => m.GetTypes().Single(t => t.Name == name);
        MethodDefinition Method(string name, string method) => Type(name).Methods.Single(x => x.Name == method);

        var tracker = Type("MissileTracker");
        tracker.Fields.Single(f => f.Name == "live").IsAssembly = true;
        tracker.Fields.Single(f => f.Name == "subscribed").IsAssembly = true;
        tracker.Methods.Single(f => f.Name == "Swap").IsAssembly = true;

        foreach (string name in new[]{"Vapour","DustWake","SeaSpray"})
        {
            var tick = Method(name,"Tick").Body;
            var load = tick.Instructions.Single(i => i.OpCode == OpCodes.Ldsfld &&
                (i.Operand as FieldReference)?.Name == "allAircraft");
            var il = tick.GetILProcessor();
            var eye = il.Create(OpCodes.Ldarg_1);
            il.InsertAfter(load,eye);
            var last = eye;
            if (name == "DustWake")
            {
                if (tick.Method.Parameters[1].ParameterType.MetadataType != MetadataType.Boolean)
                    throw new InvalidOperationException("Unexpected dust enable argument");
                last = il.Create(OpCodes.Ldarg_2);
                il.InsertAfter(eye,last);
            }
            il.InsertAfter(last,il.Create(OpCodes.Call,Helper(name switch {
                "SeaSpray" => "Spray", "DustWake" => "Dust", _ => "Nearby" })));
        }

        var cache = Method("WorldDetailPlacement","CacheRoads").Body;
        var bounds = cache.Instructions.Single(i => (i.Operand as FieldReference)?.Name == "bounds");
        Change(bounds, OpCodes.Call, Helper("RoadBounds"));
        var find = cache.Instructions.Single(i => (i.Operand as FieldReference)?.Name == "roads");
        var proc = cache.GetILProcessor();
        var next = find.Next;
        proc.InsertBefore(next,proc.Create(OpCodes.Ldarg_1));
        proc.InsertBefore(next,proc.Create(OpCodes.Ldarg_2));
        proc.InsertBefore(next,proc.Create(OpCodes.Call,Helper("LocalRoads")));

        var sim = Method("CanopyDropletSim","Update");
        var interval = sim.Body.Instructions.Single(i => i.OpCode == OpCodes.Ldc_R4 && (float)i.Operand == 1f/30f);
        proc = sim.Body.GetILProcessor();
        foreach (var arg in new[]{"rain","speedNorm","snow","melt"})
            proc.InsertBefore(interval,proc.Create(OpCodes.Ldarg,sim.Parameters.Single(p=>p.Name == arg)));
        Change(interval,OpCodes.Call,Helper("PaneInterval"));

        var scan = Method("NightVisionLook","Scan").Body;
        var sort = scan.Instructions.Single(i => (i.Operand as MethodReference)?.Name == "Sort");
        if (sort.Next.Next.Next.OpCode != OpCodes.Ldc_I4_S || Convert.ToInt32(sort.Next.Next.Next.Operand) != 40)
            throw new InvalidOperationException("Unexpected night vision candidate limit");
        Change(sort,OpCodes.Call,Helper("SortHeat"));

        // Reject zero-tint shafts before URP enqueues a pass, so there is
        // no extra cloud viewport copy or intermediate color target.
        var begin = Method("SunShaftsPass","OnBeginCamera").Body;
        var draw = Method("SunShaftsPass","Draw").Body;
        var tint = draw.Instructions.First(i => (i.Operand as FieldReference)?.Name == "tint");
        if ((tint.Next.Operand as MethodReference)?.Name != "get_maxColorComponent" ||
            tint.Next.Next.OpCode != OpCodes.Ldc_R4 || (float)tint.Next.Next.Operand != .001f)
            throw new InvalidOperationException("Unexpected sun shaft threshold");
        proc = begin.GetILProcessor();
        var enqueue = begin.Instructions.Single(i => (i.Operand as MethodReference)?.Name == "EnqueuePass");
        var entry = enqueue.Previous.Previous.Previous;
        if (entry.OpCode != OpCodes.Ldloc_0) throw new InvalidOperationException("Unexpected sun shaft pass");
        // This instruction is a branch target. Keep it in place.
        Change(entry, OpCodes.Ldarg_0);
        next = entry.Next;
        proc.InsertBefore(next,proc.Create(OpCodes.Ldflda,(FieldReference)tint.Operand));
        proc.InsertBefore(next,proc.Create(OpCodes.Call,(MethodReference)tint.Next.Operand));
        proc.InsertBefore(next,proc.Create(OpCodes.Ldc_R4,.001f));
        proc.InsertBefore(next,proc.Create(OpCodes.Blt,enqueue.Next));
        proc.InsertBefore(next,proc.Create(OpCodes.Ldloc_0));
    }

    internal static void ApplyVisualSettings(ModuleDefinition m, TypeDefinition frame)
    {
        ReduceVisualWork(m,frame.Module.GetType("DawnVisualPack.Unity6.VisualWork"));
        TuneWeather(m, frame.Module.GetType("DawnVisualPack.Unity6.CloudTransition"));
        // Patch only our embedded Vapour driver. The game still owns both wing emitters.
        var vapour = m.GetType("BoscaliSummer.Features.Immersion.Visuals.Vapour");
        // Share the existing cone instances with the wrapper. Keep the core's
        // Mach, humidity, altitude, range and particle budgets intact.
        vapour.NestedTypes.Single(t => t.Name == "Craft").IsNestedAssembly = true;
        vapour.Fields.Single(f => f.Name == "crafts").IsAssembly = true;
        var strength = vapour.Methods.Single(x => x.Name == "TipStrength");
        strength.Body = new MethodBody(strength);
        var code = strength.Body.GetILProcessor();
        code.Emit(OpCodes.Ldc_R4, 0f);
        code.Emit(OpCodes.Ret);

        // The object initializer leaves the new Craft on the stack after assigning Cone.
        // Omit both ribbon allocations and the heuristic FindTips call. Empty/Free accept null.
        var make = vapour.Methods.Single(x => x.Name == "Make");
        var body = make.Body.Instructions;
        var cone = body.Single(i => i.OpCode == OpCodes.Stfld && (i.Operand as FieldReference)?.Name == "Cone");
        int end = body.IndexOf(cone) + 1;
        if (cone.Previous.Previous.OpCode != OpCodes.Dup || cone.Next.OpCode != OpCodes.Dup ||
            body.Skip(end).Count(i => (i.Operand as MethodReference)?.Name == "Tip") != 2 ||
            !body.Skip(end).Any(i => (i.Operand as MethodReference)?.Name == "FindTips") ||
            body.Any(i => i.Operand is Instruction target && body.IndexOf(target) >= end))
            throw new InvalidOperationException("Unexpected Vapour.Make layout");
        while (body.Count > end) body.RemoveAt(body.Count - 1);
        make.Body.GetILProcessor().Emit(OpCodes.Ret);
        ApplyShaftSettings(m, frame);
    }

    static void TuneWeather(ModuleDefinition m, TypeDefinition transition)
    {
        const string weather = "BoscaliSummer.Features.Weather.";
        var manager = m.GetType(weather + "Runtime.WeatherManager");
        foreach (string name in new[]{"consoleAuto","currentWind","currentTurbulence","targetWind",
            "targetTurbulence","lastSkyboxUpdateTime","baselineWindVelocity","baselineWindTurbulence"})
            manager.Fields.Single(f => f.Name == name).IsAssembly = true;
        var climate = m.GetType(weather + "Domain.WeatherField");
        foreach (string name in new[] { "diurnal", "climateShift", "climateHaze" })
            climate.Fields.Single(f => f.Name == name).IsAssembly = true;
        // Slow the host's weather system before the key is sent to peers.
        // Keep the existing pace scale, wind factor, mission clock and field sampling.
        var pace = m.GetType(weather + "Domain.TapePace").Methods.Single(x => x.Name == "Speed");
        var end = pace.Body.Instructions.Single(i => i.OpCode == OpCodes.Ret);
        if ((end.Previous.Operand as MethodReference)?.Name != "Clamp")
            throw new InvalidOperationException("Unexpected weather speed calculation");
        var il = pace.Body.GetILProcessor();
        il.InsertBefore(end, il.Create(OpCodes.Ldc_R4, .5f));
        il.InsertBefore(end, il.Create(OpCodes.Mul));

        // Replace Toward(current, target, rate * dt) for the two cloud
        // fields only. Keep the original wind and turbulence interpolation.
        var ease = m.GetType(weather + "Domain.NativeWeather").Methods.Single(x => x.Name == "Ease");
        foreach (var (field, rate, name) in new[] { ("Conditions", .04f, "Cover"), ("CloudHeight", 50f, "Height") })
        {
            var call = ease.Body.Instructions.Single(i => (i.Operand as MethodReference)?.Name == "Toward" &&
                i.Next.OpCode == OpCodes.Stfld && (i.Next.Operand as FieldReference)?.Name == field);
            var mul = call.Previous;
            var factor = mul.Previous.Previous;
            if (mul.OpCode != OpCodes.Mul || mul.Previous.OpCode != OpCodes.Ldarg_2 ||
                factor.OpCode != OpCodes.Ldc_R4 || !Equals(factor.Operand, rate))
                throw new InvalidOperationException("Unexpected weather transition for " + field);
            Change(factor, OpCodes.Nop);
            Change(mul, OpCodes.Nop);
            call.Operand = m.ImportReference(transition.Methods.Single(x => x.Name == name));
        }

        // The rain shader has its own frozen moisture pass independent of
        // CanopyFrost. Keep the glass clear without disabling liquid droplets.
        var glass = m.GetType(weather + "Visuals.CanopyShaderDressing");
        var cold = glass.Methods.Single(x => x.Name == "SetColdMoisture");
        cold.Body = new MethodBody(cold);
        il = cold.Body.GetILProcessor();
        foreach (var name in new[] { "recentLiquid", "frost", "snowfall", "snowCover", "melt" })
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_R4, 0f);
            il.Emit(OpCodes.Stfld, glass.Fields.Single(f => f.Name == name));
        }
        il.Emit(OpCodes.Ret);
    }

    static void ApplyShaftSettings(ModuleDefinition m, TypeDefinition frame)
    {
            var pass = m.GetTypes().Single(t => t.Name == "SunShaftsPass");
            var draw = pass.Methods.Single(method => method.Name == "Draw");
            MethodReference FrameMethod(string name) => m.ImportReference(frame.Methods.Single(x => x.Name == name));
            // Retain the original solar projection, depth gate, tint and low-res blur.
            // Only substitute its tuning constants, from this camera's snapshot.
            var il = draw.Body.GetILProcessor();
            int reads = 0;
            foreach (var i in draw.Body.Instructions.ToArray())
            {
                string setting = null;
                if (i.OpCode == OpCodes.Ldsfld && i.Operand is FieldReference field && field.DeclaringType == pass)
                    setting = field.Name switch {
                        "Strength" => "Strength", "Reach" => "Reach", "GlowRadius" => "Glow", _ => null
                    };
                if (i.OpCode == OpCodes.Ldc_R4 && (float)i.Operand == 0.25f &&
                    i.Next.OpCode == OpCodes.Mul) setting = "Blur";
                if (i.OpCode == OpCodes.Ldc_R4 && (float)i.Operand == 1f &&
                    i.Previous.Operand is FieldReference id && id.Name == "ParamsId") setting = "Occlusion";
                if (setting == null) continue;
                Change(i, OpCodes.Ldarg_2);
                il.InsertAfter(i, il.Create(OpCodes.Callvirt, FrameMethod("get_Shaft" + setting)));
                reads++;
            }
            if (reads != 7) throw new InvalidOperationException("Unexpected SunShafts parameter count: " + reads);
    }
}
