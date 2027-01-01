using System;
using System.Runtime.CompilerServices;
using BepInEx;
using UnityEngine;

namespace DawnVisualPack
{
    [BepInPlugin(Guid, DisplayName, Version)]
    [BepInIncompatibility("com.marci.boscalisummer")]
    [BepInIncompatibility("com.boscalivisualpack.environment")]
    [BepInDependency("UIPlus", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class VisualPackPlugin : BaseUnityPlugin
    {
        public const string Guid = "com.dawnvisualpack.environment";
        public const string DisplayName = "Dawn Visual Pack";
        public const string Version = "0.3.0";

        MonoBehaviour _runtime;

        void Awake()
        {
            try
            {
                EmbeddedCore.Initialize();
                EmbeddedCore.InitializeHangar();
                StartRuntime();
            }
            catch (Exception ex)
            {
                if (_runtime != null) Destroy(_runtime);
                Logger.LogError(DisplayName + "初始化失败。" + ex);
            }
        }

        // Keep Core-dependent runtime types out of the JIT compilation of Awake.
        [MethodImpl(MethodImplOptions.NoInlining)]
        void StartRuntime()
        {
            var runtime = gameObject.AddComponent<VisualPackRuntime>();
            _runtime = runtime;
            runtime.Initialize(Config, Logger);
        }

        void OnDestroy()
        {
            if (_runtime != null) Destroy(_runtime);
        }
    }
}
