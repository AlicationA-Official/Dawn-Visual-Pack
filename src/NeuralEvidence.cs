using System;
using System.IO;
using System.Text;

namespace DawnVisualPack
{
    // Read only new complete lines. The native log can either be truncated or
    // appended to when the player starts. Don't interpret settings as live output.
    internal sealed class NeuralEvidence
    {
        const string PositionKey = "DawnVisualPack.Neural.LogStart";
        const string HeaderKey = "DawnVisualPack.Neural.LogHeader";

        static FileStream Open(string folder) => new FileStream(Path.Combine(folder, "OptiScaler.log"),
            FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        static string Header(Stream input)
        {
            var bytes = new byte[64];
            return Convert.ToBase64String(bytes, 0, input.Read(bytes, 0, bytes.Length));
        }

        internal static void MarkStart(string folder)
        {
            try
            {
                using (var input = Open(folder))
                {
                    AppDomain.CurrentDomain.SetData(PositionKey, input.Length);
                    AppDomain.CurrentDomain.SetData(HeaderKey, Header(input));
                }
            }
            catch (FileNotFoundException) { AppDomain.CurrentDomain.SetData(PositionKey, 0L); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

#if !NEURAL_PRELOADER
        long offset = -1;
        string first;
        string partial = "";
        readonly byte[] buffer = new byte[32768];
        bool invoked;
        float at = -100;
        string fg;
        string lastScene;
        int recorded;

        // Only a running DX12 bridge supplies completed evaluations. Hold the
        // latest snapshot in memory during flight, write once on normal teardown.
        internal void Remember(int evaluations, string status, string motion)
        {
            if (evaluations <= 0 || evaluations == recorded) return;
            recorded = evaluations;
            lastScene = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz} · DX12 主视图最近一次采样\n" +
                status + "\n云层运动与轮廓保护  " + motion + "\n";
        }

        internal void SaveLastScene(string folder)
        {
            if (lastScene == null) return;
            try { File.WriteAllText(Path.Combine(folder, "LastDX12.log"), lastScene, Encoding.UTF8); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal void Poll(string folder, float now)
        {
            if (!(AppDomain.CurrentDomain.GetData(PositionKey) is long start)) return;
            try
            {
                using (var input = Open(folder))
                {
                    if (input.Length < 64) return;
                    string header = Header(input);
                    if (offset < 0)
                    {
                        offset = start;
                        first = AppDomain.CurrentDomain.GetData(HeaderKey) as string;
                    }
                    if (header != first || input.Length < offset)
                    {
                        offset = 0;
                        first = header;
                        partial = "";
                        at = -100;
                        fg = null;
                        invoked = false;
                    }
                    // Bound the time spent reading when verbose logging is on.
                    if (input.Length - offset > buffer.Length * 8)
                    {
                        offset = input.Length - buffer.Length * 8;
                        partial = "";
                    }
                    input.Position = offset;
                    for (int i = 0; i < 8; ++i)
                    {
                        int count = input.Read(buffer, 0, buffer.Length);
                        if (count == 0) break;
                        offset += count;
                        string data = partial + Encoding.UTF8.GetString(buffer, 0, count);
                        int from = 0, end;
                        while ((end = data.IndexOf('\n', from)) >= 0)
                        {
                            Accept(data.Substring(from, end - from), now);
                            from = end + 1;
                        }
                        partial = data.Length - from <= buffer.Length ? data.Substring(from) : "";
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal void Accept(string line, float now)
        {
            if (line.Contains("DLSS-NR running before SR") || line.Contains("DLSS-NR running after SR"))
                invoked = true;
            if (line.Contains("XeFG_Dx12::Deactivate SetEnabled: false") && line.Contains("RESULT_SUCCESS"))
            {
                fg = "已暂停"; at = now;
            }
            else if (line.Contains("XeFG_Dx12::Activate SetEnabled: true") && line.Contains("RESULT_SUCCESS"))
            {
                fg = "已启用，等待倍率统计"; at = now;
            }
            if (!line.Contains("LogFpsAfterChange FPS: game")) return;
            const string running = "frame generation running x";
            int n = line.IndexOf(running, StringComparison.Ordinal);
            if (n >= 0 && n + running.Length < line.Length && line.Contains("frame generation XeFG x"))
            {
                char multiplier = line[n + running.Length];
                if (multiplier < '2' || multiplier > '6') return;
                fg = "上个周期运行 " + multiplier + " 倍";
            }
            else if (line.Contains("frame generation on and off")) fg = "上个周期有中断";
            else if (line.Contains("frame generation not running")) fg = "上个周期未运行";
            else return;
            at = now;
        }

        internal string Describe(float now, bool nrLoaded, bool fgLoaded, int active)
        {
            string nr = invoked ? "本次已执行" : nrLoaded ? "库已加载，等待执行记录" : "未加载";
            string generation = fg != null && now - at <= 45 ? fg : fgLoaded ? "库已加载，等待运行记录" : "未加载";
            return "神经渲染 " + ((active & NeuralCheck.NR) != 0 ? nr : "关闭") +
                " · XeSS 帧生成 " + ((active & NeuralCheck.FG) != 0 ? generation : "关闭");
        }
#endif
    }
}
