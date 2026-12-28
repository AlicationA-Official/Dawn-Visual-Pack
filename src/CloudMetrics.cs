using System;
using System.Diagnostics;
using System.Text;
using BepInEx.Logging;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Quality = NuclearOption.Effects.VolumetricClouds.VolumetricCloudQualitySettings;

namespace DawnVisualPack
{
    // Optional, session-scoped telemetry. All timing stays asynchronous. Never
    // infer GPU cost from command recording time or from the presented frame rate.
    internal sealed class CloudMetrics : IDisposable
    {
        internal enum Channel { Haze, Depth, March, Composite, Full, Hole }
        static readonly string[] names = { "雾霭", "深度", "步进", "合成", "整图云影", "局部云影" };
        const int Slots = 6;
        static readonly CustomSampler[,] samplers = new CustomSampler[Slots, 6];

        internal sealed class Counter
        {
            internal readonly CustomSampler marker;
            Recorder recorder;
            internal int calls;
            internal long cpuTicks, gpuNs, blocks;

            internal Counter(int slot, int index)
            {
                try
                {
                    marker = samplers[slot,index] ??= CustomSampler.Create("Dawn.Cloud." + slot + "." + (Channel)index, true);
                    if (marker == null || !marker.isValid) return;
                    recorder = marker.GetRecorder();
                    if (recorder == null || !recorder.isValid) { recorder = null; return; }
                    recorder.enabled = true;
                }
                catch { Stop(); }
            }

            internal bool Enabled => recorder != null;
            internal void Stop()
            {
                try { if (recorder != null) recorder.enabled = false; } catch { }
                recorder = null;
            }

            internal void Poll()
            {
                if (recorder == null) return;
                try
                {
                    int count = recorder.gpuSampleBlockCount;
                    long elapsed = recorder.gpuElapsedNanoseconds;
                    if (count > 0 && elapsed > 0) { blocks += count; gpuNs += elapsed; }
                }
                catch { Stop(); }
            }

            internal string Gpu => blocks > 0 ? (gpuNs / 1e6 / blocks).ToString("F3") : "无数据";
            internal double Cpu => calls > 0 ? 1000d * cpuTicks / Stopwatch.Frequency / calls : 0;
            internal void Clear() { calls = 0; cpuTicks = gpuNs = blocks = 0; }
        }

        // Graph commands and pre-cull shadow commands have different buffer APIs.
        internal readonly struct Sample
        {
            readonly Counter counter;
            readonly long start;
            readonly IBaseCommandBuffer graph;
            readonly CommandBuffer shadow;
            readonly bool opened;
            internal Sample(Counter c, IBaseCommandBuffer graph, CommandBuffer shadow)
            {
                counter = c;
                this.graph = graph;
                this.shadow = shadow;
                opened = false;
                if (c.Enabled)
                {
                    try
                    {
                        if (graph != null) graph.BeginSample(c.marker);
                        else shadow.BeginSample(c.marker);
                        opened = true;
                    }
                    catch { c.Stop(); }
                }
                start = Stopwatch.GetTimestamp();
            }

            internal void End()
            {
                if (counter == null) return;
                counter.cpuTicks += Stopwatch.GetTimestamp() - start;
                counter.calls++;
                if (!opened) return;
                try
                {
                    if (graph != null) graph.EndSample(counter.marker);
                    else shadow.EndSample(counter.marker);
                }
                catch { counter.Stop(); }
            }
        }

        internal sealed class View
        {
            internal readonly int id;
            readonly string title;
            readonly Counter[] counters = new Counter[names.Length];
            Quality preset;
            string presetName;
            int w, h, cw, ch, dw, dh, slices, stride, limit, renders, shadowVisits, resolution, steps;
            float minStep, maxStep, minPeriod, maxPeriod;
            internal int checks, forced;
            internal View(int slot, int id, string title)
            {
                this.id = id;
                this.title = title;
                for (int i = 0; i < counters.Length; i++) counters[i] = new Counter(slot, i);
                Clear();
            }

            internal Sample Begin(Channel channel, IBaseCommandBuffer graph, CommandBuffer shadow)
                => new Sample(counters[(int)channel], graph, shadow);

            internal void Graph(int width, int height, Quality q, int spacing, float scale)
            {
                renders++;
                if (!ReferenceEquals(preset, q)) { preset = q; presetName = q.name; }
                w = width;
                h = height;
                cw = Dimension(w, q.renderScale);
                ch = Dimension(h, q.renderScale);
                dw = q.enableCloudDepth ? Cells(w, spacing) : 0;
                dh = q.enableCloudDepth ? Cells(h, spacing) : 0;
                slices = q.enableCloudDepth ? q.cloudDepthSlices : 0;
                minStep = Math.Min(minStep, q.rayStep * scale);
                maxStep = Math.Max(maxStep, q.rayStep * scale);
                limit = q.maxRaymarchSteps;
                stride = q.maxRaymarchStride;
            }

            internal void Shadow(Quality q, float period)
            {
                shadowVisits++;
                resolution = q.shadowResolution;
                steps = q.shadowSteps;
                minPeriod = Math.Min(minPeriod, period);
                maxPeriod = Math.Max(maxPeriod, period);
            }

            internal void Poll() { foreach (var c in counters) c.Poll(); }
            internal void Stop() { foreach (var c in counters) c.Stop(); }
            internal void Clear()
            {
                minStep = minPeriod = float.PositiveInfinity;
                maxStep = maxPeriod = 0;
                renders = shadowVisits = checks = forced = 0;
                foreach (var c in counters) c.Clear();
            }

            internal void Report(StringBuilder log, StringBuilder panel)
            {
                if (renders + shadowVisits == 0) return;
                log.Append("云诊断 ").Append(title);
                if (renders > 0)
                {
                    log.Append($" · {presetName} · 场景 {w}×{h} · 云色目标 {cw}×{ch} · 深度 {dw}×{dh}×{slices}")
                       .Append($" · 步长 {minStep:F1}～{maxStep:F1} 米 · 步数上限 {limit} · 最大跨步 {stride} · 记录 {renders} 次");
                    panel?.Append($"\n云色 {cw}×{ch} · 深度 {dw}×{dh}×{slices}\n步长 {minStep:F1}～{maxStep:F1} 米");
                }
                if (shadowVisits > 0)
                    log.Append($" · 云影 {resolution}² × {steps} 步 · 间隔 {minPeriod:F2}～{maxPeriod:F2} 秒")
                       .Append($" · 评估 {shadowVisits} · 定时检查 {checks} · 强制整图 {forced}");
                log.Append("\n  通道   次数   每次录制 CPU 毫秒   每次 GPU 毫秒   GPU 样本");
                for (int i = 0; i < counters.Length; i++)
                {
                    var c = counters[i];
                    log.Append($"\n  {names[i]}   {c.calls}   {(c.calls == 0 ? "—" : c.Cpu.ToString("F4"))}   {c.Gpu}   {c.blocks}");
                    if (c.calls > 0 && panel != null)
                        panel.Append($"\n{names[i]} {c.calls} 次 · " + (c.blocks > 0 ?
                            $"GPU {c.Gpu} 毫秒/次" : $"CPU 录制 {c.Cpu:F4} 毫秒/次"));
                }
                log.AppendLine();
            }
        }

        internal static int Cells(int n, int step) => n > 0 && step > 0 ? 1 + (n-1)/step : 0;
        static int Dimension(int n, float scale) => Math.Max(1, (int)Math.Round(n * scale));
        internal sealed class Distribution
        {
            readonly double[] values = new double[4096];
            int count;
            internal void Add(double ms)
            {
                if (count < values.Length && ms > 0 && !double.IsInfinity(ms)) values[count++] = ms;
            }
            internal void Clear() => count = 0;
            internal string Report()
            {
                if (count == 0) return "无数据";
                Array.Sort(values, 0, count);
                double median = (values[(count-1)/2] + values[count/2]) * 0.5;
                return $"中位 {median:F2} · P95 {values[(int)Math.Ceiling(count*0.95)-1]:F2} 毫秒（{count} 帧）";
            }
        }

        readonly View[] views = new View[Slots];
        readonly Distribution frames = new Distribution(), gpu = new Distribution();
        readonly PluginConfig config;
        readonly ManualLogSource log;
        ProfilerRecorder gpuFrame;
        readonly FrameTiming[] timing = new FrameTiming[1];
        ulong previousTimestamp;
        int misses;
        bool fallback, unavailable;
        float start;
        int warmup;
        (CloudEdgeMode, CloudBudget, CloudBudget, int, int) options;
        public CloudMetrics(PluginConfig config, ManualLogSource log)
        {
            this.config = config;
            this.log = log;
            try
            {
                gpuFrame = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GPU Frame Time");
                fallback = !gpuFrame.Valid || !gpuFrame.IsRunning || gpuFrame.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds;
            }
            catch { fallback = true; }
            start = -1;
        }

        // Use one source at a time. A player can omit either counter. A delayed
        // FrameTiming can be repeated across several calls, so only count it once.
        void PollFrame()
        {
            if (unavailable) return;
            if (!fallback)
            {
                try
                {
                    if (gpuFrame.Count > 0 && gpuFrame.LastValue > 0)
                    {
                        gpu.Add(gpuFrame.LastValue / 1e6);
                        misses = 0;
                        return;
                    }
                    if (++misses < 8) return;
                }
                catch { }
                fallback = true;
            }
            try
            {
                if (!FrameTimingManager.IsFeatureEnabled()) { unavailable = true; return; }
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timing) == 0 ||
                    timing[0].frameStartTimestamp == previousTimestamp) return;
                previousTimestamp = timing[0].frameStartTimestamp;
                gpu.Add(timing[0].gpuFrameTime);
            }
            catch { unavailable = true; }
        }

        internal View For(Camera camera, bool main)
        {
            int id = camera.GetInstanceID();
            int slot = 0;
            if (!main)
            {
                slot = 1;
                while (slot < Slots-1 && views[slot] != null && views[slot].id != id) slot++;
            }
            return views[slot] ??= new View(slot, id, slot == Slots-1 ? "其余辅助视图合计" :
                (main ? "主视图 " : "辅助视图 ") + camera.name + " #" + id);
        }

        internal void Tick(float now, bool changed)
        {
            var next = (config.CloudEdges.Value, config.CloudMarch.Value, config.CloudShadow.Value, Screen.width, Screen.height);
            if (start < 0 || changed || options != next)
            {
                options = next;
                start = now;
                warmup = 6;
                Clear();
                config.CloudReport = "正在采样，约 10 秒后显示主视图统计";
                return;
            }
            // Recorder and frame counters arrive several frames after the draw.
            if (warmup > 0) { if (--warmup == 0) Clear(); return; }
            frames.Add(Time.unscaledDeltaTime * 1000.0);
            PollFrame();
            foreach (var view in views) view?.Poll();
            if (now - start < 10) return;
            var summary = new StringBuilder($"游戏帧间隔 {frames.Report()}\n整帧 GPU {gpu.Report()}");
            var text = new StringBuilder($"原版云诊断 · {now-start:F1} 秒 · 交界 {next.Item1} · 步进 {next.Item2} · 云影 {next.Item3}\n");
            text.AppendLine(summary.ToString());
            if (views[0] == null) summary.Append("\n当前未检测到主视图的原版云通道");
            for (int i = 0; i < views.Length; i++) views[i]?.Report(text, i == 0 ? summary : null);
            config.CloudReport = summary.ToString();
            log.LogInfo(text.ToString().TrimEnd());
            start = now;
            Clear();
        }

        void Clear()
        {
            frames.Clear();
            gpu.Clear();
            foreach (var v in views) v?.Clear();
        }

        public void Dispose()
        {
            foreach (var v in views) v?.Stop();
            try { if (gpuFrame.Valid) gpuFrame.Dispose(); } catch { }
        }
    }
}
