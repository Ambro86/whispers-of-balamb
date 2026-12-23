#pragma once
#include "NavigationPad.h"
#include "WalkInput.h"
#include <cstddef>
#include <cstdint>

namespace ff8nav {
struct SonyInput {
    std::uint16_t buttons=0;
    unsigned left=0, right=0;
    bool moving=false;
    unsigned report=0; // Family, input report ID and length only. No device identifiers.
};

inline bool dualShock4(unsigned product) {
    return product==0x05c4 || product==0x09cc || product==0x0ba0;
}

inline bool sonyDevice(unsigned vendor, unsigned product) {
    return vendor==0x054c && (dualShock4(product) || product==0x0ce6 || product==0x0df2);
}

// HIDP_CAPS describes the longest input report in the collection. A Windows
// DS4 Bluetooth handle can require a 547-byte read even in basic mode.
constexpr std::size_t maxSonyReport=547;
inline bool sonyReportSize(unsigned product, std::size_t size) {
    if (!sonyDevice(0x054c,product)) return false;
    if (product==0x0ba0) return size==64;
    return size==10 || size==64 || size==78 ||
        (dualShock4(product) && size>78 && size<=maxSonyReport);
}

// Sony's USB, Bluetooth basic (including Windows padding) and enhanced
// Bluetooth input layouts. USB reports share ID 1 and length 64 but swap
// the triggers and buttons. Select the layout from the device, never a guess.
// References: SDL_hidapi_ps4.c, SDL_hidapi_ps5.c and Linux hid-playstation.c.
inline bool decodeSony(const std::uint8_t* data, std::size_t size, SonyInput& state, unsigned product) {
    if (!data || !sonyReportSize(product,size)) return false;
    const bool ps4=dualShock4(product);
    const bool basic=data[0]==1 && (size==10 || size>=78);
    // Extended DS4 reports share a three-byte header. Bit 7 marks the
    // presence of gamepad state. Ignore packets containing only audio.
    const bool enhanced=ps4 ? (data[0]>=0x11 && data[0]<=0x19 && size>=78 && (data[1]&0x80))
                            : (data[0]==0x31 && size==78);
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
    state.report=((ps4 ? 4u : 5u)<<16) | (unsigned(data[0])<<10) | unsigned(size);
    return true;
}

// Feed the same command state machine as Xbox. Give Steam Input's virtual
// LT a short head start so the same physical press never advances twice.
class SonyNavigation {
    using Time=std::uint32_t;
    Pad direct;
    Time last=0, translated=0, since=0;
    bool present=false, mapped=false, held=false;
    SonyInput latest{};
public:
    void reset() { *this={}; }
    void xinput(unsigned lt,Time now) {
        if (lt<48) return;
        translated=now;
        mapped=true;
        direct.disconnect(0);
    }
    bool connected(Time now) const { return present && now-last<350; }
    unsigned report(Time now) const { return connected(now) ? latest.report : 0; }
    std::uint16_t mirror(int scene,Time now) const {
        return connected(now) && !mapped ? direct.reservedForMirror(scene,now) : 0;
    }
    std::uint16_t captured(int scene,Time now) const {
        return connected(now) && !mapped ? direct.captured(scene,now) : 0;
    }
    // Some layouts duplicate a physical hat as a full-scale left stick.
    // A real stick on that controller always has priority.
    void removeStickCopy(unsigned claimed,Time now,short& x,short& y) const {
        if (!connected(now) || latest.moving || latest.right>=48) return;
        unsigned hat=latest.buttons & claimed & 15;
        if (!hat) return;
        unsigned axes=(y>16383 ? 1u : y<-16383 ? 2u : 0u) |
                      (x>16383 ? 8u : x<-16383 ? 4u : 0u);
        if (axes!=hat) return;
        const int square=int(x)*int(x);
        if (square+static_cast<long long>(y)*y<32000LL*32000) return;
        if (hat&12) x=0;
        if (hat&3) y=0;
    }
    bool sample(const SonyInput& input,Time now,bool chasing=false) {
        if (!connected(now)) { direct.disconnect(0); held=false; }
        present=true;
        last=now;
        latest=input;
        if (mapped && now-translated<400) return false;
        mapped=false;
        if (input.left>=64 && !held) since=now;
        held=input.left>=(held ? 48u : 64u);
        auto visible=direct.filter(0,input.buttons,input.left,input.right,direct.controlScene(now)!=0,now);
        return input.moving || buttonTakeover(visible,chasing) || input.right>=48;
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
