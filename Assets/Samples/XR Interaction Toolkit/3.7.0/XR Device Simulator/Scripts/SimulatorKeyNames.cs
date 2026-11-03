using System.Text;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace UnityEngine.XR.Interaction.Toolkit.Samples.DeviceSimulator
{
    /// <summary>
    /// Legacies of the Sand: key names for the XR Device Simulator panel that do not depend on the Windows keyboard
    /// layout. InputControl.displayName follows the active layout, so with a Russian/Polish layout the panel showed
    /// "Ц, Ф, Ы, В" instead of "W, A, S, D". Keys are named after their physical (US) position instead.
    /// </summary>
    public static class SimulatorKeyNames
    {
        public static string LatinDisplayName(this InputControl control)
        {
            if (control == null) return string.Empty;
            if (!(control is KeyControl key)) return control.displayName; // mouse buttons etc. are not layout-dependent

            switch (key.keyCode)
            {
                case Key.Space: return "Space";
                case Key.Escape: return "Esc";
                case Key.Backslash: return "\\";
                case Key.Slash: return "/";
                case Key.Backquote: return "`";
                case Key.Minus: return "-";
                case Key.LeftBracket: return "[";
                case Key.RightBracket: return "]";
                case Key.Semicolon: return ";";
                case Key.Quote: return "'";
                case Key.Comma: return ",";
                case Key.Period: return ".";
                case Key.UpArrow: return "Up";
                case Key.DownArrow: return "Down";
                case Key.LeftArrow: return "Left";
                case Key.RightArrow: return "Right";
            }

            var name = key.keyCode.ToString();                    // "W", "Digit1", "LeftShift", "Numpad5" …
            if (name.StartsWith("Digit")) return name.Substring(5);
            var sb = new StringBuilder(name.Length + 4);           // "LeftShift" → "Left Shift"
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1])) sb.Append(' ');
                sb.Append(name[i]);
            }
            return sb.ToString();
        }
    }
}
