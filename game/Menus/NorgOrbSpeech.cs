using System;
using System.Numerics;
using Ff8.Accessibility.Navigation;
using Ff8.Launcher.Accessibility;

namespace Ff8.Accessibility.Menus;

internal sealed class NorgOrbSpeech(GuestMemory memory, LauncherSpeech speech)
{
    private const uint CurrentField = 0x01cd2fc0;
    private const uint EngineMode = 0x01cd8fc6;
    private const uint Encounter = 0x01cff6e0;
    private const uint SceneModels = 0x01d287dc + 0x38;
    private const uint BattlePaused = 0x01d28de9;
    private const uint RenderFlags = 0x01d96a9c;
    private const uint Models = 0x01d972c0;
    private const uint VisibleModels = 0x01d97704;
    private const uint TextureMemory = 0x01b47818;
    private const int RowStride = 2048;
    private const int TileRows = 41;
    private const int TileRowBytes = 42;

    private readonly byte[] texture = new byte[(TileRows - 1) * RowStride + TileRowBytes];
    private readonly byte[] model = new byte[0x88];
    private readonly Orb right = new(0x60, 5, "Right orb");
    private readonly Orb left = new(0x61, 4, "Left orb");
    private long nextRead;

    internal void Update(bool battle, long now, Func<bool> currentBattle, Func<bool> hasFocus)
    {
        if (!battle || !IsNorgBattle())
        {
            Reset();
            return;
        }
        if (!IsDrawing() || !hasFocus())
        {
            right.Visible = left.Visible = default;
            return;
        }
        if (now < nextRead) return;
        nextRead = now + 75;

        Atlas rightAtlas = AtlasAt(right.Slot, right.Model);
        Atlas leftAtlas = AtlasAt(left.Slot, left.Model);
        if (rightAtlas.Info != 0 && leftAtlas.Info != 0 && rightAtlas.Page == leftAtlas.Page)
            rightAtlas = leftAtlas = default;

        Swatch rightColor = ReadColor(rightAtlas);
        Swatch leftColor = ReadColor(leftAtlas);
        if (!currentBattle() || !IsNorgBattle() || !IsDrawing())
        {
            right.Visible = left.Visible = default;
            return;
        }
        right.Observe(rightAtlas, rightColor);
        left.Observe(leftAtlas, leftColor);

        string rightChange = right.Change();
        string leftChange = left.Change();
        if ((rightChange == null && leftChange == null) || !hasFocus()) return;
        speech.ResetDeduplication();
        if (!speech.Speak(rightChange == null ? leftChange : leftChange == null ? rightChange : rightChange + " " + leftChange,
            interrupt: false)) return;
        if (rightChange != null) right.Spoken = right.Stable;
        if (leftChange != null) left.Spoken = left.Stable;
    }

    internal string DescribeTarget(int slot)
    {
        Orb orb = right.Visible.Info != 0 && right.Visible.Slot == slot ? right :
            left.Visible.Info != 0 && left.Visible.Slot == slot ? left : null;
        if (orb == null || !IsNorgBattle() || !IsDrawing() || AtlasAt(slot, orb.Model) != orb.Visible) return null;
        return orb.Stable == Swatch.Unknown ? orb.Name : orb.Name + ", " + ColorName(orb.Stable);
    }

    internal void Reset()
    {
        right.Reset();
        left.Reset();
        nextRead = 0;
    }

    private bool IsNorgBattle() =>
        memory.Word(CurrentField, out ushort field) && field == 189 &&
        memory.Word(EngineMode, out ushort mode) && mode is 3 or 4 &&
        memory.Word(Encounter, out ushort encounter) && encounter == 63 &&
        memory.Dword(SceneModels, out uint roster) && roster == 0x5d606154;

    private bool IsDrawing() =>
        memory.Byte(RenderFlags, out byte flags) && (flags & 0x9c) == 0x0c &&
        memory.Byte(BattlePaused, out byte pause) && pause == 0;

    private Atlas AtlasAt(int slot, byte id)
    {
        uint address = Models + (uint)slot * 0x9c;
        // The scene draw task and target mask suppress different teardown
        // and animation states. Both checks must still own the visible orb.
        if (!memory.Word(VisibleModels, out ushort visible) || (visible & (1 << slot)) == 0 ||
            !memory.Read(address, model, model.Length) || model[4] != id ||
            (model[0] & 0x17) != 3 || (model[2] & 0x84) != 0 || (model[0x0a] & 0x40) != 0)
            return default;
        uint info = BitConverter.ToUInt32(model, 0x84);
        if (info < 0x00400000 || !memory.Word(info + 2, out ushort mask) ||
            mask == 0 || (mask & ~0xfc0) != 0 || (mask & (mask - 1)) != 0)
            return default;
        return new Atlas(info, BitOperations.TrailingZeroCount((uint)mask), slot, id);
    }

    private Swatch ReadColor(Atlas atlas)
    {
        if (atlas.Info == 0) return Swatch.Unknown;
        int x = (atlas.Page / 2 + 10) * 64;
        int y = (atlas.Page & 1) * 128;
        uint tile = TextureMemory + (uint)(y * RowStride + x * 2);
        if (!memory.Read(tile, texture, texture.Length) || AtlasAt(atlas.Slot, atlas.Model) != atlas)
            return Swatch.Unknown;

        // The render upload copies a 21-word by 41-row tile into this page.
        // The initial blue tile and the three steady atlas tiles have these
        // signatures in both orb models. The intervening frames are flashes.
        ulong hash = 14695981039346656037UL;
        for (int row = 0; row < TileRows; ++row)
        {
            int first = row * RowStride;
            for (int pos = first; pos < first + TileRowBytes; ++pos)
                hash = unchecked((hash ^ texture[pos]) * 1099511628211UL);
        }
        return hash switch
        {
            0x343e05dbecfae0e8 or 0x1c203bb3b020ea1c => Swatch.Blue,
            0x64c95175a4fd441b => Swatch.Yellow,
            0xb4869435af3be67a => Swatch.Red,
            _ => Swatch.Unknown,
        };
    }

    private static string ColorName(Swatch value) => value switch
    {
        Swatch.Blue => "blue",
        Swatch.Yellow => "yellow",
        Swatch.Red => "red",
        _ => null,
    };

    private enum Swatch { Unknown, Blue, Yellow, Red }
    private readonly record struct Atlas(uint Info, int Page, int Slot, byte Model);

    private sealed class Orb(byte model, int slot, string name)
    {
        internal readonly byte Model = model;
        internal readonly int Slot = slot;
        internal readonly string Name = name;
        internal Atlas Visible;
        internal Swatch Stable;
        internal Swatch Spoken;
        private Swatch prior;

        internal void Observe(Atlas atlas, Swatch color)
        {
            Stable = atlas == Visible && color == prior ? color : Swatch.Unknown;
            Visible = atlas;
            prior = color;
        }

        internal string Change() => Stable == Swatch.Unknown || Stable == Spoken ? null : Name + ", " + ColorName(Stable) + ".";

        internal void Reset()
        {
            Visible = default;
            Stable = Spoken = prior = Swatch.Unknown;
        }
    }
}
