using System;
using System.Collections.Generic;
using System.Linq;

namespace Keyviz.Models
{
    public sealed record MascotKey(string Id, string Label, double X, double Y, double Width, double FontSize);

    public static class MascotKeyboard
    {
        // Build a normal 61-key ANSI board. Only the enclosing desk prop is rotated.
        public static readonly IReadOnlyList<MascotKey> Keys = KeyboardLayout
            .ComputeBlockPositions(KeyboardLayout.MainRows.Skip(1).ToArray())
            .Select(Position).ToArray();

        private static MascotKey Position(PositionedKey key)
        {
            const double pitch = 12.5;
            double width = key.WidthUnits * pitch - 1.4;
            string label = key.Id switch
            {
                "Backspace" => "⌫",
                "ControlLeft" or "ControlRight" => "Ctrl",
                "MetaLeft" or "MetaRight" => "Win",
                "Alt" or "AltGr" => "Alt",
                "ShiftLeft" or "ShiftRight" => "Shift",
                "Return" => "Enter",
                "CapsLock" => "Caps",
                "Tab" => "Tab",
                "Apps" => "≡",
                _ => key.Label
            };
            double fontSize = label.Length == 1 ? 9 : Math.Min(8, (width - 1) / (label.Length * .53));
            return new MascotKey(key.Id, label, 74.45 + pitch * key.ColX, 121.5 + 15 * key.RowY, width, fontSize);
        }
    }
}
