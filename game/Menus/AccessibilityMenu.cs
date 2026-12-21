using System;
using Ff8.Accessibility.Navigation;
using Ff8.Launcher.Accessibility;

namespace Ff8.Accessibility.Menus;

// Only Game Options' focused Accessibility button can issue an Open action.
internal sealed class AccessibilityMenu
{
    private enum Row { Beacon, Notifications, People, Objects, Exits, Descriptions, Narration, Movies, Rooms, Battles, ResetRooms, ResetBattles, Gunblade, Language, Back }
    private static readonly string[] Names =
    {
        "Beacon volume", "Notifications volume", "NPC volume", "Object volume", "Nearby exit volume",
        "Audio descriptions", "Description volume", "Movie descriptions", "Room descriptions", "Battle descriptions",
        "Reset room descriptions", "Reset battle descriptions", "Gunblade timing tone", "Speech language", "Back to Game Options"
    };
    private readonly AccessibilityAudio audio;
    private readonly LauncherSpeech speech;
    private readonly IOptionsPage panel;
    private MenuFocus? host;
    private Row row;
    private long armedUntil, retry;
    private string pending;

    internal bool GunbladeEnabled => audio.Values.GunbladeCue && audio.Values.Notifications > 0;
    internal bool Available => host.HasValue;
    internal bool Open { get; private set; }

    internal AccessibilityMenu(AccessibilityAudio audio, LauncherSpeech speech, IOptionsPage panel)
    {
        this.audio = audio;
        this.speech = speech;
        this.panel = panel;
    }

    internal void Leave()
    {
        if (host == null) return;
        host = null;
        Open = false;
        armedUntil = 0;
        pending = null;
        panel.Close();
    }

    internal bool Update(MenuFocus? native, long now, Func<bool> focused)
    {
        if (!focused())
        {
            Leave();
            return false;
        }
        uint owner = PcSettingsSpeech.IsAccessibility(native) ? native.Value.Owner.Module : 0;
        OptionAction action = panel.Next(owner);
        if (owner == 0 || (host.HasValue && native != host) || (Open && action == OptionAction.Closed))
        {
            Leave();
            return false;
        }
        host = native;
        if (action == OptionAction.Open)
        {
            Open = true;
            row = Row.Beacon;
            armedUntil = 0;
            Say("Accessibility. Up and Down move. Left and Right adjust. Back returns to Game Options. " + ReadRow(), now);
        }
        else if (Open && action != OptionAction.None)
        {
            Operate(action, now);
        }
        else if (armedUntil > 0 && now >= armedUntil)
        {
            armedUntil = 0;
            Say("Reset cancelled. " + ReadRow(), now);
        }
        if (pending != null && now >= retry && focused())
        {
            speech.ResetDeduplication();
            if (speech.Speak(pending)) pending = null;
            else retry = now + 500;
        }
        return Open;
    }

    private DescriptionKind Category => row == Row.ResetRooms ? DescriptionKind.Room : DescriptionKind.Battle;
    private bool IsReset => row == Row.ResetRooms || row == Row.ResetBattles;
    private void Operate(OptionAction press, long now)
    {
        if (press == OptionAction.Cancel)
        {
            if (armedUntil == 0) Leave();
            else
            {
                armedUntil = 0;
                Say("Reset cancelled. " + ReadRow(), now);
            }
            return;
        }
        if (press is OptionAction.Up or OptionAction.Down)
        {
            row = (Row)(((int)row + Names.Length + (press == OptionAction.Up ? -1 : 1)) % Names.Length);
            armedUntil = 0;
            Say(ReadRow(), now);
            return;
        }
        if (press == OptionAction.Confirm)
        {
            if (!IsReset)
            {
                if (row == Row.Back) Leave();
                else Say(ReadRow() + ". Use Left and Right to adjust.", now);
                return;
            }

            string kind = Category == DescriptionKind.Room ? "room" : "battle";
            if (armedUntil == 0 || now >= armedUntil)
            {
                armedUntil = now + 15000;
                Say("Confirm again to reset " + kind + " descriptions across saves on this installation. Move away or go back to cancel.", now);
                return;
            }
            armedUntil = 0;
            Say(audio.Reset(Category) ? "Reset " + kind + " descriptions. You will hear them again." :
                "Could not reset " + kind + " descriptions. Your history is unchanged.", now);
            return;
        }
        if (press is not (OptionAction.Left or OptionAction.Right)) return;
        armedUntil = 0;
        bool up = press == OptionAction.Right;
        int Level(int value, int max = 100) => Math.Clamp(value + (up ? 10 : -10), 0, max);
        var p = audio.Values;
        var next = row switch
        {
            Row.Beacon => p with { Beacon = Level(p.Beacon) },
            Row.Notifications => p with { Notifications = Level(p.Notifications) },
            Row.People => p with { People = Level(p.People) },
            Row.Objects => p with { Objects = Level(p.Objects) },
            Row.Exits => p with { Exits = Level(p.Exits) },
            Row.Narration => p with { Narration = Level(p.Narration, 200) },
            Row.Descriptions => p with { Descriptions = up },
            Row.Movies => p with { Movies = up },
            Row.Rooms => p with { Rooms = up },
            Row.Battles => p with { Battles = up },
            Row.Gunblade => p with { GunbladeCue = up },
            Row.Language => p with { SpeechLanguage = (p.SpeechLanguage + (up ? 1 : -1) +
                SpeechCatalog.Codes.Length) % SpeechCatalog.Codes.Length },
            _ => p
        };
        bool saved = p == next || audio.Change(next);
        Say(ReadRow() + (saved ? "" : ". Applied for this session only. Could not save preferences."), now);
    }

    private string Value(Row which)
    {
        var p = audio.Values;
        string Toggle(bool on) => on ? "On" : "Off";
        return which switch
        {
            Row.Beacon => p.Beacon + "%",
            Row.Notifications => p.Notifications + "%",
            Row.People => p.People + "%",
            Row.Objects => p.Objects + "%",
            Row.Exits => p.Exits + "%",
            Row.Narration => p.Narration + "%",
            Row.Descriptions => Toggle(p.Descriptions),
            Row.Movies => Toggle(p.Movies),
            Row.Rooms => Toggle(p.Rooms),
            Row.Battles => Toggle(p.Battles),
            Row.ResetRooms or Row.ResetBattles when row == which && armedUntil != 0 => "Confirm again",
            Row.ResetRooms => audio.Count(DescriptionKind.Room) + " heard",
            Row.ResetBattles => audio.Count(DescriptionKind.Battle) + " heard",
            Row.Gunblade => Toggle(p.GunbladeCue),
            Row.Language => SpeechCatalog.Names[p.SpeechLanguage],
            _ => "Confirm"
        };
    }

    private string ReadRow()
    {
        string note = row switch
        {
            Row.ResetRooms or Row.ResetBattles => ". Confirm to reset",
            Row.People or Row.Objects or Row.Exits or Row.Gunblade when audio.Values.Notifications == 0 => ". Notifications are muted",
            Row.Gunblade => ". Press R1 or RB on the tone during Squall’s normal attack.",
            Row.Rooms or Row.Battles or Row.Movies or Row.Narration when !audio.Values.Descriptions => ". Audio descriptions are off",
            Row.Rooms or Row.Battles or Row.Movies when audio.Values.Narration == 0 => ". Description volume is muted",
            _ => ""
        };
        return Names[(int)row] + ", " + Value(row).Replace("%", " percent") + note;
    }

    private void Say(string message, long now)
    {
        pending = message;
        retry = now;
        string[] values = new string[Names.Length];
        for (int i = 0; i < values.Length; i++) values[i] = Value((Row)i);
        if (audio.Speech?.Translated == true)
        {
            var names = Array.ConvertAll(Names, audio.Speech.Translate);
            panel.Show(names, Array.ConvertAll(values, audio.Speech.Translate), (int)row, armedUntil != 0);
        }
        else panel.Show(Names, values, (int)row, armedUntil != 0);
    }
}

