using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DawnVisualPack
{
    // One manifest for packaging, preloading and the F1 diagnostics. The loader only
    // checks requested native components. The plugin also verifies the loader itself.
    internal sealed class NeuralCheck
    {
        internal const int NR = 1, FG = 2, SR = 4, All = NR | FG | SR;
        internal const string MaskKey = "DawnVisualPack.Neural.Available";
        internal int Available = All;
        internal int Passed, Count;
        readonly StringBuilder issues = new StringBuilder();

        internal string Summary => Passed == Count && Count > 0
            ? $"渲染组件校验通过 {Passed}/{Count}（SHA-256）"
            : $"渲染组件校验通过 {Passed}/{Count}\n" +
              (Available == 0 ? "渲染扩展不可用" : ((Available & NR) == 0 ? "神经渲染不可用 " : "") +
               ((Available & FG) == 0 ? "帧生成不可用" : "")) +
              issues.ToString() + "\n请将完整分享包解压到游戏根目录，核对以上路径后重启游戏。";

        internal static NeuralCheck Scan(string game, string bep, string patchers, int requested)
        {
            var result = new NeuralCheck();
            try
            {
                using var reader = new StreamReader(typeof(NeuralCheck).Assembly.GetManifestResourceStream("DawnNeural.Runtime"));
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var row = line.Split(',');
                    bool model = row[0] == "NR50" || row[0] == "NR34";
                    if (model && (row[0] == "NR34") != NeuralHardware.Compat) continue;
                    int affected = model || row[0] == "NR" ? NR : row[0] == "FG" ? FG : All;
                    if ((requested & affected) == 0) continue;
                    string path = row[0] == "Loader" ? Path.Combine(patchers, "DawnNeural.Preloader.dll")
                        : row[1].StartsWith("BepInEx/", StringComparison.Ordinal)
                            ? Path.Combine(bep, row[1].Substring(8)) : Path.Combine(game, row[1]);
                    if (model) result.Model(bep, Path.GetFullPath(path), row[2]);
                    else result.Check(affected, Path.GetFullPath(path), row[2]);
                }
                if (result.Count == 0) throw new InvalidDataException("组件清单为空");
            }
            catch (Exception e)
            {
                result.Count++;
                result.Available = 0;
                result.issues.Append("\n组件检查失败  ").Append(e.Message);
            }
            return result;
        }

        static string Digest(string path)
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                128 * 1024, FileOptions.SequentialScan);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
        }

        // OptiScaler resolves a fixed filename beside itself. Materialize only the
        // selected model on first NR use, never when using SR/FG alone or drawing F1.
        void Model(string bep, string source, string expected)
        {
            string active = Path.Combine(bep, "DawnNeural", "nvngx_dlssnr.dll");
#if NEURAL_PRELOADER
            try
            {
                if (File.Exists(active) && Digest(active) == expected) { Count++; Passed++; return; }
                if (!File.Exists(source)) { Check(NR, source, expected); return; }
                string tmp = active + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.Copy(source, tmp);
                    if (Digest(tmp) != expected) throw new InvalidDataException("神经渲染模型校验失败");
                    if (File.Exists(active)) File.Replace(tmp, active, null);
                    else File.Move(tmp, active);
                    Count++;
                    Passed++;
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }
            catch (Exception e)
            {
                Available &= ~NR;
                Count++;
                issues.Append("\n无法准备神经渲染模型  ").Append(source).Append("  ").Append(e.Message);
            }
#else
            Check(NR, File.Exists(source) ? source : active, expected);
#endif
        }

        void Check(int affected, string path, string expected)
        {
            Count++;
            string reason;
            try
            {
                if (Digest(path) == expected)
                {
                    Passed++;
                    return;
                }
                reason = "版本不符或文件损坏";
            }
            catch (FileNotFoundException) { reason = "缺失"; }
            catch (DirectoryNotFoundException) { reason = "缺失"; }
            catch (UnauthorizedAccessException) { reason = "无读取权限"; }
            catch (Exception e) { reason = "校验失败 " + e.Message; }
            Available &= ~affected;
            issues.Append('\n').Append(affected == NR ? "神经渲染" : affected == FG ? "帧生成" : "共用")
                .Append(" · ").Append(reason).Append("  ").Append(Path.GetFileName(path)).Append('\n').Append(path);
        }
    }
}
