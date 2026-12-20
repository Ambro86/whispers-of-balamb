using System;
using System.Collections.Generic;
using Ff8.Accessibility.Navigation;
using Ff8.Launcher.Accessibility;

namespace Ff8.Accessibility.Menus;

internal sealed class BattleActionSpeech
{
    private const uint BattleUi = 0x01d6d490;
    private const uint EngineMode = 0x01cd8fc6;
    private const uint BattlePaused = 0x01d28de9;
    private const uint ActionWindow = 0x01d766a0; // Battle window slot six.
    private const uint BoostDraw = 0x0056e130;
    private const uint ShotDraw = 0x004adbf0;
    private const uint DuelDraw = 0x004b00e0;
    private const uint RenzokukenDraw = 0x004bab00;
    private const uint RenzokukenFlags = 0x01d76700;
    private const uint LimitSettings = 0x01cfe978;
    private const uint BoostState = 0x0209cef0;
    private const uint ActionState = 0x01d76750;
    private const uint ShotAmmo = 0x01d2a220;
    internal const uint DuelMoves = 0x01cf8700;
    internal const uint DuelNames = 0x01cf3f18;
    internal const uint KernelNames = 0x01cf3e48;

    private readonly GuestMemory memory;
    private readonly LauncherSpeech speech;
    private readonly TextWindowReader windows;
    private readonly Action<bool> triggerCue;
    private readonly byte[] window = new byte[0x14];
    private readonly byte[] state = new byte[12];
    private readonly byte[] duel = new byte[0x2f];
    private readonly byte[] duelRows = new byte[21];
    private readonly byte[] renzokuken = new byte[0x5a];
    private readonly byte[] renzokukenFlags = new byte[3];
    private bool spokeRenzokuken;
    private bool spokeHits;
    private int previewedSwing = -1;
    private int cuedSwing = -1;
    private string spokenDuelMoves;
    private int spokenDuelTime = -1;
    private uint active;
    private int lastBoostPhase = -1;
    private int lastBoostValue = -1;
    private int lastAmmo = -1;
    private int lastGauge = -1;
    private long nextValue;
    private long retryAfter;

    internal bool NeedsFastPolling { get; private set; }

    internal BattleActionSpeech(GuestMemory memory, LauncherSpeech speech, TextWindowReader windows,
        Action<bool> triggerCue = null)
    {
        this.memory = memory;
        this.speech = speech;
        this.windows = windows;
        this.triggerCue = triggerCue;
    }

    internal bool Update(bool battle, long now, Func<bool> isCurrentBattle, Func<bool> hasFocus)
    {
        NeedsFastPolling = false;
        if (!battle || !memory.Dword(BattleUi, out uint context) || context < 0x00400000 ||
            !memory.Dword(ActionWindow + 8, out uint draw) ||
            draw is not (BoostDraw or ShotDraw or DuelDraw or RenzokukenDraw))
        {
            Clear();
            return false;
        }

        if (!IsDrawing(context, draw))
        {
            if (draw != RenzokukenDraw) Clear();
            return false;
        }
        if (active != draw)
        {
            Clear();
            active = draw;
        }

        bool IsCurrent() => hasFocus() && isCurrentBattle() && IsDrawing(context, draw);
        bool Speak(string message, bool interrupt)
        {
            if (now < retryAfter || !IsCurrent())
                return false;
            speech.ResetDeduplication();
            if (speech.Speak(message, interrupt)) return true;
            retryAfter = now + 150;
            return false;
        }

        if (draw == BoostDraw)
        {
            // The renderer leaves out the number until the player's first press.
            if (!memory.Read(BoostState, state, state.Length) || state[8] == 0 ||
                state[9] > 1 || state[11] != 4)
            {
                Clear();
                return false;
            }
            int phase = state[9];
            int value = BitConverter.ToUInt16(state, 2);
            if (phase != lastBoostPhase)
            {
                string signal = phase == 0 ? "X." : "Go.";
                if (Speak(lastBoostPhase < 0 ? "Boost. " + signal : signal, true))
                {
                    lastBoostPhase = phase;
                    nextValue = now + 330;
                }
            }
            else if (value is >= 75 and <= 250 && value != lastBoostValue && now >= nextValue &&
                Speak(value + " percent.", false))
            {
                lastBoostValue = value;
                nextValue = now + 450;
            }
            return true;
        }

        if (draw == DuelDraw) return UpdateDuel(Speak);
        if (draw == RenzokukenDraw) return UpdateRenzokuken(context, IsCurrent, Speak);

        if (!memory.Byte(context + 0x2d, out byte pane) || pane != 6 ||
            !memory.Read(ActionState, state, state.Length) || state[10] is < 5 or > 7 ||
            !memory.Byte(ShotAmmo, out byte rounds))
            return false;

        int total = BitConverter.ToUInt16(state, 0);
        int remaining = BitConverter.ToInt16(state, 2);
        if (total is < 4 or > 800 || remaining < 0 || remaining > total)
            return false;
        // Match the proportions of the native 48-pixel timer bar.
        int pixels = 48 * remaining / total;
        int gauge = pixels switch { <= 4 => 3, <= 12 => 2, <= 24 => 1, _ => 0 };
        bool opening = lastAmmo < 0;
        bool ammoChanged = rounds != lastAmmo && now >= nextValue;
        if (opening || ammoChanged || gauge > lastGauge)
        {
            string ammo = rounds == 1 ? "1 round." : rounds + " rounds.";
            string time = gauge switch { 1 => "Half time left.", 2 => "Quarter time left.", 3 => "Almost out of time.", _ => "" };
            string message = opening ? "Shot. " + ammo + " Pull Trigger to fire." :
                ammoChanged ? ammo : "";
            if (gauge > lastGauge && time.Length != 0)
                message = message.Length == 0 ? time : message + " " + time;
            if (Speak(message, opening || gauge > lastGauge))
            {
                lastGauge = gauge;
                if (opening || ammoChanged)
                {
                    lastAmmo = rounds;
                    nextValue = now + 320;
                }
            }
        }
        return true;
    }

    private bool UpdateDuel(Func<string, bool, bool> speak)
    {
        if (!memory.Read(ActionState, duel, duel.Length) || BitConverter.ToUInt16(duel, 2) != 0x1000 ||
            duel[0x19] is not (3 or 4) || !memory.Dword(DuelNames, out uint names)) return false;
        int ticks = BitConverter.ToInt16(duel, 0);
        if (ticks is < 1 or > 1800) return false;

        var moves = new List<string>(3);
        for (int row = 0; row < 3; ++row)
        {
            byte entry = duel[0x1a + row];
            if ((entry & 0x80) != 0) continue;
            if (!memory.Word(DuelMoves + (uint)(entry & 0x3f) * 0x20, out ushort offset) || offset == 0xffff ||
                !windows.TryReadLabel(KernelNames + names + offset, out string name)) return false;

            var buttons = new List<string>(5);
            for (int i = 0; i < 5; ++i)
            {
                byte icon = duel[0x20 + row * 5 + i];
                if (icon == 7) break;
                if (TextWindowReader.DuelControlName(icon) is not string button) return false;
                buttons.Add(button);
            }
            if (buttons.Count == 0) return false;
            moves.Add(name + " " + string.Join(", ", buttons) + ".");
        }
        if (moves.Count == 0 || !memory.Byte(ActionState + 0x19, out byte live) || live is not (3 or 4) ||
            !memory.Read(ActionState + 0x1a, duelRows, duelRows.Length) ||
            !duel.AsSpan(0x1a).SequenceEqual(duelRows)) return false;

        string text = string.Join(" ", moves);
        int band = ticks <= 60 ? 1 : ticks <= 180 ? 3 : 4;
        if (text != spokenDuelMoves)
        {
            if (speak(spokenDuelMoves == null ? "Duel. " + text : text, true))
            {
                spokenDuelMoves = text;
                spokenDuelTime = band;
            }
        }
        else if (band < spokenDuelTime && speak(band == 1 ? "One second." : "Three seconds.", false))
        {
            spokenDuelTime = band;
        }
        return true;
    }

    private bool UpdateRenzokuken(uint context, Func<bool> isCurrent, Func<string, bool, bool> speak)
    {
        if (!memory.Word(LimitSettings, out ushort settings) || (settings & 0x8001) != 0 ||
            !memory.Byte(context + 0x2d, out byte pane) || pane != 6 ||
            !memory.Read(RenzokukenFlags, renzokukenFlags, renzokukenFlags.Length) ||
            renzokukenFlags[1] == 0 || renzokukenFlags[2] == 0 ||
            !memory.Read(ActionState, renzokuken, renzokuken.Length))
            return false;

        NeedsFastPolling = triggerCue != null;
        if (renzokuken[0x54] == 0) return true;
        int swings = BitConverter.ToUInt16(renzokuken, 0x42);
        int swing = BitConverter.ToUInt16(renzokuken, 0x44);
        if (swings is < 1 or > 16 || swing > swings) return false;

        int offset = BitConverter.ToInt16(renzokuken, 0x4e);
        if (triggerCue != null && renzokukenFlags[0] != 0 && swing < swings &&
            BitConverter.ToUInt16(renzokuken, 0x4c) == 0 &&
            BitConverter.ToUInt16(renzokuken, 0x22 + swing * 2) == 0)
        {
            // The frame turns yellow at 7. The moving zone reaches the trigger brackets at 15.
            // Leave the end of the window quiet so a late read cannot signal an expired swing.
            bool ready = offset is >= 15 and <= 19 && cuedSwing != swing;
            bool approaching = offset is >= 7 and <= 14 && previewedSwing != swing;
            if ((ready || approaching) && isCurrent() &&
                memory.Word(ActionState + 0x44, out ushort liveSwing) && liveSwing == swing &&
                memory.Word(ActionState + 0x4c, out ushort record) && record == 0 &&
                memory.Word(ActionState + 0x4e, out ushort liveOffset) &&
                (ready ? liveOffset is >= 15 and <= 19 : liveOffset is >= 7 and <= 14))
            {
                previewedSwing = swing;
                if (ready) cuedSwing = swing;
                triggerCue(ready);
            }
        }

        if (!spokeRenzokuken)
        {
            string message = triggerCue == null ? "Renzokuken. Pull Trigger at the brackets." :
                "Renzokuken. Low tone approaching. Pull Trigger on the high tone.";
            spokeRenzokuken = speak(message, true);
        }
        int hits = renzokuken[0x57];
        if (!spokeHits && swing == swings && hits > 0 && hits <= swings &&
            BitConverter.ToUInt16(renzokuken, 0x58) < 0x1000)
            spokeHits = speak(hits == swings ? "All hits." : hits == 1 ? "One hit." : hits + " hits.", false);
        return true;
    }

    private bool IsDrawing(uint context, uint draw)
    {
        // The window dispatcher can suppress slot six even with a live callback.
        ushort required = draw switch
        {
            BoostDraw => 0x41,
            DuelDraw => 0x840,
            RenzokukenDraw => 0x1840,
            _ => 0x40
        };
        if (!memory.Word(EngineMode, out ushort mode) || mode is not (3 or 4) ||
            !memory.Byte(BattlePaused, out byte pause) || pause != 0 ||
            !memory.Dword(BattleUi, out uint live) || live != context ||
            !memory.Word(context + 0x1e, out ushort flags) || (flags & required) != required ||
            !memory.Read(ActionWindow, window, window.Length) || BitConverter.ToUInt32(window, 8) != draw)
            return false;
        byte visibility = window[0x10];
        if (window[0x12] != 0)
        {
            if (!memory.Byte(context + 0x21, out byte tick)) return false;
            if (tick != 0) visibility = window[0x11];
        }
        return visibility is 1 or 3;
    }

    internal void Clear()
    {
        active = 0;
        lastBoostPhase = lastBoostValue = lastAmmo = lastGauge = -1;
        spokenDuelMoves = null;
        spokenDuelTime = -1;
        spokeRenzokuken = spokeHits = NeedsFastPolling = false;
        previewedSwing = cuedSwing = -1;
        nextValue = retryAfter = 0;
    }
}
