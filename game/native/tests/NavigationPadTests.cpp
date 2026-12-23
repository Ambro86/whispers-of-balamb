#include "../NavigationPad.h"
#include "../WalkInput.h"
#include "../DualSense.h"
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
    using namespace ff8nav;
    for (int scene : {field,world}) {
        auto p=ready(scene);
        p.filter(0,0,255,0,true,5);
        p.filter(0,0,255,0,true,161);
        CHECK(p.read(scene,170)==C::Open);
        CHECK(!p.available(510) && p.controlScene(510)==scene);
        CHECK(p.filter(0,down,255,0,true,520)==0);
        CHECK(p.read(scene,560)==C::NextTarget);
        CHECK(p.filter(0,0,255,0,true,580)==0);
        CHECK(p.filter(0,b,255,0,true,910)==0);
        CHECK(p.read(scene,1230)==C::None); // discard stale event
        CHECK(p.filter(0,0,255,0,true,1240)==0);
        CHECK(p.filter(0,left,255,0,false,1580)==left); // game menu wins
        CHECK(!p.controlScene(1581));
        p=ready(scene);
        p.filter(0,0,255,0,true,20);
        CHECK(!p.controlScene(901) && p.filter(0,right,255,0,true,902)==right);
    }
    CHECK(sonyDevice(0x054c,0x0ce6) && sonyDevice(0x054c,0x0df2));
    CHECK(sonyDevice(0x054c,0x05c4) && sonyDevice(0x054c,0x09cc) && sonyDevice(0x054c,0x0ba0));
    CHECK(!sonyDevice(0x045e,0x0ce6) && !sonyDevice(0x054c,0x0268) && !sonyDevice(0x1234,0x05c4));
    SonyInput input{};
    std::uint8_t packet[547]{};
    CHECK(!decodeSony(nullptr,78,input,0x0ce6) && !decodeSony(packet,78,input,0x05c4));
    packet[0]=1;
    packet[31]=4;
    CHECK(!decodeSony(packet,64,input,0x0ba0));
    // Windows pads both the ten-byte basic report and the extended reports
    // to the DualShock 4 collection's maximum input size.
    packet[5]=2;
    packet[8]=255;
    CHECK(decodeSony(packet,547,input,0x09cc) && input.left==255 && input.buttons==right);
    CHECK(!decodeSony(packet,547,input,0x0ce6));
    static_assert(maxSonyReport==sizeof(packet));
    for (unsigned pid : {0x05c4,0x09cc}) {
        CHECK(sonyReportSize(pid,547) && !sonyReportSize(pid,548) && !sonyReportSize(pid,77));
        for (unsigned id=0x11;id<=0x19;++id) {
            std::uint8_t wireless[547]={};
            wireless[0]=static_cast<std::uint8_t>(id);
            wireless[3]=wireless[4]=128;
            wireless[7]=6;
            wireless[10]=255;
            CHECK(!decodeSony(wireless,547,input,pid)); // No HID data in this frame
            wireless[1]=0x80;
            for (unsigned length : {78,142,547}) {
                CHECK(decodeSony(wireless,length,input,pid));
                CHECK(input.buttons==left && input.left==255 && !input.right && !input.moving);
                CHECK(input.report==((4u<<16)|(id<<10)|length));
            }
            CHECK(!decodeSony(wireless,64,input,pid) && !decodeSony(wireless,548,input,pid));
        }
        for (unsigned id : {0x10,0x1a,0x31}) {
            std::uint8_t bad[547]={};
            bad[0]=static_cast<std::uint8_t>(id);
            bad[1]=0xc0;
            CHECK(!decodeSony(bad,547,input,pid));
        }
    }
    CHECK(!sonyReportSize(0x0ba0,547) && !sonyReportSize(0x0df2,547));
    for (unsigned product : {0x05c4,0x09cc,0x0ba0,0x0ce6,0x0df2}) for (int mode : {0,1,2,3,4,5}) {
        if (product==0x0ba0 && mode!=0) continue;
        const bool ps4=product!=0x0ce6 && product!=0x0df2;
        if (!ps4 && mode>=4) continue;
        const unsigned size=mode==0 ? 64 : mode==1 ? 10 : mode>=4 ? 547 : 78;
        const bool enhanced=mode==3 || mode==5;
        const int base=enhanced ? (ps4 ? 3 : 2) : 1;
        const bool basic=ps4 || mode==1 || mode==2;
        const int hat=base+(basic ? 4 : 7);
        const int triggers=base+(basic ? 7 : 4);
        for (auto& v:packet) v=0;
        packet[0]=enhanced ? (ps4 ? 0x11 : 0x31) : 1;
        if (ps4 && enhanced) packet[1]=0xc0;
        if (mode==3) CHECK(!decodeSony(packet,size,input,ps4 ? 0x0ce6 : 0x05c4));
        if (ps4) packet[hat+2]=0xfc; // high bits cycle even with no extra buttons held
        packet[base]=packet[base+1]=128;
        CHECK(!decodeSony(packet,9,input,product));
        for (int scene : {world,field,battleScene}) {
            const unsigned keys[]={6,2,0,4,0x28,0x18,0x48};
            const C actions[]={C::PreviousCategory,C::NextCategory,C::PreviousTarget,C::NextTarget,C::Guide,C::AutoWalk,C::Stop};
            const C battle[]={C::PreviousMember,C::NextMember,C::Health,C::Status};
            for (int i=0;i<(scene==battleScene ? 4 : 7);++i) {
                SonyNavigation direct;
                direct.read(scene,900);
                packet[hat]=8;
                packet[triggers]=0;
                CHECK(decodeSony(packet,size,input,product) && !direct.sample(input,905));
                packet[triggers]=255;
                packet[hat]=static_cast<std::uint8_t>(keys[i]);
                CHECK(decodeSony(packet,size,input,product) && !direct.sample(input,915));
                CHECK(direct.read(scene,940)==C::None);
                CHECK(direct.read(scene,992)==(scene==battleScene ? battle[i] : actions[i]));
                CHECK(direct.read(scene,997)==C::None);
                direct.reset();
                CHECK(!direct.connected(998));
            }
        }
        SonyNavigation direct;
        direct.read(field,1000);
        direct.sample({},1001);
        direct.sample({up,255,0,false},1010);
        direct.xinput(255,1020);
        CHECK(direct.read(field,1120)==C::None);
        direct.reset();
        direct.read(battleScene,2000);
        direct.sample({},2001);
        direct.sample({0,255,255,false},2010);
        CHECK(direct.read(battleScene,2250)==C::None);
        CHECK(direct.sample({0,0,0,true},2260));
        CHECK(direct.read(0,2290)==C::None);
        CHECK(direct.read(field,2700)==C::None);
        packet[hat]=15;
        CHECK(!decodeSony(packet,size,input,product));
    }
    const struct { Buttons button; C command; } bindings[] = {
        {left,C::PreviousCategory}, {right,C::NextCategory},
        {up,C::PreviousTarget}, {down,C::NextTarget}, {a,C::Guide}, {b,C::Stop}, {0x4000,C::AutoWalk}
    };
    for (int scene : {field,world,battleScene}) for (auto key : bindings) {
        SonyNavigation raw;
        auto p=ready(scene,1000);
        raw.read(scene,1000);
        raw.sample({},1001);
        raw.sample({0,255},1010);
        const bool owned=scene!=battleScene || key.button<=8;
        // A translated direction can arrive one frame before the HID hat.
        auto duplicate=[&](Buttons bits,T now){
            raw.xinput(0,now);
            return p.filter(0,bits,0,0,true,now,raw.mirror(scene,now));
        };
        CHECK(duplicate(key.button,1011)==(owned ? 0 : key.button));
        raw.sample({key.button,255},1012);
        CHECK(duplicate(key.button,1013)==(owned ? 0 : key.button));
        CHECK(p.read(scene,1100)==C::None);
        auto result=raw.read(scene,1100);
        if (scene!=battleScene) CHECK(result==key.command);
        else CHECK(owned ? result!=C::None : result==C::None);
        CHECK(raw.read(scene,1101)==C::None);
        CHECK(raw.captured(scene,1102)==(owned ? key.button : 0));
        raw.sample({key.button,0},1103); // release L2 first
        CHECK(duplicate(key.button,1104)==(owned ? 0 : key.button));
        raw.sample({},1105);
        CHECK(duplicate(key.button,1106)==(owned ? 0 : key.button));
        CHECK(duplicate(0,1107)==0);
        CHECK(duplicate(key.button,1108)==key.button); // next physical press
        CHECK(!raw.mirror(scene,1109) && !p.captured(scene,1109));
    }
    for (int scene : {field,world,battleScene}) {
        SonyNavigation raw;
        raw.read(scene,100);
        raw.sample({},101);
        raw.sample({up,255},102);
        CHECK(raw.mirror(scene,103)&up);
        CHECK(raw.captured(scene,103)==up);
        CHECK(!raw.mirror(0,104) && !raw.mirror(753,104));
        short x=0,y=32767;
        raw.removeStickCopy(up,105,x,y);
        CHECK(y==0 && x==0);
        y=28000;
        raw.removeStickCopy(up,105,x,y);
        CHECK(y==28000);
        raw.sample({up,255,0,true},106);
        y=32767;
        raw.removeStickCopy(up,107,x,y);
        CHECK(y==32767);
        raw.sample({up,255,0,false},108);
        raw.removeStickCopy(down,109,x,y);
        CHECK(y==32767);
        CHECK(!raw.mirror(scene,458) && !raw.captured(scene,458));
        raw.reset();
        CHECK(!raw.mirror(scene,459));
    }
    for (int scene : {field,world}) {
        for (Buttons button : {a,Buttons(0x4000),b}) {
            Pad p=ready(scene);
            auto check=[&](T now,bool talk,bool cancel) {
                std::uint8_t keys[256];
                for(auto& k:keys) k=0x81;
                removeMappedActions(keys,scene,p.reservedForMirror(scene,now));
                CHECK(keys[0x2d]==(talk ? 1 : 0x81));
                CHECK(keys[0x1e]==(talk ? 1 : 0x81));
                CHECK(keys[0x11]==(cancel ? 1 : 0x81));
                CHECK(keys[0x20]==0x81 && keys[0xc8]==0x81);
            };
            check(2,false,false);
            p.filter(0,0,255,0,true,5);
            check(6,true,true);
            CHECK(!p.filter(0,button,255,0,true,9));
            check(10,true,true);
            CHECK(!p.filter(0,button,0,0,true,11));
            check(12,button!=b,button==b);
            p.filter(0,0,0,0,true,15);
            check(16,false,false);
            CHECK(p.filter(0,button,0,0,true,18)==button);
        }
    }
    for(int scene : {0,battleScene}) {
        std::uint8_t keys[256];
        for(auto& k:keys) k=0x81;
        removeMappedActions(keys,scene,0x7000);
        CHECK(keys[0x2d]==0x81 && keys[0x1e]==0x81 && keys[0x11]==0x81);
    }
    for (unsigned hat=1;hat<=15;++hat) {
        for (unsigned stick : {0,1,2,4,8,9}) {
            std::uint8_t keys[256];
            for(auto& k:keys) k=0x81;
            removeMappedDirections(keys,hat,stick);
            for(int i=0;i<4;++i) CHECK(keys[arrows[i]]==((hat & ~stick & (1<<i)) ? 1 : 129));
            CHECK(keys[0x2c]==0x81 && keys[0x2d]==0x81);
        }
    }
    {
        SonyNavigation raw;
        raw.read(field,0);
        raw.sample({},1);
        raw.sample({left,255},2);
        auto p=ready(field);
        raw.xinput(255,3);
        CHECK(!raw.mirror(field,4));
        CHECK(!p.filter(0,left,255,0,true,4,raw.mirror(field,4)));
        CHECK(raw.read(field,100)==C::None && p.read(field,100)==C::PreviousCategory);
        CHECK(p.read(field,110)==C::None);
        raw.reset();
        raw.read(field,500);
        raw.sample({},501);
        raw.sample({0,255},510);
        CHECK(raw.mirror(field,511));
        CHECK(p.filter(0,up,0,255,true,512,raw.mirror(field,512))==up);
        CHECK(p.filter(0,up|0x40,0,0,true,513,raw.mirror(field,513))==(up|0x40));
        CHECK(p.filter(0,up,0,0,false,514,raw.mirror(field,514))==up);
        raw.read(0,515);
        CHECK(!raw.mirror(field,516));
    }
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
    {
        ff8nav::WalkInput w;
        std::uint8_t keys[256]={};
        CHECK(w.drive(340,up,100)==1);
        w.apply(keys,340,110,true);
        CHECK(w.active() && !keys[0xc8]);
        w.apply(keys,340,120);
        CHECK(!keys[0xc8]);
        CHECK(w.drive(340,up,130)==1);
        keys[0xcb]=0x80;
        w.apply(keys,340,140,true);
        CHECK(!w.active() && keys[0xcb]==0x80 && !keys[0xc8]);
    }
    {
        using ff8nav::downhillControl;
        CHECK(downhillControl(328,125,0,0));
        CHECK(downhillControl(328,125,0x20,5));
        CHECK(!downhillControl(328,125,0x20,7));
        CHECK(!downhillControl(328,92,0,5));
        CHECK(!downhillControl(321,125,0,5));
        constexpr int slow=ff8nav::slowStep;
        for(int mask=0; mask<16; ++mask) {
            ff8nav::WalkInput w;
            bool valid=mask && (mask&3)!=3 && (mask&12)!=12;
            CHECK((w.drive(328,slow|mask,0)==1)==valid);
            std::uint8_t keys[256]={};
            w.apply(keys,328,45);
            for(int i=0;i<256;++i) {
                int bit=i==0x11?slow:i==0xc8?1:i==0xd0?2:i==0xcb?4:i==0xcd?8:0;
                CHECK(keys[i]==(valid && (bit&(slow|mask))?0x80:0));
            }
        }
        for(int fieldId : {321,322,-2}) {
            ff8nav::WalkInput w;
            CHECK(w.drive(fieldId,slow|down,0)==-2);
        }
        for(int stop=0;stop<5;++stop) {
            ff8nav::WalkInput w;
            CHECK(w.drive(328,slow|down,0)==1);
            std::uint8_t keys[256]={};
            if(stop==0) keys[0xcb]=0x80;
            if(stop==1) CHECK(w.drive(328,0,10)==1);
            w.apply(keys,stop==2?322:328,stop==3?180:20,stop==4);
            CHECK(!keys[0x11] && !keys[0xd0] && !w.walkingSlowly());
            if(stop==0) CHECK(keys[0xcb]==0x80 && w.drive(328,down,25)==0);
        }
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
        CHECK(w.drive(field,down,180)==1);
        CHECK(w.drive(field,0,190)==1);
        w.apply(keys,field,195);
        CHECK(w.active() && !keys[0xc8] && !keys[0xd0] && !keys[0xcb] && !keys[0xcd]);
        CHECK(w.drive(field,down,200)==1);
        CHECK(w.drive(field,0,205)==1);
        keys[0xcb]=0x80;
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
    {
        using namespace ff8nav;
        constexpr unsigned card=0x4000;
        for (int scene : {165,167,174}) {
            WalkInput w;
            std::uint8_t keys[256]={};
            CHECK(w.drive(scene,followCardRunner|right,100)==1 && w.chasing());
            CHECK(!buttonTakeover(card,w.chasing()) && buttonTakeover(card,false));
            for (unsigned other : {1u,4u,0x1000u,0x2000u,0x8000u}) CHECK(buttonTakeover(card|other,w.chasing()));
            keys[0x1e]=0x80;
            w.apply(keys,scene,115);
            CHECK(w.active() && keys[0xcd]==0x80 && keys[0x1e]==0x80);
            CHECK(w.drive(scene,followCardRunner,135)==1 && w.chasing());
            keys[0x1e]=keys[0xcd]=0;
            w.apply(keys,scene,150);
            CHECK(!keys[0x1e] && !keys[0xcd] && w.active());
            keys[0xc8]=0x80;
            w.apply(keys,scene,155);
            CHECK(!w.active() && !w.chasing());
        }
        WalkInput off;
        CHECK(off.drive(170,followCardRunner|down,0)==-2);
        SonyNavigation device;
        SonyInput sample{};
        sample.buttons=card;
        CHECK(!device.sample(sample,10,true));
        sample.buttons=0;
        CHECK(!device.sample(sample,20,true));
        sample.buttons=card;
        CHECK(!device.sample(sample,40,true));
        sample.moving=true;
        CHECK(device.sample(sample,60,true));
        sample.moving=false;
        CHECK(device.sample(sample,70,false));
    }
    std::printf("PASS %d controller and auto-walk checks including battle controls, takeover, expiry and clock wrap\n",assertions);
}
