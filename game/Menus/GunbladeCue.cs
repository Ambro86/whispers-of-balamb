using System;
using Ff8.Accessibility.Navigation;

namespace Ff8.Accessibility.Menus;

// Normal gunblade swings share the battle timing routine with Renzokuken,
// but have a single strike and no drawn meter. Follow the visible swing,
// leaving both the button press and its success entirely to the game.
internal sealed class GunbladeCue
{
    private const uint Window = 0x01d766a0, Update = 0x004ba6c0, Owner = 0x01d98210;
    private const uint Models = 0x01d972c0, Stride = 0x9c;
    private readonly byte[] action = new byte[0x5a];
    private bool sounded;
    internal bool Pending { get; private set; }

    internal void Reset() => Pending = sounded = false;

    internal static bool Squall(uint actor, byte model, byte partyId, byte present) =>
        actor >= Models && actor <= Models + 2 * Stride && (actor - Models) % Stride == 0 &&
        model == 0 && partyId == 0 && (present & (1 << (int)((actor - Models) / Stride))) != 0;

    internal bool Sample(ReadOnlySpan<byte> swing, byte timing, bool manual)
    {
        int state = BitConverter.ToUInt16(swing);
        if (swing[0x54] == 0 || BitConverter.ToUInt16(swing[0x42..]) != 1 ||
            BitConverter.ToUInt16(swing[0x44..]) != 0 || state is < 3 or > 6)
        {
            Reset();
            return false;
        }
        if (state < 6) sounded = false;
        if (!manual || BitConverter.ToUInt16(swing[0x4c..]) != 0 || BitConverter.ToUInt16(swing[0x22..]) != 0)
            sounded = true;
        Pending = !sounded;
        // The evaluator accepts offset + 5 > 19, ending after 26.
        // Allow time for buffered sound and a human response. A late first
        // sample must never cue the tail end of a swing.
        int offset = BitConverter.ToInt16(swing[0x4e..]);
        if (sounded || state != 6 || timing != 1 || offset is < 1 or > 6) return false;
        sounded = true;
        Pending = false;
        return true;
    }

    internal bool Read(GuestMemory memory)
    {
        if (!memory.Dword(Window, out uint update) || update != Update ||
            !memory.Dword(Window + 8, out uint draw) || draw != 0 ||
            !memory.Word(Window + 0x61, out ushort flags) || flags != 0x100 ||
            !memory.Dword(Owner, out uint actor) || actor < Models || actor > Models + 2 * Stride ||
            !memory.Byte(actor + 4, out byte model) ||
            !memory.Byte(0x01d27bcb + (actor - Models) / Stride * 0xd0, out byte partyId) ||
            !memory.Byte(0x01d97704, out byte visible) || !Squall(actor, model, partyId, visible))
        {
            Reset();
            return false;
        }
        if (!memory.Byte(0x01d28de9, out byte pause) || pause != 0 ||
            !memory.Word(0x01cd8fc6, out ushort mode) || mode is not (3 or 4) ||
            !memory.Byte(0x01cfe978, out byte settings) ||
            !memory.Byte(Window + 0x60, out byte timing) ||
            !memory.Read(Window + 0xb0, action, action.Length) ||
            !memory.Dword(Window, out uint check) || check != Update ||
            !memory.Dword(Owner, out uint current) || current != actor) return false;
        return Sample(action, timing, (settings & 1) == 0);
    }
}
