using System;
using System.Buffers.Binary;
using Ff8.Accessibility.Menus;
using Ff8.Accessibility.Navigation;
using A = Ff8.Accessibility.Navigation.NavigationAction;
using P = Ff8.Accessibility.Menus.BattlePartySpeech;

internal static class BattlePartyChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var rows = new byte[P.Stride * 3];
        int Resolve(int slot, A a) => P.Resolve(rows, slot, a);
        check(Resolve(0,A.PreviousMember) == -1 && Resolve(2,A.Status) == -1, "Empty battle roster has no selection");
        void Add(int n)
        {
            int p = n * P.Stride;
            BinaryPrimitives.WriteUInt32LittleEndian(rows.AsSpan(p), 0x1cf0000u + (uint)n * 64);
            rows[p+0x48]=(byte)n;
            rows[p+0x49]=1;
            rows[p+0x50]=1;
        }
        Add(1);
        check(Resolve(-1,A.Health) == 1 && Resolve(1,A.NextMember) == 1 && Resolve(1,A.PreviousMember) == 1,
            "Solo party starts on its only visible member");
        Add(0);Add(2);
        check(Resolve(-1,A.Health)==0 && Resolve(0,A.PreviousMember)==2 && Resolve(2,A.NextMember)==0 &&
            Resolve(1,A.Status)==1, "Battle party wraps and keeps selection between queries");
        rows[P.Stride+0x50]=0;
        check(Resolve(0,A.NextMember)==2 && Resolve(2,A.PreviousMember)==0 && Resolve(1,A.Health)==0,
            "A hidden battle row is skipped, even with a name pointer");
        rows[P.Stride+0x50]=1;rows[P.Stride+0x49]=0;
        check(Resolve(0,A.NextMember)==2, "An empty slot with stale name and HP is skipped");
        rows[P.Stride+0x49]=1;rows[P.Stride+0x48]=0;
        check(Resolve(0,A.NextMember)==2, "Party slot with the wrong owner is skipped");
        rows[P.Stride+0x48]=1;
        string Label(int bit) => bit switch { 0=>"KO",1=>"Poison",17=>"Haste",22=>"Shell",40=>"Vit 0", _=>null };
        string Say(A action) => P.Describe(action,"Quistis",rows.AsSpan(P.Stride,P.Stride),Label);
        var row = rows.AsSpan(P.Stride,P.Stride);
        check(Say(A.PreviousMember)=="Quistis selected.", "Selection only identifies the requested member");
        check(Say(A.Status)=="Quistis. No active status effects.", "An empty effect list is spoken explicitly");
        BinaryPrimitives.WriteUInt32LittleEndian(row.Slice(12), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(row.Slice(16), 0x40);
        check(Say(A.Status)=="Quistis. KO, Shell." && Resolve(0,A.NextMember)==1, "KO and Shell stay available on the same member");
        BinaryPrimitives.WriteUInt32LittleEndian(row.Slice(12), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(row.Slice(16), 0x1000042);
        check(Say(A.Status)=="Quistis. Poison, Haste, Shell, Vit 0.", "Status labels from both native masks follow panel order");
        BinaryPrimitives.WriteUInt32LittleEndian(row.Slice(16), 0x8000);
        check(Say(A.Status)=="Quistis. Poison. Additional status unavailable.", "Non-status kernel rows never become effects");
        BinaryPrimitives.WriteUInt32LittleEndian(row.Slice(12), 0);
        BinaryPrimitives.WriteUInt32LittleEndian(row.Slice(16), 4);
        check(Say(A.Status)=="Quistis. Status unavailable.", "Unreadable effect label does not announce no effects");
        Convert.FromHexString("636764666b6b6b60").CopyTo(row.Slice(32));
        check(!P.Rolling(row) && Say(A.Health)=="Quistis. HP 0 of 3746.", "Zero HP is a valid reading");
        Convert.FromHexString("6b656564").CopyTo(row.Slice(36));
        check(P.Rolling(row), "Damage countdown defers the HP reading");
        BinaryPrimitives.WriteUInt16LittleEndian(row.Slice(30),554);
        check(!P.Rolling(row) && Say(A.Health)=="Quistis. HP 554 of 3746.", "Settled HUD digits supply current and maximum HP");
        row[0x3c]=0x40;row[0x3e]=1;
        check(!P.Rolling(row) && Say(A.Health)=="Quistis. HP hidden while summoning.", "Summon HP is not attributed to the party member");
        row[0x3c]=0;row[0x3e]=0;
        row[37]=0xff;
        check(Say(A.Health)=="Quistis. HP unavailable.", "Invalid digit sprites do not produce a guessed number");
    }
}
