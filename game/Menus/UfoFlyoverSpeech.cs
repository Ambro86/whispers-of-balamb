using System;
using Ff8.Accessibility.Navigation;
using Ff8.Launcher.Accessibility;

namespace Ff8.Accessibility.Menus;

internal sealed class UfoFlyoverSpeech(GuestMemory memory, LauncherSpeech speech)
{
    private const uint EngineMode = 0x01cd8fc6;
    private const uint BattlePaused = 0x01d28de9;
    private const uint RenderFlags = 0x01d96a9c;
    private const uint Encounter = 0x01cff6e0;
    private const uint FirstEnemy = 0x01d97494;
    private const ushort FirstSighting = 745;
    private const ushort LastSighting = 748;
    private const byte FirstFlyoverModel = 154;
    private const uint CameraMatrix = 0x01d97778;
    private const uint ViewProjection = 0x01ca92dc;

    private readonly byte[] model = new byte[0x60];
    private readonly byte[] camera = new byte[0x20];
    private readonly byte[] projection = new byte[10];
    private ushort spokenEncounter;
    private long retryAfter;

    internal void Update(bool battle, bool covered, long now, Func<bool> currentBattle, Func<bool> hasFocus)
    {
        if (!battle)
        {
            Clear();
            return;
        }
        if (covered || now < retryAfter || !memory.Word(Encounter, out ushort encounter) ||
            encounter is < FirstSighting or > LastSighting || spokenEncounter == encounter ||
            !hasFocus() || !currentBattle() || !FlyoverInView(encounter) ||
            !memory.Word(Encounter, out ushort current) || current != encounter || !currentBattle() || !hasFocus())
            return;

        string cargo = encounter switch
        {
            FirstSighting => "a stone head",
            746 => "a cow",
            747 => "a pattern of green rings",
            _ => "a pyramid"
        };
        string description = $"A UFO flies past carrying {cargo}.";
        speech.ResetDeduplication();
        if (speech.Speak(description, interrupt: false)) spokenEncounter = encounter;
        else retryAfter = now + 220;
    }

    private void Clear()
    {
        spokenEncounter = 0;
        retryAfter = 0;
    }

    private bool FlyoverInView(ushort encounter)
    {
        // The encounter stages the model offscreen before the camera can show the flyover.
        if (!memory.Word(EngineMode, out ushort mode) || mode is not (3 or 4) ||
            !memory.Byte(BattlePaused, out byte pause) || pause != 0 ||
            !memory.Byte(RenderFlags, out byte flags) || (flags & 0x9c) != 0x0c ||
            !memory.Read(FirstEnemy, model, model.Length) || model[4] != FirstFlyoverModel + encounter - FirstSighting ||
            (model[0] & 6) != 2 || (model[2] & 0x84) != 0 || model[5] is not (0 or 2) ||
            model[5] == 2 && model[7] < 128 ||
            !memory.Read(CameraMatrix, camera, camera.Length) ||
            !memory.Read(ViewProjection, projection, projection.Length))
            return false;

        // Compose the model position with the battle camera as the native renderer does.
        int x = BitConverter.ToInt32(model, 0x54);
        int y = BitConverter.ToInt32(model, 0x58);
        int z = BitConverter.ToInt32(model, 0x5c);
        double Rotate(int offset) =>
            (BitConverter.ToInt16(camera, offset) * (double)x +
             BitConverter.ToInt16(camera, offset + 2) * (double)y +
             BitConverter.ToInt16(camera, offset + 4) * (double)z) / 4096;
        double depth = Rotate(12) + BitConverter.ToInt32(camera, 0x1c);
        int zoom = BitConverter.ToUInt16(projection, 8);
        if (zoom is < 1 or > 4096 || depth <= zoom * .5)
            return false;

        double screenX = BitConverter.ToInt16(projection, 2) +
            (Rotate(0) + BitConverter.ToInt32(camera, 0x14)) * zoom / depth;
        double screenY = BitConverter.ToInt16(projection, 6) +
            (Rotate(6) + BitConverter.ToInt32(camera, 0x18)) * zoom / depth;

        // Wait until the center of the model has entered the viewport.
        return screenX is >= 36 and <= 284 && screenY is >= 16 and <= 204;
    }
}
