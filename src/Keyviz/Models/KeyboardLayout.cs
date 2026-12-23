using System;
using System.Collections.Generic;
using System.Linq;

namespace Keyviz.Models
{
    public sealed record KeySpec(string Id, string Label, double WidthUnits = 1.0, bool IsSpacer = false, double HeightUnits = 1.0);

    public sealed record PositionedKey(string Id, string Label, double ColX, int RowY, double WidthUnits, double HeightUnits);

    public sealed record GameKeysKeyRect(string Id, string Label, double Left, double Top, double Width, double Height, double FontSize);

    public sealed record GameKeysBlockLayout(double Width, double Height, GameKeysKeyRect[] Keys);

    public sealed record GameKeysFullLayout(
        GameKeysBlockLayout[] Blocks,
        bool ShowMouse,
        bool ShowLmb,
        bool ShowRmb,
        bool ShowScr,
        bool ShowMb5,
        bool ShowMb4);

    public static class KeyboardLayout
    {
        public const double BaseKeyWidth = 28;
        public const double BaseKeyHeight = 26;
        public const double KeyGap = 3;
        public const double CellPitch = BaseKeyWidth + KeyGap;
        public const double RowPitch = BaseKeyHeight + KeyGap;
        public static KeySpec Spacer(double widthUnits = 0.5) => new KeySpec(string.Empty, string.Empty, widthUnits, IsSpacer: true);

        // Every row in MainRows totals exactly 15.0u (true ANSI physical proportions)
        public static readonly KeySpec[][] MainRows =
        {
            // Row 0: Function keys (1 + 1 + 4 + 0.5 + 4 + 0.5 + 4 = 15.0)
            new[]
            {
                new KeySpec("Escape", "ESC", 1.0), Spacer(1.0),
                new KeySpec("F1", "F1"), new KeySpec("F2", "F2"), new KeySpec("F3", "F3"), new KeySpec("F4", "F4"), Spacer(0.5),
                new KeySpec("F5", "F5"), new KeySpec("F6", "F6"), new KeySpec("F7", "F7"), new KeySpec("F8", "F8"), Spacer(0.5),
                new KeySpec("F9", "F9"), new KeySpec("F10", "F10"), new KeySpec("F11", "F11"), new KeySpec("F12", "F12")
            },
            // Row 1: Number row (1 + 10 + 1 + 1 + 2.0 = 15.0)
            new[]
            {
                new KeySpec("BackQuote", "`"),
                new KeySpec("Num1", "1"), new KeySpec("Num2", "2"), new KeySpec("Num3", "3"), new KeySpec("Num4", "4"), new KeySpec("Num5", "5"),
                new KeySpec("Num6", "6"), new KeySpec("Num7", "7"), new KeySpec("Num8", "8"), new KeySpec("Num9", "9"), new KeySpec("Num0", "0"),
                new KeySpec("Minus", "-"), new KeySpec("Equal", "="),
                new KeySpec("Backspace", "BACK", 2.0)
            },
            // Row 2: Top alpha (1.5 + 10 + 1 + 1 + 1.5 = 15.0)
            new[]
            {
                new KeySpec("Tab", "TAB", 1.5),
                new KeySpec("KeyQ", "Q"), new KeySpec("KeyW", "W"), new KeySpec("KeyE", "E"), new KeySpec("KeyR", "R"), new KeySpec("KeyT", "T"),
                new KeySpec("KeyY", "Y"), new KeySpec("KeyU", "U"), new KeySpec("KeyI", "I"), new KeySpec("KeyO", "O"), new KeySpec("KeyP", "P"),
                new KeySpec("LeftBracket", "["), new KeySpec("RightBracket", "]"), new KeySpec("BackSlash", "\\", 1.5)
            },
            // Row 3: Home alpha (1.75 + 9 + 1 + 1 + 2.25 = 15.0)
            new[]
            {
                new KeySpec("CapsLock", "CAPS", 1.75),
                new KeySpec("KeyA", "A"), new KeySpec("KeyS", "S"), new KeySpec("KeyD", "D"), new KeySpec("KeyF", "F"), new KeySpec("KeyG", "G"),
                new KeySpec("KeyH", "H"), new KeySpec("KeyJ", "J"), new KeySpec("KeyK", "K"), new KeySpec("KeyL", "L"),
                new KeySpec("SemiColon", ";"), new KeySpec("Quote", "'"),
                new KeySpec("Return", "ENTER", 2.25)
            },
            // Row 4: Bottom alpha (2.25 + 7 + 1 + 1 + 1 + 2.75 = 15.0)
            new[]
            {
                new KeySpec("ShiftLeft", "SHIFT", 2.25),
                new KeySpec("KeyZ", "Z"), new KeySpec("KeyX", "X"), new KeySpec("KeyC", "C"), new KeySpec("KeyV", "V"), new KeySpec("KeyB", "B"),
                new KeySpec("KeyN", "N"), new KeySpec("KeyM", "M"),
                new KeySpec("Comma", ","), new KeySpec("Dot", "."), new KeySpec("Slash", "/"),
                new KeySpec("ShiftRight", "RSHIFT", 2.75)
            },
            // Row 5: Bottom modifiers (1.25*3 + 6.25 + 1.25*4 = 15.0)
            new[]
            {
                new KeySpec("ControlLeft", "CTRL", 1.25),
                new KeySpec("MetaLeft", "WIN", 1.25),
                new KeySpec("Alt", "ALT", 1.25),
                new KeySpec("Space", "SPACE", 6.25),
                new KeySpec("AltGr", "RALT", 1.25),
                new KeySpec("MetaRight", "RWIN", 1.25),
                new KeySpec("Apps", "MENU", 1.25),
                new KeySpec("ControlRight", "RCTRL", 1.25)
            }
        };

        public static readonly KeySpec[][] NavRows =
        {
            new[] { new KeySpec("PrintScreen", "PRT"), new KeySpec("ScrollLock", "SCR"), new KeySpec("Pause", "PAU") },
            new[] { new KeySpec("Insert", "INS"), new KeySpec("Home", "HM"), new KeySpec("PageUp", "PU") },
            new[] { new KeySpec("Delete", "DEL"), new KeySpec("End", "END"), new KeySpec("PageDown", "PD") },
            new[] { Spacer(3.0) },
            new[] { Spacer(1.0), new KeySpec("UpArrow", "↑"), Spacer(1.0) },
            new[] { new KeySpec("LeftArrow", "←"), new KeySpec("DownArrow", "↓"), new KeySpec("RightArrow", "→") }
        };

        public static readonly KeySpec[][] NumpadRows =
        {
            new[] { Spacer(4.0) },
            new[] { new KeySpec("NumLock", "NUM"), new KeySpec("KpDivide", "/"), new KeySpec("KpMultiply", "*"), new KeySpec("KpMinus", "-") },
            new[] { new KeySpec("Kp7", "7"), new KeySpec("Kp8", "8"), new KeySpec("Kp9", "9"), new KeySpec("KpPlus", "+", 1.0, false, 2.0) },
            new[] { new KeySpec("Kp4", "4"), new KeySpec("Kp5", "5"), new KeySpec("Kp6", "6"), Spacer(1.0) },
            new[] { new KeySpec("Kp1", "1"), new KeySpec("Kp2", "2"), new KeySpec("Kp3", "3"), new KeySpec("KpReturn", "ENT", 1.0, false, 2.0) },
            new[] { new KeySpec("Kp0", "0", 2.0), new KeySpec("KpDecimal", "."), Spacer(1.0) }
        };

        public static List<PositionedKey> ComputeBlockPositions(KeySpec[][] rows)
        {
            var result = new List<PositionedKey>();
            for (int r = 0; r < rows.Length; r++)
            {
                double colX = 0;
                foreach (var spec in rows[r])
                {
                    if (!spec.IsSpacer && !string.IsNullOrEmpty(spec.Id))
                    {
                        result.Add(new PositionedKey(spec.Id, spec.Label, colX, r, spec.WidthUnits, spec.HeightUnits));
                    }
                    colX += spec.WidthUnits;
                }
            }
            return result;
        }

        public static GameKeysFullLayout ComputeGameKeysLayout(
            IEnumerable<string>? visibleKeys,
            bool showNumberRow,
            bool showMouseButtons)
        {
            var normalized = NormalizeKeyList(visibleKeys);
            var visibleSet = new HashSet<string>(normalized, StringComparer.OrdinalIgnoreCase);

            var blockDefs = new (KeySpec[][] Rows, bool IsMain)[]
            {
                (MainRows, true),
                (NavRows, false),
                (NumpadRows, false)
            };

            var blocks = new List<GameKeysBlockLayout>(3);
            foreach (var (rows, isMain) in blockDefs)
            {
                var block = ComputeBlockLayout(rows, visibleSet, showNumberRow, isMain);
                if (block != null) blocks.Add(block);
            }

            bool showLmb = visibleSet.Contains("LMB");
            bool showRmb = visibleSet.Contains("RMB");
            bool showScr = visibleSet.Contains("SCR");
            bool showMb5 = visibleSet.Contains("MB5");
            bool showMb4 = visibleSet.Contains("MB4");
            bool showMouse = showMouseButtons && (showLmb || showRmb || showScr || showMb5 || showMb4);

            return new GameKeysFullLayout(blocks.ToArray(), showMouse, showLmb, showRmb, showScr, showMb5, showMb4);
        }

        private static GameKeysBlockLayout? ComputeBlockLayout(
            KeySpec[][] rows,
            HashSet<string> visibleSet,
            bool showNumberRow,
            bool isMainBlock)
        {
            var positioned = ComputeBlockPositions(rows)
                .Where(k =>
                {
                    if (!visibleSet.Contains(k.Id)) return false;
                    if (NumberRowKeyIds.Contains(k.Id) && !showNumberRow) return false;
                    return true;
                })
                .ToList();

            if (positioned.Count == 0) return null;

            if (isMainBlock)
            {
                int escIdx = positioned.FindIndex(k => k.Id == "Escape" && k.RowY == 0);
                if (escIdx >= 0)
                {
                    bool hasOtherRow0 = positioned.Any(k => k.RowY == 0 && k.Id != "Escape");
                    bool hasBackQuote = positioned.Any(k => k.Id == "BackQuote");
                    bool hasRow1 = positioned.Any(k => k.RowY == 1);
                    if (!hasOtherRow0 && !hasBackQuote && hasRow1)
                    {
                        var esc = positioned[escIdx];
                        positioned[escIdx] = esc with { ColX = 0.0, RowY = 1, WidthUnits = 1.0 };
                    }
                }

                int spaceIdx = positioned.FindIndex(k => k.Id == "Space");
                if (spaceIdx >= 0)
                {
                    var nonSpace = positioned.Where((_, i) => i != spaceIdx).ToList();
                    if (nonSpace.Count > 0)
                    {
                        double minNonSpaceX = nonSpace.Min(k => k.ColX);
                        double maxNonSpaceRight = nonSpace.Max(k => k.ColX + k.WidthUnits);
                        if (maxNonSpaceRight < 10.0)
                        {
                            var space = positioned[spaceIdx];
                            var leftRow5 = positioned.Where(k => k.RowY == 5 && k.Id != "Space" && k.ColX < space.ColX).ToList();
                            var rightRow5 = positioned.Where(k => k.RowY == 5 && k.Id != "Space" && k.ColX > space.ColX).ToList();

                            double leftNeighborRight = leftRow5.Count > 0 ? leftRow5.Max(k => k.ColX + k.WidthUnits) : 0.0;
                            double rightNeighborLeft = rightRow5.Count > 0 ? rightRow5.Min(k => k.ColX) : double.PositiveInfinity;

                            double spaceLeft = leftNeighborRight > 0
                                ? Math.Max(leftNeighborRight + 0.15, 1.45)
                                : Math.Max(minNonSpaceX, 1.5);
                            double spaceRight = Math.Min(rightNeighborLeft - 0.15, Math.Max(maxNonSpaceRight, spaceLeft + 2.6));
                            double spaceWidth = Math.Clamp(spaceRight - spaceLeft, 2.4, 6.25);

                            positioned[spaceIdx] = space with { ColX = spaceLeft, WidthUnits = spaceWidth };
                        }
                    }
                }
            }

            var occupiedRows = new SortedSet<int>();
            foreach (var k in positioned)
            {
                occupiedRows.Add(k.RowY);
                if (k.HeightUnits > 1.0) occupiedRows.Add(k.RowY + 1);
            }
            var rowRemap = new Dictionary<int, int>();
            int mappedIdx = 0;
            foreach (int origRow in occupiedRows) rowRemap[origRow] = mappedIdx++;

            var remapped = new List<PositionedKey>(positioned.Count);
            foreach (var k in positioned)
            {
                int newRow = rowRemap[k.RowY];
                double newHeight = k.HeightUnits;
                if (k.HeightUnits > 1.0)
                {
                    bool bottomRowHasOtherKey = positioned.Any(other => other.Id != k.Id && other.RowY == k.RowY + 1);
                    newHeight = bottomRowHasOtherKey ? k.HeightUnits : 1.0;
                }
                remapped.Add(k with { RowY = newRow, HeightUnits = newHeight });
            }

            double minX = remapped.Min(k => k.ColX);
            double maxX = remapped.Max(k => k.ColX + k.WidthUnits);
            double minY = remapped.Min(k => (double)k.RowY);
            double maxY = remapped.Max(k => k.RowY + k.HeightUnits);

            double blockW = Math.Max(BaseKeyWidth, (maxX - minX) * CellPitch - KeyGap);
            double blockH = Math.Max(BaseKeyHeight, (maxY - minY) * RowPitch - KeyGap);

            var rects = new GameKeysKeyRect[remapped.Count];
            for (int i = 0; i < remapped.Count; i++)
            {
                var k = remapped[i];
                double left = (k.ColX - minX) * CellPitch;
                double top = (k.RowY - minY) * RowPitch;
                double width = Math.Max(18, k.WidthUnits * CellPitch - KeyGap);
                double height = Math.Max(18, k.HeightUnits * RowPitch - KeyGap);
                double fontSize = k.Label.Length <= 2 ? 10.5 : k.Label.Length <= 4 ? 8.5 : 7.5;
                rects[i] = new GameKeysKeyRect(k.Id, k.Label, left, top, width, height, fontSize);
            }

            return new GameKeysBlockLayout(blockW, blockH, rects);
        }

        public static readonly KeySpec[] MouseKeys =
        {
            new KeySpec("LMB", "左键 L"),
            new KeySpec("RMB", "右键 R"),
            new KeySpec("SCR", "中键/滚轮"),
            new KeySpec("MB5", "前侧键 MB5"),
            new KeySpec("MB4", "后侧键 MB4")
        };

        public static readonly KeySpec[] FilterMouseKeys =
        {
            new KeySpec("Left", "左键 Left"),
            new KeySpec("Right", "右键 Right"),
            new KeySpec("Middle", "中键 Mid"),
            new KeySpec("Back", "后侧键 Back"),
            new KeySpec("Forward", "前侧键 Fwd"),
            new KeySpec("Drag", "拖拽 Drag"),
            new KeySpec("ScrollUp", "上滚 Up"),
            new KeySpec("ScrollDown", "下滚 Down")
        };

        public static string GetCategory(string keyId)
        {
            if (string.IsNullOrEmpty(keyId)) return "other";
            if (keyId is "ShiftLeft" or "ShiftRight" or "ControlLeft" or "ControlRight" or "Alt" or "AltGr" or "MetaLeft" or "MetaRight" or "CapsLock" or "Apps")
                return "modifier";
            if (keyId is "Escape" || (keyId.StartsWith("F", StringComparison.Ordinal) && keyId.Length <= 3 && char.IsDigit(keyId[1])))
                return "function";
            if (keyId.StartsWith("Num", StringComparison.Ordinal) && keyId.Length == 4 && char.IsDigit(keyId[3]))
                return "number";
            if (keyId.StartsWith("Key", StringComparison.Ordinal) && keyId.Length == 4)
                return "letter";
            if (keyId is "UpArrow" or "DownArrow" or "LeftArrow" or "RightArrow")
                return "arrow";
            if (keyId is "PrintScreen" or "ScrollLock" or "Pause" or "Insert" or "Home" or "PageUp" or "Delete" or "End" or "PageDown")
                return "navigation";
            if (keyId.StartsWith("Kp", StringComparison.Ordinal) || keyId == "NumLock")
                return "numpad";
            if (keyId is "LMB" or "RMB" or "SCR" or "MB4" or "MB5" or "Left" or "Right" or "Middle" or "Back" or "Forward" or "Drag" or "ScrollUp" or "ScrollDown")
                return "mouse";
            return "punctuation";
        }

        public static readonly HashSet<string> NumberRowKeyIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Escape", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
            "BackQuote", "Num1", "Num2", "Num3", "Num4", "Num5", "Num6", "Num7", "Num8", "Num9", "Num0",
            "Minus", "Equal", "Backspace"
        };

        public static readonly HashSet<string> MouseKeyIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "LMB", "RMB", "SCR", "MB4", "MB5"
        };

        private static readonly Lazy<IReadOnlyList<string>> AllKeyIdsLazy = new Lazy<IReadOnlyList<string>>(() =>
            MainRows.SelectMany(r => r)
                .Concat(NavRows.SelectMany(r => r))
                .Concat(NumpadRows.SelectMany(r => r))
                .Concat(MouseKeys)
                .Where(k => !k.IsSpacer && !string.IsNullOrEmpty(k.Id))
                .Select(k => k.Id)
                .Distinct(StringComparer.Ordinal)
                .ToList());

        public static IReadOnlyList<string> AllKeyIds => AllKeyIdsLazy.Value;

        public static string NormalizeLegacyKeyId(string id) => id switch
        {
            "Shift" => "ShiftLeft",
            "Ctrl" => "ControlLeft",
            _ => id
        };

        public static List<string> NormalizeKeyList(IEnumerable<string>? keys)
        {
            if (keys == null) return GameKeysSettings.CreateDefaultVisibleKeys();
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in keys)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var normalized = NormalizeLegacyKeyId(raw.Trim());
                if (seen.Add(normalized))
                {
                    result.Add(normalized);
                }
            }
            return result;
        }
    }
}
