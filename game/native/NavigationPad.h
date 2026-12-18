#pragma once
#include <cstdint>

namespace ff8nav {
// Values shared with Navigation/NavigationPad.cs. No Windows key emulation.
enum class Command : int {
    None, PreviousCategory, NextCategory, PreviousTarget, NextTarget, Guide, Stop, Open,
    PreviousMember, NextMember, Health, Status, AutoWalk
};
constexpr int battleScene = -3;

class Pad {
    using Time = std::uint32_t;
    using Bits = std::uint16_t;
    static constexpr Bits up=1, down=2, left=4, right=8, a=0x1000, b=0x2000;
    static constexpr Bits directions=up | down | left | right;
    static constexpr Bits x=0x4000, own=directions | a | b | x;
    static constexpr Time freshness=300, initial=600, repeat=320, intro=150;
    struct Device {
        bool sampled=false, trigger=false;
        Bits previous=0, withheld=0;
    } devices[4]{};
    int context=0, owner=-1;
    Time published=0, firstPress=0, lastStep=0;
    bool done=false, announced=false, repeated=false, canStopWalk=false;
    Bits direction=0;
    struct Event { Command action; Time stamp; };
    static constexpr unsigned limit=16;
    Event queue[limit]{};
    unsigned first=0, count=0;

    void close() {
        owner=-1;
        direction=0;
        announced=done=repeated=canStopWalk=false;
    }

    void invalidate() {
        close();
        first=count=0;
        context=0;
        // Leave only already-captured buttons hidden until physically up.
    }

    void push(Command command, Time now) {
        if (count==limit) { invalidate(); return; }
        queue[(first+count++)%limit]={command,now};
    }

    static Command step(Bits bit) {
        switch(bit) {
            case left: return Command::PreviousCategory;
            case right: return Command::NextCategory;
            case up: return Command::PreviousTarget;
            case down: return Command::NextTarget;
            default: return Command::None;
        }
    }

    static Command partyAction(Bits bit) {
        switch (bit) {
            case left: return Command::PreviousMember;
            case right: return Command::NextMember;
            case up: return Command::Health;
            case down: return Command::Status;
            default: return Command::None;
        }
    }

public:
    int available(Time now) const {
        return now-published < freshness ? context : 0;
    }
    // Announcing the menu can briefly delay the next scene publication.
    // Keep a chord we already own from leaking a direction to movement.
    // Only fresh presses can be delivered, and walking keeps its own timeout.
    int controlScene(Time now) const {
        if (owner>=0 && context!=battleScene && now-published<900) return context;
        return available(now);
    }
    // The Sony HID reader and the game can see the same press through
    // different APIs. Include buttons still down after L2 came up first.
    Bits captured(int scene,Time now) const {
        if (!scene || scene!=controlScene(now)) return 0;
        Bits result=0;
        for (const auto& d : devices) result |= d.withheld;
        return result;
    }
    Bits reservedForMirror(int scene,Time now) const {
        if (!scene || scene!=controlScene(now)) return 0;
        if (owner>=0) return scene==battleScene ? directions : own;
        return captured(scene,now);
    }
    Command read(int scene,Time now) {
        if (!scene || scene!=controlScene(now)) invalidate();
        context=scene;
        published=now;
        while (count) {
            auto event=queue[first];
            first=(first+1)%limit;
            --count;
            if (now-event.stamp<freshness) return event.action;
        }
        return Command::None;
    }

    void disconnect(unsigned index) {
        if (index>=4) return;
        devices[index]={};
        if (owner==static_cast<int>(index)) invalidate();
    }

    // FFVIII selects the first connected XInput slot. Keep LT, RT and both
    // thumb clicks native. A held LT alone cannot restart an old session.
    Bits filter(unsigned index, Bits buttons, unsigned lt, unsigned rt, bool playable, Time now,
                Bits mirror=0) {
        if (index>=4) return buttons;
        auto& d=devices[index];
        bool held=lt >= (d.trigger ? 48u : 64u);
        bool newlyHeld=held && !d.trigger && d.sampled;
        Bits pressed=buttons & ~d.previous;
        bool freshArrow=d.sampled && held && (pressed & directions)!=0;
        d.sampled=true;
        d.previous=buttons;
        d.trigger=held;
        d.withheld &= buttons;
        if (!playable || !controlScene(now)) invalidate();
        const int slot=static_cast<int>(index);
        const bool party=context==battleScene;
        const Bits reserved=party ? directions : own;
        bool nativeChord=rt>=48 || (buttons & ~reserved)!=0;
        // A translated D-pad can reach XInput without the physical trigger.
        // Latch that copy until this input stream releases it. Only the
        // original Sony stream generates the command in this case.
        if (context && !held && !nativeChord) d.withheld |= buttons & mirror & reserved;
        if (owner==slot && (!held || nativeChord)) {
            close();
            if (nativeChord) first=count=0;
        }
        // The player can hold LT through the handoff to the first turn.
        // A NEW direction after the HUD appears is also a party request.
        if (available(now) && owner<0 && (newlyHeld || (party && freshArrow)) && !nativeChord) {
            owner=slot;
            firstPress=now;
        }
        if (owner!=slot) return buttons & ~d.withheld;

        // Prevent a held direction from moving the player if LT comes up first.
        // Never replay a button that was down before LT as a new command.
        d.withheld |= buttons & reserved;
        Bits visible=buttons & ~d.withheld;
        if (done) {
            // Stop remains available even if LT was never released after X.
            if (canStopWalk && (pressed & b)) {
                canStopWalk=false;
                push(Command::Stop,now);
            }
            return visible;
        }
        Bits arrows=buttons & directions;
        if (party) {
            // A held direction is a single request, including across multiple
            // engine reads of a packet. Never turn an old held key into a query.
            if (arrows) {
                announced=true;
                const Command action=partyAction(arrows);
                if ((pressed & arrows) && action!=Command::None) push(action,now);
            } else if (!announced && now-firstPress>=240) {
                // Give RT (escape) and the stick clicks time to arrive first.
                announced=true;
                push(Command::Health,now);
            }
            return visible;
        }
        if (pressed & b) {
            done=true;
            push(Command::Stop,now);
        } else if (pressed & a) {
            done=true;
            push(Command::Guide,now);
        } else if (pressed & x) {
            canStopWalk=done=true;
            push(Command::AutoWalk,now);
        } else if (!(buttons & (a|b|x)) && step(arrows)!=Command::None) {
            if (pressed & arrows) {
                direction=arrows;
                repeated=false;
                announced=true;
                lastStep=now;
                push(step(arrows),now);
            } else if (arrows==direction && now-lastStep >= (repeated ? repeat : initial)) {
                repeated=true;
                lastStep=now;
                push(step(arrows),now);
            }
        } else {
            direction=0;
            // Briefly defer speech so an LT + stick-click shortcut is silent.
            if (!announced && !buttons && now-firstPress>=intro) {
                announced=true;
                push(Command::Open,now);
            }
        }
        return visible;
    }
};
}
