#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <xinput.h>
#include <cstdlib>
#include "NavigationPad.h"
#include "WalkInput.h"
#include "DualSense.h"

void startSonyReader();
void stopSonyReader();

namespace {
using namespace ff8nav;
using ReadState = DWORD (WINAPI*)(DWORD,XINPUT_STATE*);
static_assert(sizeof(void*)==4);
SRWLOCK lock=SRWLOCK_INIT;
Pad pad;
SonyNavigation sony;
unsigned stickDirections=0;
DWORD stickAt=0;
bool directWalking=false;
ReadState original=nullptr;
using ReadKeys = void (__thiscall*)(void*,BYTE*);
ReadKeys originalKeys=nullptr;
void* volatile* keySlot=nullptr;
WalkInput walk;
BYTE* image=nullptr;
void* volatile* imported=nullptr;
bool enabled=false;

template<typename T> T guest(DWORD address) {
    DWORD page=reinterpret_cast<const DWORD*>(image+0x188edd0)[address>>12];
    if (!page) return ~T(0);
    return *reinterpret_cast<const T*>(page+(address & 0xfff));
}

// Use the same guest state as FieldReader and WorldReader. A transition can
// start between the worker's last valid target snapshot and this frame.
bool canBrowse(int scene,bool* waiting=nullptr) {
    if (!scene) return false;
    __try {
        const DWORD context=guest<DWORD>(0x1a79d88);
        if (context<0x400000 || context>0x7ffff000) return false;
        DWORD loop=guest<DWORD>(context+0xb40);
        WORD mode=guest<WORD>(0x1cd8fc6);
        if (scene==battleScene) {
            if ((mode!=3 && mode!=4) || loop!=0x47cf60 || guest<BYTE>(0x1d28de9)!=0 ||
                guest<WORD>(0x1d7686c)!=0x1000 || guest<DWORD>(0x1d766bc)!=0x4b1740) return false;
            const DWORD ui=guest<DWORD>(0x1d6d490);
            // Window 7 is the party HUD. FFVIII suppresses it during certain
            // animations and alternative input modes, even in the battle loop.
            if (ui<0x400000 || ui>0x7ffff000 || (guest<WORD>(ui+0x1e)&0x841)!=0x40) return false;
        } else if (scene==-2) {
            if (mode!=2 || loop!=0x53f0f0 || guest<BYTE>(0xc75cf8)>=3 ||
                guest<DWORD>(0x2036ae0)!=0 || guest<BYTE>(0x2036b70)!=0) return false;
        } else if (scene<74 || scene==75 || mode!=1 || loop!=0x46fee0 ||
                   guest<WORD>(0x1cd2fc0)!=scene || guest<DWORD>(0x1ce4a64)!=4 ||
                   guest<BYTE>(0x1ce4760)!=0 ||
                   guest<WORD>(0x1ce4868)==4) return false;
        else if (guest<BYTE>(0x1ce4775)!=0) {
            // dotown_1 pauses on the first uphill crossing while Seifer runs
            // ahead. Preserve cancellation monitoring but never emit movement.
            if (!waiting || !walk.active() || scene!=340 || guest<WORD>(0x1cfeab8)!=70) return false;
            *waiting=true;
        }

        // The Remastered system menu can sit on top of a still-playable field.
        auto renderer=*reinterpret_cast<BYTE**>(image+0x178b684);
        auto settings=renderer ? *reinterpret_cast<BYTE**>(renderer+0x1238) : nullptr;
        auto impl=settings ? *reinterpret_cast<BYTE**>(settings) : nullptr;
        auto stack=impl ? *reinterpret_cast<BYTE**>(impl+0x3c) : nullptr;
        if (stack && *reinterpret_cast<void**>(stack+0x1c)) {
            auto refs=*reinterpret_cast<BYTE**>(stack+0x20);
            if (refs && *reinterpret_cast<LONG*>(refs+4)>0) return false;
        }
        return true;
    } __except(EXCEPTION_EXECUTE_HANDLER) { return false; }
}

bool canWalk(int scene,bool& waiting) {
    if ((scene<74 && scene!=-2) || !canBrowse(scene,&waiting)) return false;
    // The navigation worker only publishes a scene for the focused game.
    // Invalidate immediately if a different process has taken foreground.
    DWORD pid=0;
    HWND window=GetForegroundWindow();
    if (window && (!GetWindowThreadProcessId(window,&pid) || pid!=GetCurrentProcessId())) return false;
    __try {
        if (walk.walkingSlowly())
            return downhillControl(scene,guest<WORD>(0x1cfeab8),guest<BYTE>(0x1cfe73c),guest<BYTE>(0x1cfe744));
        if (scene!=-2) return true;
        DWORD vehicle=guest<DWORD>(0x020409e0);
        return vehicle<10 || vehicle==128;
    } __except(EXCEPTION_EXECUTE_HANDLER) { return false; }
}

// Verified EFIGS keyboard reader, after the game has merged device mappings.
// Only the caller's transient key buffer is touched. Never emit OS input.
void __fastcall walking(void* self,void*,BYTE* keys) {
    originalKeys(self,keys);
    AcquireSRWLockExclusive(&lock);
    if (enabled) {
        DWORD now=GetTickCount();
        int scene=pad.controlScene(now);
        bool waiting=false;
        unsigned taken=pad.captured(scene,now) | sony.captured(scene,now);
        // A mapped face button may reach this reader before its HID report.
        // Reserve it for the live chord, then only until physical release.
        unsigned reserved=pad.reservedForMirror(scene,now) | sony.mirror(scene,now);
        if (((taken&15) || (reserved&0x7000)) && canBrowse(scene)) {
            removeMappedDirections(keys,taken,now-stickAt<100 ? stickDirections : 0);
            removeMappedActions(keys,scene,reserved);
        }
        if (walk.active()) {
            scene=pad.available(now);
            bool playable=canWalk(scene,waiting);
            walk.apply(keys,playable ? scene : 0,now,waiting);
        }
    }
    ReleaseSRWLockExclusive(&lock);
}

DWORD WINAPI filtered(DWORD index,XINPUT_STATE* state) {
    DWORD result=original(index,state);
    if (index>=4) return result;
    AcquireSRWLockExclusive(&lock);
    if (enabled) {
        if (result!=ERROR_SUCCESS || !state) pad.disconnect(index);
        else {
            auto& input=state->Gamepad;
            DWORD now=GetTickCount();
            sony.xinput(input.bLeftTrigger,now);
            bool waiting=false;
            int scene=pad.controlScene(now);
            bool playable=canBrowse(scene,&waiting);
            input.wButtons=pad.filter(index,input.wButtons,input.bLeftTrigger,input.bRightTrigger,
                playable,now,sony.mirror(scene,now));
            if (playable && input.bRightTrigger<48) {
                auto taken=pad.captured(scene,now) | sony.captured(scene,now);
                sony.removeStickCopy(taken,now,input.sThumbLX,input.sThumbLY);
            }
            // The game prefers a deliberate left-stick move over the hat.
            stickDirections=(input.sThumbLX>16383 ? 8u : input.sThumbLX<-16383 ? 4u : 0u) |
                            (input.sThumbLY>16383 ? 1u : input.sThumbLY<-16383 ? 2u : 0u);
            stickAt=now;
            if (walk.active() && (buttonTakeover(input.wButtons,walk.chasing()) || input.bRightTrigger>=48 ||
                abs(int(input.sThumbLX))>XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE ||
                abs(int(input.sThumbLY))>XINPUT_GAMEPAD_LEFT_THUMB_DEADZONE)) walk.cancel();
        }
    }
    ReleaseSRWLockExclusive(&lock);
    return result;
}

bool replace(void* volatile* slot,void* expected,void* replacement) {
    DWORD protection=0,ignored=0;
    if (!VirtualProtect(const_cast<void**>(slot),sizeof(void*),PAGE_READWRITE,&protection)) return false;
    void* prior=InterlockedCompareExchangePointer(slot,replacement,expected);
    VirtualProtect(const_cast<void**>(slot),sizeof(void*),protection,&ignored);
    return prior==expected;
}
}

void sonySample(const ff8nav::SonyInput* input) {
    AcquireSRWLockExclusive(&lock);
    if (enabled) {
        if (!input) {
            sony.reset();
            if (directWalking) walk.cancel();
        } else if (sony.sample(*input,GetTickCount(),walk.chasing()) && walk.active()) walk.cancel();
    }
    ReleaseSRWLockExclusive(&lock);
}

extern "C" int __cdecl NavigationPadStart(HMODULE engine) {
    if (!engine || engine!=GetModuleHandleW(L"FFVIII_EFIGS.dll") || enabled) return -1;
    auto base=reinterpret_cast<BYTE*>(engine);
    auto slot=reinterpret_cast<void**>(base+0x166b5ec);
    // Check all three relocated readers (presence, gameplay and raw pad).
    if (*reinterpret_cast<WORD*>(base+0x45be6)!=0x3d8b ||
        *reinterpret_cast<WORD*>(base+0x45c86)!=0x15ff ||
        *reinterpret_cast<WORD*>(base+0x47c6d)!=0x3d8b ||
        *reinterpret_cast<void***>(base+0x45be8)!=slot ||
        *reinterpret_cast<void***>(base+0x45c88)!=slot ||
        *reinterpret_cast<void***>(base+0x47c6f)!=slot) return -2;
    HMODULE xinput=GetModuleHandleW(L"xinput9_1_0.dll");
    auto source=xinput ? GetProcAddress(xinput,"XInputGetState") : nullptr;
    if (!source || reinterpret_cast<void*>(source)!=*slot) return -3;
    // Only the game's own import is redirected. Do not replace a previous
    // mod's binding, modify the XInput DLL, or affect other applications.
    original=reinterpret_cast<ReadState>(source);
    image=base;
    imported=slot;
    AcquireSRWLockExclusive(&lock);
    pad={};
    sony.reset();
    stickDirections=stickAt=0;
    walk={};
    enabled=replace(imported,reinterpret_cast<void*>(original),reinterpret_cast<void*>(&filtered));
    auto keys=reinterpret_cast<void**>(base+0x16a3550);
    originalKeys=reinterpret_cast<ReadKeys>(base+0x1602b40);
    constexpr BYTE prefix[]={0x55,0x8b,0xec,0x56,0x57,0x8b,0x7d,0x08,0x8b,0xf1,0x68,0,1,0,0};
    if (enabled && !memcmp(base+0x1602b40,prefix,sizeof(prefix)) &&
        replace(keys,reinterpret_cast<void*>(originalKeys),reinterpret_cast<void*>(&walking))) keySlot=keys;
    ReleaseSRWLockExclusive(&lock);
    if (enabled) startSonyReader();
    return enabled ? 0 : -4;
}

extern "C" int __cdecl NavigationPadRead(int scene) {
    AcquireSRWLockExclusive(&lock);
    DWORD now=GetTickCount();
    walk.check(scene,now);
    auto result=pad.read(scene,now);
    const auto raw=sony.read(scene,now);
    const bool direct=result==Command::None && raw!=Command::None;
    if (direct) result=raw;
    if (result!=Command::None && result!=Command::Open) walk.cancel();
    ReleaseSRWLockExclusive(&lock);
    return static_cast<int>(result) | (direct ? 0x100 : 0);
}

extern "C" int __cdecl NavigationSonyReport() {
    AcquireSRWLockShared(&lock);
    unsigned value=enabled ? sony.report(GetTickCount()) : 0;
    ReleaseSRWLockShared(&lock);
    return static_cast<int>(value);
}

extern "C" int __cdecl NavigationWalk(int scene,int mask) {
    AcquireSRWLockExclusive(&lock);
    DWORD now=GetTickCount();
    int result=-1;
    // Reset the previous route and record the initiating input, including
    // keyboard starts that do not pass through NavigationPadRead.
    if (!scene && (mask==0 || mask==-1)) { walk={}; directWalking=mask==-1; }
    else if (enabled && keySlot && *keySlot==reinterpret_cast<void*>(&walking)) {
        bool waiting=false;
        if (scene==pad.available(now) && canWalk(scene,waiting)) result=walk.drive(scene,waiting ? 0 : mask,now);
        else { walk.cancel(-2); result=-2; }
    } else walk.cancel(-1);
    ReleaseSRWLockExclusive(&lock);
    return result;
}

extern "C" void __cdecl NavigationPadStop() {
    stopSonyReader();
    AcquireSRWLockExclusive(&lock);
    if (enabled) {
        enabled=false;
        walk={};
        if (keySlot) replace(keySlot,reinterpret_cast<void*>(&walking),reinterpret_cast<void*>(originalKeys));
        keySlot=nullptr;
        replace(imported,reinterpret_cast<void*>(&filtered),reinterpret_cast<void*>(original));
        pad={};
    }
    ReleaseSRWLockExclusive(&lock);
}
