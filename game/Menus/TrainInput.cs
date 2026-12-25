using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Ff8.Accessibility.Navigation;

namespace Ff8.Accessibility.Menus;

internal sealed class TrainInput
{
    // Digits 1..4 use Cancel, Confirm, Card and Menu respectively.
    private readonly string[] keys = { "C", "X", "B", "V" };
    private readonly string[] buttons = { "B", "A", "X", "Y" };
    private readonly HashSet<int> virtualKeys = new() { 13, 8, 32, 37, 38, 39, 40, 'C', 'X', 'B', 'V', 'H', 'J' };
    private bool? controller;
    private bool loaded;
    private readonly HashSet<int> heldKeys = new();
    private readonly uint[] previous = new uint[4];
    private readonly long[] probeAfter = new long[4];
    internal bool Italian { get; private set; }

    internal TrainInput(bool italian = false) => Italian = italian;

    internal void SetDevice(bool usePad) => controller = usePad;

    private void Load()
    {
        loaded = true;
        try
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "My Games", "FINAL FANTASY VIII Remastered", "Steam");
            if (!Directory.Exists(root)) return;
            var profiles = Directory.GetDirectories(root).Where(d => File.Exists(Path.Combine(d, "config.txt"))).Take(2).ToArray();
            if (profiles.Length != 1) return;
            string profile = profiles[0];
            Italian = SpeechCatalog.ConfigLanguage(File.ReadAllText(Path.Combine(profile, "config.txt"))) == "it";
            foreach (string file in new[] { "keyboard.txt", "gamepad0_efigs.txt" })
            {
                string path = Path.Combine(profile, file);
                if (File.Exists(path)) Bind(File.ReadLines(path), file == "keyboard.txt");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    internal void Bind(IEnumerable<string> lines, bool keyboard)
    {
        foreach (string line in lines)
        {
            string[] parts = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != (keyboard ? 3 : 2) || !uint.TryParse(parts[^1], out uint code) || code == 0) continue;
            if (keyboard && code is >= 48 and <= 57 or >= 65 and <= 90) virtualKeys.Add((int)code);
            if (keyboard && parts[1] != "0") continue;
            int digit = parts[0] switch { "cancel" => 0, "select" => 1, "card" => 2, "menu" => 3, _ => -1 };
            if (digit >= 0 && PcSettingsSpeech.ButtonName(code, keyboard) is string label)
                (keyboard ? keys : buttons)[digit] = label;
        }
    }

    // Navigation actions already carry their source. During scripted input
    // there is no navigation action, so watch for fresh button presses only.
    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    private static extern uint GetState(int slot, out State state);

    [StructLayout(LayoutKind.Sequential)]
    private struct State
    {
        public uint Packet;
        public ushort Buttons;
        public byte Left, Right;
        public short X, Y, RX, RY;
    }

    internal void Sample(long now)
    {
        if (!loaded) Load();
        bool keyPressed = false;
        foreach (int key in virtualKeys)
        {
            if (GameNavigation.KeyIsDown(key)) keyPressed |= heldKeys.Add(key);
            else heldKeys.Remove(key);
        }
        bool padPressed = false;
        for (int i = 0; i < previous.Length; i++)
        {
            if (now < probeAfter[i]) continue;
            if (GetState(i, out State state) != 0)
            {
                previous[i] = 0;
                probeAfter[i] = now + 1000;
                continue;
            }
            controller ??= true;
            uint active = state.Buttons;
            if (state.Left > 48) active |= 1u << 16;
            if (state.Right > 48) active |= 1u << 17;
            if (Math.Abs((int)state.X) > 16383 || Math.Abs((int)state.Y) > 16383) active |= 1u << 18;
            padPressed |= (active & ~previous[i]) != 0;
            previous[i] = active;
        }
        Observe(keyPressed, padPressed);
    }

    internal void Observe(bool keyPressed, bool padPressed)
    {
        if (padPressed) SetDevice(true);
        else if (keyPressed) SetDevice(false);
    }

    private string Name(char digit)
    {
        string label = (controller == true ? buttons : keys)[digit - '1'];
        return Italian ? label switch
        {
            "A" => "a", "B" => "bi", "C" => "ci", "V" => "vi", "X" => "ics", "Y" => "ipsilon",
            _ => label
        } : label;
    }

    // TrainKeypad.Decode validates the four substitutions. Keep digits until
    // an input source is known, and resolve again when the entry window opens.
    internal string Sequence(string digits) =>
        controller == null || digits is not [>= '1' and <= '4', ',', ' ', >= '1' and <= '4', ',', ' ',
            >= '1' and <= '4', ',', ' ', >= '1' and <= '4', '.'] ? digits :
            $"{Name(digits[0])}, {Name(digits[3])}, {Name(digits[6])}, {Name(digits[9])}.";

    internal string Diagram() => (controller == true ? "Controller" : "Tastiera") +
        $". Uno, {Name('1')}. Due, {Name('2')}. Tre, {Name('3')}. Quattro, {Name('4')}.";
}
