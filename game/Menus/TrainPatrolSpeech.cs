using System;
using Ff8.Accessibility.Navigation;
using Ff8.Launcher.Accessibility;

namespace Ff8.Accessibility.Menus;

internal sealed class TrainPatrolSpeech
{
    private const uint HeldFieldControls = 0x01ce48b0;
    private const uint CurrentField = 0x01cd2fc0;
    private const uint Actors = 0x01d9cf88;
    private const uint ActorCount = 0x01d9d019;
    private const int ActorSize = 612;

    // Apertures in the two escort cars, in the native 320-wide camera view
    // at the end of the scripted pan. The narrow door glass is included.
    // Leave space at the edges so an actor behind a pillar stays silent.
    private static readonly (int Left, int Right)[] LeftWindows =
    {
        (11, 42), (52, 84), (94, 125), (135, 166), (176, 208), (283, 294)
    };
    private static readonly (int Left, int Right)[] RightWindows =
    {
        (24, 32), (107, 137), (149, 179), (190, 221), (231, 262), (273, 303)
    };

    private readonly GuestMemory memory;
    private readonly TextWindowReader windows;
    private readonly LauncherSpeech speech;
    private readonly TrainKeypad keypad;
    private ushort room;
    private bool looking;
    internal bool ReadingCode => keypad.ReadingCode;
    internal bool QueueSpeech { get; private set; }
    private readonly byte[] camera = new byte[40];
    private readonly byte[] guards = new byte[ActorSize + 0xba];
    private Sighting? lastBlue;
    private Sighting? lastRed;
    private string candidate;
    private string spoken;
    private long stableSince;
    private long nextSample;
    private long nextSpeech;

    internal TrainPatrolSpeech(GuestMemory memory, TextWindowReader windows, LauncherSpeech speech, Action<bool> cue, TrainInput input)
    {
        this.memory = memory;
        this.windows = windows;
        this.speech = speech;
        keypad = new TrainKeypad(speech, cue, input);
    }

    internal void Reset()
    {
        keypad.Reset();
        room = 0;
        looking = false;
        lastBlue = lastRed = null;
        candidate = spoken = null;
        stableSince = nextSample = nextSpeech = 0;
    }

    internal bool Update(uint loop, ushort field, long now, Func<bool> hasFocus, MenuFocus? focus, bool timerVisible)
    {
        QueueSpeech = false;
        if (field is not (896 or 902 or 903) || !hasFocus())
        {
            if (room != 0) Reset();
            return false;
        }
        if (room != field) Reset();
        room = field;
        TrainWindows visible = windows.ReadTrain(loop, field);
        if (!memory.Word(CurrentField, out ushort current) || current != field || !hasFocus())
        {
            Reset();
            return false;
        }
        // Slot 3 opens during the last instructions. Wait for the HUD
        // countdown so the final line of dialogue cannot cancel the hint.
        keypad.Update(field, timerVisible ? visible : visible with { Climb = null }, now);
        QueueSpeech = ReadingCode || (field != 896 && visible.Result);
        if (timerVisible && field != 896 && (visible.Climb != null || ReadingCode || visible.Enter))
            Sample(field, now, hasFocus);
        else
        {
            lastBlue = lastRed = null;
            candidate = spoken = null;
            looking = false;
        }
        return TextWindowReader.HandledTrainWindow(focus, visible, ReadingCode);
    }

    private void Sample(ushort field, long now, Func<bool> hasFocus)
    {
        if (now < nextSample) return;
        nextSample = now + 55;

        bool left = field == 902;
        int control = left ? 4 : 8;
        short pan = left ? (short)28 : (short)-4;
        int firstActor = left ? 5 : 3;
        if (!FieldCamera.TryRead(memory, camera, out FieldCamera view, out short scroll) ||
            !memory.Byte(ActorCount, out byte count) || count <= firstActor + 1 || count > 64 ||
            !memory.Dword(Actors, out uint address) || address < 0x00400000 ||
            !memory.Read(address + (uint)(firstActor * ActorSize + 0x160), guards, guards.Length) ||
            !memory.Word(CurrentField, out ushort current) || current != field || !hasFocus())
        {
            lastBlue = lastRed = null;
            candidate = null;
            return;
        }

        Sighting? blue = ReadGuard(0, firstActor, left ? 43 : 27, view, scroll, pan, left);
        Sighting? red = ReadGuard(ActorSize, firstActor + 1, left ? 49 : 33, view, scroll, pan, left);
        bool inspecting = IsLooking(control) && Math.Abs(scroll - pan) <= 8;
        if (looking != inspecting) candidate = spoken = null;
        looking = inspecting;
        bool overlap = blue is Sighting b && red is Sighting r && Math.Abs(b.ScreenX - r.ScreenX) < 10;
        if (!overlap)
        {
            if (Approaching(blue, lastBlue, left)) keypad.Warn(false, null, now);
            if (Approaching(red, lastRed, left)) keypad.Warn(true, null, now);
        }
        string blueSpeech = Describe("Blue guard", blue, lastBlue, left);
        string redSpeech = Describe("Red guard", red, lastRed, left);
        lastBlue = blue;
        lastRed = red;

        // Describe an empty view only when the player has actually panned.
        if (!inspecting) return;
        string label = overlap
            ? "Guard in view."
            : blueSpeech == null && redSpeech == null ? "No guards in view."
            : blueSpeech == null ? redSpeech : redSpeech == null ? blueSpeech : blueSpeech + " " + redSpeech;
        if (label != candidate)
        {
            candidate = label;
            stableSince = now;
            return;
        }

        long duration = blue == null && red == null ? 700 : 55;
        if (label != spoken && now - stableSince >= duration && now >= nextSpeech && hasFocus())
        {
            speech.ResetDeduplication();
            if (speech.Speak(label, interrupt: false)) spoken = label;
            nextSpeech = now + 1200;
        }
    }

    private bool IsLooking(int control) => memory.Word(HeldFieldControls, out ushort held) && (held & control) != 0;

    private static bool Approaching(Sighting? current, Sighting? previous, bool left) =>
        current is Sighting c && previous is Sighting p && Math.Abs(c.TrackY - p.TrackY) >= 8 &&
        (c.TrackY > p.TrackY) == left;

    private Sighting? ReadGuard(int offset, int model, int script, FieldCamera view, short scroll, short pan, bool left)
    {
        if ((guards[offset] & 8) != 0 || BitConverter.ToInt16(guards, offset + 0xb8) != model ||
            BitConverter.ToUInt16(guards, offset + 0x18) != script) return null;

        double x = BitConverter.ToInt32(guards, offset + 0x30) / 4096.0;
        double y = BitConverter.ToInt32(guards, offset + 0x34) / 4096.0;
        double z = BitConverter.ToInt32(guards, offset + 0x38) / 4096.0;
        if (Math.Abs(z - 264) > 16 || !view.TryProject(new FieldPoint(x, y, z + 225), out double sx, out double sy) ||
            sx is < 4 or > 316 || sy is < 126 or > 166) return null;

        double apertureX = sx + scroll - pan;
        foreach (var window in left ? LeftWindows : RightWindows)
            if (apertureX >= window.Left && apertureX <= window.Right) return new Sighting(y, sx);
        return null;
    }

    private static string Describe(string name, Sighting? sighting, Sighting? previous, bool left)
    {
        if (sighting is not Sighting current) return null;
        if (previous is not Sighting prior || Math.Abs(current.TrackY - prior.TrackY) < 8) return name + " in view.";
        return (current.TrackY > prior.TrackY) == left ? name + " approaching." : name + " moving away.";
    }

    private readonly record struct Sighting(double TrackY, double ScreenX);
}
