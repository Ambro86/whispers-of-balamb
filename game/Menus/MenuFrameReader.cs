using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Ff8.Accessibility.Menus;

internal readonly record struct MenuOwner(uint Loop, uint Module, uint Update, uint State);
internal readonly record struct MenuFocus(MenuOwner Owner, int X, int Y, string Text, string Context = null)
{
    internal string SeeDRank { get; init; }
    // Descriptions belong to the selected row. A dialog or page heading
    // is separate context and may need to precede the available choices.
    internal bool SelectionHelp { get; init; }
}
internal readonly record struct MenuText(int X, int Y, int EndX, ushort Palette, string Text, bool Page = false);
internal readonly record struct MenuCursor(int X, int Y);

internal static class MenuFrameReader
{
    // The retail sysfnt glyph indices follow the FFVIII text encoding starting
    // at byte 0x20. Pairs share a single sprite. These are font cells, not text
    // guessed from the in-game language or from the index of a menu row.
    private const string BasicGlyphs = " 0123456789%/:!?…+-=*&“”() .,~";
    private const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
    private const string Accents = "ÀÁÂÄÇÈÉÊËÌÍÎÏÑÒÓÔÖÙÚÛÜŒßàáâäçèéêëìíîïñòóôöùúûüœ";
    private static readonly string[] Pairs =
    {
        "in", "e ", "ne", "to", "re", "HP", "l ", "ll", "GF", "nt", "il", "o ",
        "ef", "on", " w", " r", "wi", "fi", "EC", "s ", "ar", "FE", " S", "ag"
    };
    // Two-letter codes 0xe8..0xff in the Polish menu and battle text.
    private static readonly string[] PolishPairs =
    {
        "a ", "ni", "zy", "ie", "cz", "ia", "y ", " m", "ra", "mi", " p", "e ",
        "rz", " G", "GF", "en", "na", " o", "je", " n", "Fa", " w", "o ", " z"
    };

    internal static MenuOwner GetOwner(byte[] frame) =>
        new(Dword(frame, 8), Dword(frame, 12), Dword(frame, 16), Dword(frame, 20));

    internal static List<MenuText> ReadText(byte[] frame)
    {
        var rows = new List<MenuText>();
        uint count = Dword(frame, 28);
        if (count > MenuCapture.MaxGlyphs) return rows;

        var text = new StringBuilder();
        int startX = 0, previousX = 0, previousY = 0;
        ushort palette = 0;
        uint run = 0;
        for (int i = 0; i < count; i++)
        {
            int offset = MenuCapture.GlyphStart + i * MenuCapture.GlyphSize;
            int x = Short(frame, offset), y = Short(frame, offset + 2);
            ushort color = Word(frame, offset + 6);
            uint currentRun = Dword(frame, offset + 8);
            if (currentRun != run || y != previousY || color != palette || x - previousX > 20)
            {
                AddRow(rows, text, startX, previousY, previousX, palette, (run & 0x80000000) != 0);
                startX = x;
            }

            text.Append(DecodeCell(Word(frame, offset + 4)));
            previousX = x;
            previousY = y;
            palette = color;
            run = currentRun;
        }
        AddRow(rows, text, startX, previousY, previousX, palette, (run & 0x80000000) != 0);
        return rows;
    }

    internal static List<MenuCursor> ReadCursors(byte[] frame, bool includePinned = false)
    {
        var cursors = new List<MenuCursor>();
        uint count = Dword(frame, 24);
        if (count > MenuCapture.MaxCursors) return cursors;
        for (int i = 0; i < count; i++)
        {
            int offset = MenuCapture.HeaderSize + i * MenuCapture.CursorSize;
            byte flags = frame[offset + 4];
            if ((!includePinned && (flags & 0x80) != 0) || Word(frame, offset + 6) == 0) continue;
            // Restore the text anchor from the upper-left of the hand sprite.
            var cursor = new MenuCursor(Short(frame, offset) + 26, Short(frame, offset + 2) - 3);
            if (!cursors.Contains(cursor)) cursors.Add(cursor);
        }
        return cursors;
    }

    internal static bool HasSpaceAt(byte[] frame, MenuCursor cursor)
    {
        uint count = Dword(frame, 28);
        if (count > MenuCapture.MaxGlyphs) return false;
        for (int i = 0; i < count; i++)
        {
            int offset = MenuCapture.GlyphStart + i * MenuCapture.GlyphSize;
            if (Short(frame, offset) == cursor.X && Short(frame, offset + 2) == cursor.Y &&
                Word(frame, offset + 4) is 0 or 0x1a) return true;
        }
        return false;
    }

    internal static string ReadLine(IEnumerable<MenuText> text, int y, int left, int right) =>
        string.Join(" ", text.Where(row => row.Y == y && row.X >= left && row.EndX <= right)
            .OrderBy(row => row.X).DistinctBy(row => (row.X, row.Text)).Select(row => row.Text));

    internal static MenuFocus? FindFocus(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors,
        bool allowNumericLabel = true)
    {
        MenuFocus? match = null;
        foreach (MenuCursor cursor in cursors)
        {
            var candidates = rows.Where(row => Math.Abs(row.Y - cursor.Y) <= 3 &&
                    row.X >= cursor.X - 8 && row.X <= cursor.X + 22)
                .OrderBy(row => Math.Abs(row.Y - cursor.Y))
                .ThenBy(row => Math.Abs(row.X - cursor.X))
                .ToArray();
            if (candidates.Length == 0) continue;

            MenuText first = candidates[0];
            if (!allowNumericLabel && first.Text.All(char.IsDigit)) return null;
            if (candidates.Any(row => row.X == first.X && row.Y == first.Y && row.Text != first.Text)) continue;
            string label = first.Text;
            foreach (MenuText detail in rows.Where(row => row.Y == first.Y && row.X > first.EndX &&
                         row.X - first.EndX <= 100 && row.Palette == first.Palette &&
                         row.Text.Any(char.IsDigit) && row.Text.All(IsNumericDetail))
                         .OrderBy(row => row.X).Take(2))
            {
                if (cursors.Any(other => other != cursor && other.Y == cursor.Y && other.X <= detail.X &&
                    other.X > first.X)) break;
                label += ", " + detail.Text;
            }

            var focus = new MenuFocus(owner, first.X, first.Y, label);
            if (match != null && match != focus) return null;
            match = focus;
        }
        return match;
    }

    private static bool IsNumericDetail(char value) =>
        char.IsDigit(value) || value is ' ' or '-' or '+' or '%' or '/' or ',' or '.' or ':';

    private static void AddRow(List<MenuText> rows, StringBuilder buffer, int x, int y, int lastX, ushort palette, bool page)
    {
        string line = buffer.ToString().Trim();
        buffer.Clear();
        if (line.Length > 0) rows.Add(new MenuText(x, y, lastX + 4, palette, line, page));
    }

    // Both rendered menu glyphs and field-window bytes are decoded on the
    // capture worker. The font belongs to the game, not the speech preference.
    [ThreadStatic] internal static bool PolishFont;

    internal static string DecodeCell(int cell)
    {
        if (cell < BasicGlyphs.Length) return BasicGlyphs[cell].ToString();
        if (cell >= 0x25 && cell < 0x25 + Letters.Length) return Letters[cell - 0x25].ToString();
        if (cell >= 0x59 && cell < 0x59 + Accents.Length)
        {
            if (PolishFont)
            {
                return cell switch
                {
                    0x5a => "Ż", 0x5b => "Ź", 0x5c => "Ą", 0x5d => "Ć", 0x66 => "Ó",
                    0x6a => "Ń", 0x6d => "Ę", 0x6e => "Ł", 0x70 => "Ś", 0x71 => "ć",
                    0x72 => "ź", 0x73 => "ż", 0x76 => "ń", 0x77 => "ś", 0x7f => "ą",
                    0x80 => "ó", 0x81 => "ę", 0x84 => "ł", _ => Accents[cell - 0x59].ToString()
                };
            }
            return Accents[cell - 0x59].ToString();
        }
        if (cell >= 0xc8 && cell < 0xc8 + Pairs.Length) return (PolishFont ? PolishPairs : Pairs)[cell - 0xc8];
        return cell switch
        {
            0x1e => "”", 0x1f => "“", 0x20 => "'", 0x21 => "#", 0x22 => "$", 0x23 => "'", 0x24 => "_", 0x89 => "[",
            0x8a => "]", 0x95 => ";", 0x98 => "x", 0x9c => " degrees", 0x9f => "-",
            0xa0 => "«", 0xa1 => "»", 0xa2 => "+/-", 0xa6 => "VI", 0xa7 => "II", 0xa8 => "¡",
            0xa9 => "TM", 0xaa => "<", 0xab => ">", 0xac => "GA", 0xad => "ME", 0xae => "FOL",
            0xaf => "DE", 0xb0 => "ER", 0xb1 => "SLO", 0xb2 => "OT", _ => ""
        };
    }

    private static uint Dword(byte[] frame, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(frame.AsSpan(offset));
    private static ushort Word(byte[] frame, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(frame.AsSpan(offset));
    private static short Short(byte[] frame, int offset) => BinaryPrimitives.ReadInt16LittleEndian(frame.AsSpan(offset));
}
