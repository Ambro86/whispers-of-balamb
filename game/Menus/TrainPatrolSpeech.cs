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
    private readonly byte[] camera = new byte[40];
    private readonly byte[] guards = new byte[ActorSize + 0xba];
    private Sighting? lastBlue;
    private Sighting? lastRed;
    private string candidate;
    private string spoken;
    private long stableSince;
    private long nextSample;
    private long nextSpeech;

    internal TrainPatrolSpeech(GuestMemory memory, TextWindowReader windows, LauncherSpeech speech)
    {
        this.memory = memory;
        this.windows = windows;
        this.speech = speech;
    }

    internal void Reset()
    {
        lastBlue = lastRed = null;
        candidate = spoken = null;
        stableSince = nextSample = nextSpeech = 0;
    }

    internal void Update(uint loop, ushort field, long now, Func<bool> hasFocus)
    {
        bool left = field == 902;
        int control = left ? 4 : 8;
        if (field is not (902 or 903) || !IsLooking(control))
        {
            Reset();
            return;
        }
        if (now < nextSample) return;
        nextSample = now + 100;

        short pan = left ? (short)28 : (short)-4;
        int firstActor = left ? 5 : 3;
        if (!windows.TrainRoofPromptVisible(loop) ||
            !FieldCamera.TryRead(memory, camera, out FieldCamera view, out short scroll) || Math.Abs(scroll - pan) > 8 ||
            !memory.Byte(ActorCount, out byte count) || count <= firstActor + 1 || count > 64 ||
            !memory.Dword(Actors, out uint address) || address < 0x00400000 ||
            !memory.Read(address + (uint)(firstActor * ActorSize + 0x160), guards, guards.Length) ||
            !memory.Word(CurrentField, out ushort current) || current != field || !IsLooking(control))
        {
            lastBlue = lastRed = null;
            candidate = null;
            return;
        }

        Sighting? blue = ReadGuard(0, firstActor, left ? 43 : 27, view, scroll, pan, left);
        Sighting? red = ReadGuard(ActorSize, firstActor + 1, left ? 49 : 33, view, scroll, pan, left);
        string blueSpeech = Describe("Blue guard", blue, lastBlue, left);
        string redSpeech = Describe("Red guard", red, lastRed, left);
        lastBlue = blue;
        lastRed = red;

        string label = blue is Sighting b && red is Sighting r && Math.Abs(b.ScreenX - r.ScreenX) < 10
            ? "Guard in view."
            : blueSpeech == null && redSpeech == null ? "No guards in view."
            : blueSpeech == null ? redSpeech : redSpeech == null ? blueSpeech : blueSpeech + " " + redSpeech;
        if (label != candidate)
        {
            candidate = label;
            stableSince = now;
            return;
        }

        long duration = blue == null && red == null ? 700 : 120;
        if (label != spoken && now - stableSince >= duration && now >= nextSpeech && hasFocus())
        {
            speech.ResetDeduplication();
            if (speech.Speak(label, interrupt: false)) spoken = label;
            nextSpeech = now + 1200;
        }
    }

    private bool IsLooking(int control) => memory.Word(HeldFieldControls, out ushort held) && (held & control) != 0;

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
