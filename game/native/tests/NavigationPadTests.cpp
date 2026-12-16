#include "../NavigationPad.h"
#include "../WalkInput.h"
#include <cstdio>
#include <cstdlib>
#include <initializer_list>

using ff8nav::Pad;
using C = ff8nav::Command;
using T = std::uint32_t;
using Buttons = std::uint16_t;
static int assertions = 0;
#define CHECK(x) do { ++assertions; if (!(x)) { std::fprintf(stderr,"Line %d: %s\n",__LINE__,#x); std::exit(1); } } while(0)
constexpr int field = 838, world = -2;
constexpr Buttons up=1, down=2, left=4, right=8, a=0x1000, b=0x2000;
static Pad ready(int scene=field, T now=0) {
    Pad p;
    CHECK(p.read(scene,now)==C::None);
    CHECK(p.filter(0,0,0,0,true,now)==0);
    return p;
}

int main() {
    const struct { Buttons button; C command; } bindings[] = {
        {left,C::PreviousCategory}, {right,C::NextCategory},
        {up,C::PreviousTarget}, {down,C::NextTarget}, {a,C::Guide}, {b,C::Stop}, {0x4000,C::AutoWalk}
    };
    for (auto key : bindings) {
        auto p=ready();
        CHECK(p.filter(0,key.button,255,0,true,5)==0);
        CHECK(p.filter(0,key.button,255,0,true,5)==0); // second reader, same frame
        CHECK(p.filter(0,key.button,0,0,true,12)==0); // trigger released first
        CHECK(p.read(field,22)==key.command);
        CHECK(p.read(field,23)==C::None);
        CHECK(p.filter(0,key.button,0,0,true,42)==0);
        p.filter(0,0,0,0,true,60);
        CHECK(p.filter(0,key.button,0,0,true,61)==key.button);
        CHECK(p.read(field,62)==C::None);
        CHECK(p.filter(0,key.button,255,0,true,75)==0); // already held
        CHECK(p.read(field,80)==C::None);
    }
    {
        auto p=ready(world);
        CHECK(p.filter(0,0,63,0,true,5)==0);
        CHECK(p.filter(0,0,64,0,true,10)==0);
        p.filter(0,0,48,0,true,159);
        CHECK(p.read(world,159)==C::None);
        p.filter(0,0,48,0,true,160);
        CHECK(p.read(world,160)==C::Open);
        p.filter(0,0,60,0,true,220);
        CHECK(p.read(world,220)==C::None);
        CHECK(p.filter(0,left,47,0,true,221)==left);
    }
    for (T start : {T(0),T(0xffffff00)}) {
        auto p=ready(field,start);
        for (T t=0;t<=950;++t) {
            CHECK(p.filter(0,down,255,0,true,start+t)==0);
            CHECK(p.read(field,start+t)==((t==0||t==600||t==920) ? C::NextTarget : C::None));
        }
        CHECK(p.filter(0,up|right,255,0,true,start+951)==0);
        CHECK(p.read(field,start+951)==C::None);
        CHECK(p.filter(0,up,255,0,true,start+952)==0);
        CHECK(p.read(field,start+952)==C::None);
    }
    {
        auto p=ready();
        CHECK(p.filter(0,a,255,0,true,1)==0);
        CHECK(p.read(field,10)==C::Guide);
        CHECK(p.filter(0,b,255,0,true,12)==0);
        CHECK(p.read(field,14)==C::None); // release LT to start another session
        p.filter(0,0,0,0,true,20);
        CHECK(p.filter(0,a|b,255,0,true,23)==0);
        CHECK(p.read(field,30)==C::Stop);
    }
    constexpr Buttons shortcuts[] = {0x40,0x80,0x10,0x20,0x100,0x200,0x4000,0x8000};
    for (Buttons k : shortcuts) {
        if (k==0x4000) continue; // LT+X belongs to navigation outside battle
        auto p=ready();
        CHECK(p.filter(0,k,255,0,true,5)==k);
        CHECK(p.filter(0,right,255,0,true,8)==right);
        p.filter(0,0,0,0,true,10);
        p.filter(0,0,255,0,true,11);
        CHECK(p.filter(0,k,255,0,true,25)==k);
        CHECK(p.read(field,45)==C::None);
        CHECK(p.filter(0,a,255,0,true,46)==a);
    }
    {
        auto p=ready();
        CHECK(p.filter(0,down|a,255,255,true,1)==(down|a)); // LT+RT
        CHECK(p.read(field,9)==C::None);
        CHECK(p.filter(0,b,255,0,false,10)==b);
        CHECK(p.read(0,15)==C::None);
        CHECK(p.filter(0,up,255,0,true,20)==up);
        CHECK(p.read(field,25)==C::None);
        CHECK(p.filter(0,down,255,0,true,26)==down);
    }
    {
        auto p=ready();
        p.filter(0,up,255,0,true,5);
        CHECK(p.read(world,8)==C::None); // no stale target after transition
        CHECK(p.filter(0,up,0,0,true,11)==0);
        p.filter(0,0,0,0,true,12);
        p.filter(0,a,255,0,true,19);
        CHECK(p.read(0,22)==C::None); // focus/menu handoff
        CHECK(p.read(field,25)==C::None);
        CHECK(p.filter(0,b,255,0,true,40)==b);
        p.filter(0,0,0,0,true,45);
        CHECK(p.filter(0,b,255,0,true,326)==b); // publication expired
        CHECK(p.read(field,350)==C::None);
    }
    {
        auto p=ready();
        p.filter(1,0,0,0,true,2);
        CHECK(p.filter(0,right,255,0,true,4)==0);
        CHECK(p.filter(1,left,255,0,true,5)==left);
        CHECK(p.filter(4,a,255,0,true,6)==a);
        p.disconnect(1);
        CHECK(p.read(field,7)==C::NextCategory);
        p.filter(0,b,255,0,true,8);
        p.disconnect(0);
        CHECK(p.read(field,9)==C::None);
        CHECK(p.filter(0,a,255,0,true,10)==a); // reconnect with LT down
        CHECK(p.read(field,11)==C::None);
    }
    constexpr int battle = ff8nav::battleScene;
    const struct { Buttons button; C command; } party[] = {
        {left,C::PreviousMember}, {right,C::NextMember}, {up,C::Health}, {down,C::Status}
    };
    for (auto k : party) {
        auto p=ready(battle);
        CHECK(p.filter(0,k.button,255,0,true,2)==0);
        CHECK(p.read(battle,5)==k.command);
        for (T t=10;t<=1500;t+=10) {
            CHECK(p.filter(0,k.button,255,0,true,t)==0);
            CHECK(p.read(battle,t)==C::None);
        }
        CHECK(p.filter(0,0,255,0,true,1510)==0);
        CHECK(p.filter(0,k.button,255,0,true,1520)==0);
        CHECK(p.read(battle,1530)==k.command);
        CHECK(p.filter(0,k.button,0,0,true,1540)==0);
        CHECK(p.read(field,1550)==C::None);
        CHECK(p.filter(0,k.button,0,0,true,1560)==0);
        p.filter(0,0,0,0,true,1570);
        CHECK(p.filter(0,k.button,0,0,true,1580)==k.button);
    }
    for(auto k : shortcuts) {
        auto p=ready(battle);
        p.filter(0,0,255,0,true,1);
        CHECK(p.filter(0,k,255,0,true,100)==k);
        CHECK(p.read(battle,130)==C::None);
    }
    {
        auto p=ready(battle);
        p.filter(0,0,255,0,true,1);
        p.filter(0,0,255,0,true,240);
        CHECK(p.read(battle,240)==C::None);
        p.filter(0,0,255,0,true,241);
        CHECK(p.read(battle,242)==C::Health);
        p.filter(0,0,255,0,true,461);
        CHECK(p.read(battle,462)==C::None);
        CHECK(p.filter(0,a,255,0,true,473)==a);
        CHECK(p.filter(0,b,255,0,true,475)==b);
        p.filter(0,0,0,0,true,480);
        p.filter(0,0,255,0,true,500);
        CHECK(p.filter(0,right,255,255,true,550)==right);
        CHECK(p.read(battle,560)==C::None);
        p.filter(0,0,0,0,true,565);
        p.filter(0,left|up,255,0,true,570);
        CHECK(p.read(battle,580)==C::None);
        p.filter(0,0,255,0,true,590);
        p.filter(0,right,255,0,true,610);
        CHECK(p.read(0,620)==C::None);
        CHECK(p.read(battle,640)==C::None);
        CHECK(p.filter(0,down,255,0,true,655)==0);
        CHECK(p.read(battle,660)==C::Status);
    }
    {
        auto p=ready(world);
        p.filter(0,0,255,0,false,5);
        CHECK(p.read(battle,20)==C::None);
        p.filter(0,0,255,0,true,45);
        CHECK(p.read(battle,208)==C::None);
        p.filter(0,0,255,0,true,280);
        CHECK(p.read(battle,281)==C::None);
        CHECK(p.filter(0,left,255,0,true,315)==0);
        CHECK(p.read(battle,322)==C::PreviousMember);
        CHECK(p.filter(0,left,0,0,true,365)==0);
        CHECK(p.filter(0,0,0,0,true,370)==0);
        CHECK(p.filter(0,right,0,0,true,382)==right);
    }
    {
        auto p=ready(world);
        CHECK(p.filter(0,0x4000,255,0,true,10)==0);
        CHECK(p.read(world,20)==C::AutoWalk);
        CHECK(p.filter(0,b,255,0,true,30)==0);
        CHECK(p.read(world,40)==C::Stop);
    }
    for (int mask=1;mask<16;++mask) {
        ff8nav::WalkInput w;
        bool valid=(mask&3)!=3 && (mask&12)!=12;
        CHECK((w.drive(field,mask,100)==1)==valid);
        std::uint8_t keys[256]={};
        w.apply(keys,field,112);
        for (int i=0;i<256;++i) {
            int bit=i==0xc8?1:i==0xd0?2:i==0xcb?4:i==0xcd?8:0;
            if (keys[i]!=(valid && (bit&mask)?0x80:0)) CHECK(false);
        }
    }
    {
        ff8nav::WalkInput w;
        std::uint8_t keys[256]={};
        keys[0xcb]=0x80;
        CHECK(w.drive(field,down,200)==1);
        w.apply(keys,field,220);
        CHECK(!w.active() && keys[0xcb]==0x80 && !keys[0xd0]);
        CHECK(w.drive(field,right,230)==0); // manual takeover stays latched
        w.drive(0,0,231);
        keys[0xcb]=0;
        CHECK(w.drive(field,up,250)==1);
        w.apply(keys,field-1,260);
        CHECK(!w.active() && !keys[0xc8] && w.drive(field,up,265)==-2);
        w.drive(0,0,270);
        CHECK(w.drive(world,down,0xfffffff0)==1);
        w.apply(keys,world,165);
        CHECK(!w.active() && !keys[0xd0]);
        CHECK(w.drive(battle,up,250)==-2);
    }
    std::printf("PASS %d controller and auto-walk checks including battle controls, takeover, expiry and clock wrap\n",assertions);
}
