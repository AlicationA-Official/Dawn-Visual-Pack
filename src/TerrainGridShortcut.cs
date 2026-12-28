using System;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;

namespace DawnVisualPack
{
    internal sealed class TerrainGridShortcut
    {
        static readonly KeyCode[] ModifierKeys =
        {
            KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftShift, KeyCode.RightShift,
            KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.LeftCommand, KeyCode.RightCommand
        };

        ConfigEntry<string> _entry;
        string _lastValue;
        KeyCode _key;
        string _typed = "";
        string _error = "";
        bool _capturing;
        int _armedFrame, _drawnFrame;
        KeyCode[] _captureKeys;
        Func<bool> _menuOpen;

        internal void Bind(ConfigEntry<string> entry) => _entry = entry;

        internal bool Pressed()
        {
            if (SettingsOpen()) return false;
            Refresh();
            return _key != KeyCode.None && UnityInput.Current.GetKeyDown(_key);
        }

        bool SettingsOpen()
        {
            if (_menuOpen == null && Chainloader.PluginInfos.TryGetValue("com.bepis.bepinex.configurationmanager", out var menu)
                && menu.Instance != null)
            {
                var getter = menu.Instance.GetType().GetProperty("DisplayingWindow")?.GetGetMethod();
                if (getter != null)
                    _menuOpen = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), menu.Instance, getter, false);
            }
            return _menuOpen != null && _menuOpen();
        }

        void Refresh()
        {
            if (_lastValue == _entry.Value) return;
            _lastValue = _entry.Value;
            _key = TryParseKey(_lastValue, out var key) ? key : KeyCode.None;
            _typed = _key == KeyCode.None ? "" : _key.ToString();
        }

        // This drawer is a normal setting in Configuration Manager even when its
        // global shortcut filter is off.
        internal void Draw(ConfigEntryBase entry)
        {
            Refresh();
            _drawnFrame = Time.frameCount;
            var evt = Event.current;
            if (_capturing && _drawnFrame != _armedFrame && evt.type == EventType.KeyDown)
            {
                if (evt.keyCode == KeyCode.Escape)
                {
                    CancelCapture();
                    evt.Use();
                }
                else if (!evt.control && !evt.shift && !evt.alt && !evt.command && IsBindable(evt.keyCode))
                {
                    Save(evt.keyCode);
                    evt.Use();
                }
            }

            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            string label = _key == KeyCode.None ? MenuText.T("录入单键") : KeyLabel(_key) + MenuText.T("（重新录入）");
            if (GUILayout.Button(_capturing ? MenuText.T("等待按键（点击取消）") : label, GUILayout.ExpandWidth(true)))
            {
                if (_capturing) CancelCapture();
                else
                {
                    GUI.FocusControl(null);
                    GUIUtility.keyboardControl = 0;
                    _armedFrame = _drawnFrame;
                    _captureKeys = UnityInput.Current.SupportedKeyCodes.Where(IsBindable).ToArray();
                    _capturing = true;
                    _error = "";
                }
            }
            if (GUILayout.Button(MenuText.T("清除"), GUILayout.ExpandWidth(false))) Save(KeyCode.None);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            _typed = GUILayout.TextField(_typed, 32, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(MenuText.T("保存键名"), GUILayout.ExpandWidth(false)))
            {
                CancelCapture();
                if (TryParseKey(_typed, out var key)) Save(key);
                else _error = MenuText.T("请输入一个键名，例如 K、F8 或 Space。");
            }
            GUILayout.EndHorizontal();
            GUILayout.Label(_error.Length != 0 ? _error : _key == KeyCode.None ? MenuText.T("未绑定，可输入键名") : MenuText.T("已绑定 ") + KeyLabel(_key));
            GUILayout.EndVertical();
        }

        internal void UpdateCapture()
        {
            if (!_capturing) return;
            int frame = Time.frameCount;
            if (!SettingsOpen() || _drawnFrame < frame - 1)
            {
                CancelCapture();
                return;
            }
            if (frame == _armedFrame) return;
            // Input polling also works when the settings window does not deliver an IMGUI event.
            var input = UnityInput.Current;
            if (input.GetKeyDown(KeyCode.Escape))
            {
                CancelCapture();
                return;
            }
            if (ModifierKeys.Any(input.GetKey)) return;
            foreach (var key in _captureKeys)
                if (input.GetKeyDown(key))
                {
                    Save(key);
                    return;
                }
        }

        static bool IsBindable(KeyCode key) =>
            key > KeyCode.None && key < KeyCode.Mouse0 && key != KeyCode.Escape && key != KeyCode.F1 &&
            !ModifierKeys.Contains(key) && Enum.IsDefined(typeof(KeyCode), key);

        static bool TryParseKey(string text, out KeyCode key)
        {
            text = (text ?? "").Trim();
            if (text.Length == 1 && text[0] >= '0' && text[0] <= '9')
            {
                key = KeyCode.Alpha0 + (text[0] - '0');
                return true;
            }
            if (text.Length != 0 && char.IsLetter(text[0]) && text.IndexOf(',') < 0 &&
                Enum.TryParse(text, true, out key) && IsBindable(key)) return true;
            key = KeyCode.None;
            return false;
        }

        void Save(KeyCode key)
        {
            CancelCapture();
            _entry.Value = key == KeyCode.None ? "" : key.ToString();
            Refresh();
            _typed = _lastValue;
            _error = "";
        }

        void CancelCapture()
        {
            _capturing = false;
            _captureKeys = null;
        }

        static string KeyLabel(KeyCode key)
        {
            if (!MenuText.Chinese) return key.ToString();
            switch (key)
            {
                case KeyCode.LeftControl: return "左控制键";
                case KeyCode.RightControl: return "右控制键";
                case KeyCode.LeftShift: return "左上档键";
                case KeyCode.RightShift: return "右上档键";
                case KeyCode.LeftAlt: return "左换档键";
                case KeyCode.RightAlt: return "右换档键";
                case KeyCode.LeftCommand: return "左命令键";
                case KeyCode.RightCommand: return "右命令键";
                case KeyCode.Space: return "空格";
                case KeyCode.Return: return "回车";
                case KeyCode.Tab: return "制表键";
                case KeyCode.UpArrow: return "方向上";
                case KeyCode.DownArrow: return "方向下";
                case KeyCode.LeftArrow: return "方向左";
                case KeyCode.RightArrow: return "方向右";
                case KeyCode.Insert: return "插入键";
                case KeyCode.Delete: return "删除键";
                case KeyCode.Home: return "行首键";
                case KeyCode.End: return "行尾键";
                case KeyCode.PageUp: return "上一页";
                case KeyCode.PageDown: return "下一页";
                case KeyCode.Backspace: return "退格";
                case KeyCode.KeypadEnter: return "数字键盘回车";
                case KeyCode.BackQuote: return "反引号";
                case KeyCode.Minus: return "减号";
                case KeyCode.Equals: return "等号";
                case KeyCode.LeftBracket: return "左方括号";
                case KeyCode.RightBracket: return "右方括号";
                case KeyCode.Backslash: return "反斜杠";
                case KeyCode.Semicolon: return "分号";
                case KeyCode.Quote: return "引号";
                case KeyCode.Comma: return "逗号";
                case KeyCode.Period: return "句点";
                case KeyCode.Slash: return "斜杠";
                default:
                    if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9)
                        return ((int)key - (int)KeyCode.Alpha0).ToString();
                    if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9)
                        return "数字键盘 " + ((int)key - (int)KeyCode.Keypad0);
                    if ((key >= KeyCode.A && key <= KeyCode.Z) || (key >= KeyCode.F1 && key <= KeyCode.F15))
                        return key.ToString();
                    return "键位 " + (int)key;
            }
        }
    }
}
