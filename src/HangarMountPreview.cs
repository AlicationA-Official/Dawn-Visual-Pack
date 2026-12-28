using System;
using System.Collections.Generic;
using UnityEngine;
using Slot = UIPlus.Hangar.PylonMarkers.Slot;

namespace DawnVisualPack
{
    internal static class HangarMountPreview
    {
        static readonly HashSet<string> Reported = new HashSet<string>();

        internal static bool SamePreview(Slot previous, Slot current)
        {
            if (previous != null && previous != current) previous.PreviewedMount = null;
            if (current == null) return previous == null;
            bool same = previous == current && ReferenceEquals(current.PreviewedMount, current.Mount);
            current.PreviewedMount = current.Mount;
            return same;
        }

        // Only the native detail panel assumes an icon-bearing weapon prefab
        // has a seeker, missile and unit definition. Keep the actual slot intact.
        static WeaponMount ForDetails(WeaponMount mount)
        {
            if (!mount) return null;
            var info = mount.info;
            if (!info || !info.weaponIcon || info.cargo || info.troops || !info.weaponPrefab) return mount;
            var prefab = info.weaponPrefab;
            if (prefab.TryGetComponent<MissileSeeker>(out var seeker) && seeker &&
                prefab.TryGetComponent<Missile>(out var missile) && missile && ((Unit)missile).definition)
                return mount;

            string name = mount.mountName ?? prefab.name;
            if (Reported.Add("prefab:" + name))
                UIPlus.Plugin.Logger?.LogWarning("武器详情组件不完整，已跳过该项预览，挂点仍可使用。" + name);
            return null;
        }

        internal static void Dispatch(Action<WeaponMount> preview, WeaponMount mount)
        {
            // null is the game's normal empty/exit notification. Never skip it
            // or the last weapon's details will remain visible after unloading.
            if (preview == null) return;
            try
            {
                preview(mount is null ? null : ForDetails(mount));
            }
            catch (Exception ex) when (ex is NullReferenceException || ex is MissingReferenceException ||
                ex is ArgumentOutOfRangeException || ex is IndexOutOfRangeException)
            {
                // A stale preview during a loadout change must not reach
                // PylonMarkers.Fail(), which disables every label until reassignment.
                if (Reported.Add("event:" + ex.GetType().Name))
                    UIPlus.Plugin.Logger?.LogWarning("挂载详情暂时不可用，保留可点击的挂点标签。" + ex);
            }
        }
    }
}
