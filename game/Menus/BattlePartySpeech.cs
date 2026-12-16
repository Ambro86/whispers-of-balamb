using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Ff8.Accessibility.Navigation;
using Ff8.Launcher.Accessibility;

namespace Ff8.Accessibility.Menus;

// This selection is private to the reader. It never changes the current
// combatant, battle command, target mask or any game memory.
internal sealed class BattlePartySpeech
{
    private const uint Rows = 0x01d76928;
    internal const int Stride = 0x6c;
    private const uint HudWidth = 0x01d7686c;
    private const uint BattlePaused = 0x01d28de9;
    private const uint HudWindow = 0x01d766b4; // dispatch slot 7
    private readonly GuestMemory memory;
    private readonly TextWindowReader windows;
    private readonly LauncherSpeech speech;
    private readonly byte[] first = new byte[3 * Stride];
    private readonly byte[] check = new byte[3 * Stride];
    private readonly byte[] menuRow = new byte[Stride];
    private int selected = -1;
    private string waitingFor;
    private uint waitingPointer;
    private long waitStarted;
    private bool announcedChange;
    private string recentHealth;
    private long healthAt;

    internal BattlePartySpeech(GuestMemory memory, TextWindowReader windows, LauncherSpeech speech)
    {
        this.memory = memory;
        this.windows = windows;
        this.speech = speech;
    }

    internal bool Pending => waitingFor != null;
    internal void Cancel() => waitingFor = null;
    internal void Reset()
    {
        selected = -1;
        recentHealth = null;
        Cancel();
    }

    internal bool AlreadyReading(string member) => member != null &&
        ((Pending && member.StartsWith(waitingFor + ", ", StringComparison.Ordinal)) ||
         (member == recentHealth && Environment.TickCount64 - healthAt < 1000));

    internal bool HudVisible(uint ui)
    {
        // Mirror the party-window dispatcher and the slide-in check in 004b1740.
        if (ui < 0x400000 || ui > 0x7ffff000 ||
            !memory.Word(ui + 0x1e, out ushort flags) || (flags & 0x841) != 0x40 ||
            !memory.Byte(BattlePaused, out byte paused) || paused != 0 ||
            !memory.Word(HudWidth, out ushort width) || width != 0x1000 ||
            !memory.Dword(HudWindow + 8, out uint draw) || draw != 0x004b1740 ||
            !memory.Byte(HudWindow + 0x10, out byte visible) ||
            !memory.Byte(HudWindow + 0x12, out byte pending)) return false;
        if (pending != 0)
        {
            if (!memory.Byte(ui + 0x21, out byte tick)) return false;
            if (tick != 0 && !memory.Byte(HudWindow + 0x11, out visible)) return false;
        }
        return visible is 1 or 2 or 3;
    }

    internal void Announce(NavigationAction action, uint ui, Func<bool> current)
    {
        if (action == NavigationAction.None && Pending) action = NavigationAction.Health;
        else Cancel();
        if (action is not (NavigationAction.PreviousMember or NavigationAction.NextMember or
            NavigationAction.Health or NavigationAction.Status)) return;

        // A party member can be replaced during a battle. Only keep a slot
        // number between queries, and recheck its live identity before speech.
        for (int attempt = 0; attempt < 2; ++attempt)
        {
            if (!memory.Read(Rows, first, first.Length)) break;
            int slot = Resolve(first, selected, action);
            if (slot < 0) break;
            ReadOnlySpan<byte> row = first.AsSpan(slot * Stride, Stride);
            uint pointer = BinaryPrimitives.ReadUInt32LittleEndian(row);
            if (!windows.TryReadLabel(pointer, out string name, characterToken: true)) break;
            if (Pending && (selected != slot || waitingFor != name || waitingPointer != pointer)) break;
            string line = Describe(action, name, row, StatusLabel);
            if (!memory.Read(Rows, check, check.Length)) break;
            if (Resolve(check, selected, action) != slot) continue;
            ReadOnlySpan<byte> live = check.AsSpan(slot * Stride, Stride);
            if (BinaryPrimitives.ReadUInt32LittleEndian(live) != pointer ||
                !windows.TryReadLabel(pointer, out string still, characterToken: true) || still != name ||
                action == NavigationAction.Status && !row.Slice(12, 8).SequenceEqual(live.Slice(12, 8)) ||
                action == NavigationAction.Health && (!row.Slice(0x1e, 10).SequenceEqual(live.Slice(0x1e, 10)) ||
                    CoveredBySummon(row) != CoveredBySummon(live))) continue;
            if (!HudVisible(ui) || !current()) return;
            selected = slot;
            if (action == NavigationAction.Health && Rolling(live))
            {
                // Do not block menu speech or read out the destination value
                // before the digits reach it. A new request supersedes this one.
                long now = Environment.TickCount64;
                if (!Pending)
                {
                    waitingFor = name;
                    waitingPointer = pointer;
                    waitStarted = now;
                    announcedChange = false;
                }
                if (now - waitStarted < 7000)
                {
                    if (now - waitStarted >= 450 && !announcedChange)
                    {
                        speech.ResetDeduplication();
                        announcedChange = speech.Speak(name + ". HP changing.");
                    }
                    return;
                }
                line = name + ". HP is still changing.";
            }
            Cancel();
            speech.ResetDeduplication();
            if (speech.Speak(line) && action == NavigationAction.Health && !CoveredBySummon(live) && !Rolling(live))
            {
                recentHealth = name + ", " + Digits(live.Slice(0x24, 4)) + " HP";
                healthAt = Environment.TickCount64;
            }
            return;
        }
        Cancel();
        if (!HudVisible(ui) || !current()) return;
        speech.ResetDeduplication();
        speech.Speak("Party information unavailable.");
    }

    private static bool Present(ReadOnlySpan<byte> row, int slot) =>
        row[0x49] == 1 && row[0x50] != 0 && row[0x48] == slot &&
        BinaryPrimitives.ReadUInt32LittleEndian(row) is >= 0x400000 and < 0x80000000;

    // Command and target speech must not disclose damage from the combat
    // engine before the party row changes on screen.
    internal int MenuHealth(int slot, string name, out bool rolling)
    {
        rolling = false;
        if (slot is < 0 or > 2 || !memory.Read(Rows + (uint)(Stride * slot), menuRow, Stride) ||
            !Present(menuRow, slot) || CoveredBySummon(menuRow) ||
            !windows.TryReadLabel(BinaryPrimitives.ReadUInt32LittleEndian(menuRow), out string live, characterToken: true) ||
            live != name) return -1;
        rolling = Rolling(menuRow);
        int hp = Digits(menuRow.AsSpan(0x24, 4));
        return !rolling && hp <= Digits(menuRow.AsSpan(0x20, 4)) ? hp : -1;
    }

    internal static int Resolve(ReadOnlySpan<byte> rows, int selected, NavigationAction action)
    {
        if (rows.Length != 3 * Stride) return -1;
        int present = 0;
        for (int i = 0; i < 3; ++i)
        {
            var row = rows.Slice(i * Stride, Stride);
            if (Present(row, i)) present |= 1 << i;
        }
        if (present == 0) return -1;
        int first = (present & 1) != 0 ? 0 : (present & 2) != 0 ? 1 : 2;
        if (selected is < 0 or > 2) selected = first;
        int direction = action switch
        {
            NavigationAction.PreviousMember => -1,
            NavigationAction.NextMember => 1,
            _ => 0
        };
        if (direction == 0) return (present & (1 << selected)) != 0 ? selected : first;
        do selected = (selected + direction + 3) % 3;
        while ((present & (1 << selected)) == 0);
        return selected;
    }

    internal static string Describe(NavigationAction action, string name, ReadOnlySpan<byte> row,
        Func<int, string> label)
    {
        if (action is NavigationAction.NextMember or NavigationAction.PreviousMember)
            return name + " selected.";
        if (action == NavigationAction.Health)
        {
            if (CoveredBySummon(row)) return name + ". HP hidden while summoning.";
            // 004b2440/004b24e0 draw these two runs of four digit sprites.
            // Damage can land before the displayed count begins to roll down.
            int hp = Digits(row.Slice(0x24, 4)), maximum = Digits(row.Slice(0x20, 4));
            if (hp < 0 || maximum <= 0 || hp > maximum) return name + ". HP unavailable.";
            return $"{name}. HP {hp} of {maximum}.";
        }

        // The native status pane cycles one label at a time. Use its two
        // masks and the same label mapping as 004b2590, in cycling order.
        uint persistent = BinaryPrimitives.ReadUInt32LittleEndian(row.Slice(0xc));
        uint temporary = BinaryPrimitives.ReadUInt32LittleEndian(row.Slice(0x10));
        if ((persistent | temporary) == 0) return name + ". No active status effects.";
        var effects = new List<string>();
        bool incomplete = (persistent & ~0x7fu) != 0 || (temporary & ~0x0f3e7fffu) != 0;
        // Holes in this kernel table contain unrelated battle messages.
        ulong bits = (persistent & 0x7fu) | ((ulong)(temporary & 0x0f3e7fffu) << 16);
        for (int bit = 0; bits != 0; ++bit, bits >>= 1)
        {
            if ((bits & 1) == 0) continue;
            string effect = label(bit);
            if (string.IsNullOrWhiteSpace(effect)) incomplete = true;
            else if (!effects.Contains(effect)) effects.Add(effect);
        }
        if (effects.Count == 0) return name + ". Status unavailable.";
        return name + ". " + string.Join(", ", effects) + "." +
            (incomplete ? " Additional status unavailable." : "");
    }

    // 004b0f10 replaces the HP sprites while a GF covers this row.
    private static bool CoveredBySummon(ReadOnlySpan<byte> row) => (row[0x3e] & 1) != 0 && row[0x3c] == 0x40;

    internal static bool Rolling(ReadOnlySpan<byte> row)
    {
        int shown = Digits(row.Slice(0x24, 4));
        return !CoveredBySummon(row) && shown >= 0 && shown != BinaryPrimitives.ReadUInt16LittleEndian(row.Slice(0x1e));
    }

    private static int Digits(ReadOnlySpan<byte> cells)
    {
        int value = -1;
        foreach (byte cell in cells)
        {
            if (cell == 0x6b && value < 0) continue;
            if (cell is < 0x60 or > 0x69) return -1;
            value = Math.Max(0, value) * 10 + cell - 0x60;
        }
        return value;
    }

    private string StatusLabel(int bit)
    {
        // 0047ec70 resolves the game's own language and status label.
        return memory.Word(0x01cf8b50 + 2u * (0x39u + (uint)bit), out ushort offset) && offset != 0xffff &&
            memory.Dword(0x01cf3f28, out uint bank) && bank < 0x100000 &&
            windows.TryReadLabel(0x01cf3e48 + bank + offset, out string label) ? label : null;
    }
}
