using UnityEngine;

namespace DawnVisualPack
{
    internal sealed class HangarSidebarAnchor : MonoBehaviour
    {
        RectTransform _panel;

        internal static void Dock(RectTransform panel, Canvas canvas, RectTransform owner)
        {
            var root = canvas.rootCanvas.transform;
            var anchor = owner.GetComponent<HangarSidebarAnchor>();
            if (anchor == null) anchor = owner.gameObject.AddComponent<HangarSidebarAnchor>();

            panel.SetParent(root, false);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0f, 1f);
            panel.anchoredPosition3D = Vector3.zero;
            panel.localScale = Vector3.one;
            panel.localRotation = Quaternion.identity;
            anchor._panel = panel;
            panel.gameObject.SetActive(owner.gameObject.activeInHierarchy);
        }

        void OnEnable() => SetPanelActive(true);

        void OnDisable() => SetPanelActive(false);

        void OnDestroy()
        {
            if (_panel != null && _panel.parent != null) Destroy(_panel.gameObject);
        }

        void SetPanelActive(bool active)
        {
            // Restore() detaches a retired panel before destroying it.
            if (_panel != null && _panel.parent != null) _panel.gameObject.SetActive(active);
        }
    }
}
