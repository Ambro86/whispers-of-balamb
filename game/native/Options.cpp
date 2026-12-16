#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <cstdint>
#include <atomic>
#include <stdlib.h>
#include <MinHook.h>
#include "OptionsCanvas.h"

namespace {
using Ptr = unsigned char*;
static_assert(sizeof(Ptr) == 4);
struct Shared { Ptr object, refs; };
struct Event { unsigned action; unsigned char handled; };
using Method = void (__thiscall*)(Ptr);
using EventMethod = void (__thiscall*)(Ptr,Event*);
using TextureLoader = Ptr (__thiscall*)(Ptr,const char*,int);
using TextureCache = GLuint (__thiscall*)(Ptr,const char*,int);
using MakeButton = Shared* (__thiscall*)(Shared*, Shared*,const char*,int,int,const char*,int,int,const char*);
using AppendChild = Shared* (__thiscall*)(Ptr,Shared*,Ptr,Ptr);

template<class T> T& at(Ptr p, unsigned offset=0) { return *reinterpret_cast<T*>(p+offset); }
Ptr ptr(Ptr p, unsigned offset=0) { return at<Ptr>(p,offset); }
Ptr image;
Method initialize, beginFrame;
EventMethod dispatch;
TextureLoader loadTexture;

std::atomic<int> status{0};
std::atomic<bool> enabled{false};
std::atomic<DWORD> alive{0};
SRWLOCK guard = SRWLOCK_INIT;
struct Lock {
    Lock() { AcquireSRWLockExclusive(&guard); }
    ~Lock() { ReleaseSRWLockExclusive(&guard); }
};
struct Session {
    Ptr menu, layout, button, manager;
    GLuint label, page;
    unsigned events[64], first, count;
    bool open;
    Page display;
    unsigned drawn;
    void close() {
        first = count = 0;
        open = false;
        display.revision = drawn = 0;
    }
    void enqueue(unsigned action) {
        if (count < _countof(events)) events[(first+count++) % _countof(events)] = action;
        else close(); // No delayed changes after a stalled reader.
    }
} session{};

bool recent() { return enabled && GetTickCount()-alive.load() < 1250; }

// The PC menu owns the strong references. Consult them only from a menu
// callback with the same live top-of-stack layout, never from the CLR thread.
bool active(const Session& s) {
    if (!s.menu) return false;
    Ptr renderer = ptr(image,0x178b684);
    Ptr settings = renderer ? ptr(renderer,0x1238) : nullptr;
    Ptr impl = settings ? ptr(settings) : nullptr;
    Ptr stack = impl ? ptr(impl,0x3c) : nullptr;
    if (!stack || ptr(stack,0x1c)!=s.menu) return false;
    Ptr refs = ptr(stack,0x20);
    if (!refs || at<LONG>(refs,4)<=0 || ptr(s.menu)!=image+0x16975f4 ||
        s.menu[0x4c]!=1 || ptr(s.menu,0x44)!=s.layout || ptr(s.menu,0xb0)!=s.layout) return false;
    Ptr buttons = ptr(s.menu,0x98);
    if (!buttons || ptr(buttons)!=image+0x169a06c) return false;
    auto start=at<Shared*>(buttons,0x24), end=at<Shared*>(buttons,0x28);
    return start && end==start+6 && start[5].object==s.button && s.button[0x60]==1;
}

bool selected(const Session& s) {
    return at<int>(s.button,0x94)==2 && ptr(s.button,0xa0)[0x60]==1 &&
        ptr(s.menu,0x98)[0x64]==1 && ptr(s.menu,0x60)[0x64]==0;
}

// Allocate through the game's own OpenGL texture constructor and both of
// its caches. Private names are intercepted only for this synchronous call.
// The original icon is never modified. Each new texture has a distinct GL
// name and is released by the game's texture cache, including on mode change.
struct Request { Ptr manager; const char* name; int w,h; Canvas* pixels; bool failed; };
thread_local Request* currentRequest = nullptr;
Ptr __fastcall createTexture(Ptr self,void*,const char* path,int repeat) {
    auto r = currentRequest;
    if (!r || self!=r->manager || path!=r->name) return loadTexture(self,path,repeat);
    Ptr fresh = loadTexture(self,reinterpret_cast<const char*>(image+0x1697408),0);
    r->failed = !fresh || ptr(fresh)!=image+0x16a4e5c ||
        !r->pixels->upload(at<GLuint>(fresh,8),true);
    if (!r->failed) {
        at<int>(fresh,12)=at<int>(fresh,20)=r->w;
        at<int>(fresh,16)=at<int>(fresh,24)=r->h;
    }
    return fresh;
}

GLuint texture(Ptr manager,const char* key,int w,int h,const char* line) {
    Canvas canvas(w,h,line==nullptr);
    if (!canvas.ok()) return 0;
    if (line) canvas.text(line,0,0,w,h,31,false,RGB(255,255,255),FW_SEMIBOLD);
    Request request{manager,key,w,h,&canvas,false};
    currentRequest = &request;
    auto id = reinterpret_cast<TextureCache>(image+0x15e38c0)(manager,key,0);
    currentRequest = nullptr;
    return request.failed ? 0 : id;
}

// Match MSVC x86 shared_ptr ownership. AppendChild moves its input to
// the output after the native vector has acquired a separate strong ref.
void release(Shared value) {
    Ptr ref=value.refs;
    if (!ref || InterlockedDecrement(&at<LONG>(ref,4))) return;
    at<Method>(ptr(ref),0)(ref);
    if (!InterlockedDecrement(&at<LONG>(ref,8))) at<Method>(ptr(ref),4)(ref);
}

int installRow(Ptr menu) {
    if (!enabled || ptr(menu)!=image+0x16975f4) return -1;
    Ptr buttons=ptr(menu,0x98), layout=ptr(menu,0xb0), context=ptr(menu,0x34);
    if (!buttons || ptr(buttons)!=image+0x169a06c || !layout || !context ||
        ptr(context)!=image+0x169fddc || ptr(context,4)!=image+0x169fdf4) return -2;
    auto rows=at<Shared*>(buttons,0x24);
    if (!rows || at<Shared*>(buttons,0x28)!=rows+5 || rows[3].object!=ptr(menu,0xb8) ||
        rows[4].object!=ptr(menu,0xc0) || at<int>(rows[4].object,0x54)!=170) return -3;
    if (!wglGetCurrentContext()) return -4;
    Ptr manager=context+8;
    auto label=texture(manager,"ff8.access.option",544,48,"Accessibility");
    auto help=texture(manager,"ff8.access.help",1216,56,"Adjust navigation sounds, notifications and audio descriptions.");
    auto page=texture(manager,"ff8.access.page",PageWidth,PageHeight,nullptr);
    if (!label || !help || !page) return -5;
    // GameSettingMenu casts its shared renderer to the second (texture)
    // interface. The borrowed weak reference is live throughout construction.
    Shared cache{context+4,ptr(menu,0x38)}, button{}, result{};
    reinterpret_cast<MakeButton>(image+0x15ce750)(&cache,&button,"accessibility",0,244,
        reinterpret_cast<const char*>(image+0x1697408),70,8,"Sys_0014.png");
    Ptr b=button.object;
    if (!b || ptr(b)!=image+0x1699fb0 || !ptr(b,0xa0) ||
        at<Shared*>(b,0x28)!=at<Shared*>(b,0x24)+5) { release(button); return -6; }
    Ptr text=at<Shared*>(b,0x24)[2].object;
    at<GLuint>(text,0x64)=label;
    at<GLuint>(b,0xb8)=help;
    reinterpret_cast<AppendChild>(image+0x15a2b30)(buttons,&result,b,button.refs);
    release(result);
    Lock l;
    session={menu,layout,b,manager,label,page};
    return 1;
}

void __fastcall build(Ptr menu, void*) {
    { Lock l; session={}; }
    initialize(menu);
    status=installRow(menu);
}

// The game's UI pass resets its vertex list on the GL thread. Update only
// the mod-owned text sprite. The regular Back footer stays on the screen.
void __fastcall frame(Ptr manager, void*) {
    beginFrame(manager);
    if (status.load()!=1) return;
    Lock l;
    auto& s=session;
    if (s.manager!=manager) return;
    if (!active(s)) { s.close(); return; }
    bool focused=selected(s);
    if (!recent() || !focused) s.close();
    // The stock Up-from-Back callback hardcodes Edit Controls' help even
    // when the last button is different. Keep the live selection's own help.
    if (focused) {
        Ptr header=ptr(s.menu,0x58);
        auto first=at<Shared*>(header,0x24);
        if (first && at<Shared*>(header,0x28)==first+2 && first[1].object)
            at<GLuint>(first[1].object,0x64)=at<GLuint>(s.button,0xb8);
    }
    if (s.open && s.display.revision!=s.drawn) {
        Canvas canvas(PageWidth,PageHeight,true);
        if (canvas.ok()) {
            canvas.draw(s.display);
            if (canvas.upload(s.page,false)) s.drawn=s.display.revision;
        }
        if (s.display.revision!=s.drawn) s.close();
    }
    bool show=s.open && s.drawn!=0;
    auto children=at<Shared*>(s.button,0x24);
    auto sprite=children[2].object;
    at<int>(sprite,0x50)=show ? -42 : 70;
    at<int>(sprite,0x54)=show ? -418 : 8;
    at<GLuint>(sprite,0x64)=show ? s.page : s.label;
    children[3].object[0x60]=show ? 0 : 1;
}

bool handle(Ptr target, Event* e) {
    if (!recent() || status.load()!=1) return false;
    Lock l;
    auto& s=session;
    if (target!=s.layout || !active(s) || !selected(s)) return false;
    if (!s.open) {
        if (e->action!=32) return false;
        s.close();
        s.open=true;
        s.enqueue(256);
        return true;
    }
    switch (e->action) {
        case 1: case 2: case 4: case 8: case 16: case 32:
            s.enqueue(e->action);
            return true;
        case 64:
            s.enqueue(16);
            return true;
        default:
            return false;
    }
}

void __fastcall route(Ptr target,void*,Event* e) {
    if (handle(target,e)) { e->handled=1; return; }
    dispatch(target,e);
}

bool code(unsigned offset, unsigned exceptionHandler) {
    return memcmp(image+offset,"\x55\x8b\xec\x6a\xff\x68",6)==0 &&
        ptr(image+offset,6)==image+exceptionHandler;
}
}

extern "C" int __cdecl OptionsStart(HMODULE engine) {
    if (!engine || engine!=GetModuleHandleW(L"FFVIII_EFIGS.dll")) return -1;
    image=reinterpret_cast<Ptr>(engine);
    // The managed loader has already checked the file hash. Verify the
    // individual call sites again in the loaded, relocated image.
    if (!code(0x15b8f30,0x16605b8) || !code(0x15a0e60,0x1662e28) ||
        !code(0x15e3ab0,0x16622d8) || !code(0x15ce750,0x16623c9) ||
        !code(0x15a2b30,0x165eb50) || !code(0x15e38c0,0x1664490) ||
        memcmp(image+0x15e3770,"\x8b\x01\x0f\x57\xc0\x89\x41\x04\x8b\x41",10)) return -2;
    if (MH_Initialize()!=MH_OK) return -3;
    if (MH_CreateHook(image+0x15a0e60,route,reinterpret_cast<void**>(&dispatch))!=MH_OK ||
        MH_CreateHook(image+0x15e3ab0,createTexture,reinterpret_cast<void**>(&loadTexture))!=MH_OK ||
        MH_CreateHook(image+0x15e3770,frame,reinterpret_cast<void**>(&beginFrame))!=MH_OK ||
        MH_CreateHook(image+0x15b8f30,build,reinterpret_cast<void**>(&initialize))!=MH_OK ||
        MH_EnableHook(MH_ALL_HOOKS)!=MH_OK) {
        MH_DisableHook(MH_ALL_HOOKS);
        return -4;
    }
    alive=GetTickCount();
    enabled=true;
    return 0;
}

extern "C" int __cdecl OptionsRead(Ptr owner) {
    alive=GetTickCount();
    if (!owner) return 0;
    Lock l;
    auto& s=session;
    if (!s.open || owner!=s.menu) return 512;
    if (!s.count) return 0;
    unsigned event=s.events[s.first];
    s.first=(s.first+1)%_countof(s.events);
    --s.count;
    return static_cast<int>(event);
}
extern "C" void __cdecl OptionsShow(const char* lines,int selected,int armed) {
    if (!lines || selected<0 || selected>=RowCount) return;
    Lock l;
    if (!session.open) return;
    auto& page=session.display;
    strncpy_s(page.lines,lines,_TRUNCATE);
    page.selected=selected;
    page.armed=armed!=0;
    ++page.revision;
}
extern "C" void __cdecl OptionsClose() { Lock l; session.close(); }
extern "C" void __cdecl OptionsStop() { enabled=false; OptionsClose(); }
extern "C" int __cdecl OptionsStatus() { return status.load(); }
