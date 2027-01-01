using System;
using TMPro;
using UnityEngine;

namespace DawnVisualPack
{
    // The popup is sized after BuildRow and can be clamped by the canvas.
    // Listen on the row, not its labels, so moving the split cannot recurse.
    internal sealed class HangarWeaponRow : MonoBehaviour
    {
        RectTransform _row;
        TMP_Text _name, _info;
        string _original, _amounts;
        float _lastWidth;

        internal static void Attach(TMP_Text name, TMP_Text info)
        {
            if (string.IsNullOrEmpty(info.text)) return;
            var row = (RectTransform)info.rectTransform.parent;
            var layout = row.gameObject.AddComponent<HangarWeaponRow>();
            layout._name = name;
            layout._info = info;
            layout._original = info.text;
            layout._row = row;
            layout.OnRectTransformDimensionsChange();
        }

        internal void SetDetail(string text,string amounts)
        {
            _original = text;
            _amounts = amounts;
            _info.text = text;
            _lastWidth = -1;
            OnRectTransformDimensionsChange();
        }

        void OnRectTransformDimensionsChange()
        {
            if (!_row || !_name || !_info) return;
            float width = _row.rect.width;
            if (width == _lastWidth) return;
            _lastWidth = width;
            var name = _name.rectTransform;
            var info = _info.rectTransform;
            // Keep the icon, gap between columns, and favourite button clear.
            float left = name.offsetMin.x;
            float right = width + info.offsetMax.x - info.offsetMin.x;
            float pad = _info.fontSize * 0.2f;
            if (right <= left + pad) return;
            float budget = DetailBudget(right - left, _name.preferredWidth, pad);
            string detail = FitDetail(_original, budget, Measure);
            if (_amounts!=null && detail.StartsWith("…",StringComparison.Ordinal))
            {
                // On narrow canvases keep the quantities visible even if the
                // per-rack weights would push the first options off the row.
                int first = _original.IndexOf('×');
                string stats = first>0 ? _original.Substring(0,first) : "";
                detail = FitDetail(stats+_amounts,budget,Measure);
            }
            if (_info.text != detail) _info.text = detail;
            float boundary = Math.Max(left, right - Measure(detail) - pad);
            float split = boundary / width;
            name.anchorMax = new Vector2(split, name.anchorMax.y);
            info.anchorMin = new Vector2(split, info.anchorMin.y);
        }

        float Measure(string text) => _info.GetPreferredValues(text).x;

        // A long name can still use all space left over after fitting the stats.
        internal static float DetailBudget(float usable, float nameWidth, float pad) =>
            usable - Math.Min(nameWidth + pad, usable * 0.44f) - pad;

        internal static string FitDetail(string original, float available, Func<string, float> measure)
        {
            if (measure(original) <= available) return original;
            const string separator = " · ";
            string compact = original.Replace("  ·  ", separator);
            if (measure(compact) <= available) return compact;

            // Keep complete fields together. A popup row is 40 units high at
            // a 12-unit font, so even the fallback fits without growing the row.
            int last = compact.LastIndexOf(separator, StringComparison.Ordinal);
            if (last < 0) return compact;
            int cut = last;
            while (cut >= 0)
            {
                string second = compact.Substring(cut + separator.Length);
                if (measure(second) > available) break;
                string first = compact.Substring(0, cut);
                if (measure(first) <= available) return first + "\n" + second;
                cut = first.LastIndexOf(separator, StringComparison.Ordinal);
            }

            // An unusually long localized guidance name can exceed a whole
            // line. Drop leading fields first, never the trailing weight.
            string head = compact.Substring(0, last);
            string tail = compact.Substring(last + separator.Length);
            for (int i = head.IndexOf(separator, StringComparison.Ordinal); i >= 0;
                 i = head.IndexOf(separator, i + separator.Length, StringComparison.Ordinal))
            {
                string shortHead = "…" + head.Substring(i);
                if (measure(shortHead) <= available) return shortHead + "\n" + tail;
            }
            return "…\n" + tail;
        }
    }
}
