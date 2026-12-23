using System;
using Ff8.Accessibility.Menus;

namespace Ff8.Accessibility.Navigation;

internal sealed class ZoneAnnouncements
{
    private long entered;
    private int zone = -1;
    private bool namePending, scenePending, waiting;

    internal void Enter(int id, long now)
    {
        zone = id;
        entered = now;
        namePending = true;
        scenePending = id is 220 or 159;
        waiting = false;
    }

    internal static string WaitHint(int field, int story) => (field, story) switch
    {
        // bg2f_4 director 77 starts the roll call on its own timer. Talking
        // to the pacing Zell is optional and never advances the timer.
        (141, 142) => "Wait here for the SeeD exam results.",
        (330, 83) => "Wait in Central Square for the patrol.",
        _ => null
    };

    // The exam departure is acted out in two fields. Neither starts a movie clock.
    internal static string Departure(int field, int story) => (field, story) switch
    {
        (220, 38) => "Squall, Zell and Seifer get into the car.",
        (159, 38) => "The car drives through the Garden gates.",
        _ => null
    };

    internal void Tick(int field, int story, long now, TextWindowReader places, bool movies,
        bool playable, bool busy, Func<string, bool> speak)
    {
        if (field != zone || now - entered < 170) return;
        if (namePending && (playable || now - entered >= 450) && !busy)
        {
            string name = places.CurrentArea(field == -2);
            if (field == -2) name = name == null ? "World map" : "World map. " + name;
            name = field switch
            {
                262 when story == 38 => "Inside the car",
                315 => "Dollet stairway",
                321 => "Dollet. Bridge",
                340 => "Dollet. Street above the stairs",
                342 => "Dollet. Uphill street",
                344 => "Dollet. Road to Central Square",
                330 or 332 => "Dollet. Central Square",
                _ => name
            };
            if (name != null && speak(name)) { namePending = false; return; }
        }

        if (scenePending && story >= 0)
        {
            string line = Departure(field, story);
            long elapsed = now - entered;
            if (line == null || !movies || elapsed > (field == 220 ? 10500 : 3800)) scenePending = false;
            else if (!busy && elapsed >= (field == 220 ? 2200 : 700) && speak(line)) scenePending = false;
        }
        if (playable && !busy && !waiting && WaitHint(field, story) is string hint)
            waiting = speak(hint);
    }
}
