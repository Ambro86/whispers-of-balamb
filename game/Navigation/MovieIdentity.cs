using System;

namespace Ff8.Accessibility.Navigation;

// The EFIGS video player assigns a number when opening the actual filename.
// disc02_17h.avi => 217. Credits.avi => 999. The camera alone is ambiguous
// for three pairs of files, including two consecutive movies in one field.
internal static class MovieIdentity
{
    internal const string Garden = "movie.2.E4E3FE04B4FF111369E4936BAF814A57DD9DCFD6A3E82DE697BA70238510F02C";
    internal const string Chamber = "movie.3.4C4F62F59BDFF78F84CF1A7F14B9AF90F60C56B875C7EF3D74471A8B7A4C36B1";
    internal const string Visor = "movie.3.6DAAD5C53656DC94C2582E117F1740848FB2B44D9AE1DF68D55A490B49C88FE4";
    private const uint Number = 0x01742584, Decoder = 0x01781c68, Frame = 0x01781d5c;
    private const uint Renderer = 0x0178b684, MovieType = 0x016913d4;
    internal const string Credits = "credits";
    private static uint Image(GuestMemory memory) => unchecked((uint)memory.EngineBase.ToInt32());

    internal static string Select(string key, uint number) => key switch
    {
        Garden => number switch { 122 => Garden + ".22", 130 => Garden + ".30", _ => null },
        Chamber => number switch { 204 => Chamber + ".04", 205 => Chamber + ".05", _ => null },
        Visor => number switch { 217 => Visor + ".17", 218 => Visor + ".18", _ => null },
        _ => key
    };

    internal static string Read(string key, GuestMemory memory)
    {
        if (key != Garden && key != Chamber && key != Visor) return key;
        uint image = Image(memory);
        return memory.NativeDword(image + Number, out uint id) &&
            memory.NativeDword(image + Decoder, out uint decoder) && decoder != 0 &&
            memory.NativeDword(image + Number, out uint current) && current == id ? Select(key, id) : null;
    }

    // The additional Remastered credits run on a PC overlay, outside the
    // 15 fps field movie loop. Current frame is the decoder's 30 fps count.
    internal static bool CreditsVisible(uint number, uint typeRva, uint mode, byte active, byte skipping, uint frame) =>
        number == 999 && typeRva == MovieType && mode == 4 && active == 1 && skipping == 0 && frame is > 0 and <= 12913;

    internal static bool ReadCredits(GuestMemory memory, out int frame)
    {
        frame = 0;
        uint image = Image(memory);
        if (!memory.NativeDword(image + Number, out uint id) || id != 999 ||
            !memory.NativeDword(image + Renderer, out uint renderer) || renderer == 0 ||
            !memory.NativeDword(renderer + 0x1260, out uint player) || player == 0 ||
            !memory.NativeDword(player, out uint type) || type != image + MovieType ||
            !memory.NativeDword(player + 0x18, out uint mode) ||
            !memory.NativeByte(player + 0x20, out byte active) ||
            !memory.NativeByte(player + 0x21, out byte skipping) ||
            !memory.NativeDword(image + Decoder, out uint decoder) || decoder == 0 ||
            !memory.NativeDword(image + Frame, out uint count) ||
            !CreditsVisible(id, type - image, mode, active, skipping, count) ||
            !memory.NativeDword(renderer + 0x1260, out uint same) || same != player ||
            !memory.NativeDword(image + Number, out uint current) || current != id) return false;
        frame = (int)count;
        return true;
    }
}
