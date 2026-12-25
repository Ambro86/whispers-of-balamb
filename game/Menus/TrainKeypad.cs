using System;
using System.Buffers.Binary;
using Ff8.Launcher.Accessibility;

namespace Ff8.Accessibility.Menus;

// The four AMES windows can overlap. Focus alone cannot tell which prompts
// have appeared. Only remember digits from a complete, visible Rinoa page.
internal readonly record struct TrainWindows(string Digits, bool Enter, bool Result,
    string Climb, string Blue, string Red);

internal sealed class TrainKeypad
{
    private readonly LauncherSpeech speech;
    private readonly Action<bool> cue;
    private readonly TrainInput input;
    private ushort room;
    private string pending;
    private long lastCode;
    private bool repeated;
    private bool explained;
    private string climb;
    private string blue;
    private string red;
    private long nextBlue, nextRed;

    internal TrainKeypad(LauncherSpeech speech, Action<bool> cue, TrainInput input = null)
    {
        this.speech = speech;
        this.cue = cue;
        this.input = input;
    }

    internal bool ReadingCode => pending != null;

    internal static string Decode(ReadOnlySpan<byte> page, ReadOnlySpan<byte> numbers)
    {
        if (numbers.Length < 16) return null;
        Span<char> digits = stackalloc char[4];
        int count = 0;
        for (int i = 0; i < page.Length; ++i)
        {
            int op = page[i];
            if (op is 0 or 1 or 7)
                return count == 4 ? $"{digits[0]}, {digits[1]}, {digits[2]}, {digits[3]}." : null;
            if (op >= 0x20 || op == 2) continue;
            if (++i == page.Length) break;
            if (op != 4) continue;
            if (count >= 4 || (page[i] != 0x30 + count && page[i] != 0x20 + count)) return null;
            uint digit = BinaryPrimitives.ReadUInt32LittleEndian(numbers.Slice(count * 4));
            if (digit is < 1 or > 4) return null;
            digits[count++] = (char)('0' + digit);
        }
        return null;
    }

    internal void Reset()
    {
        room = 0;
        pending = climb = blue = red = null;
        nextBlue = nextRed = lastCode = 0;
        repeated = explained = false;
    }

    internal void Update(ushort field, TrainWindows visible, long now)
    {
        if (field != room)
        {
            Reset();
            room = field;
        }

        if (visible.Result || (visible.Climb != null && visible.Digits == null && !visible.Enter) ||
            (now - lastCode > 5000 && !(visible.Enter && repeated)))
            pending = null;
        if (visible.Digits != null && !visible.Result)
        {
            if (pending != visible.Digits)
            {
                speech.ResetDeduplication();
                if (speech.Speak(input?.Sequence(visible.Digits) ?? visible.Digits))
                {
                    pending = visible.Digits;
                    repeated = false;
                }
            }
            lastCode = now;
        }
        if (visible.Enter && !repeated && pending != null)
            repeated = speech.Speak((input?.Italian == true ? "Via. " : "Enter. ") +
                (input?.Sequence(pending) ?? pending), interrupt: false);

        if (visible.Climb != null && visible.Climb != climb)
        {
            speech.ResetDeduplication();
            string hint = field == 902 ? "Hold L1 or LB to look left." : "Hold R1 or RB to look right.";
            string text = explained ? visible.Climb :
                visible.Climb + ". " + hint + " Low tone, blue guard. High tone, red guard.";
            if (speech.Speak(text, interrupt: false)) explained = true;
        }
        climb = visible.Climb;
        if (visible.Blue != null && visible.Blue != blue) Warn(false, visible.Blue, now);
        if (visible.Red != null && visible.Red != red) Warn(true, visible.Red, now);
        blue = visible.Blue;
        red = visible.Red;
    }

    // The tone can start immediately even with all four digits still in the
    // speech queue. Coalesce the actor sighting and the matching lookout call.
    internal void Warn(bool isRed, string message, long now)
    {
        ref long next = ref (isRed ? ref nextRed : ref nextBlue);
        if (now >= next)
        {
            cue?.Invoke(isRed);
            next = now + 3500;
        }
        if (message != null)
        {
            speech.ResetDeduplication();
            speech.Speak(message, interrupt: false);
        }
    }
}
