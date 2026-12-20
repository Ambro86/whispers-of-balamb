using System;
using System.Collections.Generic;

namespace Ff8.Accessibility.Navigation;

internal sealed partial class FieldReader
{
    // The field engine uses this lookup for the shallow octant, in steps of 1/256 turn.
    // Read it from the same verified engine as the actor records.
    private readonly byte[] talkAngles = new byte[258];
    private bool haveTalkAngles;
    private readonly byte[] actionHeader = new byte[64];

    // Mirror the field's Confirm dispatch (004796E0 and 00477380). Walking uses a
    // different heading. Only the best facing match receives the input, including
    // actors with invisible models such as the counter and draw-point triggers.
    internal static int ConfirmOwner(byte[] data, int count, int player, byte[] angles)
    {
        if (count is < 1 or > 48 || player < 0 || player >= count ||
            data.Length < count * ActorSize || angles.Length < 258) return -1;

        int source = player * ActorSize;
        int x = Coord(source), y = Coord(source + 4), z = Coord(source + 8);
        int radius = Word(data, source + 0x1F6), facing = data[source + 0x241];
        int best = 64, owner = -1;
        for (int index = 0; index < count; index++)
        {
            int actor = index * ActorSize;
            if (index == player || data[actor + 0x24B] != 0 || Short(data, actor + 0x218) == -1) continue;
            int dx = Coord(actor) - x, dy = Coord(actor + 4) - y;
            if ((dx == 0 && dy == 0) || Math.Abs(Coord(actor + 8) - z) >= 256) continue;
            int reach = radius + Word(data, actor + 0x1F8);
            if (Math.Abs(dx) >= reach || Math.Abs(dy) >= reach) continue;
            int distance = (int)Math.Sqrt((long)dx * dx + (long)dy * dy);
            if (distance >= reach) continue;

            int u = dx * 128 / distance, v = dy * 128 / distance;
            int delta = angles[2 * Math.Min(Math.Abs(u), Math.Abs(v))];
            int direction = Math.Abs(u) <= Math.Abs(v)
                ? (v <= 0 ? Math.Sign(u) * delta : 128 - Math.Sign(u) * delta)
                : (u > 0 ? 64 + Math.Sign(v) * delta : 192 - Math.Sign(v) * delta);
            int diff = Math.Abs(((direction - facing + 128) & 255) - 128);
            if (diff >= best) continue;
            best = diff;
            owner = index;
        }
        return owner;

        int Coord(int offset) => BitConverter.ToInt32(data, offset + 0x190) >> 12;
    }

    // bgeat_1 loads a different cast during the early Garden visit. Match the
    // visible worker and her live counter by script, independent of actor slots.
    internal static (int Worker, int Trigger) CounterActors(byte[] data, int count, bool left)
    {
        int worker = -1, trigger = -1;
        for (int i = 0; i < count; i++)
        {
            int offset = i * ActorSize;
            int script = Word(data, offset + 0x178);
            int model = Short(data, offset + 0x218);
            bool hidden = (data[offset + 0x160] & 8) != 0;
            if (script == (left ? 139 : 123) && model == 12 && !hidden) worker = i;
            if (script == (left ? 133 : 129) && model == 13 && hidden && data[offset + 0x24B] == 0)
                trigger = i;
        }
        return (worker, trigger);
    }

    private void ReadInteraction(int player, int count, uint actorAddress, List<FieldTarget> targets)
    {
        if (!haveTalkAngles)
        {
            if (!memory.Read(0x00B80C18, talkAngles, talkAngles.Length) ||
                talkAngles[0] != 0 || talkAngles[128] != 21 || talkAngles[180] != 32) return;
            haveTalkAngles = true;
        }
        int owner = ConfirmOwner(actors, count, player, talkAngles);
        if (owner < 0) return;
        int offset = owner * ActorSize;
        ushort script = Word(actors, offset + 0x178);
        if (!HasConfirmScript(script, out bool draw) ||
            !memory.Byte(FieldInputLocked, out byte locked) || locked != 0 ||
            !memory.Dword(ActorArray, out uint stillHere) || stillHere != actorAddress ||
            !memory.Byte(actorAddress + (uint)(player * ActorSize) + 0x241, out byte facing) ||
            facing != actors[player * ActorSize + 0x241] ||
            !memory.Byte(actorAddress + (uint)offset + 0x24B, out byte disabled) || disabled != 0 ||
            !memory.Word(actorAddress + (uint)offset + 0x178, out ushort current) || current != script)
            return;

        foreach (FieldTarget target in targets)
        {
            if (target.Kind == CueKind.Exit || target.StoryOnly || target.Label == "Save point") continue;
            if (draw)
            {
                // A marker's walking stance can be offset from its actual particle origin.
                int slot = target.Id - 200;
                if ((uint)slot >= markerStates.Length || target.Label != "Draw point" ||
                    markerStates[slot] != 1 || Position(markers, slot * 24).Distance(ActorPosition(offset)) >= 2)
                    continue;
            }
            else if (target.InteractionActor != owner) continue;
            target.CanConfirm = true;
        }
    }

    // An empty push handler is common on scenery, followers and walk-up events.
    // Do not transfer the input to the next nearest actor in that case.
    private bool HasConfirmScript(ushort script, out bool draw)
    {
        draw = false;
        if (!memory.Dword(FieldScriptEntries, out uint entries) || !memory.Dword(FieldScriptInstructions, out uint code) ||
            entries < 0x400000 || code <= entries || code - entries > 0x10000) return false;
        uint entry = entries + (script + 2u) * 2;
        if (entry + 4 > code || !memory.Read(entry, actionHeader, 4)) return false;
        int start = Word(actionHeader, 0) & 0x7fff;
        int length = (Word(actionHeader, 2) & 0x7fff) - start;
        uint address = code + (uint)start * 4;
        int size = Math.Min(length, 16) * 4;
        if (length < 3 || !memory.Read(address, actionHeader, size) ||
            BitConverter.ToUInt32(actionHeader, 0) != 0x05000000u + script + 2u) return false;
        uint first = BitConverter.ToUInt32(actionHeader, 4);
        if (first == 0 || first >> 24 is 6 or 28) return false;
        // The field scripts put DRAWPOINT after setup and, sometimes, a branch.
        for (int i = 8; i < size; i += 4)
            if (BitConverter.ToUInt32(actionHeader, i) == 0x137) { draw = true; break; }
        return true;
    }
}
