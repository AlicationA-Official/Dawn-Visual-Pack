using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HarmonyLib;

// Offline only. Resolve the game's actual IL without patching it or starting Unity.
static class Unity6Probe
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static void Check(bool ok, string message) { if (!ok) throw new Exception("Unity 6: " + message); }

    internal static void Run(Assembly plugin, Assembly core, Assembly hangar)
    {
        var adapter = AppDomain.CurrentDomain.GetAssemblies().Single(a => a.GetName().Name == "DawnVisualPack.Unity6");
        Check(string.IsNullOrEmpty(adapter.Location) && adapter.GetName().Version == plugin.GetName().Version, "adapter origin");
        var parent = adapter.GetType("DawnVisualPack.Unity6.VisualPass", true);
        foreach (var method in new[] { "RecordRenderGraph", "Execute" })
            RuntimeHelpers.PrepareMethod(parent.GetMethod(method, All).MethodHandle);
        foreach (var name in new[] { "CanopySceneCopy", "CloudProbePass", "SunShaftsPass", "WeatherCloudPass", "NvgPass" })
        {
            var ns = name == "NvgPass" ? "Effects.NightVision" : "Weather.Visuals";
            var pass = core.GetType("BoscaliSummer.Features." + ns + "." + name, true);
            var method = pass.GetMethod("Draw", All);
            Check(pass.BaseType == parent && method.GetBaseDefinition().DeclaringType == parent, name);
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }
        foreach (var (type, name) in new[] {
            ("Core.Game.GameAccess","TryGetNightVisionState"), ("Core.Game.GameAccess","SetNightVisionSelected"),
            ("Features.Weather.Visuals.OceanDressing","ReadLighting"), ("Features.Weather.Visuals.HeatDistortionSorting","Update"),
            ("Features.Immersion.Visuals.WorldDetailPlacement","TryGround"), ("Features.Immersion.Visuals.WorldDetailPlacement","Begin") })
            RuntimeHelpers.PrepareMethod(core.GetType("BoscaliSummer." + type, true).GetMethod(name, All).MethodHandle);
        foreach (var (type, name) in new[] { ("PylonMarkers","RefreshSlots"), ("StockLoadout","StandardWeapons") })
            RuntimeHelpers.PrepareMethod(hangar.GetType("UIPlus.Hangar." + type, true).GetMethod(name, All).MethodHandle);
        Console.WriteLine("Unity 6: embedded adapter, 5 Render Graph draws, night vision, ocean, terrain and loadout methods prepared.");

        var simulationHooks = plugin.GetType("DawnVisualPack.Unity6Weather", true);
        var rendering = plugin.GetType("DawnVisualPack.WeatherRendering", true);
        var clouds = plugin.GetType("DawnVisualPack.CloudRenderer", true);
        var atmosphere = plugin.GetType("DawnVisualPack.AtmosphereRenderer", true);
        var snapshot = plugin.GetType("DawnVisualPack.SkyFrame", true);
        Check(snapshot.IsValueType && snapshot.GetFields(All).All(f => f.IsInitOnly), "immutable sky input");
        foreach (var module in new[] { clouds, atmosphere })
        {
            Check(typeof(IDisposable).IsAssignableFrom(module) &&
                  module.GetMethod("Apply", All).GetParameters()[0].ParameterType == snapshot, module.Name);
            foreach (var name in new[] { "Install", "Apply", "Dispose" })
                RuntimeHelpers.PrepareMethod(module.GetMethod(name, All).MethodHandle);
        }
        foreach (var (type, method) in new[] {
            (simulationHooks, "OwnWeather"), (simulationHooks, "Shutdown"), (rendering, "LateUpdate"),
            (rendering, "Restore"), (rendering, "Shutdown"), (clouds, "Reset"), (clouds, "BeforeWeather"),
            (clouds, "AfterWeather"), (clouds, "ForView"), (atmosphere, "VisualCover") })
            RuntimeHelpers.PrepareMethod(type.GetMethod(method, All).MethodHandle);
        var reset = Decode(rendering.GetMethod("ResetFrame", All));
        var applySky = rendering.GetMethod("ApplyAtmosphere", All);
        Check(reset.Any(i => Equals(i.operand, clouds.GetMethod("Reset", All))) &&
              reset.Any(i => Equals(i.operand, applySky)) &&
              Decode(applySky).Any(i => Equals(i.operand, atmosphere.GetMethod("Apply", All))), "both renderers reset");
        var teardown = Decode(rendering.GetMethod("Shutdown", All)).Select(i => i.operand).OfType<MethodInfo>()
            .Where(m => m.Name == "Detach").Select(m => m.GetGenericArguments().Single()).ToArray();
        Check(teardown.SequenceEqual(new[] { atmosphere, clouds }), "independent renderer teardown");
        foreach (var (caller, module) in new[] { (applySky, atmosphere), (rendering.GetMethod("LateUpdate", All), clouds) })
            Check(Decode(caller).Any(i => i.operand is MethodInfo m && m.Name == "Detach" &&
                m.GetGenericArguments().Single() == module), "isolated renderer fallback " + module.Name);
        Check(!Decode(simulationHooks.GetMethod("Install", All)).Any(i => i.operand is MethodInfo m &&
              (m.DeclaringType == clouds || m.DeclaringType == atmosphere)), "simulation/renderer separation");
        bool Native(bool low, bool live) => (bool)rendering.GetMethod("UseNative", All).Invoke(null, new object[] {low, live});
        Check(Native(false, false) && Native(false, true) && Native(true, false) && !Native(true, true), "renderer selection");

        var signal = plugin.GetType("DawnVisualPack.CloudSignal", true);
        object Sample(float sky, float low, float storm, float rain, float depth) =>
            signal.GetMethod("Sample", All).Invoke(null, new object[] {0.6f, sky, low, storm, rain, depth, 0.05f, 0.88f});
        float F(object value, string name) => (float)value.GetType().GetField(name, All).GetValue(value);
        var clear = Sample(0.02f,0f,0f,0f,0f);
        var overcast = Sample(0.82f,0.7f,0.03f,0f,1500f);
        var storm = Sample(1f,0.95f,1f,1f,6700f);
        var bad = Sample(float.NaN, float.PositiveInfinity, -1f, 5f, float.NaN);
        Check(F(clear,"Cover") < F(overcast,"Cover") && F(overcast,"Cover") < F(storm,"Cover") &&
            F(storm,"Cover") == 0.88f && float.IsFinite(F(bad,"Depth")), "field range");
        var shape = signal.GetMethod("Shape", All);
        var args = shape.GetParameters().Select(p => Activator.CreateInstance(p.ParameterType)).ToArray();
        foreach (var (name, value) in new[] { ("baseCoverage",0.37f), ("tallCoverage",0.5f),
            ("thickness",2400f), ("densityMultiplier",1f), ("atmosphereFogDarkening",0.25f) })
            args[0].GetType().GetField(name, All).SetValue(args[0], value);
        var a = shape.Invoke(clear, args);
        var b = shape.Invoke(storm, args);
        foreach (string field in new[] { "baseCoverage", "tallCoverage", "thickness", "densityMultiplier" })
            Check(F(b,field) > F(a,field), "storm response " + field);
        Check(F(b,"atmosphereFogDarkening") == 0.25f && F(args[0],"thickness") == 2400f, "native preset preservation");
        float Smoothed(int hz)
        {
            var value = Sample(0.02f,0f,0f,0f,0f);
            for (int i = 0; i < hz * 3; i++) signal.GetMethod("Approach", All).Invoke(value, new object[] {storm,1f/hz});
            return F(value,"Cover");
        }
        Check(Math.Abs(Smoothed(30) - Smoothed(144)) < 0.0001f && Smoothed(60) < 0.88f, "cloud smoothing");
        Console.WriteLine("Unity 6: native/low-spec routing, clear/overcast/storm signals, bounds, preserved fog and 30/144 Hz smoothing verified.");

        var game = shape.ReturnType.Assembly;
        CheckMountPreview(plugin, hangar, game);
        CheckWeaponStyle(hangar);
        CheckVortices(plugin, core, game);
        CheckCones(plugin, core, game);
        CheckNeuralGraph(plugin);
        CheckCloudMotion(plugin);
        var simulation = game.GetType("LevelInfo", true).GetMethod("UpdateSimulation", All);
        var generator = new DynamicMethod("Probe", typeof(void), Type.EmptyTypes).GetILGenerator();
        var original = Decode(simulation);
        var start = original.FindIndex(i => (i.operand as FieldInfo)?.Name == "windRandomRange") - 1;
        var label = generator.DefineLabel();
        original[start].labels.Add(label);
        var routed = ((IEnumerable<CodeInstruction>)simulationHooks.GetMethod("KeepTimeAndAdvection", All)
            .Invoke(null, new object[] {original, generator})).ToList();
        Check(routed.Count == original.Count + 3 && routed[start].labels.Contains(label) &&
            routed[start+2].opcode == OpCodes.Brtrue, "simulation control flow");
        int end = routed.FindIndex(i => i.labels.Contains((Label)routed[start+2].operand));
        int Index(string name) => routed.FindIndex(i => (i.operand as MemberInfo)?.Name == name);
        Check(Index("set_NetworktimeOfDay") >= 0 && Index("set_NetworkmoonPhase") < start &&
            start < Index("RandomWind") && start < Index("RandomWeather") && Index("set_NetworkcloudHeight") == end - 1 &&
            end + 2 == Index("volumetricCloudOffset") && Index("set_NetworkvolumetricCloudOffset") > end, "simulation boundaries");
        var feature = game.GetType("NuclearOption.Effects.VolumetricClouds.VolumetricCloudFeature", true);
        CheckShafts(core, adapter, feature, parent);
        CheckCloudViewport(clouds, feature);
        CheckCloudPerformance(plugin, feature, clouds);
        CheckProfiles(plugin, core, feature, clouds, atmosphere);
        CheckSkyOptics(plugin, feature, clouds, atmosphere);
        CheckWeatherTransitions(plugin, core);
        CheckOcean(plugin, core);
        foreach (var name in new[] { "OnCameraPreCull", "AddRenderPasses" })
            Check(Decode(feature.GetMethod(name, All)).Any(i => i.operand is MethodInfo m &&
                m.Name == "GetWeather" && m.ReturnType == shape.ReturnType), "weather input of " + name);
        Console.WriteLine("Unity 6: real UpdateSimulation branch boundaries and native shadow/cloud GetWeather call sites verified.");
    }

    static void CheckSkyOptics(Assembly plugin, Type feature, Type clouds, Type sky)
    {
        var pass = feature.GetNestedType("CloudPass", All);
        var generation = feature.Assembly.GetType(feature.Namespace + ".VolumetricCloudGenerationSettings", true);
        List<CodeInstruction> Apply(Type target, string transform, MethodInfo source, List<CodeInstruction> code)
        {
            var method = target.GetMethod(transform, All);
            var args = method.GetParameters().Length > 1 ? new object[]{code,source} : new object[]{code};
            return ((IEnumerable<CodeInstruction>)method.Invoke(null, args)).ToList();
        }
        foreach (string name in new[]{"Apply","ApplyCompute","ApplyParentCloudCompute","ApplyShadowCompute","EnsureLookupData"})
        {
            var m = generation.GetMethod(name, All);
            var patched = Apply(clouds,"AdjustShape",m,Decode(m));
            Check(patched.Count(op => (op.operand as MethodInfo)?.Name == "ShapeRead") >= 2, "shared shape " + name);
        }
        foreach (string name in new[]{"SetFrameData","PrepareRaymarchProperties"})
        {
            var m = pass.GetMethod(name,All);
            var patched = Apply(clouds,"AdjustLight",m,Decode(m));
            Check(patched.Any(op => (op.operand as MethodInfo)?.Name == "LightRead"),"cloud lighting " + name);
            if (name == "PrepareRaymarchProperties")
                Check(Apply(clouds,"ScaleStep",m,patched).Count > patched.Count,"combined step and lighting");
            else
                Check(Apply(sky,"CloudHaze",m,patched).Count == patched.Count + 1,"combined haze colour and lighting");
        }
        var haze = pass.GetMethod("get_WeatherHazeDensity",All);
        var raw = Decode(haze);
        Check(Apply(sky,"CloudHaze",haze,raw).Count == raw.Count + 1,"cloud haze extinction");
        var render = feature.Assembly.GetType("LevelInfo",true).GetMethod("ApplyVolumetricWeatherAtmosphere",All);
        var baseSky = Apply(sky,"SkyMaterial",render,Decode(render));
        var air = Apply(sky,"ScatterMaterial",render,baseSky);
        var daylight = render.DeclaringType.GetMethod("UpdateVolumetricTimeOfDayLighting",All);
        var original = Decode(daylight);
        var disc = Apply(sky,"SunEmission",daylight,original);
        int index = disc.FindIndex(op => op.operand is MethodInfo m && m.DeclaringType==sky && m.Name=="Disc");
        Check(disc.Count==original.Count+1 && index>=0 && disc[index+1].operand is MethodInfo write &&
            write.Name=="SetColor" && write.GetParameters()[1].ParameterType == ((MethodInfo)disc[index].operand).ReturnType,
            "sun emission injection");
        Check(air.Count == baseSky.Count + 6, "six sky writes");
        for (int i = 0; i < air.Count; i++)
            if (air[i].operand is MethodInfo read && read.DeclaringType == sky && read.Name != "VisualCover")
            {
                var setter = (MethodInfo)air[i+1].operand;
                Check(setter.GetParameters().Last().ParameterType == read.ReturnType, "sky stack " + read.Name);
            }
        float Scale(string name, float v, int id, float weight) =>
            (float)clouds.GetMethod(name, All).Invoke(null, new object[]{v,id,weight});
        for (int i = 0; i < 7; i++)
            Check(Scale("ScaleProfile",.55f,i,0f) == .55f && Scale("ScaleLight",.55f,i,0f) == .55f,"identity at zero");
        for (int i = 4; i <= 6; i++)
        {
            float last = 0;
            for (int j = 0; j <= 64; j++)
            {
                float value = Scale("ScaleProfile",j/64f,i,1f);
                Check(value >= last && value <= 1 && (j != 0 || value == 0), "monotone cloud profile");
                last = value;
            }
            Check(last == 1, "profile top end");
        }
        Check(Scale("ScaleLight",1,0,1) < 1 && Scale("ScaleLight",.25f,5,1) > .25f, "daylight direction");
        var t = plugin.GetType("DawnVisualPack.AirScattering",true);
        object Evaluate(float h,float sun,float weather,float strength) => Activator.CreateInstance(t,All,null,
            new object[]{h,sun,weather,weather,weather,50f-46f*weather,strength,strength},null);
        float Get(object a,string field) => (float)t.GetField(field,All).GetValue(a);
        float Channel(object a,string field,string channel)
        {
            var c = t.GetField(field,All).GetValue(a);
            return (float)c.GetType().GetField(channel,All).GetValue(c);
        }
        foreach(float h in new[]{-10f,0f,2500f,12000f,30000f,float.NaN})
        foreach(float y in new[]{-1f,0f,.1f,.5f,1f})
        foreach(float weather in new[]{0f,.5f,1f})
        foreach(float w in new[]{0f,1f})
        {
            var a = Evaluate(h,y,weather,w);
            foreach(string field in new[]{"SkyGain","FogGain","SkyAmbient","SolarGain","ShaftGain"})
            {
                float v = Get(a,field);
                float minimum = field switch { "ShaftGain"=>0f, "SkyGain"=>.035f, "SkyAmbient"=>.16f, _=>.4f };
                Check(v >= minimum && v < 1.5f && (w != 0 || v == 1f),field);
                if (field!="FogGain" && y <= -.11f) Check(v==1f,"night sky " + field);
            }
            foreach(string field in new[]{"Sun","Horizon","Zenith","Cloud"})
            foreach(string ch in new[]{"r","g","b"})
            {
                float v = Channel(a,field,ch);
                Check(v >= .5f && v < 1.5f && ((w != 0 && y > -.11f) || v == 1f),"night and identity");
            }
        }
        Check(Get(Evaluate(0,1,1,1),"FogGain") > Get(Evaluate(0,1,0,1),"FogGain") &&
            Get(Evaluate(0,1,0,1),"FogGain") > Get(Evaluate(12000,1,0,1),"FogGain"), "aerial perspective");
        float At(float h,string field) => Get(Evaluate(h,1,0,.7f),field);
        var duskSky=Evaluate(0,.12f,0,.7f);
        var stormSky=Evaluate(0,.6f,1,.7f);
        Check(Channel(duskSky,"Horizon","r")>1.12f && Channel(duskSky,"Horizon","b")<.83f &&
            Channel(stormSky,"Cloud","b")>1.07f && At(0,"FogGain")<.91f &&
            Math.Abs(Scale("ScaleLight",1,0,.8f)-.84f)<.0001f, "sunset, cool storm, clear horizon and cloud light");
        var filter = t.GetMethod("Disc",All);
        float Peak(float peak, float compression)
        {
            var type=filter.ReturnType;
            object source=Activator.CreateInstance(type,new object[]{peak,peak*.5f,0f,.65f});
            var result=filter.Invoke(null,new object[]{source,compression});
            float R(string ch)=>(float)type.GetField(ch).GetValue(result);
            Check(R("a")==.65f && R("g")==R("r")*.5f && R("b")==0f,"disc colour");
            return R("r");
        }
        float discWeight = At(30000,"DiscCompression");
        Check(Peak(1e6f,At(6000,"DiscCompression"))==1e6f && Peak(10f,discWeight)==10f &&
            Peak(1e6f,discWeight)>20 && Peak(1e6f,discWeight)<32 &&
            Get(Evaluate(30000,1,0,0),"DiscCompression")==0 &&
            Get(Evaluate(30000,-1,0,1),"DiscCompression")==0,"solar bloom bounds");
        var flight = plugin.GetType("DawnVisualPack.FlightContrails",true);
        float Ice(float h,float v,float temp,float moisture,bool missile=false) =>
            (float)flight.GetMethod("Density",All).Invoke(null,new object[]{h,v,temp,moisture,missile});
        int Steps(float d) => (int)flight.GetMethod("Steps",All).Invoke(null,new object[]{d,2.6f,780f,.02f});
        Check(Ice(4000,300,-5,1)==0 && Ice(10000,0,15,1)==0 && Ice(21000,500,15,1,true)==0 &&
            Ice(8900,280,20,1)>Ice(8900,280,20,.1f) && Ice(9000,280,5,.7f)>Ice(9000,280,25,.7f) &&
            Ice(10000,100,15,1,true)==0 && Ice(10000,800,15,1,true)>.8f &&
            Ice(float.NaN,300,15,1)==0 && Steps(1)==0 && Steps(16)==6 && Steps(4000)==-1,"contrail conditions");
        Check(feature.Assembly.GetType("JetNozzle",true).GetField("thrustTransform",All)?.FieldType.Name=="Transform",
            "nozzle anchor");
        Console.WriteLine($"Sun disc peak at 30 km {Peak(1e6f,discWeight):F1}. Contrail gates and segment spacing passed.");
        foreach(string field in new[]{"SkyGain","SkyAmbient","SolarGain","ShaftGain"})
        {
            float last=At(6000,field);
            for(int h=6100;h<=60000;h+=100)
            {
                float current=At(h,field);
                Check(current<=last+.0001f && last-current<.015f,"smooth altitude " + field);
                last=current;
            }
        }
        Check(At(6000,"ShaftGain")==1 && At(6000,"SolarGain")==1 && At(6000,"SkyAmbient")==1 &&
            At(30000,"ShaftGain")<.04f && At(30000,"SkyGain")<.2f,"upper atmosphere");
        foreach(int h in new[]{6000,12000,20000,30000,40000})
            Console.WriteLine($"Upper sky {h}m: scatter {At(h,"SkyGain"):F3}, ambient {At(h,"SkyAmbient"):F3}, sky sun {At(h,"SolarGain"):F3}, shafts {At(h,"ShaftGain"):F3}");
        var gap = plugin.GetType("DawnVisualPack.WeatherRounds",true).GetMethod("OpeningStrength",All);
        float Opening(float dryness,float local,float cover) =>
            (float)gap.Invoke(null,new object[]{dryness,local,cover});
        Check(Opening(.2f,.2f,.5f)==1 && Opening(.2f,.2f,0)==0 && Opening(0,.2f,.5f)==0,"regional cloud openings");
        float previous = 1;
        for (int i = 0; i <= 100; i++)
        {
            float value = Opening(.2f,i/100f,.5f);
            Check(value >= 0 && value <= previous && previous-value < .061f && (i < 63 || value == 0),
                "continuous openings through rain onset");
            previous = value;
        }
        Console.WriteLine("Sky optics: native profile LUT, depth, haze, shadows, light, combined ray step, regional openings, six sky writes and 180 atmosphere inputs passed.");
    }

    static void CheckOcean(Assembly plugin, Assembly core)
    {
        var dressing = core.GetType("BoscaliSummer.Features.Weather.Visuals.OceanDressing", true);
        var lighting = plugin.GetType("DawnVisualPack.OceanLighting", true);
        CheckWaves(lighting, dressing, core);
        CheckFft(lighting, core);
        var upload = dressing.GetMethod("Upload", All);
        var underlay = Decode(upload).Where(x=>x.opcode==OpCodes.Ldarg_2).ToArray();
        Check(underlay.Length==1 && upload.GetParameters()[1].ParameterType==typeof(float) &&
            lighting.GetMethod("ReserveTrough",All).GetParameters()[0].ParameterType==typeof(float).MakeByRefType(),
            "underlay clearance");
        var fields = lighting.GetMethod("AfterUpload", All).GetParameters();
        foreach (var p in fields)
        {
            var t = p.Name.StartsWith("___") ? dressing.GetField(p.Name.Substring(3), All).FieldType :
                upload.GetParameters()[int.Parse(p.Name.Substring(2))].ParameterType;
            Check(p.ParameterType == t, "ocean hook " + p.Name);
        }
        var inputs = Decode(upload).Select(i => (i.operand as FieldInfo)?.Name).ToArray();
        foreach (var name in new[] { "SeaId","Sea2Id","DeepId","DeepGrazingId","ShallowId" })
            Check(inputs.Contains(name), "ocean baseline " + name);
        foreach (var name in new[] { "OnRelease", "AfterUpload", "Apply", "Refresh", "DropProbe", "Dispose" })
            RuntimeHelpers.PrepareMethod(lighting.GetMethod(name, All).MethodHandle);
        var restore = Decode(lighting.GetMethod("DropProbe", All)).Select(i => (i.operand as MethodInfo)?.Name).ToArray();
        Check(restore.Contains("SkyTexture") && restore.Contains("SetTexture") && restore.Contains("Destroy") &&
            dressing.GetMethod("Release", All) != null, "restore probe before releasing waves");
        var sky = plugin.GetType("DawnVisualPack.OceanSky", true);
        var quality = plugin.GetType("DawnVisualPack.OceanQuality", true);
        var sun = new UnityEngine.Vector3(.8f, .6f, 0f);
        object Make(float cloud, float rain, float power, UnityEngine.Vector3 light, int size = 32) =>
            Activator.CreateInstance(sky, All, null, new object[] {light, UnityEngine.Color.white,
                new UnityEngine.Color(.45f,.56f,.72f), 1f, new UnityEngine.Vector2(.5f, .25f),
                cloud, rain, 0f, power, .05f, size, .65f}, null);
        var sample = sky.GetMethod("Sample", All);
        UnityEngine.Color At(object state, UnityEngine.Vector3 d) =>
            (UnityEngine.Color)sample.Invoke(state, new object[] { d });
        var direction = (Func<int,float,float,UnityEngine.Vector3>)sky.GetMethod("Direction", All)
            .CreateDelegate(typeof(Func<int,float,float,UnityEngine.Vector3>));
        var day = Make(0,0,1,sun);
        var storm = Make(1,1,1,sun);
        var night = Make(0,0,1,-sun);
        Check(At(day,sun).r > At(Make(0,0,0,sun),sun).r + 1 && At(day,sun).r > At(storm,sun).r &&
            At(night,sun).r < .04f, "glint, storm attenuation, no midnight sun");
        var west = new UnityEngine.Vector3(-.8f, .6f, 0f);
        Check(At(day,west).r < At(day,sun).r && At(day,west).b > At(day,west).r, "directional reflection");
        foreach (var q in Enum.GetValues(quality))
        {
            int size = (int)sky.GetMethod("Size", All).Invoke(null,new[]{q});
            Check(size == 16 << (int)q, "reflection tier");
            var state = Make(.54f,.2f,.75f,sun,size);
            for (int f = 0; f < 6; f++)
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var d = direction(f,(x+.5f)*2/size-1,(y+.5f)*2/size-1);
                var c = At(state,d);
                Check(Math.Abs(d.sqrMagnitude - 1) < .00001f && c.a == 1 &&
                    c.r >= 0 && c.g >= 0 && c.b >= 0 && c.r+c.g+c.b < 32, "finite reflection texel");
            }
        }
        var rough = (Func<float,float,float,float>)lighting.GetMethod("Roughness",All)
            .CreateDelegate(typeof(Func<float,float,float,float>));
        Check(rough(.05f,0,0) < rough(.05f,1,0) && rough(.05f,.5f,0) < rough(.05f,.5f,6500), "altitude glint filtering");
        var tint = (UnityEngine.Color)lighting.GetMethod("Tint",All).Invoke(null, new object[] {
            new UnityEngine.Color(.08f,.15f,.13f,.37f), .5f, 0f, true });
        Check(tint.a == .37f && tint.g > .15f, "preserve shore turbidity");
        Console.WriteLine("Ocean: verified upload and release hooks, 3 probe sizes, sun, night, rain, roughness and depth tint.");
    }

    static void CheckFft(Type lighting, Assembly core)
    {
        var t=lighting.Assembly.GetType("DawnVisualPack.OceanFft",true);
        var fft=Activator.CreateInstance(t,true);
        var generate=(Action<float,float,float,float>)t.GetMethod("Generate",All)
            .CreateDelegate(typeof(Action<float,float,float,float>),fft);
        const int n=128;
        generate(0,1,0,256);
        var h=(float[])t.GetProperty("Height",All).GetValue(fft);
        var data=(byte[])t.GetField("Pixels",All).GetValue(fft);
        Check(h.Length==n*n && data.Length==4*n*n,"wave grid");
        var initial=(float[])h.Clone();
        var imaginary=(float[])t.GetField("im",All).GetValue(fft);
        Check(imaginary.All(x=>Math.Abs(x)<1e-4) && Math.Abs(h.Average())<1e-6,"real surface without DC drift");
        double rms=Math.Sqrt(h.Average(x=>x*x));
        Check(rms>.3 && rms<.55,"wave RMS");
        for(int i=0;i<n*n;i++)
        {
            int x=i%n,z=i/n;
            float H(int dx,int dz) => h[((z+dz+n)%n)*n+(x+dx+n)%n];
            float a=(H(-1,0)-H(1,0))*.25f,b=(H(0,-1)-H(0,1))*.25f;
            float k=1/MathF.Sqrt(1+a*a+b*b);
            Check(Math.Abs(data[i*4]/127.5f-1-a*k)<.004 && Math.Abs(data[i*4+1]/127.5f-1-b*k)<.004 &&
                data[i*4+3]==255 && Math.Abs((data[i*4+2]-128)/64f-Math.Clamp(h[i],-2f,127f/64))<.008,
                "height and periodic normals");
        }
        generate(1f/30,1,0,256);
        double east=0,north=0,travel=0;
        for(int j=1;j<n-1;j++)
        for(int k=1;k<n-1;k++)
        {
            int i=j*n+k;
            float dx=initial[i+1]-initial[i-1], dz=initial[i+n]-initial[i-n];
            east+=dx*dx; north+=dz*dz;
            travel-=(h[i]-initial[i])*dx;
        }
        Check(east>north*2 && travel>0,"downwind FFT propagation and crest orientation");
        Console.WriteLine($"Ocean FFT: along-wind / crosswind slope energy {east/north:F2}, forward travel passed.");
        double step=Math.Sqrt(h.Select((v,i)=>(v-initial[i])*(v-initial[i])).Average());
        Check(step>.001 && step<.07,"wave evolution");
        generate(0,0,1,256);
        Check(h.Select((v,i)=>Math.Abs(v-initial[i])).Average()>.1f,"wind rotates spectral energy");
        generate(0,1,0,256);
        Check(h.SequenceEqual(initial),"deterministic waves");
        var layer=(Func<float,float,float,float,float,float,UnityEngine.Vector4>)lighting.GetMethod("Layer",All)
            .CreateDelegate(typeof(Func<float,float,float,float,float,float,UnityEngine.Vector4>));
        foreach(var axis in new[]{(1f,0f),(.7648422f,-.6442177f),(.8775826f,.4794255f)})
        {
            var p=layer(-2048,4096,axis.Item1,axis.Item2,197.2f,1);
            var q=layer(0,2048,axis.Item1,axis.Item2,197.2f,1);
            double u=p.x+2048*(axis.Item1-axis.Item2)*p.z-q.x;
            double v=p.y-2048*(axis.Item1+axis.Item2)*p.z-q.y;
            Check(Math.Abs(u-Math.Round(u))<.00001 && Math.Abs(v-Math.Round(v))<.00001,"FFT world anchor");
        }
        // Validate the serialized shader in the actual embedded mod, including
        // the two UnityFS file offsets and the registered vertex texture slot.
        using var stream=core.GetManifestResourceStream("BoscaliSummer.Weather.surfaces.bundle");
        using var buffer=new System.IO.MemoryStream();
        stream.CopyTo(buffer);
        byte[] raw=buffer.ToArray();
        int Big(int offset)=>System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(raw.AsSpan(offset));
        int Int(int offset)=>BitConverter.ToInt32(raw,240+offset);
        int end=Big(64+56);
        Check(Big(34)==raw.Length && Big(64+105)==end && Big(240+28)==end &&
            0x13d70+0x1788+Int(0x13d50)==end && raw.Length==240+end+Big(64+113),"FFT asset boundaries");
        Check(Int(91668)==2 && Int(91688)==18 && Int(91692)==1 && Int(91696)==1 &&
            Int(91704+16)==10 && Int(91804+16)==26 && Int(91820+16)==29,"FFT vertex bindings");
        int start=0x16d64+48;
        int code=start+Int(start-4)-Int(start-8);
        int ps=Int(code+40);
        Check(Int(code+234)==0x43425844 && Int(code+234+24)+234+18==ps-84 &&
            Int(code+ps+70)==0x43425844 && ps+Int(code+44)==Int(start-8),"FFT platform programs");
        var timer=System.Diagnostics.Stopwatch.StartNew();
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100;i++) generate(i/30f,.6f,.8f,256);
        long alloc=GC.GetAllocatedBytesForCurrentThread()-before;
        timer.Stop();
        Check(alloc==0,"steady FFT arrays");
        var request=t.GetMethod("Request",All);
        object[] args={0f,1f,0f,256f};
        Check((bool)request.Invoke(fft,args) && !(bool)request.Invoke(fft,args),"single outstanding FFT");
        Check(System.Threading.SpinWait.SpinUntil(()=>(bool)t.GetProperty("Ready",All).GetValue(fft),3000),
            "wave worker");
        t.GetMethod("CheckResult",All).Invoke(fft,null);
        Check(h.SequenceEqual(initial),"worker reproducibility");
        Console.WriteLine($"Ocean FFT: RMS {rms:F3}, dt RMS {step:F4}, {timer.Elapsed.TotalMilliseconds/100:F3} ms/grid offline, {alloc} bytes in 100 transforms. Height, normals, worker, shader and anchor passed.");
    }

    static void CheckWaves(Type lighting, Type dressing, Assembly core)
    {
        var sea = core.GetType("BoscaliSummer.Features.Weather.Domain.SeaState",true);
        object Run(Type t, string name, params object[] args) => t.GetMethod(name, All).Invoke(null,args);
        float Target(float rain,float convection) => (float)Run(lighting,"StormTarget",rain,convection);
        float Foam(float boost,float strength) => (float)Run(lighting,"StormFoam",0f,boost,strength);
        Check(Foam(4,0)==0 && Foam(0,1)==0 && Foam(4,.55f)>.13f && Foam(4,1)<=.34f,"storm whitecaps");
        Check(Target(0,1)==0 && Target(20,0)==0 && Target(14.4f,.85f)==1 && Target(20,1)==1,"storm bounds");
        float Grow(int fps)
        {
            float state=0;
            for(int i=0;i<12*fps;i++) state=(float)Run(lighting,"AdvanceStorm",state,1f,1f/fps);
            return state;
        }
        Check(Grow(30)>.95f && Math.Abs(Grow(30)-Grow(144))<.0001f,"storm response");
        Check((float)Run(lighting,"StormWindStep",3.5f,22f,.1f,4f)==.4f &&
            (float)Run(lighting,"StormWindStep",3.5f,22f,.1f,0f)==.1f &&
            (float)Run(lighting,"StormWindStep",22f,3.5f,.1f,4f)==.1f,"storm wind response");
        foreach(float speed in new[]{0f,3.5f,10f,19f,22f,35f})
        foreach(float fine in new[]{0f,.55f,1f})
        {
            float Gain(float boost) => (float)Run(lighting,"WaveGain",speed,fine,boost);
            Check(Math.Abs(Gain(4)/Gain(0)-5)<.0001f,"full storm FFT gain");
            foreach(float boost in new[]{0f,2f,4f})
            {
                var bands=new float[16];
                Run(sea,"Amplitudes",speed,bands);
                Run(lighting,"ShapeWaves",bands,fine);
                Run(lighting,"BalanceSpectrum",bands,Gain(boost),boost);
                float hs=(float)Run(sea,"SignificantHeight",bands);
                Check(hs>0 && hs<=4.501f*(1+.15f*boost) && bands.All(v=>float.IsFinite(v)&&v>=0),"storm energy");
                if(speed==22f && fine==.55f)
                    Console.WriteLine($"Storm {1+boost}x: FFT gain {Gain(boost):F3}, long wave Hs {hs:F2} m.");
            }
        }
        foreach (var method in new[] { "Drive", "MoveAnchor" })
        {
            var code = Decode(dressing.GetMethod(method, All),true);
            var patched = ((IEnumerable<CodeInstruction>)Run(lighting, "WaveCalls", code)).ToArray();
            var calls = patched.Select(c => c.operand).OfType<MethodInfo>().Where(m => m.DeclaringType == lighting).ToArray();
            Check(calls.Count(m => m.Name == "Wavelength") == (method == "Drive" ? 2 : 1), "stable ocean anchor");
            if (method == "Drive")
                foreach (string name in new[] { "SeaEase","Amplitudes","Spread" })
                    Check(calls.Count(m => m.Name == name) == 1, "wave hook " + name);
            foreach (var call in calls) RuntimeHelpers.PrepareMethod(call.MethodHandle);
        }
        double Length(int i,float scale) => (double)Run(lighting,"ScaledLength",i,scale);
        for(int i = 0; i < 16; i++)
        {
            Check(Length(i,0) < Length(i,1) && Length(i,.55f) > (double)Run(sea,"Wavelength",i), "longer wave " + i);
            Check((double)Run(lighting,"Wavelength",i) == (double)Run(sea,"Wavelength",i), "stock wave fallback");
        }
        float Coverage(float wind,float rain,float slider) =>
            (float)Run(lighting,"FoamCoverage",Run(sea,"Whitecaps",wind),rain,slider);
        float calm = Coverage(3.5f,0,.55f), storm = Coverage(22,1,.55f);
        Check(calm > .005f && calm < .02f && storm > calm && storm <= .22f && Coverage(22,1,0)==0, "foam limits");
        foreach (float wind in new[] {3.5f, 6f, 12f, 22f, 35f})
        foreach (float detail in new[] {0f,.55f,1f})
        {
            var a = new float[16];
            Run(sea,"Amplitudes",wind,a);
            Run(lighting,"ShapeWaves",a,detail);
            float h = (float)Run(sea,"SignificantHeight",a);
            Check(h > 0 && h <= 4.501f && a.All(x => x >= 0), "bounded ocean spectrum");
            if (detail == 0) Check(a[15] == 0 && a[0] > 0,"fine ripples independent of swell");
        }
        foreach(int hz in new[]{30,144})
        {
            float speed = 3.5f;
            for(int i=0; i<hz*30; i++) speed = (float)Run(lighting,"EaseWind",speed,22f,1f/hz,true);
            Check(Math.Abs(speed-(22-18.5/Math.E))<.004, "30 second sea response");
            Check(Equals(Run(lighting,"EaseWind",speed,3.5f,5f,true),Run(sea,"Ease",speed,3.5f,5f)), "stock decay");
        }
        var sky = lighting.Assembly.GetType("DawnVisualPack.OceanSky",true);
        var grey = (UnityEngine.Color)Run(sky,"Saturate",new UnityEngine.Color(.021f,.1f,.7f,.4f),0f);
        Check(grey.r==grey.g && grey.g==grey.b && grey.a==.4f, "desaturate without changing depth");
        Console.WriteLine($"Ocean II: wave hooks, anchor, 30/144 Hz, height cap and tint passed. Foam input {calm:F4} to {storm:F4}.");
    }

    static void CheckCloudPerformance(Assembly plugin, Type feature, Type clouds)
    {
        var pass = feature.GetNestedType("CloudPass", All);
        var metrics = plugin.GetType("DawnVisualPack.CloudMetrics", true);
        var mode = plugin.GetType("DawnVisualPack.CloudBudget", true);
        object stock = Enum.Parse(mode, "原版"), balanced = Enum.Parse(mode, "均衡"), fast = Enum.Parse(mode, "性能");
        object Call(string method, params object[] args) => clouds.GetMethod(method, All).Invoke(null, args);
        float Step(object m, float h, float d = 2000, bool main = true, float size = 25, float rain = 0)
            => (float)Call("StepScale", m, main, h, d, size, rain);
        float Period(object m, float t, bool main = true, bool stable = true)
            => (float)Call("ShadowPeriod", m, t, main, stable);
        bool Near(float a, float b) => Math.Abs(a-b) < 0.0001f;
        Check(Step(stock,-5000) == 1 && Step(fast,-5000,main:false) == 1 &&
            Step(fast,300) == 1 && Step(fast,-250) == 1 && Step(fast,2250) == 1 &&
            Near(Step(balanced,-2000),1.18f) && Near(Step(fast,4000),1.35f) &&
            Step(fast,-2000,rain:1) < Step(fast,-2000) && Step(fast,-2000,400) == 1 &&
            Step(fast,-2000,size:100) == 1 && Step(fast,float.NaN) == 1 &&
            Step(fast,-2000,float.PositiveInfinity) == 1, "step safeguards");
        for (int h = 1; h <= 3000; h++)
            Check(Step(fast,-h) >= Step(fast,1-h) && Step(fast,-h)-Step(fast,1-h) < 0.0004f &&
                Step(fast,-h) == Step(fast,2000+h), "smooth altitude response");
        Check(Period(stock,0.2f) == 0.2f && Period(fast,0.2f,false) == 0.2f &&
            Period(fast,0.2f,true,false) == 0.2f && Near(Period(balanced,0.2f),0.3f) &&
            Near(Period(fast,0.2f),0.4f) && Period(fast,0.4f) == 0.5f &&
            Period(balanced,0.65f) == 0.65f && Period(fast,0) == 0, "shadow period bounds");
        int Cells(int w,int spacing) => (int)metrics.GetMethod("Cells",All).Invoke(null,new object[]{w,spacing});
        Check(Cells(1706,8)*Cells(1066,8) == 28676 && Cells(1706,6)*Cells(1066,6) == 50730 &&
            Cells(1600,8) == 200 && Cells(100,0) == 0, "depth spacing counts");

        List<CodeInstruction> Rewrite(string name, MethodInfo source, bool duplicate = false)
        {
            var original = Decode(source);
            if (duplicate) original.AddRange(original.ToArray());
            var m = clouds.GetMethod(name,All);
            var args = m.GetParameters().Length == 1 ? new object[]{original} : new object[]{original,source};
            return ((IEnumerable<CodeInstruction>)m.Invoke(null,args)).ToList();
        }
        int Find(List<CodeInstruction> code, string call) => code.FindIndex(i => (i.operand as MemberInfo)?.Name == call);
        void RejectDuplicate(string name, MethodInfo method)
        {
            try { Rewrite(name,method,true); }
            catch (TargetInvocationException e) when (e.InnerException is InvalidOperationException) { return; }
            throw new Exception("Ambiguous cloud patch accepted " + name);
        }
        var prefix = clouds.GetMethod("StartGraph",All);
        foreach (var p in prefix.GetParameters())
        {
            var expected = p.Name == "__1" ? pass.GetMethod("RecordRenderGraph",All).GetParameters()[1].ParameterType
                : pass.GetField(p.Name.Substring(3),All).FieldType;
            Check(expected == p.ParameterType, "graph prefix " + p.Name);
        }
        var channels = new[]{"HazeMask","CloudDepth","Raymarch","Composite"};
        for (int i=0; i<channels.Length; i++)
        {
            var source = pass.GetMethod("Record"+channels[i]+"Pass",All);
            var code = Rewrite("TagGraphPass",source);
            int tag = Find(code,"Tag");
            Check(tag >= 2 && (int)code[tag-1].operand == i && code[tag-2].opcode == OpCodes.Dup &&
                code[tag+1].opcode == OpCodes.Ldarg_0 && code[tag+2].opcode == OpCodes.Stfld,"tag stack " + channels[i]);
            var execute = pass.GetMethod("Execute"+channels[i],All);
            var hook = clouds.GetMethod(i<2 ? "BeginCompute" : "BeginRaster",All);
            Check(execute.GetParameters()[0].ParameterType.IsClass &&
                execute.GetParameters()[1].ParameterType == hook.GetParameters()[1].ParameterType, "pass signature " + channels[i]);
            RejectDuplicate("TagGraphPass",source);
        }
        foreach (string name in new[]{"ExecuteCloudDepth","PrepareRaymarchProperties"})
        {
            var source = pass.GetMethod(name,All);
            var code = Rewrite("ScaleStep",source);
            Check(Find(code,"AdjustStep") == Find(code,"rayStep")+1, "paired step " + name);
            RejectDuplicate("ScaleStep",source);
        }
        var cull = feature.GetMethod("OnCameraPreCull",All);
        var gate = Rewrite("ShadowGate",cull);
        Check(Find(gate,"CheckShadow") == Find(gate,"shadowUpdateInterval")+7 &&
            Find(gate,"TimerCheck") == Find(gate,"lastShadowConditions")+1 &&
            cull.GetParameters()[1].ParameterType == clouds.GetMethod("CheckShadow",All).GetParameters()[2].ParameterType &&
            Find(gate,"TimerCheck") < Find(gate,"DispatchShadow"), "shadow trigger, byref and forced branches");
        RejectDuplicate("ShadowGate",cull);
        foreach (string name in new[]{"DispatchShadow","RefreshShadowCameraHole"})
        {
            var method = feature.GetMethod(name,All);
            var code = Rewrite("ShadowMarkers",method);
            Check(Find(code,"StartShadow") == Find(code,"Get")+3 &&
                  Find(code,"EndShadow") == Find(code,"ExecuteCommandBuffer")-1, "shadow sample " + name);
            RejectDuplicate("ShadowMarkers",method);
        }

        // Bind two overlapping render graphs, execute in reverse, then recycle data for another view.
        var owner = RuntimeHelpers.GetUninitializedObject(clouds);
        var table = clouds.GetField("pending",All);
        table.SetValue(owner,Activator.CreateInstance(table.FieldType));
        var active = clouds.GetField("active",All);
        var recording = clouds.GetField("recording",All);
        void Bind(object data, float factor, int id)
        {
            var work = Activator.CreateInstance(recording.FieldType);
            recording.FieldType.GetField("scale",All).SetValue(work,factor);
            recording.SetValue(owner,work);
            Call("Tag",data,id);
        }
        void Execute(object data, float expected)
        {
            var s = Call("BeginGraphPass",data,null);
            Check(Near((float)Call("AdjustStep",25f),expected), "deferred pass budget");
            Call("EndGraphPass",s);
            Check((float)Call("AdjustStep",25f) == 25,"restore step");
        }
        try
        {
            active.SetValue(null,owner);
            object main = new object(), aux = new object();
            Bind(main,1.18f,2);
            Bind(aux,1,1);
            Execute(aux,25);
            Execute(main,29.5f);
            Bind(main,1.35f,1);
            Execute(main,33.75f);
            Bind(main,1,2);
            Execute(main,25);
        }
        finally { active.SetValue(null,null); }

        var distribution = metrics.GetNestedType("Distribution",All);
        var samples = Activator.CreateInstance(distribution,true);
        object Run(string method,params object[] args) => distribution.GetMethod(method,All).Invoke(samples,args);
        foreach (double bad in new[]{0,-1,double.NaN,double.PositiveInfinity}) Run("Add",bad);
        Check((string)Run("Report") == "无数据", "ignore invalid GPU readings");
        for(int i=100;i>0;i--) Run("Add",(double)i);
        string stats = (string)Run("Report");
        Check(stats.Contains("P95 95") && stats.Contains(50.5.ToString("F2")), "frame median and p95");
        Run("Clear");
        Check((string)Run("Report") == "无数据", "window reset");
        var counter = metrics.GetNestedType("Counter",All);
        var fallback = RuntimeHelpers.GetUninitializedObject(counter);
        var sampleType = metrics.GetNestedType("Sample",All);
        var cpuOnly = Activator.CreateInstance(sampleType, All, null, new[]{fallback,null,null}, null);
        sampleType.GetMethod("End", All).Invoke(cpuOnly,null);
        Check((int)counter.GetField("calls",All).GetValue(fallback) == 1 &&
            (double)counter.GetProperty("Cpu",All).GetValue(fallback) > 0 &&
            (string)counter.GetProperty("Gpu",All).GetValue(fallback) == "无数据","CPU only, no invented GPU cost");
        counter.GetField("gpuNs",All).SetValue(fallback,5000000L);
        counter.GetField("blocks",All).SetValue(fallback,4L);
        Check((string)counter.GetProperty("Gpu",All).GetValue(fallback) == 1.25.ToString("F3"),"GPU ns per block");
        counter.GetMethod("Clear",All).Invoke(fallback,null);
        Check((int)counter.GetField("calls",All).GetValue(fallback) == 0 &&
            (string)counter.GetProperty("Gpu",All).GetValue(fallback) == "无数据", "pass reset");
        foreach (string method in new[]{"StartGraph","BeginCompute","BeginRaster","CheckShadow","UpdatePerformance"})
            RuntimeHelpers.PrepareMethod(clouds.GetMethod(method,All).MethodHandle);
        Console.WriteLine("Cloud profiling: 6 native pass sites, real IL guards, delayed view isolation, paired steps, depth grids, shadow timing and empty GPU results passed.");
    }

    static void CheckWeatherTransitions(Assembly plugin, Assembly core)
    {
        Check(Enum.GetNames(plugin.GetType("DawnVisualPack.WeatherCommand", true)).SequenceEqual(new[] {
            "无", "继续任务天气", "重生成云层", "晴朗", "晴间积云", "阴天", "持续降雨", "雷暴", "海雾", "锋面过境"
        }), "seven selectable weather presets");
        const string prefix = "BoscaliSummer.Features.Weather.";
        var speed = core.GetType(prefix + "Domain.TapePace", true).GetMethod("Speed", All);
        float Speed(int pace, float wind) => (float)speed.Invoke(null, new object[] { pace, wind });
        Check(Math.Abs(Speed(3, 4f) - 11.5f) < .05f, "halved weather speed at 4 m/s wind");
        for (int i = 2; i <= 6; i++)
            Check(Speed(i, 12f) > Speed(i - 1, 12f), "weather pace " + i);

        var ease = core.GetType(prefix + "Domain.NativeWeather", true).GetMethod("Ease", All);
        var cover = ease.ReturnType.GetField("Conditions", All);
        var height = ease.ReturnType.GetField("CloudHeight", All);
        object Sky(float c, float h)
        {
            var v = Activator.CreateInstance(ease.ReturnType);
            cover.SetValue(v, c);
            height.SetValue(v, h);
            return v;
        }
        void Expect(object v, float c, float h) =>
            Check(Math.Abs((float)cover.GetValue(v) - c) < .0001f &&
                  Math.Abs((float)height.GetValue(v) - h) < .3f, "cloud change limit " + c + "/" + h);
        foreach (int hz in new[] { 30, 144 })
        {
            object[] args = { Sky(0, 1000), Sky(1, 3000), 1f / hz };
            for (int i = 0; i < 10 * hz; i++) args[0] = ease.Invoke(null, args);
            Expect(args[0], .25f, 1200);
            args[1] = Sky(0, 1000);
            for (int i = 0; i < 10 * hz; i++) args[0] = ease.Invoke(null, args);
            Expect(args[0], .25f / (float)Math.E, 1000f + 200f / (float)Math.E);
        }
        Expect(ease.Invoke(null, new object[] { Sky(0, 1000), Sky(1, 3000), 0f }), 0, 1000);
        Expect(ease.Invoke(null, new object[] { Sky(0, 1000), Sky(1, 3000), 5f }), .00625f, 1005);

        Check(core.GetType("BoscaliSummer.Features.Immersion.Visuals.CanopyFrost") == null, "no frost overlay");
        var cold = core.GetType(prefix + "Visuals.CanopyShaderDressing", true).GetMethod("SetColdMoisture", All);
        RuntimeHelpers.PrepareMethod(cold.MethodHandle);
        var code = Decode(cold);
        foreach (var name in new[] { "recentLiquid", "frost", "snowfall", "snowCover", "melt" })
        {
            int n = code.FindIndex(i => i.opcode == OpCodes.Stfld && (i.operand as FieldInfo)?.Name == name);
            Check(n > 0 && Equals(code[n - 1].operand, 0f), "glass " + name);
        }
        Console.WriteLine($"Weather: 7 presets, pace 3 at 4 m/s wind = {Speed(3, 4f):F2} m/s, 30/144 Hz, pause, hitch and frost removal passed.");
    }

    static void CheckProfiles(Assembly plugin, Assembly core, Type feature, Type clouds, Type atmosphere)
    {
        var profiles = plugin.GetType("DawnVisualPack.WeatherProfiles", true);
        Type Domain(string name) => core.GetType("BoscaliSummer.Features.Weather.Domain." + name, true);
        object Run(string name, params object[] args) => profiles.GetMethod(name, All).Invoke(null, args);
        var keyType = Domain("WeatherKey");
        var fieldType = Domain("WeatherField");
        var scenarioType = Domain("WeatherScenario");
        var scenario = Domain("WeatherScenarios").GetMethod("Apply", All);
        var manager = core.GetType("BoscaliSummer.Features.Weather.Runtime.WeatherManager", true);
        var key = Activator.CreateInstance(keyType, All, null, new object[] { 2175555568u, 0f, false,
            (byte)1,(byte)0,(byte)0,false,0f,0f,(byte)255,(byte)255,1800f,203f,161501f,23f,0f,0f,0f,(byte)0 }, null);
        var field = Activator.CreateInstance(fieldType,true);
        object Spawn(string name) => scenario.Invoke(null,new object[]{Enum.Parse(scenarioType,name),key,true,1500f,-300f,0f,1f});
        object Point(object k, float x)
        {
            fieldType.GetMethod("Build",All).Invoke(field, new object[]{k,5f,81920f,81920f,10f,0.45f,false});
            var point = fieldType.GetMethod("Sample",All).Invoke(field,new object[]{x,-300f});
            object[] args = { field, x, -300f, point };
            Run("AfterSample",args);
            return args[3];
        }
        float Value(object obj, string name) => (float)obj.GetType().GetField(name,All).GetValue(obj);
        var eye = Spawn("HurricaneEye");
        Check(Value(Point(eye,1500),"RainRate") == 0 && Value(Point(eye,15000),"RainRate") > 8,"eye and wall");
        foreach (byte id in new byte[]{0,7,28,34,44})
        {
            var clean = Run("CleanKey",eye,id);
            Check((bool)Run("Fixed",clean) && !(bool)keyType.GetProperty("HasAnchor",All).GetValue(clean),"scenario reset");
            var point = Point(clean,1500);
            Check(id < 34 ? Value(point,"RainRate") == 0 && Value(point,"LightningRate") == 0 :
                Value(point,"RainRate") >= 7, "rain for preset " + id);
            Check(Value(point,"SkyCover") == (float)Run("Coverage",id),"sky for preset " + id);
            if (id == 44)
            {
                object[] reset = { (byte)7,point };
                Run("ShapePoint",reset);
                Check(Value(reset[1],"RainRate") == 0 && Value(reset[1],"LightningRate") == 0,"storm to fair");
            }
        }
        object[] front = { Enum.Parse(scenarioType,"FrontalPassage"),Spawn("FrontalPassage") };
        Run("MovingFront",front);
        Check((bool)keyType.GetProperty("Dynamic",All).GetValue(front[1]),"moving front");
        Check(Value(Point(Spawn("SeaFog"),1500),"VisibilityKm") <= 1.8f &&
            Value(Point(Spawn("MountainWave"),1500),"RainRate") == 0,"fog and wave");
        foreach (var pair in new[]{ (profiles,"Lightning",manager.GetMethod("UpdateRainSystems",All)),
            (clouds,"SelectQuality",feature.GetMethod("ResolveQualitySettings",All)),
            (atmosphere,"SkyMaterial",feature.Assembly.GetType("LevelInfo",true).GetMethod("ApplyVolumetricWeatherAtmosphere",All)) })
        {
            var source = Decode(pair.Item3);
            var result = ((IEnumerable<CodeInstruction>)pair.Item1.GetMethod(pair.Item2,All).Invoke(null,new object[]{source})).ToList();
            Check(result.Count > source.Count, pair.Item2 + " missing");
            if (pair.Item2 == "SkyMaterial")
            {
                int idx = result.FindIndex(i => (i.operand as MethodInfo)?.Name == "VisualCover");
                Check(!pair.Item3.IsStatic && idx > 1 && result[idx-1].opcode == OpCodes.Ldarg_0 &&
                    (result[idx-2].operand as FieldInfo)?.Name == "conditions" &&
                    ((MethodInfo)result[idx].operand).GetParameters().Select(p => p.ParameterType)
                        .SequenceEqual(new[] { typeof(float), pair.Item3.DeclaringType }), "sky cover stack");
            }
        }
        foreach (var (label, spacing) in new[]{ ("原版",12), ("精细",6), ("超精细",4), ("兼容",12), ("均衡",8) })
        {
            var mode = Enum.Parse(plugin.GetType("DawnVisualPack.CloudEdgeMode",true), label);
            int Step(int size, bool main) => (int)clouds.GetMethod("Spacing",All).Invoke(null,new object[]{size,mode,main});
            Check(Step(12,true) == spacing && Step(3,true) == 3 && Step(32,false) == 32 &&
                Step(12,false) == 12, "per-view spacing " + label);
        }
        Console.WriteLine("Weather rendering: separate simulation, cloud and atmosphere hooks, sky input, primary and auxiliary depth spacing verified.");
        foreach (var (owner,hook,target) in new[] {
            (clouds,"ShapeOpenings",feature.GetMethod("SelectNearestDisruptions",All)),
            (profiles,"TimedSample",fieldType.GetMethod("Sample",All)),
            (profiles,"SharedTargets",Domain("NativeWeather").GetMethod("Client",All)),
            (profiles,"AfterSample",fieldType.GetMethod("Sample",All)),
            (profiles,"MovingFront",scenario), (profiles,"BeforeEase",manager.GetMethod("ApplySmoothModulation",All)) })
        {
            var method = owner.GetMethod(hook, All);
            foreach (var arg in method.GetParameters())
            {
                var expected = arg.Name switch {
                    "__instance" => target.DeclaringType, "__result" => target.ReturnType,
                    _ => target.GetParameters()[int.Parse(arg.Name.Substring(2))].ParameterType
                };
                Type actual = arg.ParameterType.IsByRef ? arg.ParameterType.GetElementType() : arg.ParameterType;
                if (expected.IsByRef) expected = expected.GetElementType();
                Check(actual == expected, $"signature {hook}.{arg.Name} {actual} vs {expected}");
            }
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }
        Console.WriteLine("Weather profiles: 5 preset resets, real field samples, dry transition, hurricane, fog, wave, front, quality and lightning hooks verified.");
        var rounds = plugin.GetType("DawnVisualPack.WeatherRounds", true);
        object Auto(uint seed, byte regime, bool moving = true, float epoch = 0f) =>
            Activator.CreateInstance(keyType, All, null, new object[] { seed, epoch, moving, regime, (byte)0,
                (byte)0, false, 0f, 0f, (byte)255, (byte)255, 1800f, 203f, 161501f, 11.475f, 0f, 0f, 0f, (byte)0 }, null);
        object At(object k, float t) => Activator.CreateInstance(rounds, All, null, new object[]{k,t}, null);
        int Read(object round, string member) => (int)rounds.GetField(member,All).GetValue(round);
        object Sky(object round) => rounds.GetMethod("Sky",All).Invoke(round, new object[]{0.05f,0.88f});
        var automatic = Auto(2560971151u, 1);
        var frozen = Auto(2560971151u, 1, false, 600f);
        Check(At(frozen,900f).Equals(At(automatic,600f)), "held weather");
        int now = 0;
        for (int table = 0; table < 2; table++)
        {
            var durations = new HashSet<int>();
            for (int i = 0; i < 181; i++)
            {
                object current = At(automatic,now);
                int end = Read(current,"End");
                Check(Read(current,"Start") == now && Read(current,"Index") == 181*table+i &&
                    end-now >= 120 && end-now <= 300 && durations.Add(end-now), "round boundaries");
                var before = At(automatic,end-0.1f);
                var after = At(automatic,end);
                Check(Read(before,"Index")+1 == Read(after,"Index") &&
                    Math.Abs(Value(before,"Global") - Value(after,"Global")) < 0.00001f, "continuous round switch");
                Check(Math.Abs(Value(before,"Global") - Value(current,"Global")) <= .30001f, "bounded target change");
                At(Auto(42u, 4),end);
                Check(current.Equals(At(automatic,now)), "late join after other mission");
                now = end;
            }
            Check(now == (table+1)*38010, "full table length");
        }
        void Prepare(object k, float t) => fieldType.GetMethod("Build",All).Invoke(field,
            new object[]{ k,t,81920f,81920f,12f,1f,true });
        var baseline = Activator.CreateInstance(Domain("NativeBaseline"), All, null, new object[] {
            3f,0f,4f,0.15f,0.05f,0.88f,0.5f,1f }, null);
        Prepare(automatic,45f);
        var server = Domain("NativeWeather").GetMethod("Server",All).Invoke(null,new[]{field,baseline});
        object[] sharedArgs = {field,baseline,null};
        Check(!(bool)Run("SharedTargets",sharedArgs) && server.Equals(sharedArgs[2]),"client delegates to host calculation");
        object Timed(float x, float z)
        {
            object[] args = {field,x,z,null};
            Check(!(bool)Run("TimedSample",args),"timed sample hook");
            var point = args[3];
            Run("AfterSample",args);
            Check(point.Equals(args[3]),"automatic weather untouched by manual scenarios");
            return point;
        }
        foreach (var manual in new[]{Run("CleanKey",eye,(byte)7),Spawn("SeaFog"),Spawn("FrontalPassage")})
        {
            Prepare(manual,235f);
            Check((bool)Run("TimedSample",field,0f,0f,null),"manual command priority");
            Check((bool)Run("SharedTargets",field,baseline,null),"manual native path");
        }
        int dry = 0, wet = 0, stormCount = 0;
        for (byte c = 0; c <= 6; c++)
        {
            var autoKey = Auto(2560971151u, c);
            Prepare(autoKey,45f);
            var first = Timed(0f,0f);
            var sky = Sky(At(autoKey,45f));
            float lo = 1, hi = 0;
            for (int z = -80000; z <= 80000; z += 8000)
            {
                object previous = null;
                for (int x = -80000; x <= 80000; x += 500)
                {
                    var p = Timed(x,z);
                    float s = Value(p,"ClassSampled"), rain = Value(p,"RainRate");
                    Check(s >= 0 && s <= 1, "normalized sampled conditions");
                    lo = Math.Min(lo,s); hi = Math.Max(hi,s);
                    if (rain == 0) dry++; else wet++;
                    if (Value(p,"LightningRate") > 0) stormCount++;
                    Check(rain >= 0 && rain <= 20 && (rain == 0 || Value(p,"SkyCover") > .84f) &&
                        (Value(p,"LightningRate") == 0 || rain > 9), "rain and storm thresholds");
                    Check(Value(first,"NativeDeck") == Value(p,"NativeDeck") &&
                        Value(first,"WindZ") == Value(p,"WindZ"),"shared cloud base and wind");
                    if (previous != null)
                        Check(Math.Abs(Value(p,"SkyCover") - Value(previous,"SkyCover")) < .025f &&
                            Math.Abs(rain - Value(previous,"RainRate")) < 1f, "regional seam");
                    previous = p;
                }
            }
            Check(hi-lo <= .40001f && hi-lo > .05f && first.Equals(Timed(0f,0f)) &&
                sky.Equals(Sky(At(autoKey,45f))), "stable return, global sky and local differences");
        }
        Check(dry > 0 && wet > 0 && stormCount > 0, "weather range");
        Console.WriteLine($"Weather rounds: 362 boundaries, pause, late join, manual commands, 500m transects, dry={dry}, wet={wet}, electric={stormCount} passed.");
    }

    static void CheckShafts(Assembly core, Assembly adapter, Type feature, Type parent)
    {
        var tune = adapter.GetType("DawnVisualPack.Unity6.ShaftLight", true).GetMethod("Tune", All);
        object At(float cover, float rain = 0, float fog = 0, bool native = true,
            float gain = 1, float reach = 0.78f, float soft = 0.5f, float mask = 1) =>
                tune.Invoke(null, new object[] {gain,reach,soft,mask,native,cover,rain,fog});
        float Read(object value, string name = "Strength") => (float)value.GetType().GetField(name).GetValue(value);
        var medium = At(0.51f);
        var low = At(1,1,1,false);
        Check(Math.Abs(Read(low) - 0.22f) < 1e-6f && Read(low,"Reach") == 0.78f &&
            Math.Abs(Read(low,"Glow") - 0.32f) < 1e-6f && Read(low,"Blur") == 0.25f &&
            Read(low,"Occlusion") == 1f, "legacy shaft tuning");
        Check(Read(medium) > Read(At(0)) && Read(medium) > Read(At(0.9f)) &&
            Read(medium) > Read(At(0.51f,1)) && Read(medium) > Read(At(0.51f,0,1)) &&
            Read(At(0.51f,gain:0)) == 0 && Read(At(0.51f,mask:0),"Occlusion") == 0 &&
            Read(At(0.51f,soft:0),"Blur") < Read(At(0.51f,soft:1),"Blur"), "shaft controls and weather");
        var pass = core.GetType("BoscaliSummer.Features.Weather.Visuals.SunShaftsPass",true);
        var calls = Decode(pass.GetMethod("Draw", All)).Select(i => (i.operand as MethodInfo)?.Name).ToArray();
        Check(calls.Count(x => x == "get_ShaftOcclusion") == 2 && calls.Count(x => x == "get_ShaftReach") == 2 &&
            calls.Contains("get_ShaftStrength") && calls.Contains("get_ShaftGlow") && calls.Contains("get_ShaftBlur") &&
            calls.Count(x => x == "Blit") == 4 && calls.Contains("GetProjectionMatrix"), "shaft mask, solar projection and blur");
        var graph = parent.GetMethod("RecordRenderGraph",All);
        var global = graph.GetParameters()[0].ParameterType.GetMethod("GetGlobal",All,null,new[]{typeof(int)},null);
        Check(global != null && global.ReturnType.Name == "TextureHandle" &&
            Decode(graph).Any(i => (i.operand as MethodInfo)?.Name == "Resolve"), "graph cloud texture lookup");
        var composite = feature.GetNestedType("CloudPass",All).GetMethod("RecordCompositePass",All);
        var instructions = Decode(composite);
        Check(instructions.Any(i => (i.operand as FieldInfo)?.Name == "CloudTexture") &&
            instructions.Any(i => (i.operand as MethodInfo)?.Name == "SetGlobalTextureAfterPass"), "native texture export");
        var maskType = adapter.GetType("DawnVisualPack.Unity6.NativeSunMask", true);
        foreach (var name in new[]{"FindLookup","Resolve","Draw"})
            RuntimeHelpers.PrepareMethod(maskType.GetMethod(name,All).MethodHandle);
        Console.WriteLine("Sun shafts: native graph export, mask binding, solar projection, sliders, weather and legacy defaults verified offline.");
    }

    static void CheckCloudViewport(Type bridge, Type feature)
    {
        var pass = feature.GetNestedType("CloudPass", All);
        var record = pass.GetMethod("RecordRenderGraph", All);
        var code = Decode(record);
        int count = code.Count;
        var patch = bridge.GetMethod("CloudTextures", All);
        List<CodeInstruction> Patch(List<CodeInstruction> il) =>
            ((IEnumerable<CodeInstruction>)patch.Invoke(null, new object[] { il })).ToList();
        var graph = Patch(Decode(record));
        var adjust = bridge.GetMethod("DepthSpacing", All);
        RuntimeHelpers.PrepareMethod(adjust.MethodHandle);
        int keep = graph.FindIndex(i => (i.operand as MethodInfo)?.Name == "KeepCloudTexture");
        Check(keep > 5 && graph[keep-1].opcode == OpCodes.Ldarg_2 && graph[keep-2].opcode == OpCodes.Dup &&
            (graph[keep-6].operand as MethodInfo)?.Name == "RecordRaymarchPass" &&
            graph.FindIndex(i => (i.operand as MethodInfo)?.Name == "RecordCompositePass") > keep,
            "main cloud handle between raymarch and composite");
        Check(graph.Count == count + 8 && graph.Count(i => Equals(i.operand, adjust)) == 2 &&
            adjust.IsStatic && adjust.ReturnType == typeof(int) && adjust.GetParameters()
                .Select(p => p.ParameterType).SequenceEqual(new[] { typeof(int),record.GetParameters()[1].ParameterType }),
            "two independent depth dimensions");
        for (int i = 0; i < graph.Count; i++)
            if (Equals(graph[i].operand, adjust))
                Check(graph[i-1].opcode == OpCodes.Ldarg_2 &&
                    (graph[i-2].operand as FieldInfo)?.Name == "cloudDepthPixelSize" &&
                    graph[i+1].opcode == OpCodes.Conv_R4, "depth hook stack");
        var stale = Decode(record);
        stale.RemoveAt(stale.FindIndex(i => (i.operand as FieldInfo)?.Name == "cloudDepthPixelSize"));
        var partial = Patch(stale);
        Check(!partial.Any(i => Equals(i.operand, adjust)) &&
            partial.Any(i => (i.operand as MethodInfo)?.Name == "CreateCloudTexture"), "depth-only fallback");
        stale = Decode(record);
        stale.First(i => Equals(i.operand, "_VolumetricCloudTexture")).operand = "_UnknownTexture";
        partial = Patch(stale);
        Check(partial.Count(i => Equals(i.operand, adjust)) == 2 &&
            !partial.Any(i => (i.operand as MethodInfo)?.Name == "CreateCloudTexture"), "color-only fallback");
        var changed = ((IEnumerable<CodeInstruction>)bridge.GetMethod("SizeCloudTexture", All)
            .Invoke(null, new object[] { code })).ToList();
        int call = changed.FindIndex(i => (i.operand as MethodInfo)?.Name == "CreateCloudTexture");
        Check(changed.Count == count + 1 && call > 0 && changed[call - 1].opcode == OpCodes.Ldarg_2 &&
            Equals(changed[call + 2].operand, "_VolumetricCloudTexture") &&
            changed.Count(i => Equals(i.operand, "_VC_CloudDepthTexture")) == 1, "only native cloud color resized");
        var replacement = (MethodInfo)changed[call].operand;
        var ctor = (ConstructorInfo)Decode(record)[call - 1].operand;
        Check(!record.IsStatic && replacement.IsStatic && replacement.ReturnType == typeof(void) &&
            replacement.GetParameters().Select(p => p.ParameterType).SequenceEqual(
                new[] { ctor.DeclaringType.MakeByRefType() }.Concat(ctor.GetParameters().Select(p => p.ParameterType))
                    .Concat(new[] { record.GetParameters()[1].ParameterType })), "cloud descriptor call stack");
        RuntimeHelpers.PrepareMethod(replacement.MethodHandle);
        Check(Decode(pass.GetMethod("GetViewports", All)).Any(i => (i.operand as MethodInfo)?.Name == "GetScaledSize"),
            "native cloud pass uses the scaled viewport");

        var type = bridge.GetNestedType("CloudExtent", All);
        object Fit(object prev, int w, int h, float scale) => type.GetMethod("ForView", All).Invoke(null,
            new object[] { prev, w, h, 2560, 1600, new UnityEngine.Vector2(scale, scale) });
        UnityEngine.Vector2Int Size(object extent, int w, int h) =>
            (UnityEngine.Vector2Int)((Delegate)type.GetField("resolve", All).GetValue(extent))
                .DynamicInvoke(new UnityEngine.Vector2Int(w, h));
        var quality = Fit(null, 1706, 1066, 0.5f);
        var half = new UnityEngine.Vector2Int(853, 533);
        Check(Size(quality, 2560, 1600) == half && Size(quality, 1706, 1066) == half &&
            ReferenceEquals(quality, Fit(quality, 1706, 1066, 0.5f)), "1.5x extent and delegate reuse");
        var performance = Fit(quality, 1280, 800, 0.5f);
        Check(Size(performance, 3840, 2160) == new UnityEngine.Vector2Int(640, 400) &&
            Size(quality, 3840, 2160) == half, "2x extent and retained allocation isolation");
        Check(Size(Fit(null, 1505, 941, 1f), 2560, 1600) == new UnityEngine.Vector2Int(1505, 941) &&
            Size(Fit(null, 1505, 941, 0.5f), 2560, 1600) == new UnityEngine.Vector2Int(752, 470) &&
            Fit(quality, 2560, 1600, 0.5f) == null && Fit(null, 0, 800, 1) == null &&
            Fit(null, 1706, 1066, float.NaN) == null, "cloud quality scale, rounding and native fallback");
        Console.WriteLine("Exhaust cloud viewport: actual IL, 1.5x/1.7x/2x scene sizes, pooled targets and native fallback verified.");
    }

    static void CheckCloudMotion(Assembly plugin)
    {
        var bridge = plugin.GetType("DawnVisualPack.NeuralBridge", true);
        var packet = bridge.GetNestedType("CloudPacket", All);
        Check(Marshal.SizeOf(packet) == 240 && (int)Marshal.OffsetOf(packet, "Depth") == 192 &&
            (int)Marshal.OffsetOf(packet, "Corrected") == 232, "cloud motion native layout");
        var scene = Decode(bridge.GetMethod("BuildScene", All));
        int prepare = scene.FindIndex(i => (i.operand as MethodInfo)?.Name == "PrepareMotion");
        Check(prepare > 0 && prepare < scene.FindIndex(i => (i.operand as MethodInfo)?.Name == "Pack"),
            "velocity must be prepared before the DLSS frame is packed");
        var layer = plugin.GetType("DawnVisualPack.CloudLayerMotion", true);
        object State(float x, float wind, int epoch = 7)
        {
            object value = Activator.CreateInstance(layer);
            layer.GetField("Epoch", All).SetValue(value, epoch);
            layer.GetField("Origin", All).SetValue(value, new UnityEngine.Vector3(x, 800, 0));
            layer.GetField("Drift", All).SetValue(value, new UnityEngine.Vector2(wind, -wind));
            layer.GetField("Thickness", All).SetValue(value, 900f);
            layer.GetField("Range", All).SetValue(value, 30000f);
            return value;
        }
        bool Continuous(object a, object b) => (bool)layer.GetMethod("Continuous", All).Invoke(a, new[] { b });
        var old = State(0, 0);
        var now = State(2, 3);
        var travel = (UnityEngine.Vector3)layer.GetMethod("Travel", All).Invoke(now,
            new object[] {old, new UnityEngine.Vector3(10, 2, 0)});
        Check(travel.x == 5 && travel.y == 2 && travel.z == 3 && Continuous(now, old) &&
            !Continuous(State(120,0), old) && !Continuous(State(0,90), old) && !Continuous(State(0,0,8), old),
            "cloud travel and history invalidation");
        var input = plugin.GetType("DawnVisualPack.CloudMotionInput", true);
        object Voxel(int epoch) => input.GetField("Layer", All).GetValue(
            input.GetMethod("FromVelocity", All).Invoke(null, new object[] {null, epoch}));
        Check(Continuous(Voxel(7), Voxel(7)) && !Continuous(Voxel(7), Voxel(8)) &&
            !Continuous(Voxel(7), now), "velocity provider source or epoch change");
        Console.WriteLine("Cloud motion: native layout, bridge order, advection, resets and direct provider verified.");
    }

    static void CheckNeuralGraph(Assembly plugin)
    {
        var bridge = plugin.GetType("DawnVisualPack.NeuralBridge", true);
        bridge.GetMethod("ValidatePipeline", All).Invoke(null, null);
        var targets = (MethodInfo[])bridge.GetMethod("PipelineTargets", All).Invoke(null, null);
        Check(targets.Length == 4 && targets.Distinct().Count() == 4, "URP targets");
        var names = new[] { "ScaleStack", "PrepareCamera", "Jitter", "Enqueue" };
        for (int t = 0; t < targets.Length; t++)
        {
            var method = bridge.GetMethod(names[t], All);
            foreach (var arg in method.GetParameters())
            {
                var expected = arg.Name switch {
                    "__instance" => targets[t].DeclaringType, "__result" => targets[t].ReturnType,
                    _ => targets[t].GetParameters()[int.Parse(arg.Name.Substring(2))].ParameterType
                };
                Check((arg.ParameterType.GetElementType() ?? arg.ParameterType) ==
                    (expected.GetElementType() ?? expected), "patch signature " + names[t]);
            }
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }
        foreach (var key in new[] { "GraphPass", "CockpitPass" })
        {
            var pass = bridge.GetNestedType(key, All);
            var graph = pass.GetMethod("RecordRenderGraph", All);
            Check(graph.GetBaseDefinition().DeclaringType == pass.BaseType, key + " override");
            RuntimeHelpers.PrepareMethod(graph.MethodHandle);
            foreach (var method in pass.GetNestedTypes(All).SelectMany(c => c.GetMethods(All | BindingFlags.DeclaredOnly))
                .Where(m => m.Name.Contains("RecordRenderGraph"))) RuntimeHelpers.PrepareMethod(method.MethodHandle);
        }
        foreach (string name in new[] { "Initialize", "Update", "Targets", "BuildScene", "InstallPipeline" })
            RuntimeHelpers.PrepareMethod(bridge.GetMethod(name, All).MethodHandle);
        RuntimeHelpers.PrepareMethod(bridge.GetNestedType("GraphPass", All).GetMethod("RecordCommands", All).MethodHandle);
        var renderer = targets[0].DeclaringType.Assembly.GetType("UnityEngine.Rendering.Universal.UniversalRenderer", true);
        var after = Decode(renderer.GetMethod("OnAfterRendering", All));
        int post = after.FindIndex(i => (i.operand as MethodInfo)?.Name == "RenderPostProcessingRenderGraph");
        int custom = after.FindIndex(post + 1, i => (i.operand as MethodInfo)?.Name == "RecordCustomRenderGraphPasses");
        int display = after.FindIndex(custom + 1, i => (i.operand as MethodInfo)?.DeclaringType?.Name == "FinalBlitPass");
        Check(post > 0 && custom > post && display > custom && after.GetRange(custom,display-custom)
            .Exists(i => (i.operand as MethodInfo)?.Name == "get_cameraColor"), "display order");
        var stack = Decode(targets[1]);
        Check(stack.FindIndex(i => Equals(i.operand,targets[0])) >= 0 &&
            stack.FindIndex(i => Equals(i.operand,targets[0])) < stack.FindIndex(i => (i.operand as MethodInfo)?.Name == "InitializeScaledDimensions"),
            "stack sizing order");
        Console.WriteLine("Unity 6 neural: four URP patch signatures, two graph passes, sizing, post-process and final blit order verified.");
    }

    static void CheckWeaponStyle(Assembly hangar)
    {
        var picker = hangar.GetType("UIPlus.Hangar.WeaponPicker", true);
        var scrollbar = hangar.GetType("UIPlus.Hangar.PickerChrome", true).GetMethod("Scrollbar", All);
        var bar = Decode(scrollbar);
        var x = bar.Where(i => i.operand is float f && f < 0).Select(i => (float)i.operand).ToArray();
        Check(x.Length == 2 && x[1] - x[0] == 8 && x[0] + x[1] == -20 && x[0] > -18 &&
            bar.Count(i => (i.operand as MethodInfo)?.Name == "set_raycastTarget") == 2,
            "scrollbar width, center and hit targets");
        foreach (var method in new[] { "BuildPanel", "BuildDetailPane" })
        {
            var code = Decode(picker.GetMethod(method, All));
            Check(code.Any(i => Equals(i.operand, scrollbar)) && code.Any(i => Equals(i.operand, 18f)),
                "weapon scroll gutter in " + method);
            if (method == "BuildPanel")
                Check(code.Count(i => Equals(i.operand, .18f)) == 3 && code.Any(i => Equals(i.operand, .22f)),
                    "gray panel and selected row");
        }
        var build = Decode(picker.GetMethod("Build", All));
        int accent = build.FindIndex(i => i.opcode == OpCodes.Stfld && (i.operand as FieldInfo)?.Name == "_accent");
        Check(accent >= 4 && Equals(build[accent-4].operand, .76f) && build[accent-3].opcode == OpCodes.Dup &&
              build[accent-2].opcode == OpCodes.Dup && build[accent-1].opcode == OpCodes.Newobj,
              "weapon accent is silver");
        foreach (var name in new[] {"Build", "BuildPanel", "IconTint"})
            RuntimeHelpers.PrepareMethod(picker.GetMethod(name, All).MethodHandle);
        Console.WriteLine("Weapon picker: gray panel, silver accent and 8-unit scrollbar in both list and detail views verified.");
    }

    static void CheckMountPreview(Assembly plugin, Assembly hangar, Assembly game)
    {
        var policy = plugin.GetType("DawnVisualPack.HangarMountPreview", true);
        var markers = hangar.GetType("UIPlus.Hangar.PylonMarkers", true);
        var picker = hangar.GetType("UIPlus.Hangar.WeaponPicker", true);
        var dispatch = policy.GetMethod("Dispatch", All);
        var same = policy.GetMethod("SamePreview", All);
        var send = hangar.GetType("UIPlus.Hangar.HangarList", true).GetField("DispatchMountPreview", All);
        var compare = markers.GetField("SamePreview", All);
        Delegate.CreateDelegate(send.FieldType, dispatch);
        Delegate.CreateDelegate(compare.FieldType, same);
        var notify = picker.GetMethod("NotifyHover", All);
        RuntimeHelpers.PrepareMethod(notify.MethodHandle);
        RuntimeHelpers.PrepareMethod(policy.GetMethod("ForDetails", All).MethodHandle);
        Check(Decode(notify).Any(i => Equals(i.operand, send)), "isolated weapon hover event");
        var draw = Decode(markers.GetMethod("Draw", All));
        Check(draw.Any(i => Equals(i.operand, compare)) && draw.Count(i => Equals(i.operand, notify)) == 2,
            "both marker hover paths");
        foreach (var method in new[] { "ShowCursor", "Close" })
            Check(Decode(picker.GetMethod(method, All)).Any(i => Equals(i.operand, notify)), "preview in " + method);

        // Exercise the actual per-slot cache with inert object identities. No Unity scene or native calls.
        var slot = markers.GetNestedType("Slot", All);
        var mount = slot.GetField("Mount", All);
        var weapon = RuntimeHelpers.GetUninitializedObject(game.GetType("WeaponMount", true));
        bool Same(object a, object b) => (bool)same.Invoke(null, new[] { a, b });
        var slots = Enumerable.Range(0, 8).Select(_ => RuntimeHelpers.GetUninitializedObject(slot)).ToArray();
        foreach (var s in slots)
        {
            mount.SetValue(s, weapon);
            Check(!Same(null, s) && Same(s, s), "loaded slot hover");
            mount.SetValue(s, null);
            Check(!Same(s, s) && Same(s, s), "clear without moving the pointer");
        }
        var state = hangar.GetType("UIPlus.Hangar.PylonLayout", true).GetMethod("State", All);
        Check(state.Invoke(null, new object[] { false, false }).ToString() == "Empty", "empty pylon state");
        Check(!Same(slots[0], slots[1]) && !Same(slots[1], null) && Same(null, null), "empty hover and exit");
        mount.SetValue(slots[2], weapon);
        Check(!Same(slots[2], slots[2]) && Same(slots[2], slots[2]), "refill without aircraft switch");

        // The stock info panel can fail even while the marker UI remains usable.
        int calls = 0;
        Action<object> listener = value =>
        {
            Check(value == null, "empty selection delivered");
            if (++calls == 1) throw new NullReferenceException("synthetic detail panel failure");
        };
        dispatch.Invoke(null, new object[] { listener, null });
        dispatch.Invoke(null, new object[] { listener, null });
        Check(calls == 2, "listener survived a failed preview and accepted the next empty slot");
        Console.WriteLine("Hangar preview: empty all slots, rearm, stationary pointer, hover event isolation and picker paths passed.");
    }

    static void CheckCones(Assembly plugin, Assembly core, Assembly game)
    {
        var type = plugin.GetType("DawnVisualPack.VapourCones", true);
        var driver = core.GetType("BoscaliSummer.Features.Immersion.Visuals.Vapour", true);
        Check(driver.GetNestedType("Craft", All).IsNestedAssembly &&
            driver.GetField("crafts", All).IsAssembly, "access to embedded cone instances");
        var emitter = game.GetType("VaporEmitter", true);
        Check(emitter.GetField("transonic", All).FieldType == typeof(bool) &&
            emitter.GetField("contrail", All).FieldType == typeof(bool), "native cone flags");
        foreach (var name in new[] { "Initialize", "Style", "Tick", "Reset", "Scan", "HideNative", "UpdateLook", "UpdateMask" })
            RuntimeHelpers.PrepareMethod(type.GetMethod(name, All).MethodHandle);
        bool Stock(string name, bool sonic, bool trail) => (bool)type.GetMethod("IsStockCone", All)
            .Invoke(null, new object[] { name, sonic, trail });
        Check(Stock("vaporCone", true, false) && !Stock("vaporCone", true, true) &&
            !Stock("vaporCone", false, false) && !Stock("wingVapor_R", true, false) &&
            !Stock("wingtipvortex_L", true, false), "stock cone isolation");
        foreach (var name in new[] { "HideNative", "Reset" })
        {
            var il = Decode(type.GetMethod(name, All));
            int i = il.FindIndex(x => (x.operand as MethodInfo)?.Name == "set_forceRenderingOff");
            Check(i > 0 && il[i-1].opcode == (name == "Reset" ? OpCodes.Ldc_I4_0 : OpCodes.Ldc_I4_1),
                "native cone renderer visibility " + name);
        }
        float Sample(string name, float x, float y) => (float)type.GetMethod(name, All).Invoke(null, new object[] { x, y });
        float Day(float brightness) => Sample("WhiteLevel", 1f, brightness);
        float dusk = Sample("WhiteLevel", 0.25f, 1.2f);
        Check(dusk > 0.25f && dusk < Day(1.2f) && Day(1.2f) > 1f && Day(0.5f) < Day(2f), "cone brightness");
        float Mask(float r, float s) => Sample("Falloff", r, s);
        Check(Mask(0.75f, 1f) > Mask(0.75f, 0f), "soft edge extension");
        foreach (float s in new[] { 0f, 0.65f, 1f })
        {
            Check(Mask(0f, s) > 0f && Mask(1f, s) == 0f, "cone mask endpoints");
            for (int i = 1; i <= 64; i++)
                Check(Mask(i / 64f, s) <= Mask((i-1) / 64f, s), "cone mask smooth decay");
        }
        Console.WriteLine("Vapour cones: native filter, hide/restore calls, daylight and softness curves verified.");
    }

    static void CheckVortices(Assembly plugin, Assembly core, Assembly game)
    {
        var vapour = core.GetType("BoscaliSummer.Features.Immersion.Visuals.Vapour", true);
        var make = Decode(vapour.GetMethod("Make", All));
        Check(make.Any(i => (i.operand as FieldInfo)?.Name == "Cone") &&
            !make.Any(i => (i.operand as MethodInfo)?.Name is "Tip" or "FindTips"), "cone without legacy ribbons");
        Check(Equals(vapour.GetMethod("TipStrength", All).Invoke(null, new object[]{10f}), 0f), "no high-G ribbons");
        var emitter = game.GetType("VaporEmitter", true);
        Check(game.GetType("VaporEffect", true).GetField("emitters", All).FieldType == emitter.MakeArrayType() &&
            emitter.GetField("currentOpacity", All).FieldType == typeof(float), "native wingtip inputs");
        var type = plugin.GetType("DawnVisualPack.WingtipVortices", true);
        var pair = type.GetNestedType("Pair", All);
        var sample = type.GetNestedType("Sample", All);
        var vec = sample.GetField("L").FieldType;
        object Point(float x, float z) => Activator.CreateInstance(vec, x, 0f, z);
        var trail = Activator.CreateInstance(pair);
        int Count() => (int)pair.GetField("Count").GetValue(trail);
        void Record(float t, float z, float strength = 1f)
        {
            object s = Activator.CreateInstance(sample);
            sample.GetField("L").SetValue(s, Point(-6f,z));
            sample.GetField("R").SetValue(s, Point(6f,z));
            sample.GetField("Time").SetValue(s,t);
            sample.GetField("Left").SetValue(s,strength);
            sample.GetField("Right").SetValue(s,strength);
            pair.GetMethod("Record").Invoke(trail, new[]{s, 3f, 200f});
        }
        for (int i = 0; i <= 1440; ++i) Record(i / 144f, 200f * i / 144f);
        int count = Count();
        Check(count > 120 && count <= 200, "bounded trail history");
        Record(10f, 2000f);
        Check(count == Count(), "paused wingtip");
        var renderer = Activator.CreateInstance(type, All, null, new object[]{null,null}, null);
        type.GetMethod("PrepareCircle", All).Invoke(renderer,null);
        var build = type.GetMethod("Build",All);
        object color = Activator.CreateInstance(build.GetParameters().Last().ParameterType);
        foreach (bool left in new[]{true,false})
            build.Invoke(renderer, new[]{trail,left,10f,Point(20f,2000f),1f,3f,1f,color});
        var vertices = (System.Collections.IList)type.GetField("_verts",All).GetValue(renderer);
        var indices = (List<int>)type.GetField("_indices",All).GetValue(renderer);
        int half = vertices.Count / 2;
        Check(half == 30 * count && indices.Count == 360 * (count-1) &&
            indices.All(i => i >= 0 && i < vertices.Count) &&
            indices.Take(indices.Count/2).All(i => i < half) && indices.Skip(indices.Count/2).All(i => i >= half),
            "two disjoint circular trails");
        Record(10.01f, 4000f);
        Check(Count() == 1, "teleport reset");
        Record(10.02f, 4002f);
        Record(10.5f, 4098f);
        Check(Count() == 1, "time gap reset");
        for (int i = 1; i <= 100; ++i) Record(10.5f+i/30f, 4098f+200f*i/30f,0f);
        Check(Count() == 0, "trail expiration");
        Console.WriteLine("Wingtip: legacy ribbons absent, cone retained, native inputs, disjoint meshes, pause, teleport and expiry passed.");
    }

    internal static void CheckFolds(Assembly plugin, Assembly cm, Dictionary<string, string> categories)
    {
        var folds = plugin.GetType("DawnVisualPack.SettingsFolds", true);
        var draw = cm.GetType("ConfigurationManager.ConfigurationManager", true).GetMethod("DrawSinglePlugin", All);
        var original = Decode(draw, true);
        List<CodeInstruction> Patch(List<CodeInstruction> code) =>
            ((IEnumerable<CodeInstruction>)folds.GetMethod("InsertFolds", All).Invoke(null, new object[] { code, draw })).ToList();
        var patched = Patch(original);
        int call = patched.FindIndex(i => i.operand is MethodInfo m && m.DeclaringType == folds && m.Name == "Draw");
        Check(call >= 0 && patched[call + 1].opcode == OpCodes.Switch, "CM category hook");
        var targets = (Label[])patched[call + 1].operand;
        int show = patched.FindIndex(i => i.labels.Contains(targets[0]));
        int skip = patched.FindIndex(i => i.labels.Contains(targets[1]));
        Check(show > call && skip > show && (patched[show + 1].operand as FieldInfo)?.Name == "Settings" &&
            (patched[skip + 1].operand as MethodInfo)?.Name == "MoveNext" && patched[skip - 1].opcode == OpCodes.Endfinally,
            "open and closed paths must avoid entering the middle of a protected region");
        var unknown = original.Where(i => (i.operand as MethodInfo)?.Name != "DrawCategoryHeader").ToList();
        Check(Patch(unknown).SequenceEqual(unknown), "unrecognized menu layout must pass through");

        var info = plugin.GetType("DawnVisualPack.VisualPackPlugin").GetCustomAttribute<BepInEx.BepInPlugin>();
        var other = new BepInEx.BepInPlugin("test.other", "Test", "1.0.0");
        int Route(string category, string search = "", bool foreign = false) =>
            (int)folds.GetMethod("Route", All).Invoke(null, new object[] { foreign ? other : info, search, category });
        void Click(string category)
        {
            var args = new object[] { category, 123 };
            folds.GetMethod("Toggle", All).Invoke(null, args);
            Check((int)args[1] == 0, "cached plugin height must reset");
        }
        var groups = categories.Values.Distinct().ToArray();
        Check(groups.Length == 11 && groups[0] == "常规" && categories["General/Enabled"] == "常规" &&
            categories["General/Tools"] == "常规" && categories["General/Presets"] == "常规" &&
            categories["General/Language"] == "常规" && categories.Values.Count(c => Route(c) == 0) == 4 &&
            groups.Skip(1).All(c => Route(c) == 1), "pinned language, master and tools");
        foreach (var group in groups.Skip(1))
        {
            Check(Route(group, "云") == -1 && Route(group, "", true) == -1 && Route(group) == 1, "CM filter bypass");
            Click(group);
            Check(Route(group) == 0 && Route(group, "云") == -1 && Route(group) == 0, "fold survives search");
        }
        Check(groups.All(c => Route(c) == 0), "multiple groups may stay open");
        foreach (var group in groups.Skip(1)) Click(group);
        Check(groups.Skip(1).All(c => Route(c) == 1), "close all groups");
        Console.WriteLine("F1: real CM category loop, pinned master and tools, 10 independent folds, search, foreign plugins and fallback passed.");
    }

    static List<CodeInstruction> Decode(MethodInfo method, bool resolveBranches = false)
    {
        var ops = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(x => (OpCode)x.GetValue(null)).ToDictionary(o => unchecked((ushort)o.Value));
        var bytes = method.GetMethodBody().GetILAsByteArray();
        var result = new List<CodeInstruction>();
        var offsets = new Dictionary<int, int>();
        var labels = new Dictionary<int, Label>();
        var il = resolveBranches ? new DynamicMethod("Labels", typeof(void), Type.EmptyTypes).GetILGenerator() : null;
        for (int p = 0; p < bytes.Length;)
        {
            if (resolveBranches) offsets.Add(p, result.Count);
            ushort id = bytes[p++];
            if (id == 0xfe) id = (ushort)(0xfe00 | bytes[p++]);
            var op = ops[id];
            object operand = null;
            if (op.OperandType == OperandType.InlineMethod || op.OperandType == OperandType.InlineField)
                operand = method.Module.ResolveMember(BitConverter.ToInt32(bytes,p));
            else if (op.OperandType == OperandType.InlineType)
                operand = method.Module.ResolveType(BitConverter.ToInt32(bytes,p));
            else if (op.OperandType == OperandType.InlineString)
                operand = method.Module.ResolveString(BitConverter.ToInt32(bytes,p));
            else if (resolveBranches && op.OperandType is OperandType.InlineBrTarget or OperandType.ShortInlineBrTarget)
            {
                int target = op.OperandType == OperandType.InlineBrTarget ?
                    p + 4 + BitConverter.ToInt32(bytes, p) : p + 1 + unchecked((sbyte)bytes[p]);
                if (!labels.ContainsKey(target)) labels.Add(target, il.DefineLabel());
                operand = labels[target];
            }
            else if (op.OperandType == OperandType.ShortInlineR) operand = BitConverter.ToSingle(bytes,p);
            else if (resolveBranches && op.OperandType == OperandType.ShortInlineVar) operand = bytes[p];
            result.Add(new CodeInstruction(op,operand));
            p += op.OperandType switch {
                OperandType.InlineNone => 0, OperandType.ShortInlineVar or OperandType.ShortInlineI or OperandType.ShortInlineBrTarget => 1,
                OperandType.InlineVar => 2, OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(bytes,p), _ => 4
            };
        }
        foreach (var pair in labels) result[offsets[pair.Key]].labels.Add(pair.Value);
        return result;
    }
}
