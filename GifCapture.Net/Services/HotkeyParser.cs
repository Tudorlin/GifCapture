using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace GifCapture.Services
{
    /// <summary>
    /// Converts hotkey strings (for example "Ctrl+Alt+Shift+W") to/from WPF key data.
    /// </summary>
    public static class HotkeyParser
    {
        public static bool TryParse(string? text, out ModifierKeys modifiers, out Key key)
        {
            modifiers = ModifierKeys.None;
            key = Key.None;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            var tokens = text.Split('+').Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
            if (tokens.Count == 0)
            {
                return false;
            }

            for (var i = 0; i < tokens.Count - 1; i++)
            {
                switch (tokens[i].ToLowerInvariant())
                {
                    case "ctrl":
                    case "control":
                        modifiers |= ModifierKeys.Control;
                        break;
                    case "alt":
                        modifiers |= ModifierKeys.Alt;
                        break;
                    case "shift":
                        modifiers |= ModifierKeys.Shift;
                        break;
                    case "win":
                    case "windows":
                        modifiers |= ModifierKeys.Windows;
                        break;
                    default:
                        return false;
                }
            }

            if (!Enum.TryParse(tokens[tokens.Count - 1], true, out key) || key == Key.None || IsModifierKey(key))
            {
                return false;
            }
            return true;
        }

        public static string Format(ModifierKeys modifiers, Key key)
        {
            var parts = new List<string>();
            if ((modifiers & ModifierKeys.Control) != 0) parts.Add("Ctrl");
            if ((modifiers & ModifierKeys.Alt) != 0) parts.Add("Alt");
            if ((modifiers & ModifierKeys.Shift) != 0) parts.Add("Shift");
            if ((modifiers & ModifierKeys.Windows) != 0) parts.Add("Win");
            parts.Add(GetKeyName(key));
            return string.Join("+", parts);
        }

        public static string ToDisplay(string? hotkey)
        {
            return TryParse(hotkey, out var modifiers, out var key)
                ? Format(modifiers, key)
                : string.Empty;
        }

        public static bool IsModifierKey(Key key)
        {
            switch (key)
            {
                case Key.LeftCtrl:
                case Key.RightCtrl:
                case Key.LeftAlt:
                case Key.RightAlt:
                case Key.LeftShift:
                case Key.RightShift:
                case Key.LWin:
                case Key.RWin:
                case Key.System:
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsFunctionKey(Key key)
        {
            return key >= Key.F1 && key <= Key.F24;
        }

        public static uint ToNativeModifiers(ModifierKeys modifiers)
        {
            uint value = 0;
            if ((modifiers & ModifierKeys.Alt) != 0) value |= 0x0001;      // MOD_ALT
            if ((modifiers & ModifierKeys.Control) != 0) value |= 0x0002;  // MOD_CONTROL
            if ((modifiers & ModifierKeys.Shift) != 0) value |= 0x0004;    // MOD_SHIFT
            if ((modifiers & ModifierKeys.Windows) != 0) value |= 0x0008;  // MOD_WIN
            return value;
        }

        private static string GetKeyName(Key key)
        {
            if (key >= Key.D0 && key <= Key.D9)
            {
                return ((int)(key - Key.D0)).ToString();
            }
            if (key >= Key.NumPad0 && key <= Key.NumPad9)
            {
                return "Num" + ((int)(key - Key.NumPad0));
            }
            return key.ToString();
        }
    }
}
