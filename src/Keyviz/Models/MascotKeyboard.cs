using System.Collections.Generic;

namespace Keyviz.Models
{
    public sealed record MascotKey(string Id, string Label, int X, int Y, int Width);

    public static class MascotKeyboard
    {
        public static readonly IReadOnlyList<MascotKey> Keys = Build();

        private static List<MascotKey> Build()
        {
            var keys = new List<MascotKey>();
            // The pet faces the viewer. Both renderers turn each legend around its own center.
            void Add(int row, int column, string id, string label, int span = 1) =>
                keys.Add(new MascotKey(id, label, 75 + 17 * (11 - column - span), 121 + 15 * (4 - row), span * 17 - 2));
            void Letters(int row, string letters, int start = 0)
            {
                for (int i = 0; i < letters.Length; i++)
                    Add(row, start + i, "Key" + letters[i], letters[i].ToString());
            }

            for (int i = 0; i < 10; i++)
                Add(0, i, "Num" + ((i + 1) % 10), ((i + 1) % 10).ToString());
            Add(0, 10, "Backspace", "←");
            Add(1, 0, "Tab", "Tab");
            Letters(1, "QWERTYUIOP", 1);
            Add(2, 0, "CapsLock", "⇪");
            Letters(2, "ASDFGHJKL", 1);
            Add(2, 10, "Return", "↵");
            Letters(3, "ZXCVBNM", 2);
            Add(3, 0, "ShiftLeft", "Shift", 2);
            Add(3, 9, "UpArrow", "↑");
            Add(3, 10, "ShiftRight", "⇧");
            Add(4, 0, "ControlLeft", "Ctrl", 2);
            Add(4, 2, "Alt", "Alt");
            Add(4, 3, "Space", "SPACE", 4);
            Add(4, 7, "ControlRight", "Ctrl");
            Add(4, 8, "LeftArrow", "←");
            Add(4, 9, "DownArrow", "↓");
            Add(4, 10, "RightArrow", "→");
            return keys;
        }
    }
}
