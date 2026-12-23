#pragma once
#include <cstdint>

namespace ff8nav {
// Logical directions rebuilt by FFVIII's input mapper. Only clear a
// direction owned by navigation, never an independent thumbstick move.
constexpr int arrows[]={0xc8,0xd0,0xcb,0xcd};
inline void removeMappedDirections(std::uint8_t* keys,unsigned captured,unsigned stick) {
    for (int i=0;i<4;++i)
        if ((captured & ~stick) & (1u<<i)) keys[arrows[i]] &= 0x7f;
}
// The mapped device can present a second copy even when XInput was
// already filtered. Cross and Square can both map to the talk action.
// Keep the up/down transition bits and unrelated controls untouched.
inline void removeMappedActions(std::uint8_t* keys,int scene,unsigned reserved) {
    if (scene!=-2 && scene<74) return;
    if (reserved & (0x1000 | 0x4000)) {
        keys[0x2d] &= 0x7f; // confirm
        keys[0x1e] &= 0x7f; // challenge
    }
    if (reserved & 0x2000) keys[0x11] &= 0x7f; // cancel / walk
}
// One short-lived direction request, never a queued series of moves. A stop
// from the game thread stays latched until acknowledged by the worker.
// Additional gait request for the downhill escape only. The native field
// reader resolves the walk action after Remastered has mapped the devices.
constexpr int slowStep=16;
// A live pursuit may coexist with the player's own Square / X presses.
// This flag only changes cancellation. It must never reach the key buffer.
constexpr int followCardRunner=32;
inline bool buttonTakeover(unsigned buttons,bool chasing) {
    return (buttons & ~(chasing ? 0x4000u : 0u))!=0;
}
inline bool downhillControl(int scene,int story,unsigned config,unsigned binding) {
    // Legacy custom controls can repurpose this slot. Never press another
    // action when the save no longer maps it to field walk (bit 0x10).
    return scene==328 && story==125 && (!(config&0x20) || binding==5);
}
class WalkInput {
    using Time = std::uint32_t;
    static constexpr Time lifetime=180;
    int scene=0, bits=0, result=1;
    Time published=0;
public:
    bool walkingSlowly() const { return (bits&slowStep)!=0; }
    bool chasing() const { return (bits&followCardRunner)!=0; }
    bool active() const { return scene!=0; }
    void cancel(int reason=0) {
        if (active()) { scene=bits=0; result=reason; }
    }
    void check(int current,Time now) {
        if (scene!=current || now-published>=lifetime) cancel(-2);
    }
    int drive(int current,int mask,Time now) {
        if (!current && !mask) { *this={}; return 1; }
        check(current,now);
        if (result!=1) return result;
        // Zero in a live scene is a temporary wait for a clear route.
        // Keep monitoring takeover and expiry without issuing a direction.
        if ((current!=-2 && current<74) || mask<0 || mask>63 ||
            ((mask&followCardRunner) && (current!=165 && current!=167 && current!=174)) ||
            ((mask&slowStep) && (current!=328 || !(mask&15))) ||
            (mask&3)==3 || (mask&12)==12) {
            cancel(-2);
            return -2;
        }
        scene=current;
        bits=mask;
        published=now;
        return 1;
    }
    void apply(std::uint8_t* keys,int current,Time now,bool paused=false) {
        check(current,now);
        if (!active()) return;
        // A scripted pause drops even the last published direction. Movement
        // needs a new route from the worker after control comes back.
        if (paused) bits=0;
        // FFVIII has just rebuilt the logical DirectInput buffer. Leave all
        // physical input intact, including remapped directions and actions.
        for (int key : arrows)
            if (keys[key]&0x80) { cancel(); return; }
        // EFIGS logical Cancel, after hardware mapping. Do this only
        // alongside a direction, after expiry, pause and takeover checks.
        if (walkingSlowly()) keys[0x11]|=0x80;
        for (int i=0;i<4;++i)
            if (bits&(1<<i)) keys[arrows[i]]=0x80;
    }
};
}
