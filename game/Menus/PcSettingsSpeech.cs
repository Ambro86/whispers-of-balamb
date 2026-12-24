using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using Ff8.Accessibility.Navigation;

namespace Ff8.Accessibility.Menus;

internal sealed class PcSettingsSpeech
{
    // The Remastered pause and settings screens are native Windows objects.
    // Guest menu windows can remain active below the entire PC overlay.
    private const uint RendererInstanceRva = 0x0178b684;
    private const uint TitleLogoType = 0x016913f0;
    private const uint MainMenuType = 0x0169b0a4;
    private const uint OptionsMenuType = 0x016975f4;
    private const uint SystemOptionsType = 0x016a0d84;
    private const uint ControlsMenuType = 0x01697870;
    private const uint KeyboardMenuType = 0x01698634;
    private const uint ControllerMenuType = 0x0169733c;
    private const uint CheatsType = 0x0169ace4;
    private const uint BoostsType = 0x0169649c;
    private const uint SpriteType = 0x01699f98;
    private const uint FirstWidgetTable = 0x01696000;
    private const uint LastWidgetTable = 0x016a6000;

    private static readonly Dictionary<string, string> Labels = new(StringComparer.Ordinal)
    {
        ["game-setting"] = "Game Options",
        ["parameter-change"] = "Cheats",
        ["boost-setting"] = "Boosts",
        ["exit"] = "Exit",
        ["system-setting"] = "System",
        ["key-bind"] = "Edit Controls",
        ["accessibility"] = "Accessibility",
        ["KeyBoard"] = "Keyboard",
        ["GamePad"] = "Controller",
        ["resolution"] = "Resolution",
        ["screen-mode"] = "Display Mode",
        ["display"] = "Primary Display",
        ["brightness"] = "Brightness",
        ["anti-aliasing"] = "Antialiasing",
        ["camera-moving-scale"] = "Battlecam Trigger Rate",
        ["camera-speed"] = "Camera Speed",
        ["master-volume"] = "Master Volume",
        ["background-music-volume"] = "Background Music Volume",
        ["sound-effect-volume"] = "Sound Effect Volume",
        ["cursor"] = "Cursor",
        ["active-time-battle"] = "Active Time Battle",
        ["libra"] = "Scan",
        ["battle-speed"] = "Battle Speed",
        ["battle-message"] = "Battle Message",
        ["field-message"] = "Field Message",
        ["item"] = "All Items",
        ["ability"] = "All Abilities",
        ["GFlevel"] = "GF Max Level",
        ["gil"] = "Max Gil",
        ["magic"] = "Max Magic",
        ["skil"] = "All Limit Breaks",
        ["card"] = "All Cards",
        ["high-speed"] = "Speed Boost, three times speed",
        ["battle-assist"] = "Battle Assist",
        ["no-encount"] = "No Encounters",
        ["back"] = "Back",
        ["initialize"] = "Default",
        ["apply"] = "Apply",
        ["default"] = "Cancel",
        ["information-decide"] = "Yes",
        ["information-cancel"] = "No"
    };

    private static readonly Dictionary<string, Binding> Bindings = new(StringComparer.Ordinal)
    {
        ["UpMove"] = new(3, "Move Up"),
        ["DownMove"] = new(6, "Move Down"),
        ["LeftMove"] = new(4, "Move Left"),
        ["RightMove"] = new(5, "Move Right"),
        ["Decide"] = new(0, "Confirm"),
        ["Cancel"] = new(1, "Cancel"),
        ["Menu"] = new(2, "Menu"),
        ["CardGame"] = new(8, "Triple Triad or GF Boost"),
        ["Pause"] = new(7, "Pause"),
        ["LeftRotate"] = new(9, "Rotate Camera Left"),
        ["RightRotate"] = new(10, "Rotate Camera Right or Pull Trigger"),
        ["ViewChange"] = new(12, "Change Point of View"),
        ["BattleEscape"] = new(11, "Flee Battle"),
        ["MapChange"] = new(13, "Map Change")
    };

    private readonly GuestMemory memory;
    private readonly uint image;
    private readonly byte[] node = new byte[0x44];
    private readonly byte[] name = new byte[64];
    private readonly byte[] reference = new byte[8];
    private readonly List<Marker> markers = new();
    private uint previousLayout;
    private uint previousMenu;
    private long refreshAfter;

    internal static bool IsAccessibility(MenuFocus? focus) => focus is MenuFocus row &&
        row.Owner.Update == OptionsMenuType && row.Context == "Game Options." && row.Text == "Accessibility";

    internal PcSettingsSpeech(GuestMemory memory)
    {
        this.memory = memory;
        image = unchecked((uint)memory.EngineBase.ToInt32());
    }

    internal MenuFocus? ReadTitlePrompt(uint loop)
    {
        if (!memory.NativeDword(image + RendererInstanceRva, out uint renderer) || renderer == 0 ||
            !memory.NativeDword(renderer + 0x1260, out uint logo) || logo == 0 ||
            !memory.NativeDword(logo, out uint kind) || kind != image + TitleLogoType ||
            !memory.NativeDword(logo + 0x18, out uint phase) || phase != 2 ||
            !memory.NativeDword(logo + 0x2c, out uint promptTexture) || promptTexture == 0 ||
            !memory.NativeDword(renderer + 0x1260, out uint active) || active != logo) return null;

        return new MenuFocus(new MenuOwner(loop, logo, TitleLogoType, phase), 0, 0, "Press any key");
    }

    internal bool TryRead(long now, uint loop, out MenuFocus? focus)
    {
        focus = null;
        if (!memory.NativeDword(image + RendererInstanceRva, out uint renderer) || renderer == 0 ||
            !memory.NativeDword(renderer + 0x1238, out uint settings) || settings == 0 ||
            !memory.NativeDword(settings, out uint implementation) || implementation == 0 ||
            !memory.NativeDword(implementation + 0x3c, out uint stack) || stack == 0 ||
            !TryReadWeakReference(stack + 0x1c, out uint menu))
        {
            previousMenu = 0;
            previousLayout = 0;
            return false;
        }

        if (!memory.NativeByte(menu + 0x4c, out byte ready) || ready != 1 ||
            !TryReadWeakReference(menu + 0x44, out uint layout) ||
            !memory.NativeDword(menu, out uint table) || table < image) return true;

        uint kind = table - image;
        if (layout != previousLayout || menu != previousMenu || now >= refreshAfter)
        {
            markers.Clear();
            var visited = new HashSet<uint>();
            FindMarkers(layout, 0, visited, null, kind is KeyboardMenuType or ControllerMenuType);
            previousLayout = layout;
            previousMenu = menu;
            refreshAfter = now + 600;
        }

        Marker? selected = null;
        bool ambiguous = false;
        foreach (Marker marker in markers)
        {
            if (!memory.NativeByte(marker.Address + 0x60, out byte visible) || visible != 1) continue;
            if (selected == null || marker.Priority > selected.Value.Priority)
            {
                selected = marker;
                ambiguous = false;
            }
            else if (marker.Priority == selected.Value.Priority) ambiguous = true;
        }

        if (!ambiguous && selected is Marker option && TryReadWeakReference(stack + 0x1c, out uint current) && current == menu &&
            TryReadWeakReference(menu + 0x44, out uint currentLayout) && currentLayout == layout)
        {
            string label = Bindings.TryGetValue(option.Name, out Binding binding) &&
                kind is KeyboardMenuType or ControllerMenuType ? binding.Label : Labels.GetValueOrDefault(option.Name);
            if (label == null) return true;
            string value = kind switch
            {
                SystemOptionsType => ReadSystemValue(menu, option.Name),
                CheatsType or BoostsType => ReadToggle(menu, kind, option.Name),
                KeyboardMenuType or ControllerMenuType => ReadBinding(menu, kind, option),
                _ => null
            };
            if (value != null) label += ", " + value;
            string title = kind switch
            {
                MainMenuType => "System Menu.",
                OptionsMenuType => "Game Options.",
                SystemOptionsType => "System.",
                ControlsMenuType => "Edit Controls.",
                KeyboardMenuType => "Keyboard.",
                ControllerMenuType => "Controller.",
                CheatsType => "Cheats.",
                BoostsType => "Boosts.",
                _ => null
            };
            if (option.Priority == 2)
            {
                title = kind switch
                {
                    MainMenuType => "Exit game?",
                    SystemOptionsType or KeyboardMenuType or ControllerMenuType => "Restore default settings?",
                    _ => title
                };
            }
            focus = new MenuFocus(new MenuOwner(loop, menu, kind, 0), 0, 0, label, title);
        }
        return true;
    }

    private string ReadBinding(uint menu, uint kind, Marker option)
    {
        if (!Bindings.TryGetValue(option.Name, out Binding binding)) return null;
        bool keyboard = kind == KeyboardMenuType;
        uint primary = menu + (keyboard ? 0x1e4u : 0x1d8u);
        uint offset = (uint)binding.Index * 4;
        if (option.Name == "BattleEscape")
        {
            string left = ReadButton(primary + offset, keyboard);
            string right = ReadButton(primary + offset + 4, keyboard);
            return left != null && right != null ? left + " plus " + right : null;
        }

        bool secondary = keyboard && option.Column == 2;
        string button = ReadButton(primary + offset + (secondary ? 14 * 4u : 0), keyboard);
        if (button == null) return null;
        return keyboard ? (secondary ? "Secondary, " : "Primary, ") + button : button;
    }

    private string ReadButton(uint address, bool keyboard)
    {
        if (!memory.NativeDword(address, out uint code)) return null;
        return ButtonName(code, keyboard);
    }

    internal static string ButtonName(uint code, bool keyboard)
    {
        if (code == uint.MaxValue || code == 0) return "Unassigned";
        if (!keyboard) return code switch
        {
            1 => "A", 2 => "B", 3 => "Y", 4 => "X", 5 => "Left Bumper", 6 => "Right Bumper",
            9 => "Start", 10 => "Back", 11 => "Left Trigger", 12 => "Right Trigger",
            13 => "D-pad Up", 14 => "D-pad Left", 15 => "D-pad Right", 16 => "D-pad Down", _ => null
        };

        // The PC keyboard screen stores GLFW key tokens.
        return code switch
        {
            >= 65 and <= 90 or >= 48 and <= 57 => ((char)code).ToString(),
            >= 290 and <= 314 => "F" + (code - 289),
            >= 320 and <= 329 => "Numpad " + (code - 320),
            32 => "Space", 39 => "Apostrophe", 44 => "Comma", 45 => "Minus", 46 => "Period", 47 => "Slash",
            59 => "Semicolon", 61 => "Equals", 91 => "Left Bracket", 92 => "Backslash", 93 => "Right Bracket",
            96 => "Grave Accent", 161 => "World 1", 162 => "World 2", 256 => "Escape", 257 => "Enter",
            258 => "Tab", 259 => "Backspace", 260 => "Insert", 261 => "Delete", 262 => "Right Arrow",
            263 => "Left Arrow", 264 => "Down Arrow", 265 => "Up Arrow", 266 => "Page Up", 267 => "Page Down",
            268 => "Home", 269 => "End", 280 => "Caps Lock", 281 => "Scroll Lock", 282 => "Num Lock",
            283 => "Print Screen", 284 => "Pause", 330 => "Numpad Decimal", 331 => "Numpad Divide",
            332 => "Numpad Multiply", 333 => "Numpad Minus", 334 => "Numpad Plus", 335 => "Numpad Enter",
            336 => "Numpad Equals", 340 => "Left Shift", 341 => "Left Control", 342 => "Left Alt",
            343 => "Left Windows", 344 => "Right Shift", 345 => "Right Control", 346 => "Right Alt",
            347 => "Right Windows", 348 => "Menu Key", _ => null
        };
    }

    private string ReadToggle(uint menu, uint kind, string name)
    {
        uint offset;
        uint value;
        if (kind == BoostsType)
        {
            offset = name switch { "high-speed" => 0x140, "battle-assist" => 0x141, "no-encount" => 0x142, _ => 0 };
            if (offset == 0 || !memory.NativeByte(menu + offset, out byte selection)) return null;
            value = selection;
        }
        else
        {
            offset = name switch
            {
                "item" => 0x140, "ability" => 0x144, "GFlevel" => 0x148, "gil" => 0x14c,
                "magic" => 0x150, "skil" => 0x154, "card" => 0x158, _ => 0
            };
            if (offset == 0 || !memory.NativeDword(menu + offset, out value)) return null;
        }
        return value switch { 0 => "Available", 1 => "Selected", 3 => "Locked", _ => null };
    }

    private string ReadSystemValue(uint menu, string setting)
    {
        if (setting == "resolution")
        {
            if (!memory.NativeDword(menu + 0x140, out uint first) ||
                !memory.NativeDword(menu + 0x144, out uint end) || end <= first || end - first > 256 * 8 ||
                !memory.NativeDword(menu + 0x14c, out uint index) || index >= (end - first) / 8 ||
                !memory.NativeDword(first + index * 8, out uint width) || width is < 320 or > 16384 ||
                !memory.NativeDword(first + index * 8 + 4, out uint height) || height is < 200 or > 16384) return null;
            return $"{width} by {height}";
        }

        uint offset = setting switch
        {
            "screen-mode" => 0x150,
            "display" => 0x154,
            "brightness" => 0x158,
            "anti-aliasing" => 0x15c,
            "camera-moving-scale" => 0x160,
            "camera-speed" => 0x164,
            "master-volume" => 0x168,
            "sound-effect-volume" => 0x16c,
            "background-music-volume" => 0x170,
            "cursor" => 0x174,
            "active-time-battle" => 0x178,
            "libra" => 0x17c,
            "battle-speed" => 0x180,
            "battle-message" => 0x184,
            "field-message" => 0x188,
            _ => 0
        };
        if (offset == 0 || !memory.NativeDword(menu + offset, out uint value)) return null;
        return setting switch
        {
            "screen-mode" => value switch { 0 => "Fullscreen", 1 => "Borderless Windowed", 2 => "Windowed", _ => null },
            "display" => value < 16 ? (value + 1).ToString() : null,
            "anti-aliasing" => value switch { 0 => "Off", 1 => "FXAA", _ => null },
            "camera-speed" => value <= 8 ? ((int)value - 4).ToString() : null,
            "cursor" => value switch { 0 => "Initial", 1 => "Memory", _ => null },
            "active-time-battle" => value switch { 0 => "Active", 1 => "Wait", _ => null },
            "libra" => value switch { 0 => "Once", 1 => "Always", _ => null },
            _ => value <= 100 ? value.ToString() : null
        };
    }

    private void FindMarkers(uint address, int depth, HashSet<uint> visited, string bindingRow, bool controls)
    {
        if (depth > 8 || visited.Count >= 660 || !visited.Add(address) ||
            !memory.ReadNative(address, node, node.Length)) return;
        uint type = Word(node, 0) - image;
        if (type < FirstWidgetTable || type >= LastWidgetTable) return;

        uint first = Word(node, 0x24), end = Word(node, 0x28), capacity = Word(node, 0x2c);
        if ((type == SpriteType || controls) && TryReadName(address, out string widget))
        {
            if (controls && Bindings.ContainsKey(widget)) bindingRow = widget;
            if (type == SpriteType && (widget.EndsWith(":select", StringComparison.Ordinal) ||
                widget.EndsWith(":focus", StringComparison.Ordinal)))
            {
                string control = widget[..widget.LastIndexOf(':')];
                if (bindingRow != null && control == bindingRow) markers.Add(new Marker(address, control, 0, 0));
                else if (bindingRow != null && control is "button1" or "button2")
                    markers.Add(new Marker(address, bindingRow, control == "button1" ? 1 : 2, 1));
                else if (Labels.ContainsKey(control))
                    markers.Add(new Marker(address, control, 0, control.StartsWith("information-", StringComparison.Ordinal) ? 2 : 0));
            }
        }

        if (first == 0 || end < first || capacity < end || (end - first) % 8 != 0 || end - first > 64 * 8) return;
        for (uint item = first; item < end; item += 8)
        {
            if (memory.NativeDword(item, out uint child) && child != 0)
                FindMarkers(child, depth + 1, visited, bindingRow, controls);
        }
    }

    private bool TryReadName(uint address, out string value)
    {
        value = null;
        uint length = Word(node, 0x1c), capacity = Word(node, 0x20);
        if (length == 0 || length >= name.Length || capacity < length || capacity > 127) return false;
        uint start = capacity < 16 ? address + 0xc : Word(node, 0xc);
        if (!memory.ReadNative(start, name, (int)length)) return false;
        for (int i = 0; i < length; i++)
            if (name[i] is < 32 or > 126) return false;
        value = Encoding.ASCII.GetString(name, 0, (int)length);
        return true;
    }

    private bool TryReadWeakReference(uint address, out uint target)
    {
        target = 0;
        if (!memory.ReadNative(address, reference, reference.Length)) return false;
        uint pointer = Word(reference, 0), owner = Word(reference, 4);
        if (pointer == 0 || owner == 0 || !memory.NativeDword(owner + 4, out uint references) || references == 0)
            return false;
        target = pointer;
        return true;
    }

    private static uint Word(byte[] value, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(value.AsSpan(offset));
    private readonly record struct Marker(uint Address, string Name, int Column, int Priority);
    private readonly record struct Binding(int Index, string Label);
}
