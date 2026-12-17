#pragma once
#include "NavigationPad.h"
#include <cstddef>
#include <cstdint>

namespace ff8nav {
struct SonyInput {
    std::uint16_t buttons=0;
    unsigned left=0, right=0;
    bool moving=false;
};

inline bool dualShock4(unsigned product) {
    return product==0x05c4 || product==0x09cc || product==0x0ba0;
}

inline bool sonyDevice(unsigned vendor, unsigned product) {
    return vendor==0x054c && (dualShock4(product) || product==0x0ce6 || product==0x0df2);
}

// Sony's USB, Bluetooth basic (including Windows padding) and enhanced
// Bluetooth input layouts. USB reports share ID 1 and length 64 but swap
// the triggers and buttons. Select the layout from the device, never a guess.
// References: SDL_hidapi_ps4.c, SDL_hidapi_ps5.c and Linux hid-playstation.c.
inline bool decodeSony(const std::uint8_t* data, std::size_t size, SonyInput& state, unsigned product) {
    if (!data || size < 10 || !sonyDevice(0x054c, product)) return false;
    const bool ps4=dualShock4(product);
    const bool basic=data[0]==1 && (size==10 || size==78);
    const bool enhanced=data[0]==(ps4 ? 0x11 : 0x31) && size==78;
    const bool usb=data[0]==1 && size==64;
    if (!basic && !enhanced && !usb) return false;
    if (product==0x0ba0 && (!usb || (data[31]&4))) return false; // empty Sony adapter
    const auto* payload=data+(enhanced ? (ps4 ? 3 : 2) : 1);
    const bool buttonsFirst=ps4 || basic;
    const auto* keys=payload+(buttonsFirst ? 4 : 7);
    const auto* triggers=payload+(buttonsFirst ? 7 : 4);
    static constexpr unsigned hats[]={1,9,8,10,2,6,4,5,0};
    const unsigned hat=keys[0]&15;
    if (hat>8) return false;
    unsigned b=hats[hat];
    if (keys[0]&0x10) b|=0x4000; // Square
    if (keys[0]&0x20) b|=0x1000; // Cross
    if (keys[0]&0x40) b|=0x2000; // Circle
    if (keys[0]&0x80) b|=0x8000;
    // Preserve both stick clicks, shoulders, menu, Create, PS and touchpad
    // as native chords. The high bits of basic byte 3 are a counter.
    if ((keys[1]&0xf3) || (keys[2]&(buttonsFirst ? 3 : 7))) b|=0x10;
    state.buttons=static_cast<std::uint16_t>(b);
    state.left=triggers[0];
    state.right=triggers[1];
    state.moving=payload[0]<96 || payload[0]>159 || payload[1]<96 || payload[1]>159;
    return true;
}

// Feed the same command state machine as Xbox. Give Steam Input's virtual
// LT a short head start so the same physical press never advances twice.
class SonyNavigation {
    using Time=std::uint32_t;
    Pad direct;
    Time last=0, translated=0, since=0;
    bool present=false, mapped=false, held=false;
public:
    void reset() { *this={}; }
    void xinput(unsigned lt,Time now) {
        if (lt<48) return;
        translated=now;
        mapped=true;
        direct.disconnect(0);
    }
    bool connected(Time now) const { return present && now-last<350; }
    bool sample(const SonyInput& input,Time now) {
        if (!connected(now)) { direct.disconnect(0); held=false; }
        present=true;
        last=now;
        if (mapped && now-translated<400) return false;
        mapped=false;
        if (input.left>=64 && !held) since=now;
        held=input.left>=(held ? 48u : 64u);
        auto visible=direct.filter(0,input.buttons,input.left,input.right,direct.controlScene(now)!=0,now);
        return input.moving || visible || input.right>=48;
    }
    Command read(int scene,Time now) {
        if (present && !connected(now)) reset();
        if (mapped && now-translated<400) return direct.read(0,now);
        if (!scene || scene!=direct.available(now)) return direct.read(scene,now);
        if (now-since<70) return Command::None;
        return direct.read(scene,now);
    }
};
}
