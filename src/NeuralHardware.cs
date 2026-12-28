using System;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace DawnVisualPack
{
    // The preloader runs before Unity's graphics API is ready. Carry its selection
    // over to the F1 bindings so both generate the same startup profile.
    internal static class NeuralHardware
    {
        const string Key = "DawnVisualPack.Neural.Series";
        internal static int Series => AppDomain.CurrentDomain.GetData(Key) is int value ? value : 0;
        internal static bool Compat => Series == 30 || Series == 40;

        internal static int Identify(string name)
        {
            var match = Regex.Match(name ?? "", @"\bRTX\s*(30|40|50)(?!00)\d{2}(?!\d)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return match.Success ? int.Parse(match.Groups[1].Value) : 0;
        }

#if NEURAL_PRELOADER
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Display
        {
            internal int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Device;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Name;
            internal int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Key;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool EnumDisplayDevicesW(string parent, uint index, ref Display display, uint flags);

        internal static void Detect()
        {
            int series = 0;
            try
            {
                // Include unattached adapters on hybrid laptops. Prefer the cross-generation
                // runtime on mixed RTX systems since it also runs on the 50 series.
                for (uint i = 0; i < 64; i++)
                {
                    var d = new Display { Size = Marshal.SizeOf(typeof(Display)) };
                    if (!EnumDisplayDevicesW(null, i, ref d, 0)) break;
                    int candidate = Identify(d.Name);
                    if (candidate != 0 && (series == 0 || candidate < series)) series = candidate;
                }
                if (series == 0)
                {
                    // A hybrid laptop can hide the discrete GPU from EnumDisplayDevices.
                    // Read installed adapter descriptions without starting a graphics device.
                    using var adapters = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                        @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
                    if (adapters != null)
                    foreach (var id in adapters.GetSubKeyNames())
                    {
                        if (!int.TryParse(id, out _)) continue;
                        using var item = adapters.OpenSubKey(id);
                        int candidate = Identify(item?.GetValue("DriverDesc") as string);
                        if (candidate != 0 && (series == 0 || candidate < series)) series = candidate;
                    }
                }
            }
            catch (Exception ex) { Console.WriteLine("[拂晓渲染] GPU detection: " + ex.Message); }
            AppDomain.CurrentDomain.SetData(Key, series);
        }
#endif
    }
}
