using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Ff8.Accessibility.Navigation;
using static Ff8.Accessibility.Menus.MenuFrameReader;

namespace Ff8.Accessibility.Menus;

internal sealed class PartyMenuDetails(GuestMemory memory, TextWindowReader windows)
{
    internal const uint MagicUpdate = 0x004f02f0;
    internal const uint PartyJunctionUpdate = 0x004e8b50;
    internal const uint RefineUpdate = 0x004d7410;
    internal const uint GuardianForceUpdate = 0x004d2a00;
    private const uint PartyJunctionSlotMask = 0x01d75599;
    private const uint Characters = 0x01cfe0e8;
    private const uint GuardianForces = 0x01cfdca8;
    private const uint AngeloLearning = 0x01cfe772;
    private const uint AngeloKernelRecords = 0x01d2bafc;
    private const uint AngeloKernelText = 0x01d2bb14;
    private const uint StatusModeFlags = 0x01d7d972;
    private static readonly string[] CharacterNames =
    {
        "Squall", "Zell", "Irvine", "Quistis", "Rinoa", "Selphie", "Seifer", "Edea", "Laguna", "Kiros", "Ward"
    };
    private static readonly string[] JunctionStats =
    {
        "HP", "Strength", "Vitality", "Magic", "Spirit", "Speed", "Evasion", "Hit", "Luck"
    };

    private static readonly string[] Elements = { "Fire", "Ice", "Thunder", "Earth", "Poison", "Wind", "Water", "Holy" };
    private static readonly string[] StatusEffects =
    {
        "Death", "Poison", "Petrify", "Darkness", "Silence", "Berserk", "Zombie", "Sleep", "Slow", "Stop",
        "Curse", "Confuse", "Drain"
    };

    internal MenuFocus? Read(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors, byte absorbMask = 0) => owner.Update switch
    {
        0x004c0cf0 => ReadPartyTarget(owner, rows, cursors),
        0x004c9060 when owner.State == 9 => ReadBook(owner, rows, cursors, false),
        0x004c9cb0 => ReadHelpAndFocus(owner, rows, cursors, 34),
        0x004cba50 => ReadSwitch(owner, rows, cursors),
        0x004ce080 => ReadStatus(owner, rows, cursors, absorbMask),
        GuardianForceUpdate => ReadGuardianForce(owner, rows, cursors),
        0x004d4d30 => ReadPage(owner, rows, cursors, true),
        0x004d5f10 when owner.State == 7 => ReadCharacterReport(owner, rows, cursors) ?? ReadPage(owner, rows, cursors, true),
        RefineUpdate => ReadRefine(owner, rows, cursors),
        0x004e77a0 => ReadHelpAndFocus(owner, rows, cursors, 38),
        MagicUpdate => ReadMagic(owner, rows, cursors),
        _ => null
    };

    private static MenuFocus? ReadPartyTarget(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors)
    {
        // The width and left edge of the centered notice depend on the language.
        if (owner.State == 0x13 && cursors.Count == 0)
        {
            string notice = ReadLine(rows, 102, 40, 260);
            if (notice.Length > 0) return new MenuFocus(owner, 112, 102, notice);
        }

        if (owner.State != 0xa || cursors.Count != 1 || cursors[0].X != 38) return null;
        int y = cursors[0].Y + 2;
        string name = ReadLine(rows, y, 40, 120);
        string level = ReadLine(rows, y + 2, 130, 170);
        string hp = ReadFraction(ReadLine(rows, y + 2, 175, 255));
        // A solo party can start on an empty row. Require another visible
        // party member before reporting a blank slot during the opening fade.
        if (y is 44 or 70 or 96 && name.Length == 0 && level.Length == 0 && hp == null &&
            rows.Any(r => r.X == 40 && r.Y is 44 or 70 or 96 && r.Y != y))
            return new MenuFocus(owner, 40, y, $"Empty party slot {(y - 44) / 26 + 1}",
                "Use Up or Down to select a character") { SelectionHelp = true };
        return name.Length > 0 && level.Length > 0 && hp != null
            ? new MenuFocus(owner, 40, y, $"{name}, level {level}, HP {hp}")
            : null;
    }

    internal MenuFocus? ReadItemTarget(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors)
    {
        if (!memory.Byte(owner.Module + 0x64, out byte gfTargets) ||
            !memory.Dword(owner.Module + 0x38, out uint mask)) return null;
        string help = ReadLine(rows, 38, 40, 365);
        if (owner.State == 0x10)
        {
            return ReadAllItemTargets(owner, rows, gfTargets != 0, mask, help);
        }

        if (!memory.Word(owner.Module + 0x58, out ushort cell)) return null;
        if (gfTargets != 0)
        {
            // The GF names on this panel are rendered separately from the menu text.
            if (cell >= 16 || (mask & (1u << (16 + cell))) == 0) return null;
            int x = 196 + cell % 2 * 82;
            int y = 64 + cell / 2 * 13;
            string level = ReadLine(rows, 184, 226, 286);
            string hp = ReadFraction(ReadLine(rows, 199, 223, 315));
            if (!cursors.Contains(new MenuCursor(x, y)) ||
                level.Length == 0 || !level.All(char.IsDigit) || hp == null ||
                !windows.TryReadLabel(GuardianForces + cell * 0x44u, out string name)) return null;
            return new MenuFocus(owner, x, y, $"{name}, level {level}, HP {hp}", help);
        }

        if ((mask & 0xffff0000) != 0 || cell >= BitOperations.PopCount(mask)) return null;
        int characterY = 66 + cell * 13;
        if (!cursors.Contains(new MenuCursor(200, characterY))) return null;
        string character = ReadLine(rows, characterY, 200, 300);
        string currentHp = ReadLine(rows, characterY + 2, 304, 355);
        return character.Length > 0 && currentHp.Length > 0 && currentHp.All(char.IsDigit)
            ? new MenuFocus(owner, 200, characterY, $"{character}, {currentHp} HP", help)
            : null;
    }

    internal MenuFocus? ReadPartyJunction(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors)
    {
        if (owner.State == 0xb && cursors.Count == 0 &&
            rows.Any(row => row.X == 98 && row.Y == 115 && row.Text == "The junction party has not been set"))
            return new MenuFocus(owner, 98, 115, "The junction party has not been set");

        string help = ReadLine(rows, 38, 40, 365);
        bool assigningParty = help == "Set junction party";
        if (!assigningParty && help != "Exchanges all that is junctioned") return null;
        string guidance = help + ".";
        var tab = new MenuCursor(assigningParty ? 50 : 136, 13);
        if (!cursors.Contains(tab)) return null;

        // The game draws the tabs and portraits as artwork. The active hand and
        // the accompanying text identify which visible controls have focus.
        if (owner.State == 9 && cursors.Count == 1)
            return new MenuFocus(owner, tab.X, tab.Y, assigningParty ? "Party Junction" : "Junction Exchange", guidance);
        if (owner.State == 0x12 && cursors.Count == 1)
            return ReadPartyJunctionPreview(owner, rows);
        bool hasSlots = memory.Byte(PartyJunctionSlotMask, out byte slots) && slots is 1 or 3 or 5 or 7;
        if (owner.State == 7 && assigningParty && cursors.Count == 3)
        {
            var recipient = cursors.Find(cursor => cursor is { X: 54, Y: 76 or 126 or 176 });
            string name = ReadLine(rows, 184, 200, 305);
            if (recipient == default || name.Length == 0) return null;
            int assignment = name.IndexOf('(');
            if (assignment > 0 && name.EndsWith(')'))
                name = name[..assignment] + ", currently " + name[(assignment + 1)..^1];
            string choice;
            if (recipient.Y == 76)
                choice = name + ", assignment locked";
            else
            {
                string source = hasSlots ? ReadPartyJunctionSource(owner, cursors, slots) : null;
                choice = source switch
                {
                    null => "Assign to " + name,
                    "" => "Clear " + name,
                    _ => $"Assign {source} to {name}"
                };
            }
            return new MenuFocus(owner, recipient.X, recipient.Y, choice, guidance);
        }

        bool choosingExchangeTarget = owner.State == 5 && !assigningParty;
        if ((owner.State != 3 && !choosingExchangeTarget) || cursors.Count != (choosingExchangeTarget ? 3 : 2))
            return null;
        var selected = cursors.Find(cursor => cursor is { X: 142, Y: 76 or 126 or 176 } or
            { X: 208 or 246 or 284 or 322, Y: 78 or 133 });
        if (selected == default) return null;
        string character = ReadLine(rows, 184, 200, 305);
        string level = ReadLine(rows, 184, 330, 370);
        string health = ReadFraction(ReadLine(rows, 200, 226, 368));
        int dreamSlot = hasSlots && selected.X == 142 ? PartyJunctionSlotAt(slots, selected.Y) : -1;
        string dreamName = dreamSlot >= 0 ? PartyJunctionName(8 + dreamSlot) : null;
        if (character.Length == 0 && level.Length == 0 && health == null)
        {
            string empty = dreamName == null ? "Empty junction slot" : $"{dreamName}, no junction assigned";
            if (!assigningParty) empty += ", unavailable";
            return new MenuFocus(owner, selected.X, selected.Y, empty, guidance);
        }
        if (character.Length == 0 || level.Length == 0 || !level.All(char.IsAsciiDigit) || health == null) return null;
        string details = $"{character}, level {level}, HP {health}";
        if (dreamName != null) details = $"{dreamName}. {details}";
        if (choosingExchangeTarget)
            details = cursors.Contains(new MenuCursor(selected.X - 4, selected.Y - 4))
                ? details + ". Already selected"
                : "Exchange with " + details;
        return new MenuFocus(owner, selected.X, selected.Y, details, guidance);
    }

    private string ReadPartyJunctionSource(MenuOwner owner, List<MenuCursor> cursors, byte slots)
    {
        if (!memory.Byte(owner.Module + 0x32, out byte side) || side > 1) return null;
        uint address;
        if (side == 0)
        {
            if (!memory.Byte(owner.Module + 0x34, out byte cell) || cell >= 8 ||
                !cursors.Contains(new MenuCursor(208 + cell % 4 * 38, 78 + cell / 4 * 55))) return null;
            address = owner.Module + 0x3bu + cell;
        }
        else
        {
            if (!memory.Byte(owner.Module + 0x35, out byte slot) || slot >= 3 || (slots & (1 << slot)) == 0 ||
                !cursors.Any(cursor => cursor.X == 142 && PartyJunctionSlotAt(slots, cursor.Y) == slot)) return null;
            address = owner.Module + 0x38u + slot;
        }
        if (!memory.Byte(address, out byte character)) return null;
        return character < 8 ? PartyJunctionName(character) : character == 0xff ? "" : null;
    }

    // The renderer packs the visible portraits when a dream party member is absent.
    private static int PartyJunctionSlotAt(byte slots, int y)
    {
        if (y is not (76 or 126 or 176)) return -1;
        int row = (y - 76) / 50;
        for (int slot = 0; slot < 3; slot++)
        {
            if ((slots & (1 << slot)) == 0) continue;
            if (row == 0) return slot;
            row--;
        }
        return -1;
    }

    private string PartyJunctionName(int character) => windows.TryReadName(0x30 + character, out string name) ? name :
        character is 0 or 4 ? null : CharacterNames[character];

    private static MenuFocus? ReadPartyJunctionPreview(MenuOwner owner, List<MenuText> rows)
    {
        string name = ReadLine(rows, 57, 79, 195);
        string level = ReadLine(rows, 75, 120, 180);
        string health = ReadCharacterOverviewHp(rows);
        if (name.Length == 0 || level.Length == 0 || !level.All(char.IsAsciiDigit) || health == null) return null;

        var details = new List<string> { $"{name}, level {level}, HP {health}" };
        string commands = ReadColumn(63, 115, 278);
        string weapon = ReadLine(rows, 128, 209, 365);
        string abilities = ReadColumn(151, 220, 209);
        if (commands.Length > 0) details.Add("Commands. " + commands);
        if (weapon.Length > 0) details.Add("Weapon. " + weapon);
        if (abilities.Length > 0) details.Add("Abilities. " + abilities);
        return new MenuFocus(owner, 79, 57, string.Join(". ", details), "Junction preview.");

        string ReadColumn(int top, int bottom, int left) => string.Join(", ", rows
            .Where(row => row.Y >= top && row.Y <= bottom && row.X >= left)
            .Select(row => row.Y).Distinct().OrderBy(y => y).Select(y => ReadLine(rows, y, left, 365)));
    }

    private MenuFocus? ReadAllItemTargets(MenuOwner owner, List<MenuText> rows, bool gf, uint mask, string help)
    {
        if (mask == 0 || (gf ? (mask & 0xffff) != 0 : (mask >> 16) != 0)) return null;
        var names = new List<string>();
        int count = BitOperations.PopCount(mask);
        if (!gf)
        {
            for (int row = 0; row < count; row++)
            {
                string name = ReadLine(rows, 66 + row * 13, 200, 300);
                if (name.Length == 0) return null;
                names.Add(name);
            }
            return new MenuFocus(owner, 200, 66, "All targets. " + string.Join(", ", names), help);
        }

        if (help.Length == 0) return null;
        for (int slot = 0; slot < 16; slot++)
        {
            if ((mask & (1u << (slot + 16))) == 0) continue;
            if (!windows.TryReadLabel(GuardianForces + (uint)slot * 0x44, out string name)) return null;
            names.Add(name);
        }
        return new MenuFocus(owner, 196, 64, "All targets. " + string.Join(", ", names), help);
    }

    private static MenuFocus? ReadSwitch(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors)
    {
        if (owner.State == 0xe && cursors.Count == 0 &&
            rows.Any(row => row.X == 121 && row.Y == 115 && row.Text == "The party has not been set"))
            return new MenuFocus(owner, 121, 115, "The party has not been set");

        string help = ReadLine(rows, 38, 40, 350);
        bool formingParty = owner.State == 2 && help == "Please make a party of 3";
        if (owner.State == 0xc && cursors.Count == 1 && cursors[0].Y == 13)
        {
            // These two tabs are background art. The rendered hand and help
            // text identify which tab owns the current controls.
            if (cursors[0].X == 50 && help == "Please make a party of 3")
                return new MenuFocus(owner, 50, 13, "Switch Member", help);
            if (cursors[0].X == 141 && help == "Exchanges all that is junctioned")
                return new MenuFocus(owner, 141, 13, "Junction Exchange", help);
        }
        if (owner.State == 2 && cursors.Count == 1 && (formingParty || help == "Exchanges all that is junctioned"))
        {
            MenuCursor portrait = cursors[0];
            bool partySlot = portrait is { X: 38, Y: 76 or 126 or 176 };
            if (partySlot || portrait.X is >= 208 and <= 350)
            {
                // The detail panel renders the selected active or reserve character.
                string character = ReadLine(rows, 184, 200, 305);
                string rank = ReadLine(rows, 184, 330, 370);
                string health = ReadFraction(ReadLine(rows, 200, 226, 368));
                if (character.Length > 0 && rank.Length > 0 && rank.All(char.IsAsciiDigit) && health != null &&
                    (!partySlot || character == ReadLine(rows, portrait.Y - 12, 71, 149)))
                    return new MenuFocus(owner, portrait.X, portrait.Y, $"{character}, level {rank}, HP {health}", help + ".");
                if (formingParty && portrait is { X: 246 or 284 or 322, Y: 133 } &&
                    character.Length == 0 && rank.Length == 0 && health == null)
                    return new MenuFocus(owner, portrait.X, portrait.Y, "Empty reserve slot", help);
            }
        }

        if (cursors.Count != 1 || cursors[0].X is not (38 or 202) || cursors[0].Y < 67)
            return ReadHelpAndFocus(owner, rows, cursors, 38);
        MenuCursor hand = cursors[0];
        int x = hand.X == 38 ? 71 : 235;
        int y = hand.Y - 12;
        string name = ReadLine(rows, y, x, x + 78);
        if (formingParty && hand.X == 38 && hand.Y is 76 or 126 or 176 && name.Length == 0 &&
            rows.Any(row => row.X == 71 && row.Y is 64 or 114 && row.Text.Any(char.IsLetter)))
            return new MenuFocus(owner, x, y, "Empty party slot", help);
        string level = ReadLine(rows, y + 18, x + 40, x + 85);
        string hp = ReadFraction(ReadLine(rows, y + 36, x + 33, x + 111));
        return name.Length > 0 && level.Length > 0 && hp != null
            ? new MenuFocus(owner, x, y, $"{name}, level {level}, HP {hp}", formingParty ? help : null)
            : null;
    }

    private MenuFocus? ReadStatus(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors, byte absorbMask)
    {
        if (owner.State != 3 || !memory.Byte(owner.Module + 0x39, out byte page))
            return ReadHelpAndFocus(owner, rows, cursors, 38);
        if (!memory.Word(owner.Module + 0x2c, out ushort slide) || slide != 0) return null;
        if (page == 3)
        {
            if (!memory.Byte(owner.Module + 0x36, out byte character) || character > 10) return null;
            if (character == 4 && memory.Word(StatusModeFlags, out ushort flags) && (flags & 0x80) == 0)
                return ReadAngeloStatus(owner, rows, cursors);
            return ReadLimitStatus(owner, rows, cursors, character);
        }
        if (cursors.Count != 0) return ReadHelpAndFocus(owner, rows, cursors, 38);
        string name = ReadLine(rows, 57, 79, 170);
        if (name.Length == 0) return null;
        var detail = new List<string> { name };
        if (page == 1)
        {
            detail.Add("Elemental defense");
            AddColumn(detail, rows, Elements, 0, 4, 66, 215, 245, true, absorbMask);
            AddColumn(detail, rows, Elements, 4, 4, 66, 307, 340, true, absorbMask);
            detail.Add("Status defense");
            AddColumn(detail, rows, StatusEffects, 1, 6, 139, 215, 245, true);
            AddColumn(detail, rows, StatusEffects, 0, 1, 126, 307, 340, true);
            AddColumn(detail, rows, StatusEffects, 7, 6, 139, 307, 340, true);
            if (detail.Count != 24) return null;
        }
        else if (page == 0)
        {
            if (!AddCharacterTotals(detail, rows)) return null;
            AddColumn(detail, rows, JunctionStats, 1, 4, 162, 64, 111, false);
            AddColumn(detail, rows, new[] { "Speed", "Luck", "Evasion", "Hit" }, 0, 4, 162, 140, 173, false);
            string weapon = ReadLine(rows, 128, 209, 350);
            if (weapon.Length > 0) detail.Add("Weapon " + weapon);
            string commands = string.Join(", ", rows.Where(row => row.X == 278 && row.Y is >= 63 and <= 102)
                .OrderBy(row => row.Y).Select(row => row.Text).Distinct());
            if (commands.Length > 0) detail.Add("Commands. " + commands);
            string abilities = string.Join(", ", rows.Where(row => row.X >= 205 && row.Y is >= 151 and <= 208 &&
                row.Text.Any(char.IsLetter)).OrderBy(row => row.Y).Select(row => row.Text).Distinct());
            if (abilities.Length > 0) detail.Add("Abilities. " + abilities);
        }
        else if (page == 2)
        {
            detail.Add("Guardian Force compatibility");
            int character = FindCharacter(name);
            if (character < 0) return null;
            memory.Word(Characters + (uint)character * 0x98 + 0x58, out ushort junctioned);
            foreach (var gf in rows.Where(row => row.X == 50 && row.Y is >= 105 and <= 209 && (row.Y - 105) % 13 == 0)
                         .OrderBy(row => row.Y))
            {
                for (int id = 0; id < 16; id++)
                {
                    if (!windows.TryReadLabel(GuardianForces + (uint)id * 0x44, out string label) || label != gf.Text) continue;
                    string value = ReadCompatibility(character, id);
                    detail.Add(label + ((junctioned & (1 << id)) != 0 ? ", junctioned" : "") +
                        (value == null ? "" : ", " + value));
                    break;
                }
            }
            if (detail.Count <= 2) return null;
        }
        else return ReadPage(owner, rows, cursors, false);

        return new MenuFocus(owner, 0, page, string.Join(". ", detail));
    }

    // The fourth Status page has its own hand, over a still-rendered stat sheet.
    // 4ce8a0 packs only learned entries. 4ce080 indexes that list after the
    // setting rows, and keeps a separate cursor for each character.
    private MenuFocus? ReadLimitStatus(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors, byte character)
    {
        if (!memory.Word(owner.Module + 0x34, out ushort open) || open != 0x1000 ||
            !memory.Byte(0x01d7d7a0, out byte id) || id > 10 ||
            !memory.Byte(0x01cfe0f0 + character * 0x98u, out byte actual) || id != actual ||
            !memory.Byte(0x01d7d7a4, out byte layout) || layout > 3 ||
            !memory.Byte(0x01d7d7a5, out byte count) || count > 36) return null;

        string name = ReadLine(rows, 57, 79, 170);
        if (name.Length == 0) return null;
        string context = name + ". Limit Break.";
        if (count == 0 && cursors.Count == 0)
            return new MenuFocus(owner, 0, 3, context + " No entries.");
        uint selection = owner.Module + 0x41u + id;
        if (cursors.Count != 1 || !memory.Byte(selection, out byte index) || index >= count) return null;
        var hand = cursors[0];
        bool setting = layout == 0 && index < 4 || layout == 1 && index == 0;
        int column = layout is 0 or 3 ? index % 2 : 0;
        int line = (layout is 0 or 3 ? index / 2 : index) - (layout == 0 ? 2 : layout == 1 ? 1 : 0);
        if (setting)
        {
            if (hand.X != 48 || hand.Y != (layout == 0 ? 125 + index / 2 * 17 : 60)) return null;
        }
        else
        {
            if (!memory.Word(0x01d7d7ac, out ushort left) || !memory.Word(0x01d7d7ae, out ushort top) ||
                !memory.Word(0x01d7d7b0, out ushort width) || !memory.Word(0x01d7d7b2, out ushort height) ||
                hand.X != left + column * width || hand.Y != top + line * height) return null;
        }

        string label = rows.FirstOrDefault(row => row.X == hand.X && row.Y == hand.Y).Text;
        if (string.IsNullOrWhiteSpace(label)) return null;
        if (setting)
        {
            string value = LimitSetting(rows, hand.Y);
            if (value == null) return null;
            label += ", " + value;
        }
        else if (layout == 1 && id == 1 && ReadDuelInputs(index, label) is string buttons)
            label += ". " + buttons;

        string help = ReadLine(rows, 38, 40, 365);
        if (!memory.Byte(selection, out byte current) || current != index ||
            !memory.Byte(owner.Module + 0x39, out byte page) || page != 3 ||
            !memory.Byte(owner.Module + 0x36, out byte live) || live != character) return null;
        return new MenuFocus(owner, hand.X, hand.Y, help.Length == 0 ? label : label + ". " + help, context);
    }

    internal static string LimitSetting(List<MenuText> rows, int y)
    {
        // The highlighted choice has palette 7. Auto can disable both indicator choices.
        // Card on the underlying main menu also occupies Y 60, at X 277.
        var options = rows.Where(row => row.Y == y && row.X is >= 208 and < 360 && row.X != 277).ToArray();
        if (options.Length != 2) return null;
        if (options.All(row => row.Palette == 0x3812)) return "unavailable";
        return options.Count(row => row.Palette == 0x39d2) == 1
            ? options.First(row => row.Palette == 0x39d2).Text : null;
    }

    private string ReadDuelInputs(byte index, string renderedName)
    {
        if (index is < 1 or > 10 || !memory.Byte(0x01d7d750u + index - 1, out byte move) || move >= 10)
            return null;
        uint record = BattleActionSpeech.DuelMoves + (uint)move * 0x20;
        if (!memory.Word(record, out ushort offset) || offset == 0xffff ||
            !memory.Dword(BattleActionSpeech.DuelNames, out uint bank) ||
            !windows.TryReadLabel(BattleActionSpeech.KernelNames + bank + offset, out string name) ||
            name != renderedName) return null;
        var words = new ushort[5];
        for (int i = 0; i < words.Length; i++)
            if (!memory.Word(record + 0x10 + (uint)i * 2, out words[i])) return null;
        return DuelInputs(words);
    }

    internal static string DuelInputs(ReadOnlySpan<ushort> words)
    {
        // Match 4cd190. Bits 8-11 are flags, including a simultaneous second icon.
        var steps = new List<string>(5);
        foreach (ushort word in words)
        {
            if (word == 0xffff) break;
            int mask = word & 0xf0ff;
            if (BitOperations.PopCount((uint)mask) != ((word & 0x800) == 0 ? 1 : 2)) return null;
            var icons = new List<string>(2);
            for (int bit = 0; bit < 16; bit++)
            {
                if ((mask & (1 << bit)) == 0) continue;
                if (TextWindowReader.DuelControlName((byte)(0x80 + bit)) is not string action) return null;
                icons.Add(action);
            }
            steps.Add(string.Join(" + ", icons));
        }
        return steps.Count == 0 ? null : string.Join(", ", steps);
    }

    private MenuFocus? ReadAngeloStatus(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors)
    {
        if (!memory.Byte(owner.Module + 0x36, out byte character) || character != 4 ||
            !memory.Word(owner.Module + 0x34, out ushort open) || open != 0x1000 ||
            !memory.Word(owner.Module + 0x2c, out ushort slide) || slide != 0 ||
            !memory.Byte(owner.Module + 0x3a, out byte markedSkill) ||
            !memory.Word(AngeloLearning, out ushort skills) ||
            !memory.Dword(AngeloKernelRecords, out uint records) || records == 0 ||
            !memory.Dword(AngeloKernelText, out uint bank) || bank == 0 ||
            !windows.TryReadName(0x40, out string companion) || ReadLine(rows, 163, 40, 133) != companion)
            return null;

        // The same mask and table entries control the drawn skill rows and
        // their 64-pixel bars. Match each row to its rendered name first.
        if (cursors.Count > 1 || cursors.Count == 1 && cursors[0].X != 132) return null;
        int visible = (skills & 0xff) | (skills >> 8);
        int row = 0;
        var detail = new List<string>();
        MenuFocus? focus = null;
        for (int skill = 0; skill < 8; skill++)
        {
            int bit = 1 << skill;
            if ((visible & bit) == 0) continue;
            uint record = records + (uint)(skill * 8);
            int y = 106 + row++ * 13;
            string name = ReadLine(rows, y, 136, 277);
            if (!memory.Word(record, out ushort label) || name.Length == 0 || name != windows.ReadPageText(bank + label) ||
                !memory.Byte(record + 4, out byte total) || total == 0 ||
                !memory.Byte(AngeloLearning + 2 + (uint)skill, out byte left)) return null;

            int width = Math.Clamp((total - left) * 64 / total, 0, left == 0 ? 64 : 63);
            string description = name + ((skills & bit) != 0 ? ", learned" : $", {(width * 100 + 32) / 64} percent learned");
            if (markedSkill == skill && (skills & bit) == 0) description += ", training";
            if (cursors.Count == 1 && cursors[0].Y == y)
            {
                string help = ReadLine(rows, 38, 40, 365);
                focus = new MenuFocus(owner, 136, y, help.Length == 0 ? description : description + ". " + help, companion + ".");
            }
            detail.Add(description);
        }

        if (detail.Count == 0 || !memory.Byte(owner.Module + 0x3a, out byte liveSelection) || liveSelection != markedSkill ||
            !memory.Word(AngeloLearning, out ushort liveSkills) || liveSkills != skills) return null;

        return cursors.Count == 1 ? focus :
            new MenuFocus(owner, 136, 106, companion + ". " + string.Join(". ", detail));
    }

    private static void AddColumn(List<string> destination, List<MenuText> rows, string[] names, int first, int count,
        int y, int left, int right, bool percent, byte absorbMask = 0)
    {
        for (int i = 0; i < count; i++)
        {
            int line = y + i * 13;
            string number = ReadLine(rows, line, left, right);
            if (number.Length == 0) continue;
            bool hasPercent = percent || rows.Any(row => row.Y is >= 162 and <= 203 && row.Y == line + 2 &&
                row.X >= left && row.X <= right && row.Text == "%");
            string absorption = (absorbMask & (1 << (first + i))) != 0 ? ", absorbs damage" : "";
            destination.Add(names[first + i] + " " + number + (hasPercent ? " percent" : "") + absorption);
        }
    }

    // The current HP is right-aligned. A four-digit value can start at x109.
    private static string ReadCharacterOverviewHp(List<MenuText> rows) =>
        ReadFraction(ReadLine(rows, 93, 100, 205));

    private static bool AddCharacterTotals(List<string> detail, List<MenuText> rows)
    {
        string level = ReadLine(rows, 75, 123, 160);
        string hp = ReadCharacterOverviewHp(rows);
        string exp = ReadLine(rows, 123, 117, 194);
        string next = ReadLine(rows, 134, 117, 194);
        if (level.Length == 0 || hp == null || exp.Length == 0 || next.Length == 0) return false;
        detail.Add("Level " + level);
        detail.Add("HP " + hp);
        detail.Add("Current experience " + exp);
        detail.Add("To next level " + next);
        return true;
    }

    private MenuFocus? ReadGuardianForce(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors)
    {
        if (owner.State is 2 or 4 && cursors.Count == 1 &&
            memory.Byte(owner.Module + 0x35, out byte cell) && cell < 16)
        {
            MenuCursor hand = cursors[0];
            if (hand.X != 36 + cell % 8 * 40 || hand.Y != 70 + cell / 8 * 72) return null;
            uint entry = GuardianForces + cell * 0x44u;
            string level = ReadLine(rows, hand.Y + 52, hand.X + 1, hand.X + 39);
            if (level.Length > 0 && memory.Byte(entry + 0x11, out byte obtained) && obtained != 0 &&
                windows.TryReadLabel(entry, out string name))
                return new MenuFocus(owner, hand.X, hand.Y, $"{name}, level {level}");
            if (level.Length == 0 && memory.Byte(entry + 0x11, out obtained) && obtained == 0)
                return new MenuFocus(owner, hand.X, hand.Y, $"Slot {cell + 1}, blank");
        }

        if (owner.State == 0xb && memory.Word(owner.Module + 0x2a, out ushort openness) && openness == 0x1000)
        {
            string name = ReadLine(rows, 57, 79, 175);
            if (name.Length == 0) return null;
            var details = new List<string> { name };
            if (!AddCharacterTotals(details, rows)) return null;
            string learning = ReadLine(rows, 186, 46, 144);
            string progress = ReadLine(rows, 202, 32, 125);
            if (learning.Length > 0) details.Add("Learning " + learning + FormatProgress(progress));
            if (memory.Byte(owner.Module + 0x31, out byte gf) && gf < 16 &&
                windows.TryReadLabel(GuardianForces + gf * 0x44u, out string current) && current == name)
            {
                foreach (var member in rows.Where(row => row.X == 210 && row.Y is >= 73 and <= 177 && (row.Y - 73) % 13 == 0)
                             .OrderBy(row => row.Y))
                {
                    string value = ReadCompatibility(FindCharacter(member.Text), gf);
                    if (value != null) details.Add(member.Text + " compatibility " + value);
                }
            }
            if (rows.Any(row => row.X == 50 && row.Y == 14 && row.Text == "Learn")) details.Add("Learn");
            return new MenuFocus(owner, 0, 0, string.Join(". ", details));
        }

        if (owner.State == 0x14)
        {
            if (cursors.Count != 1 || cursors[0].X != 159 ||
                !memory.Word(owner.Module + 0x28, out ushort slide) || slide != 0 ||
                !memory.Byte(owner.Module + 0x36, out byte page) || page > 1 ||
                !memory.Byte(owner.Module + 0x39u + page, out byte row) || row >= 11 ||
                cursors[0].Y != 66 + row * 13 ||
                ReadHelpAndFocus(owner, rows, cursors, 38) is not MenuFocus { X: 178 } selected)
                return null;

            string ap = ReadLine(rows, selected.Y + 4, 280, 357);
            // The Learn cursor moves independently of the ability receiving AP.
            // The game's confirm handler copies the row id into GF+0x40 without
            // moving the cursor. Verify both that id and the rendered Learning line.
            uint index = (uint)(11 * page + row);
            bool learning = memory.Byte(owner.Module + 0x31, out byte active) && active < 16 &&
                memory.Dword(0x01d7daa0, out uint count) && count <= 22 && index < count &&
                memory.Byte(0x01d7d9f0 + index * 8, out byte ability) &&
                memory.Byte(GuardianForces + active * 0x44u + 0x40, out byte current) &&
                IsLearning(ability, current, selected.Text, ReadLine(rows, 186, 46, 144));
            return selected with { Text = (learning ? "Selected: " : "") + selected.Text + FormatProgress(ap) };
        }
        return ReadHelpAndFocus(owner, rows, cursors, 38);
    }

    internal static bool IsLearning(byte ability, byte current, string label, string learning) =>
        current is > 0 and < 255 && ability == current && !string.IsNullOrWhiteSpace(label) && label == learning;

    internal bool GuardianForceLearningHasPages() =>
        memory.Dword(0x01d7daa0, out uint count) && count is >= 12 and <= 22;

    private int FindCharacter(string name)
    {
        for (int i = 0; i < CharacterNames.Length; i++)
        {
            string saved = CharacterNames[i];
            if (i is 0 or 4 && windows.TryReadName(0x30 + i, out string custom)) saved = custom;
            if (saved == name) return i;
        }
        return -1;
    }

    private string ReadCompatibility(int character, int gf) => character >= 0 &&
        memory.Word(Characters + (uint)character * 0x98 + 0x70 + (uint)gf * 2, out ushort raw) && raw <= 6000
        ? ((6000 - raw) / 5).ToString()
        : null;

    private static string ReadFraction(string value)
    {
        string[] parts = value.Split('/', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && parts.All(part => part.Length > 0 && part.All(char.IsDigit))
            ? parts[0] + " of " + parts[1] : null;
    }

    private static string FormatProgress(string value) => ReadFraction(value) is string fraction ?
        ", " + fraction + " AP" : "";

    // Tabs are graphics. The native selection byte is independent of text
    // width. Only the active submenu's byte changes when moving its hand.
    internal static uint JunctionSelectionOffset(uint state) => state switch
    {
        3 => 0x4e, 0x26 => 0x4a, 0xf => 0x4b, 0xb => 0x4c, _ => 0
    };

    internal static MenuFocus? JunctionCommand(MenuOwner owner, MenuCursor hand, string help, string member, byte index)
    {
        if (hand.Y != 13 || string.IsNullOrWhiteSpace(help)) return null;
        // Keep the English hand/help guard against stale frames. Other
        // localizations use the same indices but different positions.
        var expected = help switch
        {
            "Junctioning" => (3, 50, 0),
            "Removes all junctioned items" => (3, 105, 1),
            "Junctions magic automatically" => (3, 135, 2),
            "Sets ability" => (3, 171, 3),
            "Junction GF" => (0x26, 141, 0),
            "Junction Magic" => (0x26, 167, 1),
            "Remove all junctioned magic" => (0xf, 116, 0),
            "Remove all junctioned GF & magic" => (0xf, 149, 1),
            "Junction magic to up Str" => (0xb, 122, 0),
            "Junction magic to up Mag" => (0xb, 151, 1),
            "Junction magic to up HP" => (0xb, 184, 2),
            _ => default
        };
        if (expected != default && expected != ((int)owner.State, hand.X, (int)index)) return null;

        string label = (owner.State, index) switch
        {
            (3, 0) => "Junction",
            (3, 1) => "Remove junctions",
            (3, 2) => "Auto junction",
            (3, 3) => "Ability",
            (0x26, 0) => "GF",
            (0x26, 1) => "Magic",
            (0xf, 0) => "Remove magic junctions",
            (0xf, 1) => "Remove all junctions",
            (0xb, 0) => "Attack",
            (0xb, 1) => "Magic",
            (0xb, 2) => "Defense",
            _ => null
        };
        if (label == null) return null;
        string context = owner.State is 0x26 or 0xf ? null : help;
        if (owner.State == 3 && index == 0)
            context = (member.Length > 0 ? member + ". " : "") + "Use Left or Right to choose, then Confirm to open";
        return new MenuFocus(owner, hand.X, hand.Y, label, context);
    }

    internal static string JunctionGuardian(List<MenuText> rows, MenuFocus gf)
    {
        // Commands behind the GF overlay share this baseline at x=278.
        // Read only the name beginning at the selected row's actual anchor.
        string name = ReadLine(rows.Where(row => row.X == gf.X), gf.Y, 212, 316);
        string level = ReadLine(rows, gf.Y, 317, 360);
        string label = name.Length != 0 && int.TryParse(level, out int number) && number is >= 1 and <= 100
            ? $"{name}, level {number}" : gf.Text;
        string character = ReadLine(rows, 128, 209, 360);
        return character.Length == 0 ? label : label + ", junctioned to " + character;
    }

    internal MenuFocus? ReadJunction(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors, byte absorbMask)
    {
        // The Junction menu opens this notice in slot zero without giving
        // that slot dialogue focus.
        if (owner.State == 0x44 && cursors.Count == 0 &&
            windows.ReadVisible(owner.Loop, 0) is MenuFocus notice && notice.Owner.Update == 0x01D8B144 &&
            notice.Text.StartsWith("Junctioned to ", StringComparison.Ordinal))
            return notice with { Owner = owner };

        if (owner.State == 0x2c && cursors.Count == 1 && cursors[0] is { X: 136, Y: 103 or 116 } confirmation &&
            ReadLine(rows, 71, 140, 245) == "Changes current HP" && ReadLine(rows, 84, 140, 245) == "OK?")
        {
            string choice = ReadLine(rows, confirmation.Y, 136, 245);
            if (choice.Length > 0)
                return new MenuFocus(owner, confirmation.X, confirmation.Y, choice, "Changes current HP. OK?");
        }

        string help = ReadLine(rows, 38, 39, 350);
        uint offset = JunctionSelectionOffset(owner.State);
        if (offset != 0 && cursors.Count == 1 && cursors[0].Y == 13)
        {
            if (!memory.Byte(owner.Module + offset, out byte index)) return null;
            return JunctionCommand(owner, cursors[0], help, ReadLine(rows, 57, 79, 200), index);
        }

        if (cursors.Count == 1 && owner.State == 0x34 &&
            memory.Byte(owner.Module + 0x58, out byte cell) && cell < 20 && cell != 15 && help.Length > 0)
        {
            MenuCursor hand = cursors[0];
            int y = 148 + cell % 5 * 13;
            int pageOffset = -160 * Math.Min(cell / 5, 2);
            if (hand.Y != y || hand.X != (cell < 15 ? 40 : 200) ||
                !memory.Word(owner.Module + 0x38, out ushort panelOffset) || (short)panelOffset != pageOffset)
                return null;

            string slot;
            string name;
            string value = "";
            if (cell >= 10)
            {
                bool left = cell < 15;
                slot = JunctionStats[cell - (left ? 10 : 11)];
                name = ReadLine(rows, y, left ? 70 : 230, left ? 158 : 315);
                value = ReadJunctionStatValue(rows, cell);
            }
            else
            {
                int position = cell % 5;
                bool element = cell >= 5;
                slot = (element ? "Elemental" : "Status") + (position == 0 ? " attack" : $" defense slot {position}");
                name = ReadLine(rows, y, 70, 165);
            }
            string equipped = name is "----" or "------" or "" ? "empty" : name;
            string label = slot + ", " + equipped + (value.Length == 0 ? "" : ", " + value);
            return AddJunctionEffects(new MenuFocus(owner, hand.X, hand.Y, label, help), rows, cell, absorbMask);
        }

        if (owner.State is >= 0x3b and <= 0x3f)
        {
            // The renderer can draw the old and new spell pages together while sliding.
            if (owner.State != 0x3b || cursors.Count != 1 || cursors[0].X != 90 ||
                !memory.Word(owner.Module + 0x34, out ushort slide) || slide != 0 ||
                !memory.Byte(owner.Module + 0x50, out byte selected) || selected >= 32 ||
                !memory.Byte(owner.Module + 0x44, out byte page) || page != selected / 4 ||
                !memory.Byte(owner.Module + 0x43, out byte member) || member >= CharacterNames.Length ||
                !memory.Word(Characters + member * 0x98u + 0x10u + (uint)selected * 2, out ushort stocked))
                return null;

            int y = 63 + selected % 4 * 13;
            if (cursors[0].Y != y) return null;
            string name = ReadLine(rows, y, 90, 160);
            string quantity = ReadLine(rows, y, 161, 194);
            int stock = stocked >> 8;
            if ((stocked & 0xff) == 0 || stock == 0)
                return name.Length == 0 && quantity.Length == 0 ? new MenuFocus(owner, 90, y, "Empty slot", help) : null;
            if (name.Length == 0 || !int.TryParse(quantity, out int shown) || shown != stock) return null;

            var spell = new MenuFocus(owner, 90, y, $"{name}, {shown}", help);
            if (!memory.Byte(owner.Module + 0x58, out byte previewCell)) return spell;
            if (previewCell is >= 10 and < 20 and not 15)
            {
                if (!memory.Word(owner.Module + 0x38, out ushort panelOffset) || (short)panelOffset != -320)
                    return spell;
                string value = ReadJunctionStatValue(rows, previewCell);
                if (value.Length == 0) return spell;
                string stat = JunctionStats[previewCell - (previewCell < 15 ? 10 : 11)];
                return spell with { Text = $"{spell.Text}. {stat}, {value}" };
            }
            return AddJunctionEffects(spell, rows, previewCell, absorbMask);
        }

        MenuFocus? focus = ReadHelpAndFocus(owner, rows, cursors, 38);
        if (owner.State == 0x29 && focus is MenuFocus { X: 212 } gf)
        {
            gf = gf with { Text = JunctionGuardian(rows, gf) };
            if (HasGuardianForcePages())
            {
                const string paging = "Use Left and Right to change Guardian Force pages.";
                gf = gf with { Context = string.IsNullOrEmpty(gf.Context) ? paging : gf.Context + ". " + paging };
            }
            return gf;
        }
        if (owner.State == 0x18 && cursors.Count == 1 && cursors[0].X == 43 &&
            cursors[0].Y is 94 or 107 or 120 && rows.Any(row => row.X == 57 && row.Y == 81))
        {
            int slot = (cursors[0].Y - 94) / 13 + 1;
            return new MenuFocus(owner, 43, cursors[0].Y, $"Command slot {slot}, {focus?.Text ?? "empty"}");
        }
        if (owner.State == 0x18 && cursors.Count == 1 && cursors[0] is { X: 70, Y: 153 or 166 or 179 or 192 } ability)
        {
            int slot = (ability.Y - 153) / 13;
            if (!memory.Byte(owner.Module + 0x5e, out byte selected) || selected != slot + 3 ||
                !memory.Byte(owner.Module + 0x43, out byte member) || member >= CharacterNames.Length ||
                !memory.Byte(Characters + member * 0x98u + 0x54 + (uint)slot, out byte equipped)) return null;

            // Empty passive slots have a hand but no painted name. The native slot and the
            // matching row distinguish an empty slot from a frame that is still being drawn.
            string label = ReadLine(rows, ability.Y, 84, 191);
            if ((equipped == 0) != (label.Length == 0)) return null;
            return new MenuFocus(owner, ability.X, ability.Y, $"Ability slot {slot + 1}, {(equipped == 0 ? "empty" : label)}");
        }
        return focus;
    }

    private static string ReadJunctionStatValue(List<MenuText> rows, int cell) =>
        ReadLine(rows, 148 + cell % 5 * 13, cell < 15 ? 158 : 315, cell < 15 ? 195 : 350);

    private bool HasGuardianForcePages()
    {
        int available = 0;
        for (uint slot = 0; slot < 16; slot++)
        {
            if (memory.Byte(GuardianForces + slot * 0x44 + 0x11, out byte obtained) &&
                obtained == 1 && ++available > 4) return true;
        }
        return false;
    }

    private MenuFocus AddJunctionEffects(MenuFocus focus, List<MenuText> rows, int cell, byte absorbMask)
    {
        if (cell >= 10 || !memory.Byte(focus.Owner.Module + 0x42, out byte panel) || panel != 6 ||
            !memory.Word(focus.Owner.Module + 0x36, out ushort slide) || slide != 0)
            return focus;

        bool elemental = cell >= 5;
        bool defense = cell % 5 != 0;
        string[] names = elemental ? Elements : StatusEffects;
        var effects = new List<string>();
        for (int i = 0; i < names.Length; i++)
        {
            // These coordinates match the icon rows after the panel has finished sliding.
            // The status attack panel omits Curse and puts Confuse in that row.
            if (!elemental && !defense && i == 10) continue;
            int x, y;
            if (elemental)
            {
                x = 213 + i / 4 * 105;
                y = 159 + i % 4 * 13;
            }
            else
            {
                x = i < 6 ? 211 : 316;
                int row = i < 6 ? i : i - 6;
                if (defense && i < 6) row++;
                if (!defense && i > 10) row--;
                y = (defense ? 127 : 140) + row * 13;
            }
            MenuText number = rows.FirstOrDefault(text => text.X == x && text.Y == y &&
                text.Text.EndsWith('%') && int.TryParse(text.Text.AsSpan(0, text.Text.Length - 1), out _));
            if (number.Text == null) return focus;

            string change = number.Palette switch { 0x3892 => ", increased", 0x38d2 => ", decreased", _ => "" };
            bool absorbs = elemental && defense && (absorbMask & (1 << i)) != 0;
            if (number.Text != "0%" || change.Length > 0 || absorbs)
                effects.Add(names[i] + " " + number.Text + (absorbs ? ", absorbs damage" : "") + change);
        }

        return focus with { Text = focus.Text + ". " + (effects.Count > 0 ? string.Join(", ", effects) : "All effects 0%") };
    }

    private MenuFocus? ReadMagic(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors)
    {
        if (owner.State is 0x1c or 0x2c or 0x3f)
            return ReadMagicExchange(owner, rows, cursors);

        MenuFocus? focus = ReadHelpAndFocus(owner, rows, cursors, 38);
        if (owner.State == 3 && cursors.Count == 1 && cursors[0] is { Y: 13 } action)
        {
            // The action tabs are drawn as artwork. The help row describes
            // the current tab, and must agree with the active cursor.
            string help = ReadLine(rows, 38, 39, 350);
            string expected = action.X switch
            {
                50 => "Use magic",
                81 => "Exchange magic with members",
                127 => "Take all magic from other members",
                153 => "Organizes magic during battle",
                _ => null
            };
            if (help == expected) return new MenuFocus(owner, action.X, action.Y, help);
        }
        if (owner.State == 0x0d && focus == null && cursors.Count == 1 && cursors[0] == new MenuCursor(212, 67))
            return new MenuFocus(owner, 212, 67, "No magic stocked");
        if (owner.State != 0x14 || focus is not { X: 38 } target || cursors.Count != 1 ||
            cursors[0] != new MenuCursor(38, target.Y) || target.Y is < 66 or > 157 || (target.Y - 66) % 13 != 0)
            return focus;

        // The caster's details can share the target row's baseline. Use the
        // target name column and the separate target detail panel.
        string label = rows.First(row => row.X == target.X && row.Y == target.Y).Text;
        string level = ReadLine(rows, 184, 70, 145);
        if (ReadLine(rows, 184, 38, 69) == "LV" && level.Length > 0 && level.All(char.IsAsciiDigit))
            label += ", level " + level;
        string currentHp = ReadLine(rows, target.Y + 2, 145, 205);
        string hp = ReadFraction(ReadLine(rows, 199, 60, 180));
        if (ReadLine(rows, 199, 38, 69) == "HP" && currentHp.Length > 0 && hp != null &&
            hp.StartsWith(currentHp + " of ", StringComparison.Ordinal))
            label += ", HP " + hp;
        return target with { Text = label };
    }

    private MenuFocus? ReadMagicExchange(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors)
    {
        if (owner.State == 0x3f)
        {
            // The split box draws two changing totals and leaves the original hands pinned.
            if (cursors.Count != 0) return null;
            string spell = ReadLine(rows, 118, 81, 225);
            string source = ReadLine(rows, 137, 88, 175);
            string recipient = ReadLine(rows, 161, 88, 175);
            string sourceTotal = ReadLine(rows, 137, 175, 216);
            string recipientTotal = ReadLine(rows, 161, 175, 216);
            if (spell.Length == 0 || source.Length == 0 || recipient.Length == 0 ||
                !int.TryParse(sourceTotal, out int sourceCount) || sourceCount is < 0 or > 100 ||
                !int.TryParse(recipientTotal, out int recipientCount) || recipientCount is < 0 or > 100)
                return null;

            return new MenuFocus(owner, 81, 118, $"Split {spell}. {source}, {sourceCount}. {recipient}, {recipientCount}");
        }

        if (cursors.Count != 1) return null;
        // The recipient's portrait, name and second spell list are below the sender's list.
        MenuCursor hand = cursors[0];
        string name = ReadLine(rows, 148, 79, 175);
        if (name.Length == 0) return null;
        if (owner.State == 0x1c)
            return hand == new MenuCursor(40, 148) ? new MenuFocus(owner, hand.X, hand.Y, $"Select recipient. {name}") : null;

        if (hand.X != 212 || hand.Y is < 154 or > 193 || (hand.Y - 154) % 13 != 0) return null;
        if (ReadHelpAndFocus(owner, rows, cursors, 38) is MenuFocus target)
            return target with { Text = $"{target.Text}. {name}" };

        // A missing draw alone could also be an unfinished frame. The native slot must be empty.
        if (!memory.Byte(owner.Module + 0x62, out byte recipientId) || recipientId >= CharacterNames.Length ||
            !memory.Byte(owner.Module + 0x38 + recipientId, out byte slot) || slot >= 32 || hand.Y != 154 + (slot % 4) * 13 ||
            !memory.Word(Characters + 0x10 + (uint)recipientId * 0x98 + (uint)slot * 2, out ushort stock) ||
            (stock & 0xff) != 0 && (stock >> 8) != 0)
            return null;

        return new MenuFocus(owner, hand.X, hand.Y, $"{name}. Empty magic slot");
    }

    private static MenuFocus? ReadRefine(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors)
    {
        if (owner.State == 0x29 && rows.Any(row => row.X == 99 && row.Y == 124 && row.Text == "Number to refine"))
        {
            string amount = ReadLine(rows, 124, 254, 291);
            string source = ReadLine(rows, 110, 99, 242);
            string remaining = ReadLine(rows, 110, 254, 291);
            string result = ReadLine(rows, 138, 99, 242);
            string total = ReadLine(rows, 138, 254, 291);
            return amount.Length > 0 && source.Length > 0 && remaining.Length > 0 && result.Length > 0 && total.Length > 0
                ? new MenuFocus(owner, 99, 124, $"Number to refine {amount}. {source} remaining {remaining}. {result} after refining {total}.")
                : null;
        }

        if (ReadHelpAndFocus(owner, rows, cursors, 38) is not MenuFocus selected) return null;
        if (selected.X == 52 && rows.Any(row => row.X == 52 && row.Y == selected.Y && row.Palette == 0x3812))
            selected = selected with { Text = selected.Text + ", unavailable" };
        return selected;
    }

    private static MenuFocus? ReadHelpAndFocus(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors, int helpY)
    {
        if (FindFocus(owner, rows, cursors) is not MenuFocus selected) return null;
        string help = ReadLine(rows, helpY, 39, 350);
        return help.Length > 0 && help != selected.Text ? selected with { Context = help, SelectionHelp = true } : selected;
    }

    private static MenuFocus? ReadCharacterReport(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors)
    {
        if (cursors.Count != 0) return null;
        var page = rows.Where(row => row.Page).ToList();
        const string title = "Character Report";
        string header = ReadLine(page, 12, 36, 273);
        if (!header.StartsWith(title, StringComparison.Ordinal)) return null;

        string[] numbers = header[title.Length..].Trim().Split('/');
        if (numbers.Length != 2 || !int.TryParse(numbers[0], out int current) ||
            !int.TryParse(numbers[1], out int total) || current < 1 || current > total) return null;

        var entries = new List<string>();
        for (int y = 35; y <= 131; y += 48)
        {
            string name = ReadLine(page, y, 34, 273);
            if (name.Length == 0) continue;
            string kills = ReadCount(y + 16, "Enemies Killed");
            string knockouts = ReadCount(y + 32, "KO'd");
            if (kills == null || knockouts == null) return null;
            entries.Add($"{name}. Enemies killed {kills}. Knockouts {knockouts}");
        }

        return entries.Count == 0 ? null : new MenuFocus(owner, 36, 12,
            $"{title}. Page {current} of {total}. " + string.Join(". ", entries),
            total > 1 ? "Press Left or Right to change pages." : null);

        string ReadCount(int y, string label)
        {
            string line = ReadLine(page, y, 34, 273);
            if (!line.StartsWith(label, StringComparison.Ordinal)) return null;
            string number = line[label.Length..].Trim();
            return number.Length > 0 && number.All(char.IsAsciiDigit) ? number : null;
        }
    }

    internal static MenuFocus? ReadPage(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors, bool select)
    {
        var page = rows.Where(row => row.Page && row.Y is >= 5 and <= 206 && row.X >= 13 && row.EndX < 374).ToList();
        if (page.Count == 0) return null;
        string body = string.Join(" ", page.GroupBy(row => row.Y).OrderBy(line => line.Key)
            .Select(line => string.Join(" ", line.OrderBy(row => row.X).Select(row => row.Text).Distinct())));
        if (select && FindFocus(owner, page, cursors) is MenuFocus option)
            return option with { Context = body };
        return new MenuFocus(owner, 0, 0, body);
    }

    internal MenuFocus? ReadBook(MenuOwner owner, List<MenuText> rows, List<MenuCursor> cursors, bool inventory)
    {
        if (ReadPage(owner, rows, cursors, false) is not MenuFocus rendered) return null;
        string body = ReadBookText(owner, rendered.Text, inventory) ?? rendered.Text;
        if (!inventory)
        {
            string footer = ReadLine(rows, 200, 24, 360);
            if (footer.Contains("to scroll", StringComparison.Ordinal) && footer.EndsWith("to go to Tutorial", StringComparison.Ordinal))
                body += " Press Left or Right to scroll. Press Cancel to return to Tutorial.";
        }
        if (inventory && rows.Any(row => row.X == 193 && row.Y == 94 && row.Text == "Items for remodeling"))
        {
            var materials = new List<string>();
            foreach (var label in rows.Where(row => row.X == 207 && row.Y is >= 110 and <= 158).OrderBy(row => row.Y))
            {
                string quantity = ReadLine(rows, label.Y, 329, 361);
                if (quantity.Length > 0 && quantity.All(char.IsDigit)) materials.Add(label.Text + ", " + quantity);
            }
            if (materials.Count > 0) body += ". " + string.Join(". ", materials);
        }
        return rendered with { Text = body };
    }

    private string ReadBookText(MenuOwner owner, string rendered, bool inventory)
    {
        uint bank = 0x01d773a4;
        uint page;
        uint records;
        if (inventory)
        {
            if (!memory.Byte(owner.Module + 0x52, out byte number) ||
                !memory.Dword(0x01d2bb6c, out records) || !memory.Dword(0x00b86d30, out uint archive)) return null;
            page = number;
            bank = archive + 0x1f000;
        }
        else if (!memory.Dword(owner.Module + 0x28, out page) || !memory.Dword(0x01d2baf8, out records))
            return null;
        if (page >= 69 || records == 0 || !memory.Word(bank, out ushort count) || count is 0 or > 256)
            return null;
        var lines = new List<string>();
        for (uint i = 0; i < 4; i++)
        {
            if (!memory.Byte(records + page * 68 + 0x37 + i * 4, out byte index)) return null;
            if (index == 0xff) continue;
            if (index >= count || !memory.Word(bank + 2 + index * 2u, out ushort offset) || offset < count * 2 + 2)
                return null;
            string line = windows.ReadPageText(bank + offset);
            if (line == null) return null;
            if (line.Length > 0) lines.Add(line);
        }
        return lines.Count > 0 && rendered.StartsWith(lines[0], StringComparison.Ordinal)
            ? string.Join(" ", lines).Replace("  ", " ") : null;
    }
}
