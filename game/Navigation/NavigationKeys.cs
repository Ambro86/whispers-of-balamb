using System;
using System.Collections.Generic;

namespace Ff8.Accessibility.Navigation;

// Sample just the navigation keys between expensive field / terrain reads.
// Preserve a tapped key until the next verified snapshot in the same scene.
internal sealed class NavigationKeys
{
    private static readonly (int Key, int Keypad, NavigationAction Action)[] Bindings =
    {
        (0x24, 0x67, NavigationAction.PreviousCategory), // Home / Num 7
        (0x23, 0x61, NavigationAction.NextCategory),     // End / Num 1
        (0x21, 0x69, NavigationAction.PreviousTarget),   // Page Up / Num 9
        (0x22, 0x63, NavigationAction.NextTarget),       // Page Down / Num 3
        (0x2e, 0, NavigationAction.Toggle)
    };
    private readonly Func<int, bool> pressed;
    private readonly Queue<NavigationAction> pending = new();
    private int scene, held;
    private long last;

    internal NavigationKeys(Func<int, bool> pressed) => this.pressed = pressed;

    internal void Reset()
    {
        scene = held = 0;
        pending.Clear();
    }

    internal bool Sample(int current, long now)
    {
        if (current == 0) { Reset(); return false; }
        bool fresh = scene == current && now - last < 300;
        if (!fresh) pending.Clear();
        scene = current;
        last = now;
        int down = 0;
        for (int i = 0; i < Bindings.Length; ++i)
        {
            var (key, keypad, action) = Bindings[i];
            if (!pressed(key) && (keypad == 0 || !pressed(keypad))) continue;
            int bit = 1 << i;
            down |= bit;
            // Don't borrow screen reader or Windows shortcuts. Keep the key
            // latched until released, even if the modifier comes up first.
            if (!fresh || (held & bit) != 0 || pressed(0x11) || pressed(0x12) ||
                pressed(0x5b) || pressed(0x5c)) continue;
            if (action == NavigationAction.Toggle && pressed(0x10)) action = NavigationAction.AutoWalk;
            pending.Enqueue(action);
        }
        held = down;
        return pending.Count != 0;
    }

    internal bool Take(out NavigationAction action) => pending.TryDequeue(out action);
}
