using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ff8.Accessibility.Navigation;

namespace Ff8.Accessibility.Menus;

internal sealed class TextWindowReader
{
    private const uint FocusedWindow = 0x01d2b51c;
    private const uint Windows = 0x01d2b330;
    private const uint SharedTextBank = 0x01d2b80c;
    private const uint NumberVariables = 0x01d2b530;
    private const uint DrawPointText = 0x01d9cecc;
    private const uint FieldLoop = 0x0046fee0;
    private const uint BattleLoop = 0x0047cf60;
    private const uint EngineMode = 0x01cd8fc6;
    private const uint ScanName = 0x0269aa78;
    private const uint ScanClosed = 0x0269d93a;
    private const uint ScanPageAddresses = 0x0279cc70;
    private const int ScanMaxPages = 8;
    private const uint WorldLoop = 0x0053f0f0;
    private const uint WorldEvent = 0x02036b70;
    private const byte WorldDrawEvent = 10;
    private const uint WorldDrawPhase = 0x02040a20;
    private const uint WorldDrawSelection = 0x02043140;
    private const uint WorldDialogues = 0x00c761a0;
    private const uint WorldDrawMessage = 0x02043c78;
    private const uint WorldDrawChoices = 0x02043e74;
    private const uint CurrentField = 0x01cd2fc0;
    private const ushort CastleSealField = 98;
    private const uint ReleasedCastleSeals = 0x01cfeb06;
    private const int WindowSize = 0x3c;
    private static readonly byte[] PaintingChoicePage = { 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 0 };
    private static readonly byte[] BahamutUnlabeledGlyph = { 6, 0x21, 0x3a, 6, 0x27 };
    private static readonly byte[] ObelInscriptionStart = { 0xa9, 6, 0x21, 0x20, 0x20 };
    private static readonly byte[] ObelInscriptionEnd = { 0x20, 6, 0x27, 0xaa };
    private static readonly string[] PaintingTitles =
    {
        "Ignus", "Inandantia", "Iudicium", "Intervigilium", "Venus", "Viator",
        "Vigil", "Vividarium", "Inaudax", "Xystus", "Xerampelinae", "Xiphias"
    };
    private static readonly string[] CastleSealNames =
    {
        "Item", "Magic", "GF", "Draw", "Command Ability", "Limit Break", "Resurrection", "Save"
    };
    private static readonly byte[] TrainDiagram =
    {
        0x20, 0x20, 0x05, 0x34, 0x25, 0x02,
        0x05, 0x37, 0x24, 0x20, 0x05, 0x35, 0x22, 0x02,
        0x20, 0x20, 0x05, 0x36, 0x23, 0x00
    };
    private static readonly string[] ButtonActions =
    {
        "Flee Battle", "Change Point of View", "Rotate Camera Left", "Rotate Camera Right",
        "Menu", "Cancel", "Confirm", "Triple Triad", "Select", "Unassigned control", "Unassigned control", "Start",
        "Up", "Right", "Down", "Left"
    };
    private readonly GuestMemory memory;
    private readonly byte[] window = new byte[WindowSize];
    private readonly byte[] recheck = new byte[WindowSize];
    private readonly byte[] encoded = new byte[512];
    private readonly byte[] lineColors = new byte[32];
    private readonly byte[] name = new byte[32];
    private readonly byte[] numbers = new byte[8 * sizeof(uint)];
    private readonly byte[] recheckNumbers = new byte[8 * sizeof(uint)];
    private readonly byte[] buttonSlots = new byte[12];
    private readonly byte[] scanPages = new byte[ScanMaxPages * sizeof(uint) + 1];

    internal TextWindowReader(GuestMemory memory) => this.memory = memory;

    internal MenuFocus? Read(uint loop, bool pageIcons = false)
    {
        return memory.Byte(FocusedWindow, out byte slot) ? ReadSlot(loop, slot, true, pageIcons) : null;
    }

    internal MenuFocus? ReadVisible(uint loop, byte slot, bool pageIcons = false) => ReadSlot(loop, slot, false, pageIcons);

    // A closed field message can retain its focus slot and page state until
    // the next message. Check the completed close animation, not its text.
    internal bool IsDismissed(byte slot) =>
        slot < 8 && memory.Byte(FocusedWindow, out byte current) && current == slot &&
        memory.Read(Windows + (uint)(slot * WindowSize), window, window.Length) &&
        Dword(window, 8) >= 0x00400000 && Dword(window, 0x24) == 7 &&
        window[0x16] == 0 && Word(window, 0x1c) == 0 && window[0x23] is > 0 and <= 16;

    internal bool IsBattleScanOpen() =>
        memory.Word(EngineMode, out ushort mode) && mode is 3 or 4 &&
        memory.Byte(ScanClosed, out byte closed) && closed == 0 &&
        (HasScanTitle() || TryReadScanPageAddress(out _));

    internal bool TryReadBattleScan(out string introduction, out string information)
    {
        introduction = information = null;
        if (!IsBattleScanOpen()) return false;

        // The full Scan viewer opens the title, description, and the same
        // individual information window used by the short animation.
        bool full = HasScanTitle();
        MenuFocus? target = full ? ReadVisible(BattleLoop, 2) : null;
        // The one-line name can finish drawing before the description.
        bool descriptionReady = full && HasScanWindow(0, 170, 52, 136, 128) && Dword(window, 0x24) == 7;
        MenuFocus? description = descriptionReady ? ReadVisible(BattleLoop, 0) : null;
        MenuFocus? detail = TryReadScanPageAddress(out uint source) ? ReadVisible(BattleLoop, 1, pageIcons: true) : null;
        if (!IsBattleScanOpen()) return false;
        if (descriptionReady && target is { Owner.Update: ScanName } title)
        {
            string text = description is { } visible ? visible.Text + " " : "";
            introduction = $"Scan. {title.Text}. {text}Press Confirm to close Scan.";
        }
        else if (!full)
            introduction = "Scan. Press Confirm to close Scan.";
        if (detail is { } page && page.Owner.Update == source)
            information = string.Join(' ', page.Text.Replace("?????", "unknown", StringComparison.Ordinal)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return true;
    }

    private bool HasScanTitle() => HasScanWindow(2, 170, 30, 136, 28) && Dword(window, 8) == ScanName;

    private bool TryReadScanPageAddress(out uint source)
    {
        source = 0;
        if (!HasScanWindow(1, 16, 180, 296, 28) || !memory.Read(ScanPageAddresses, scanPages, scanPages.Length) ||
            scanPages[^1] is 0 or > ScanMaxPages) return false;
        source = Dword(window, 8);
        for (int index = 0; index < scanPages[^1]; index++)
            if (Dword(scanPages, index * sizeof(uint)) == source) return true;
        return false;
    }

    private bool HasScanWindow(byte slot, ushort x, ushort y, ushort width, ushort height) =>
        memory.Read(Windows + (uint)(slot * WindowSize), window, window.Length) &&
        Word(window, 0) == x && Word(window, 2) == y && Word(window, 4) == width && Word(window, 6) == height &&
        Dword(window, 8) >= 0x00400000 && Dword(window, 0x24) is > 0 and <= 10;

    internal MenuFocus? ReadWorldDialogue()
    {
        if (!memory.Byte(WorldEvent, out byte state)) return Read(WorldLoop);

        MenuFocus? dialogue = state == WorldDrawEvent ? ReadWorldDrawDialogue() : Read(WorldLoop);
        if (dialogue == null && state == 14)
        {
            // World scripts can open a text window without assigning focus.
            dialogue = ReadVisible(WorldLoop, 0, pageIcons: true) ?? ReadVisible(WorldLoop, 2, pageIcons: true);
        }
        return memory.Byte(WorldEvent, out byte liveState) && liveState == state ? dialogue : null;
    }

    private MenuFocus? ReadWorldDrawDialogue()
    {
        if (!memory.Dword(WorldDrawPhase, out uint phase)) return null;
        // The draw event opens logical windows 3 and 4 for the announcement and menu.
        // When a character cannot draw, their message opens over the recipient list.
        uint dialogue = phase switch
        {
            1 or 2 or 3 or 8 => 3,
            4 => 4,
            5 or 6 when memory.Dword(WorldDrawSelection, out uint row) && row is >= 1 and <= 3 => 4 + row,
            _ => 0
        };
        if (dialogue == 0) return null;
        uint descriptor = WorldDialogues + 16 * dialogue;
        byte message = phase switch { 1 => 18, 3 => 19, 5 => 22, 6 => 23, _ => 0xfe };
        if (!memory.Byte(descriptor, out byte currentMessage) || currentMessage != message ||
            !memory.Byte(descriptor + 2, out byte slot)) return null;

        bool choosing = phase == 4;
        MenuFocus? focus = ReadSlot(WorldLoop, slot, choosing, pageIcons: true, worldDrawChoice: choosing);
        if (focus == null || (phase is 2 or 8 && focus.Value.Owner.Update != WorldDrawMessage) ||
            !memory.Dword(WorldDrawPhase, out uint livePhase) || livePhase != phase ||
            !memory.Byte(descriptor, out currentMessage) || currentMessage != message ||
            !memory.Byte(descriptor + 2, out byte liveSlot) || liveSlot != slot) return null;
        return focus;
    }

    internal string ReadVisibleDigit(uint loop, byte slot, byte numberToken)
    {
        // The guard surrounds each number substitution with decorative glyphs.
        string text = ReadVisible(loop, slot)?.Text;
        return text is { Length: 1 } && text[0] is >= '0' and <= '9' &&
            encoded[0] == 0xae && encoded[1] == 4 && encoded[2] == numberToken && encoded[3] == 0xaf && encoded[4] == 0
            ? text : null;
    }

    internal MenuFocus? ReadWorldStation(uint loop)
    {
        MenuFocus? station = ReadVisible(loop, 1);
        return station != null && encoded[0] == 0x0e && encoded[1] is >= 0x2f and <= 0x31 && encoded[2] == 0
            ? station : null;
    }

    internal TrainWindows ReadTrain(uint loop, ushort field)
    {
        // ReadSlot verifies the page and its numeric substitutions twice.
        // Both buffers belong to that read only, before we inspect slot 5.
        string digits = ReadVisible(loop, 4, true) != null ? TrainKeypad.Decode(encoded, numbers) : null;
        bool prompt = ReadVisible(loop, 5, true) != null;
        bool enter = prompt && encoded[0] == 6 && encoded[1] == 0x22;
        string climb = field == 896 ? null : ReadVisible(loop, 3, true)?.Text;
        string blue = field == 902 ? ReadVisible(loop, 6, true)?.Text : null;
        string red = field == 902 ? ReadVisible(loop, 7, true)?.Text : null;
        return new TrainWindows(digits, enter, prompt && !enter, climb, blue, red);
    }

    internal static bool HandledTrainWindow(MenuFocus? focus, TrainWindows train, bool reading)
    {
        if (focus is not { Owner.State: 7 } page) return false;
        return page.Owner.Module switch
        {
            Windows + 3 * WindowSize => train.Climb != null,
            Windows + 4 * WindowSize => train.Digits != null,
            Windows + 5 * WindowSize => train.Enter && reading,
            Windows + 6 * WindowSize => train.Blue != null,
            Windows + 7 * WindowSize => train.Red != null,
            _ => false
        };
    }

    internal MenuFocus? ReadFlyingDuelLegend() =>
        ReadSlot(FieldLoop, 4, false, true) is { } legend &&
        encoded[0] == 5 && encoded[1] == 0x24 &&
        legend.Text.Contains(" Punch ", StringComparison.Ordinal) &&
        legend.Text.Contains(" Block ", StringComparison.Ordinal) &&
        legend.Text.EndsWith(" Kick", StringComparison.Ordinal) ? legend : null;

    internal MenuFocus? ReadRubyDuelPrompt(bool defend)
    {
        byte slot = defend ? (byte)3 : (byte)4;
        byte icon = defend ? (byte)0x27 : (byte)0x24;
        string action = defend ? "to defend" : "to attack";
        if (ReadSlot(FieldLoop, slot, false, true) is not { } caption || encoded[0] != 5 || encoded[1] != icon ||
            !caption.Text.EndsWith(" " + action + "!", StringComparison.Ordinal))
            return null;
        string button = caption.Text[..^(action.Length + 1)].TrimEnd();
        return caption with { Text = (defend ? "Hold " : "Press ") + button + " " + action + "." };
    }

    internal (string Point, bool Open)? ReadPandoraContact(uint loop)
    {
        string point = ReadVisible(loop, 3)?.Text switch
        {
            "1st Contact Pt" => "First contact point, city center",
            "2nd Contact Pt" => "Second contact point, skyway crossing",
            "3rd Contact Pt" => "Third contact point, north of the shopping mall",
            _ => null
        };
        if (point == null) return null;

        // The boarding window is marked by the red text control in the field message.
        return (point, encoded[0] == 6 && encoded[1] == 0x2b);
    }

    internal bool TrainDiagramVisible(uint loop)
    {
        // The briefing draws this button diagram in a passive window while another window owns input.
        for (byte slot = 0; slot < 8; slot++)
            if (ReadSlot(loop, slot, false, true) != null && encoded.AsSpan(0, TrainDiagram.Length).SequenceEqual(TrainDiagram))
                return true;
        return false;
    }

    private MenuFocus? ReadSlot(uint loop, byte slot, bool focused, bool pageIcons = false, bool worldDrawChoice = false)
    {
        if (slot >= 8) return null;
        uint address = Windows + (uint)(slot * WindowSize);
        if (!memory.Read(address, window, window.Length)) return null;
        uint source = Dword(window, 8);
        uint state = Dword(window, 0x24);
        if (source == 0 || state is not (7 or 10 or 13) || window[0x16] == 0 || Word(window, 0x1c) != 0x1000 ||
            window[0x23] is 0 or > 16 || !memory.Read(source, encoded, encoded.Length)) return null;
        if (!focused && state != 7) return null;
        if (worldDrawChoice && (state != 13 || source != WorldDrawChoices)) return null;

        // States 7, 10 and 13 wait for acknowledgement, the next page, or a
        // choice. At those points the current page has finished appearing.
        // End-of-page controls stop the read before any later text.
        bool drawPoint = slot == 6 && source == DrawPointText;
        List<string> page = ReadPage(pageIcons, drawPoint, worldDrawChoice);
        if (page == null || (focused && (!memory.Byte(FocusedWindow, out byte after) || after != slot)) ||
            !memory.Read(address, recheck, recheck.Length) || !window.AsSpan(8, 40).SequenceEqual(recheck.AsSpan(8, 40)))
            return null;

        ushort field = 0;
        if (loop == FieldLoop) memory.Word(CurrentField, out field);
        bool steamPressure = field is >= 300 and <= 306 && DescribeSteamPressure(page);

        int top = Math.Max(0, (short)Word(window, 0x12) / 16);
        int bottom = Math.Min(page.Count, top + window[0x23]);
        if (top >= bottom) return null;
        var owner = new MenuOwner(loop, address, source, state);
        if (state == 13)
        {
            int first = window[0x29];
            int choice = window[0x2b];
            if (window[0x28] != 1 || first == 0xff || choice < first || choice > window[0x2a] ||
                choice < top || choice >= bottom) return null;
            string prompt = string.Join(" ", page.Skip(top).Take(Math.Max(0, first - top))
                .Where(line => !steamPressure || line.Length != 0)).Trim();
            string option = page[choice];
            if (option.Length == 0)
            {
                if (field == 846 && slot == 2 && first == 1 && choice == 3 &&
                    page.Count == 4 && page[1] == "For the sake of protecting something" &&
                    page[2] == "None of your business" && TryReadBahamutChoice())
                    option = "Unlabeled third choice.";
                else if (field == CastleSealField && slot == 1 && first == 1 && window[0x2a] == CastleSealNames.Length &&
                    page.Count == CastleSealNames.Length + 1 && page[0] == "“Release which seal?”" &&
                    page.Skip(first).All(row => row.Length == 0))
                {
                    // testbl9 draws the eight labels as scenery and darkens released rows.
                    if (!memory.Byte(ReleasedCastleSeals, out byte seals) ||
                        !memory.Word(CurrentField, out ushort liveField) || liveField != CastleSealField ||
                        !memory.Byte(FocusedWindow, out byte currentSlot) || currentSlot != slot ||
                        !memory.Read(address, recheck, recheck.Length) ||
                        !window.AsSpan(8, 40).SequenceEqual(recheck.AsSpan(8, 40))) return null;
                    int row = choice - first;
                    option = CastleSealNames[row];
                    if ((seals & (1 << row)) != 0) option += ", already released";
                }
                else
                {
                    if (slot != 0 || first != 0 || !TryReadPaintingTitle(loop, choice, out option) ||
                        !memory.Byte(FocusedWindow, out byte currentSlot) || currentSlot != slot ||
                        !memory.Read(address, recheck, recheck.Length) || !window.AsSpan(8, 40).SequenceEqual(recheck.AsSpan(8, 40)))
                        return null;
                    prompt = "Painting title.";
                }
            }
            if (page[0] == "Who will draw?" &&
                (drawPoint && lineColors[choice] == 0x20 || worldDrawChoice && lineColors[choice] == 0x21))
                option += ", unavailable";
            return new MenuFocus(owner, 0, choice, "Selected. " + option, prompt);
        }

        string inscriptions = loop == WorldLoop && state == 7 && slot is 0 or 2
            ? ReadObelInscriptions(page, top, bottom) : null;
        string visible = inscriptions ?? string.Join(" ", page.Skip(top).Take(bottom - top)
            .Where(line => !steamPressure || line.Length != 0)).Trim();
        return visible.Length > 0 ? new MenuFocus(owner, 0, top, visible) : null;
    }

    private string ReadObelInscriptions(List<string> page, int top, int bottom)
    {
        if (page.Count != 4 || !memory.Byte(WorldEvent, out byte worldEvent) || worldEvent != 14) return null;

        // The lake displays four bracketed rows, each with six separately drawn letters.
        const int bytesPerRow = 21;
        var rows = new List<string>(bottom - top);
        for (int row = 0; row < page.Count; row++)
        {
            var text = encoded.AsSpan(row * bytesPerRow, bytesPerRow);
            if (!text.StartsWith(ObelInscriptionStart) || !text[^5..^1].SequenceEqual(ObelInscriptionEnd) ||
                text[^1] != (row == page.Count - 1 ? 0 : 2)) return null;
            string[] letters = page[row].Trim('[', ']', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (letters.Length != 6 || letters.Any(letter => letter.Length != 1 || !char.IsAsciiLetterUpper(letter[0])))
                return null;
            if (row >= top && row < bottom)
                rows.Add($"Row {row + 1}. {string.Join(", ", letters)}.");
        }
        return string.Join(" ", rows);
    }

    private bool TryReadBahamutChoice()
    {
        // The third row has a dark glyph and is reached by moving the normal cursor.
        // The game displays its words only after the player selects it.
        int end = Array.IndexOf(encoded, (byte)0);
        return end >= BahamutUnlabeledGlyph.Length &&
            encoded.AsSpan(end - BahamutUnlabeledGlyph.Length, BahamutUnlabeledGlyph.Length).SequenceEqual(BahamutUnlabeledGlyph) &&
            memory.Word(CurrentField, out ushort liveField) && liveField == 846;
    }

    private static bool DescribeSteamPressure(List<string> page)
    {
        if (page.Count < 3) return false;
        string title = page[0];
        int spend = title.IndexOf("Expending ", StringComparison.Ordinal);
        int replenish = title.IndexOf("Replenishing ", StringComparison.Ordinal);
        if (title.Contains("Current Reserve Steam Pressure", StringComparison.Ordinal))
            title = "Current reserve steam pressure.";
        else if (spend >= 0 && spend + 10 < title.Length && title[spend + 10] is >= '1' and <= '9')
            title = "Expending " + title[spend + 10] + " steam pressure.";
        else if (replenish >= 0 && replenish + 13 < title.Length && title[replenish + 13] is >= '1' and <= '9')
            title = "Replenishing " + title[replenish + 13] + " steam pressure.";
        else if (title.Contains("Complete", StringComparison.Ordinal)) title = "Complete.";
        else return false;

        // The value at the end of the first bar row is the visible reserve
        // or the result of the selected expenditure. The second row is the scale.
        string value = page[1];
        int firstDigit = value.Length;
        while (firstDigit > 0 && char.IsAsciiDigit(value[firstDigit - 1])) firstDigit--;
        if (!int.TryParse(value.AsSpan(firstDigit), out int remaining) || remaining is < 0 or > 20) return false;
        page[0] = title + " Reserve " + remaining + " out of 20.";
        page[1] = "";
        page[2] = "";
        if (page.Count > 3 && page[3].All(character => character == '=')) page[3] = "";
        return true;
    }

    private bool TryReadPaintingTitle(uint loop, int row, out string title)
    {
        title = null;
        if (loop != 0x0046fee0 || row >= PaintingTitles.Length ||
            !encoded.AsSpan(0, PaintingChoicePage.Length).SequenceEqual(PaintingChoicePage) ||
            !memory.Word(0x01cd2fc0, out ushort field) || field != 579 ||
            !memory.Byte(0x01ce4760, out byte transition) || transition != 0 ||
            !memory.Byte(0x01cfeaf9 + (uint)row, out byte choice) || choice < 1 || choice > PaintingTitles.Length ||
            !memory.Dword(0x01d9cf8c, out uint backgrounds) || backgrounds < 0x00400000) return false;

        // The title is drawn as a background tile. Its frame determines the row
        // it occupies, with one separate layer for each title.
        uint slot = 0x01d9d020 + (uint)(7 + choice) * 4;
        if (!memory.Dword(slot, out uint layer) || layer < backgrounds || layer - backgrounds >= 16 * 436 ||
            (layer - backgrounds) % 436 != 0 ||
            !memory.Word(layer + 0x178, out ushort owner) || owner != 35 + (choice - 1) * 15 ||
            !memory.Word(layer + 0x160, out ushort flags) || (flags & 0x1000) == 0 ||
            !memory.Word(layer + 0x188, out ushort frame) || frame != row * 64 ||
            !memory.Word(0x01cd2fc0, out ushort current) || current != field ||
            !memory.Dword(slot, out uint currentLayer) || currentLayer != layer) return false;
        title = PaintingTitles[choice - 1];
        return true;
    }

    internal static bool IsDrawPointReceipt(MenuFocus focus) =>
        focus.Owner is { Module: Windows + 6 * WindowSize, Update: DrawPointText, State: 7 } &&
        (focus.Text.Contains(" stocked ", StringComparison.Ordinal) ||
         focus.Text.Contains(" is unable to stock ", StringComparison.Ordinal));

    internal string ReadPageText(uint source)
    {
        if (!memory.Read(source, encoded, encoded.Length)) return null;
        return ReadPage(true) is List<string> page ? string.Join(" ", page).Trim() : null;
    }

    private List<string> ReadPage(bool pageIcons = false, bool drawPoint = false, bool worldDrawChoice = false)
    {
        var lines = new List<string>();
        var line = new StringBuilder();
        bool hasNumbers = false;
        Array.Clear(lineColors);
        for (int i = 0; i < encoded.Length && lines.Count < lineColors.Length; i++)
        {
            int code = encoded[i];
            if (code is 0 or 1 or 7)
            {
                if (hasNumbers && (!memory.Read(NumberVariables, recheckNumbers, recheckNumbers.Length) ||
                    !numbers.AsSpan().SequenceEqual(recheckNumbers))) return null;
                lines.Add(line.ToString().Trim());
                return lines;
            }
            if (code >= 0x20)
            {
                line.Append(MenuFrameReader.DecodeCell(code - 0x20));
                continue;
            }
            if (code == 2)
            {
                lines.Add(line.ToString().Trim());
                line.Clear();
                continue;
            }
            if (++i == encoded.Length) return null;
            int argument = encoded[i];
            if (code == 6)
            {
                lineColors[lines.Count] = (byte)argument;
                continue;
            }
            if (code is 8 or 9) continue; // Text speed and timing.
            if (worldDrawChoice && code == 5 && argument == 0x40) continue; // Icon beside the recipient's name.
            if (drawPoint && code == 5 && argument == 0x41)
            {
                line.Append(", stock full");
                continue;
            }
            if (pageIcons && code == 5)
            {
                string icon = argument switch
                {
                    >= 0x20 and < 0x40 => ReadButtonAction(argument),
                    0x43 => "damage absorption icon", 0x45 => "Junction Ability icon",
                    0x46 => "Command Ability icon", 0x48 => "Character Ability icon", 0x49 => "Party Ability icon",
                    0x4a => "GF Ability icon", 0x4b => "Menu Ability icon",
                    0x5d => "Fire", 0x5e => "Ice", 0x5f => "Thunder", 0x60 => "Earth",
                    0x61 => "Poison", 0x62 => "Wind", 0x63 => "Water", 0x64 => "Holy", _ => null
                };
                if (icon == null) return null;
                line.Append(' ').Append(icon).Append(' ');
                continue;
            }
            if (code == 3 && TryReadName(argument, out string character))
            {
                line.Append(character);
                continue;
            }
            if (code is 0x0c or 0x0d && TryReadInventoryLabel(code, argument - 0x20, out string label))
            {
                line.Append(label);
                continue;
            }
            if (code is 0x0e or 0x0f && TryReadSharedText(code, argument, out string shared))
            {
                line.Append(shared);
                continue;
            }
            if (code == 4 && argument is >= 0x20 and <= 0x27 or >= 0x30 and <= 0x37)
            {
                // The two formats refer to the same eight variables. Take
                // one snapshot so a train code never combines two prompts.
                if (!hasNumbers && !memory.Read(NumberVariables, numbers, numbers.Length)) return null;
                hasNumbers = true;
                line.Append(Dword(numbers, (argument & 7) * sizeof(uint)).ToString("N0"));
                continue;
            }
            // The other controls can substitute names, numbers, icons or
            // words. Suppress the page if a token cannot be resolved faithfully.
            return null;
        }
        return null;
    }

    private string ReadButtonAction(int icon)
    {
        // The script's logical icons use the game's legacy slot assignment.
        // Remastered maps each resulting slot onto its own control action.
        int slot = icon & 15;
        if (icon < 0x30 && slot < buttonSlots.Length &&
            memory.Byte(0x01cfe73c, out byte flags) && (flags & 0x20) != 0)
        {
            if (!memory.Read(0x01cfe740, buttonSlots, buttonSlots.Length)) return "assigned control";
            slot = Array.IndexOf(buttonSlots, (byte)(slot + 1));
            if (slot < 0) return "Unassigned control";
        }
        return ButtonActions[slot];
    }

    // The pause menu and save screen resolve SETPLACE through the current
    // language's AREAMES bank. Names may include compressed place-name tokens.
    internal string CurrentArea(bool world)
    {
        if (!memory.Word(0x01cfdc5c, out ushort id) || id == 0 || world && id >= 65) return null;
        string name = AreaName(id);
        return memory.Word(0x01cfdc5c, out ushort check) && check == id ? name : null;
    }

    internal string AreaName(ushort id)
    {
        if (id == 0 || !memory.Dword(0x01d2bb48, out uint bank) || bank is < 0x400000 or > 0x7ffe0000 ||
            !memory.Word(bank, out ushort count) || count > 512 || id >= count ||
            !memory.Word(bank + 2 + 2u * id, out ushort offset) || offset < 2 * (count + 1)) return null;
        var text = new byte[80];
        if (!memory.Read(bank + offset, text, text.Length)) return null;
        var value = new StringBuilder();
        for (int at = 0; at < text.Length; at++)
        {
            int code = text[at];
            if (code == 0)
            {
                string label = value.ToString().Trim();
                return label.Length > 0 && label.Trim('?').Length > 0 &&
                    memory.Dword(0x01d2bb48, out uint current) && current == bank ? label : null;
            }
            if (code >= 0x20) value.Append(MenuFrameReader.DecodeCell(code - 0x20));
            else if (code is 0x0e or 0x0f && ++at < text.Length &&
                TryReadSharedText(code, text[at], out string shared)) value.Append(shared);
            else return null;
        }
        return null;
    }

    private bool TryReadSharedText(int code, int argument, out string label)
    {
        label = null;
        if (argument < 0x20) return false;
        uint index = (uint)((code - 0x0e) * 0xe0 + argument - 0x20);
        return memory.Dword(SharedTextBank, out uint table) && table != 0 &&
            memory.Word(table, out ushort count) && index < count &&
            memory.Word(table + 2 + index * 2, out ushort offset) && offset >= ((uint)count + 1) * 2 &&
            TryReadLabel(table + offset, out label);
    }

    internal static string DuelControlName(byte icon) => icon is >= 0x80 and <= 0x87 or >= 0x8c and <= 0x8f
        ? ButtonActions[icon & 0xf] : null;

    internal bool TryReadName(int code, out string character)
    {
        character = null;
        uint address;
        switch (code)
        {
            case 0x30: address = 0x01cfdc70; break;
            case 0x34: address = 0x01cfdc7c; break;
            case 0x40: address = 0x01cfdc88; break;
            case 0x50: address = 0x01cfe754; break;
            case 0x60: address = 0x01cfdc94; break;
            case >= 0x31 and <= 0x3f:
                if (!memory.Word(0x01cf75ec + (uint)((code - 0x30) * 0x24), out ushort offset) ||
                    offset == 0xffff || !memory.Dword(0x01cf3ee0, out uint section)) return false;
                address = 0x01cf3e48 + section + offset;
                break;
            default: return false;
        }

        return TryReadLabel(address, out character);
    }

    private bool TryReadInventoryLabel(int code, int index, out string label)
    {
        label = null;
        if (index <= 0) return false;
        if (code == 0x0c && index >= 0x40)
            return index < 0x50 && TryReadLabel(0x01cfdca8 + (uint)(index - 0x40) * 0x44, out label);

        (uint table, uint section, uint stride) = code switch
        {
            0x0c => (0x01cf4064u, 0x01cf3eccu, 0x3cu),
            0x0d when index <= 0x20 => (0x01cf7778u, 0x01cf3ee4u, 0x18u),
            _ => (0x01cf7a0cu, 0x01cf3ee8u, 4u)
        };
        return memory.Word(table + (uint)index * stride, out ushort offset) && offset != 0xffff &&
            memory.Dword(section, out uint bank) && TryReadLabel(0x01cf3e48 + bank + offset, out label);
    }

    internal bool TryReadLabel(uint address, out string label, bool characterToken = false)
    {
        label = null;
        if (!memory.Read(address, name, name.Length)) return false;
        int end = Array.IndexOf(name, (byte)0);
        // The battle data for named guests can store a single character-name token.
        if (characterToken && end == 2 && name[0] == 3) return TryReadName(name[1], out label);
        if (end <= 0 || name.Take(end).Any(value => value < 0x20)) return false;
        label = string.Concat(name.Take(end).Select(value => MenuFrameReader.DecodeCell(value - 0x20))).Trim();
        return label.Length > 0;
    }

    private static ushort Word(byte[] data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));
    private static uint Dword(byte[] data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));
}
