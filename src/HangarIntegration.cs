using System;
using System.Linq;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using UIPlus.Hangar;
using UnityEngine;

namespace DawnVisualPack
{
    internal sealed class HangarIntegration : IDisposable
    {
        readonly PluginConfig _config;
        readonly ManualLogSource _log;
        readonly Harmony _observers = new Harmony(VisualPackPlugin.Guid + ".hangar-observers");
        readonly Harmony _features = new Harmony(VisualPackPlugin.Guid + ".hangar");
        readonly Type[] _featurePatches;
        bool _requestedFeatures;
        bool _pylonRefreshPending;
        volatile bool _aircraftLayoutPending;
        int _layoutStoppedFrame = -1;

        internal HangarIntegration(PluginConfig config, ManualLogSource log)
        {
            _config = config;
            _log = log;
            UIPlus.Plugin.Logger = log;
            HangarList.Style = config.AircraftList;
            HangarList.WeaponPicker = config.WeaponPickerEnabled;
            HangarList.PickerStyle = config.WeaponPickerLayout;
            HangarList.WeaponSlots = config.PylonDisplay;
            HangarList.PylonLabels = config.PylonLabels;
            HangarList.FoldedRankGroups = config.FoldedHangarRanks;
            HangarList.FixWeaponScrolling = config.WeaponPickerEnabled;
            CompactHangarGrid.DockSidebar = HangarSidebarAnchor.Dock;
            HangarList.FitWeaponPopup = HangarWeaponRow.Attach;
            HangarArmory.Install();
            HangarList.DispatchMountPreview = HangarMountPreview.Dispatch;
            PylonMarkers.SamePreview = HangarMountPreview.SamePreview;
            PylonLayout.ResolveSide = HangarPylonPlacement.ResolveSide;
            PylonMarkers.UseLeftColumn = HangarPylonPlacement.UseLeftColumn;
            PylonMarkers.PlaceNearStable = HangarPylonPlacement.PlaceNear;

            var assembly = EmbeddedCore.InitializeHangar();
            var inventoryPatch = assembly.GetType("UIPlus.Hangar.HangarInitializePatch", true);
            var loadoutPatch = assembly.GetType("UIPlus.Hangar.PylonMarkers+OnAssign", true);
            _featurePatches = assembly.GetTypes()
                .Where(type => type != inventoryPatch && type != loadoutPatch && type.IsDefined(typeof(HarmonyPatch), false))
                .ToArray();
            try
            {
                _observers.CreateClassProcessor(inventoryPatch).Patch();
                _observers.CreateClassProcessor(loadoutPatch).Patch();
                config.AircraftList.SettingChanged += AircraftLayoutChanged;
                config.WeaponPickerEnabled.SettingChanged += WeaponPickerChanged;
                UpdateFeatures();
            }
            catch
            {
                _observers.UnpatchSelf();
                throw;
            }
        }

        internal static HangarIntegration Install(PluginConfig config, ManualLogSource log)
        {
            if (Chainloader.PluginInfos.ContainsKey("UIPlus"))
            {
                log.LogInfo("检测到独立 UI Plus，机库界面由独立模组处理。");
                return null;
            }
            try { return new HangarIntegration(config, log); }
            catch (Exception error)
            {
                log.LogWarning("机库界面安装失败：" + error);
                return null;
            }
        }

        void AircraftLayoutChanged(object sender, EventArgs args) => _aircraftLayoutPending = true;

        void WeaponPickerChanged(object sender, EventArgs args)
        {
            if (HangarList.FeaturesEnabled && !_config.WeaponPickerEnabled.Value) WeaponDropdownScroll.CloseCustomPickers();
        }

        internal void Update()
        {
            UpdateFeatures();
            if (!HangarList.FeaturesEnabled || _layoutStoppedFrame == Time.frameCount) return;
            RefreshPylons();
            // Initialize has returned, including other mods' postfixes. Multiple
            // initializations before this tick coalesce into the latest roster.
            if (HangarList.InventoryPending)
            {
                HangarList.InventoryPending = false;
                _aircraftLayoutPending = true;
            }
            if (!_aircraftLayoutPending) return;

            var inventory = HangarList.ObservedInventory;
            if (inventory == null || !inventory.isActiveAndEnabled) return;

            var requested = _config.AircraftList.Value;
            var current = HangarList.Current;
            try
            {
                if (current != null && current._inventory == inventory)
                {
                    if (current._style == requested)
                    {
                        _aircraftLayoutPending = false;
                        return;
                    }

                    current.Stop();
                    // The old view's components are destroyed at the end of the frame.
                    _layoutStoppedFrame = Time.frameCount;
                }

                if (requested == HangarListStyle.Vanilla)
                    _aircraftLayoutPending = false;
                else if (_layoutStoppedFrame != Time.frameCount)
                {
                    _aircraftLayoutPending = false;
                    HangarList.StartFor(inventory, HangarList.ObservedPlayer);
                }
            }
            catch (Exception error)
            {
                _aircraftLayoutPending = false;
                _log.LogWarning("切换飞机列表失败：" + error);
            }
        }

        void UpdateFeatures()
        {
            bool requested = _config.HangarEnabled.Value;
            if (requested == _requestedFeatures) return;
            _requestedFeatures = requested;

            try
            {
                if (requested)
                {
                    foreach (var patch in _featurePatches) _features.CreateClassProcessor(patch).Patch();
                    HangarList.FeaturesEnabled = true;
                    _aircraftLayoutPending = true;
                    _pylonRefreshPending = true;
                }
                else
                    DisableFeatures();
            }
            catch (Exception error)
            {
                HangarList.FeaturesEnabled = false;
                _features.UnpatchSelf();
                _log.LogWarning("切换机库美化失败：" + error);
            }
        }

        void RefreshPylons()
        {
            if (!_pylonRefreshPending) return;
            var loadout = PylonMarkers.ObservedLoadout;
            if (loadout == null || !loadout.isActiveAndEnabled) return;
            _pylonRefreshPending = false;
            var active = PylonMarkers._active;
            if (active == null || !active.isActiveAndEnabled || active._selector != loadout)
                PylonMarkers.Install(loadout);
        }

        void DisableFeatures()
        {
            if (!HangarList.FeaturesEnabled) return;
            HangarList.FeaturesEnabled = false;
            _aircraftLayoutPending = false;
            _pylonRefreshPending = false;
            _layoutStoppedFrame = Time.frameCount;
            try
            {
                WeaponDropdownScroll.CloseCustomPickers();
                var popup = WeaponDropdownScroll.HangarPopup;
                if (popup != null) popup.Hide();
                if (HangarList.Current != null) HangarList.Current.Stop();
                foreach (var marker in UnityEngine.Object.FindObjectsByType<PylonMarkers>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    marker.enabled = false;
                    marker.Release();
                    UnityEngine.Object.Destroy(marker);
                }
            }
            finally { _features.UnpatchSelf(); }
        }

        public void Dispose()
        {
            _config.AircraftList.SettingChanged -= AircraftLayoutChanged;
            _config.WeaponPickerEnabled.SettingChanged -= WeaponPickerChanged;
            try { DisableFeatures(); }
            finally
            {
                _observers.UnpatchSelf();
                HangarList.InventoryPending = false;
                HangarList.ObservedInventory = null;
                HangarList.ObservedPlayer = null;
                PylonMarkers.ObservedLoadout = null;
            }
        }
    }
}
