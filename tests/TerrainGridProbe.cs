using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;

// CPU mesh generation only. No Unity scene, GPU submission, or input is simulated.
static class TerrainGridProbe
{
    const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;
    const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;
    const string Domain = "BoscaliSummer.Features.Command.Domain.";

    internal static void Run(Assembly plugin, Assembly core)
    {
        var geometry = plugin.GetType("DawnVisualPack.TerrainGridGeometry", true);
        var sightType = plugin.GetType("DawnVisualPack.TerrainGridSight", true);
        var scan = sightType.GetMethod("Scan", Instance);
        var look = sightType.GetMethod("Coverage", Instance);
        var samplesType = plugin.GetType("DawnVisualPack.TerrainGridSamples", true);
        var halfCells = geometry.GetMethod("HalfCells", Static);
        var grid = New(geometry, halfCells.Invoke(null, new object[] { 20000f }));
        var read = geometry.GetMethod("ReadHeightField", Static);
        var sample = geometry.GetMethod("Sample", Instance);
        var paint = geometry.GetMethod("Paint", Instance);
        var vertices = (Array)geometry.GetField("Vertices", Instance).GetValue(grid);
        var indices = (uint[])geometry.GetField("Indices", Instance).GetValue(grid);
        var vertexType = vertices.GetType().GetElementType();
        if (vertices.Length <= ushort.MaxValue ||
            (int)geometry.GetField("CellMetres", Static).GetRawConstantValue() != 240)
            throw new InvalidOperationException("Terrain grid vertex or index counts changed.");

        var tryColour = geometry.GetMethod("TryColour", Static);
        object[] colourInput = { "#26B5ED", null };
        if (!(bool)tryColour.Invoke(null, colourInput) ||
            (byte)colourInput[1].GetType().GetField("r").GetValue(colourInput[1]) != 0x26 ||
            (byte)colourInput[1].GetType().GetField("g").GetValue(colourInput[1]) != 0xB5 ||
            (byte)colourInput[1].GetType().GetField("b").GetValue(colourInput[1]) != 0xED ||
            (bool)tryColour.Invoke(null, new object[] { "#26B5", null }))
            throw new InvalidOperationException("Terrain grid colour parsing failed.");

        var plane = new Vector3(110f, 600f, -95f);
        var eye = new Vector3(115f, 604f, -103f);
        int half = (int)halfCells.Invoke(null, new object[] { 8000f });
        int side = 2 * half + 1;
        int ribbonNode = (side * half + half + 3) * 4;
        CheckShortcut(plugin);
        CheckRidge(core, sightType, scan, look);
        CheckSchedule(plugin);
        CheckLiveGrid(plugin, plane, eye);

        foreach (string map in new[] { "terrain2_map", "terrain_naval_map" })
        {
            object field;
            using (var stream = core.GetManifestResourceStream("BoscaliSummer.Command." + map + ".bmap.deflate"))
            {
                if (stream == null) throw new InvalidOperationException("Missing baked terrain: " + map);
                using var decoder = new System.IO.Compression.DeflateStream(stream, System.IO.Compression.CompressionMode.Decompress, true);
                var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(decoder));
                var expected = map == "terrain2_map" ? "9B652BD4458211F2C28CF0D24345A44C170949693F22A0787A05F932C541B104"
                    : "545B21A2CBBB8F34ED3726C7F78BA4EE523EE7F4D8EBAECB7F03406E34A2C020";
                if (hash != expected) throw new InvalidOperationException("Decoded heightfield differs from original: " + map);
                float width = map == "terrain2_map" ? 81920f : 163840f, height = 81920f;
                stream.Position = 0;
                field = read.Invoke(null, new[] { stream, Activator.CreateInstance(read.GetParameters()[1].ParameterType, width, height) });
                Console.WriteLine($"Terrain data: {map}, {width:F0} x {height:F0} m");
            }

            var samples = New(samplesType, field);
            object[] sampleArgs = { samples, 0, 0, half };
            var sight = Activator.CreateInstance(sightType, true);
            object[] paintArgs = { 0, 0, plane, eye, colourInput[1], 0.55f, 0f, 0.001f, 8000f, 0f, sight };
            sample.Invoke(grid, sampleArgs);
            int sampled = CountSamples();
            sampleArgs[1] = 1;
            sample.Invoke(grid, sampleArgs);
            sampleArgs[1] = 0;
            sample.Invoke(grid, sampleArgs);
            if (sampled != side * side || CountSamples() != sampled + side)
                throw new InvalidOperationException("Moving or returning one grid cell resampled the overlapping terrain.");
            Console.WriteLine($"  Height cache: retained {sampled - side} points, sampled {side} on a one-cell move, reused all on return.");
            int coreOnly = (int)paint.Invoke(grid, paintArgs);
            float narrow = RibbonDistance(vertices, ribbonNode + 1, 1);
            var alpha = vertexType.GetField("A");
            byte oldAlpha = (byte)alpha.GetValue(vertices.GetValue(ribbonNode + 1));
            paintArgs[5] = 3f;
            int strongCore = (int)paint.Invoke(grid, paintArgs);
            paintArgs[9] = 0.25f;
            int withGlow = (int)paint.Invoke(grid, paintArgs);
            if (coreOnly <= 0 || withGlow != strongCore * 3 || indices.Take(withGlow).Max() >= vertices.Length ||
                (byte)alpha.GetValue(vertices.GetValue(ribbonNode + 1)) <= oldAlpha ||
                (byte)alpha.GetValue(vertices.GetValue(ribbonNode)) != 0 ||
                RibbonDistance(vertices, ribbonNode, 3) <= narrow)
                throw new InvalidOperationException("Terrain grid glow or increased strength failed.");
            paintArgs[9] = 0f;
            paintArgs[5] = 0.55f;
            paintArgs[7] = 0.004f;
            paint.Invoke(grid, paintArgs);
            float wide = RibbonDistance(vertices, ribbonNode + 1, 1);
            if (!(narrow > 0f) || Math.Abs(wide / narrow - 4f) > 0.03f)
                throw new InvalidOperationException("Terrain grid line width failed.");
            paintArgs[5] = 0f;
            if ((int)paint.Invoke(grid, paintArgs) != 0)
                throw new InvalidOperationException("Terrain grid zero opacity failed.");

            paintArgs[5] = 0.55f;
            paintArgs[7] = 0.001f;
            paintArgs[9] = 0.25f;
            object[] scanArgs = { field, eye, plane, 8000f, true };
            scan.Invoke(sight, scanArgs);
            int visible = (int)paint.Invoke(grid, paintArgs);
            if (visible <= 0 || indices.Take(visible).Count(index => index < side * side * 8) > withGlow * 1.05f)
                throw new InvalidOperationException("Terrain grid visibility clipping failed.");
            CheckCylinder(vertices, indices, visible, half, plane, 8000f);
            Report(8000f, visible);

            sampleArgs[3] = halfCells.Invoke(null, new object[] { 20000f });
            scanArgs[3] = 20000f;
            paintArgs[8] = 20000f;
            sample.Invoke(grid, sampleArgs);
            scan.Invoke(sight, scanArgs);
            int far = (int)paint.Invoke(grid, paintArgs);
            float furthest = CheckCylinder(vertices, indices, far, (int)sampleArgs[3], plane, 20000f);
            if (far <= visible || furthest < 17750f || indices.Take(far).Max() <= ushort.MaxValue)
                throw new InvalidOperationException("The 20 km range did not use distant grid lines and 32-bit indices.");
            Report(20000f, far);
            CheckWorker(plugin, field, eye, plane, colourInput[1]);
            int CountSamples() => (int)samplesType.GetProperty("SampledCount", Instance).GetValue(samples);

            void Report(float radius, int count)
            {
                double repaint = Time(() => { scan.Invoke(sight, scanArgs); paint.Invoke(grid, paintArgs); });
                Console.WriteLine($"  {radius / 1000:F0} km cylinder: {count / 3} triangles. CPU ms/update for sight and paint: {repaint:F3}");
            }
        }

        Console.WriteLine("Terrain grid verified: 240 m spacing, 8/20 km aircraft-centred cylinder, ridge outline and occlusion, adjustable thickness and glow.");
    }

    static float RibbonDistance(Array vertices, int index, int offset)
    {
        var type = vertices.GetType().GetElementType();
        object a = vertices.GetValue(index), b = vertices.GetValue(index + offset);
        float dx = (float)type.GetField("X").GetValue(a) - (float)type.GetField("X").GetValue(b);
        float dy = (float)type.GetField("Y").GetValue(a) - (float)type.GetField("Y").GetValue(b);
        float dz = (float)type.GetField("Z").GetValue(a) - (float)type.GetField("Z").GetValue(b);
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    static float CheckCylinder(Array vertices, uint[] indices, int count, int half, Vector3 plane, float radius)
    {
        int side = 2 * half + 1;
        int nodes = side * side;
        int ridgeStart = nodes * 8;
        float furthest2 = 0f;
        var vertexType = vertices.GetType().GetElementType();
        var xField = vertexType.GetField("X");
        var zField = vertexType.GetField("Z");
        for (int i = 0; i < count; i++)
        {
            uint index = indices[i];
            float x, z;
            if (index < ridgeStart)
            {
                int node = (int)(index / 4) % nodes;
                x = (node % side - half) * 240 - plane.x;
                z = (node / side - half) * 240 - plane.z;
            }
            else
            {
                int first = (int)(index / 4) * 4;
                var a = vertices.GetValue(first + 1);
                var b = vertices.GetValue(first + 2);
                x = ((float)xField.GetValue(a) + (float)xField.GetValue(b)) * 0.5f - plane.x;
                z = ((float)zField.GetValue(a) + (float)zField.GetValue(b)) * 0.5f - plane.z;
            }
            float distance2 = x * x + z * z;
            if (distance2 > radius * radius + 5f)
                throw new InvalidOperationException("A triangle used a terrain node outside the aircraft-centred cylinder.");
            furthest2 = Math.Max(furthest2, distance2);
        }
        return MathF.Sqrt(furthest2);
    }

    static void CheckRidge(Assembly core, Type sightType, MethodInfo scan, MethodInfo look)
    {
        const int side = 41;
        var heights = new float[side * side];
        var land = new bool[heights.Length];
        for (int i = 0; i < heights.Length; i++)
        {
            int x = i % side - side / 2;
            heights[i] = x >= 5 && x <= 7 ? 220f : 40f;
            land[i] = true;
        }
        var fieldType = core.GetType(Domain + "TerrainHeightField", true);
        var field = fieldType.GetConstructors(Instance).Single().Invoke(new object[] { heights, land, side, 100f, 0f, 100f });
        var sight = Activator.CreateInstance(sightType, true);
        var eye = new Vector3(0f, 100f, 0f);
        var plane = new Vector3(100f, 3000f, 60f);
        scan.Invoke(sight, new object[] { field, eye, plane, 1800f, true });
        float Coverage(float x, float y) => (float)look.Invoke(sight, new object[] { x, y - 100f, 0f });
        if (Coverage(300f, 40f) < 0.9f || Coverage(1000f, 40f) != 0f || Coverage(1200f, 420f) < 0.9f)
            throw new InvalidOperationException("Ridge occlusion did not distinguish near slope, back slope, and higher ground.");
        float[] weights = Enumerable.Range(300, 90).Select(y => Coverage(1000f, y)).ToArray();
        if (weights.Count(value => value > 0f && value < 1f) < 4 ||
            !weights.SequenceEqual(weights.OrderBy(value => value)))
            throw new InvalidOperationException("The occlusion boundary did not fade smoothly.");
        var ridge = sightType.GetMethod("TryRidge", Instance);
        object[] output = { 0, null };
        if (!(bool)ridge.Invoke(sight, output) || output[1] is not Vector3 point ||
            point.x < 500f || point.x > 700f || Math.Abs(point.y - 120f) > 0.1f)
            throw new InvalidOperationException("The contour is not on the visible summit.");
        scan.Invoke(sight, new object[] { field, eye, plane, 1800f, false });
        if ((bool)ridge.Invoke(sight, output) || Coverage(1000f, 40f) != 0f)
            throw new InvalidOperationException("Disabling ridge drawing must keep back-slope occlusion.");
        scan.Invoke(sight, new object[] { field, eye, new Vector3(-600f, 0f, 0f), 800f, true });
        if ((bool)ridge.Invoke(sight, output)) throw new InvalidOperationException("The cylinder included a ridge beyond its range.");
        Console.WriteLine("Synthetic ridge: gradual occlusion boundary, back slope hidden with outline on/off, crest clipped by horizontal range.");
    }

    static void CheckLiveGrid(Assembly plugin, Vector3 plane, Vector3 eye)
    {
        var live = plugin.GetType("DawnVisualPack.LiveTerrainGrid", true);
        int probes = 0;
        Func<float,float,float> sample = (x,z) => { probes++; return z < 0f ? 0 : 600f + x * 0.02f; };
        var cache = Activator.CreateInstance(live, Instance, null, new object[] {
            new Vector2(163840f, 163840f), sample }, null);
        var fill = live.GetMethod("Fill", Instance);
        void Complete(float x, float range)
        {
            for (int n = 0; n < 400; n++)
            {
                int before = probes;
                bool ready = (bool)fill.Invoke(cache, new object[] { x, 0f, range, 128, long.MaxValue });
                if (probes - before > 128) throw new Exception("Exceeded terrain budget");
                if (ready) return;
            }
            throw new Exception("Terrain sampling did not converge");
        }
        Complete(0, 3000f);
        Complete(0, 8000f);
        int count = probes;
        Complete(0, 8000f);
        if (count == 0 || count != probes) throw new Exception("Unstable terrain cache");
        Complete(240, 8000f);
        if (probes - count != 75) throw new Exception("Expected a single new terrain column");
        Complete(0, 20000f);
        var field = live.GetField("Field", Instance).GetValue(cache);
        var get = field.GetType().GetMethod("Sample", Instance | BindingFlags.Public);
        if (Math.Abs((float)get.Invoke(field,new object[]{240f, 240f}) - 604.8f) > 0.01f ||
            (float)get.Invoke(field,new object[]{0f,-480f}) != 0f) throw new Exception("Offset map origin or sea");
        CheckWorker(plugin, field, eye, plane, new Color32(38,181,237,255));
        Console.WriteLine($"Terrain: Inverno-size synthetic map, {count} samples at 8km, stationary +0, 240m east +75, worker ready.");
    }

    static void CheckSchedule(Assembly plugin)
    {
        var view = plugin.GetType("DawnVisualPack.TerrainGridView", true);
        var advance = view.GetMethod("ShouldRefresh", Instance);
        object last = MakeView(view, new Vector3(0, 600f, 0), new Vector3(0, 610f, 0), default, 12000f);
        if ((bool)advance.Invoke(last, new[] { last, (object)30f }))
            throw new InvalidOperationException("An unchanged view is still triggering a rebuild.");
        const float speed = 1331f / 3.6f;
        int updates = 0;
        float lastTime = 0f;
        for (int frame = 1; frame <= 600; frame++)
        {
            float now = frame / 60f;
            object current = MakeView(view, new Vector3(speed * now, 600f, 0f), new Vector3(speed * now, 610f, 0f), default, 12000f);
            if (!(bool)advance.Invoke(current, new[] { last, (object)(now - lastTime) })) continue;
            last = current;
            lastTime = now;
            updates++;
        }
        if (updates < 12 || updates > 14) throw new InvalidOperationException("Flight update cadence was not throttled.");
        Console.WriteLine($"Terrain mesh schedule: zero rebuilds at rest, {updates} over 10 seconds at 1,331 km/h (12 km radius).");
    }

    static void CheckWorker(Assembly plugin, object field, Vector3 eye, Vector3 plane, object colour)
    {
        var worker = plugin.GetType("DawnVisualPack.TerrainGridBuild", true);
        var viewType = plugin.GetType("DawnVisualPack.TerrainGridView", true);
        var build = worker.GetMethod("Build", Instance);
        object builder = New(worker, field);
        Array previous = null;
        foreach (float radius in new[] { 800f, 8000f, 12000f, 20000f, 8000f, 8000f, 20000f })
        {
            var view = MakeView(viewType, plane, eye, (Color32)colour, radius);
            var error = Task.Run(() => build.Invoke(builder, new[] { view })).GetAwaiter().GetResult();
            if (error != null) throw new InvalidOperationException("Terrain worker failed.", (Exception)error);
            int side = 2 * (int)Math.Ceiling(radius / 240f + 0.5f) + 1;
            var buffer = (Array)worker.GetField("Vertices", Instance).GetValue(builder);
            var indicesBuffer = (Array)worker.GetField("Indices", Instance).GetValue(builder);
            if (buffer.Length != side * side * 8 + 1080 * 4 ||
                indicesBuffer.Length != 18 * (2 * side * (side - 1) + 1080) ||
                (previous?.Length == buffer.Length && !ReferenceEquals(previous, buffer)))
                throw new InvalidOperationException("Unexpected terrain buffer capacity or reuse at radius " + radius);
            previous = buffer;
        }
        int vertices = (int)worker.GetProperty("VertexCount", Instance).GetValue(builder);
        int indices = (int)worker.GetProperty("IndexCount", Instance).GetValue(builder);
        var data = (uint[])worker.GetField("Indices", Instance).GetValue(builder);
        if (vertices <= 0 || data.Take(indices).Distinct().Count() != vertices || data.Take(indices).Max() >= vertices)
            throw new InvalidOperationException("Terrain worker did not compact its visible vertices.");
        Console.WriteLine($"  Worker compact mesh at 20 km: {vertices} vertices, {indices / 3} triangles.");
    }

    static object MakeView(Type type, Vector3 plane, Vector3 eye, Color32 colour, float radius)
    {
        object view = Activator.CreateInstance(type);
        type.GetField("Aircraft", Instance).SetValue(view, plane);
        type.GetField("Eye", Instance).SetValue(view, eye);
        type.GetField("Colour", Instance).SetValue(view, colour);
        type.GetField("Radius", Instance).SetValue(view, radius);
        type.GetField("Outline", Instance).SetValue(view, true);
        type.GetField("Strength", Instance).SetValue(view, 0.55f);
        type.GetField("Glow", Instance).SetValue(view, 0.25f);
        type.GetField("PixelScale", Instance).SetValue(view, 0.001f);
        return view;
    }

    static object New(Type type, object field) =>
        Activator.CreateInstance(type, Instance, null, new[] { field }, null);

    static void CheckShortcut(Assembly plugin)
    {
        var parse = plugin.GetType("DawnVisualPack.TerrainGridShortcut", true)
            .GetMethod("TryParseKey", Static);
        Check("k", KeyCode.K);
        Check(" 8 ", KeyCode.Alpha8);
        Check(" F8 ", KeyCode.F8);
        Check("LeftControl + K", KeyCode.None);
        Check("K LeftControl", KeyCode.None);
        Check("K,L", KeyCode.None);
        Check("Escape", KeyCode.None);
        Check("F1", KeyCode.None);
        Check("", KeyCode.None);
        Console.WriteLine("Shortcut key names: accepts single keys, rejects combos and reserved keys.");

        void Check(string text, KeyCode expected)
        {
            object[] input = { text, null };
            if ((bool)parse.Invoke(null, input) != (expected != KeyCode.None) || !Equals(input[1], expected))
                throw new InvalidOperationException("Invalid single-key parser result: " + text);
        }
    }

    static double Time(Action update)
    {
        for (int i = 0; i < 15; i++) update();
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < 50; i++) update();
        return timer.Elapsed.TotalMilliseconds / 50;
    }
}
