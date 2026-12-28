using System;
using System.IO;
using System.Reflection;

namespace DawnVisualPack
{
    internal static class EmbeddedCore
    {
        const string CoreName = "DawnVisualPack.Core";
        const string AdapterName = "DawnVisualPack.Unity6";
        static readonly Lazy<Assembly> Adapter = new Lazy<Assembly>(() => Load(AdapterName));
        const string HangarName = "DawnVisualPack.Hangar";

        static readonly Assembly Package = typeof(EmbeddedCore).Assembly;
        static readonly Version ExpectedVersion = Package.GetName().Version;
        static readonly Lazy<Assembly> Core = new Lazy<Assembly>(() => Load(CoreName));
        static readonly Lazy<Assembly> Hangar = new Lazy<Assembly>(() => Load(HangarName));
        static bool _resolverRegistered;

        internal static Assembly Initialize()
        {
            if (!_resolverRegistered)
            {
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                _resolverRegistered = true;
            }
            _ = Adapter.Value;
            return Core.Value;
        }

        internal static Assembly InitializeHangar() => Hangar.Value;

        static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            var requested = new AssemblyName(args.Name);
            if (requested.Version != ExpectedVersion) return null;
            if (requested.Name == AdapterName) return Adapter.Value;
            return requested.Name == CoreName ? Core.Value : requested.Name == HangarName ? Hangar.Value : null;
        }

        static Assembly Load(string name)
        {
            using (var resource = Package.GetManifestResourceStream(name + ".dll"))
            {
                if (resource == null) throw new InvalidDataException("Missing embedded assembly " + name);
                var image = new byte[checked((int)resource.Length)];
                int offset = 0;
                while (offset < image.Length)
                {
                    int count = resource.Read(image, offset, image.Length - offset);
                    if (count == 0) throw new EndOfStreamException(name);
                    offset += count;
                }
                var loaded = Assembly.Load(image);
                var identity = loaded.GetName();
                if (identity.Name != name || identity.Version != ExpectedVersion)
                    throw new InvalidDataException("Unexpected embedded assembly identity: " + identity.FullName);
                return loaded;
            }
        }
    }
}
