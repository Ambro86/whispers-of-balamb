using System;
using System.Collections.Generic;
using Ff8.Accessibility.Menus;

internal static class SelectionChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var details = new PartyMenuDetails(null, null);
        var party = new MenuOwner(0x4a22c0, 0, 0x4c0cf0, 0xa);
        var solo = new List<MenuText> { new(277,24,330,0,"Oggetti"), new(40,70,80,0,"Squall"),
            new(132,72,148,0,"19"), new(182,72,245,0,"1001/1001") };
        check(details.Read(party, solo, new() { new(38,42) })?.Text.StartsWith("Empty party slot 1") == true &&
            details.Read(party, solo, new() { new(38,94) })?.Text.StartsWith("Empty party slot 3") == true &&
            details.Read(party, solo, new() { new(38,68) })?.Text.StartsWith("Squall") == true &&
            details.Read(party, new(), new() { new(38,42) }) == null, "Italian solo party and incomplete frame");
        var empty = details.Read(party, solo, new() { new(38,42) }).Value;
        check(MenuSpeech.FocusMessage(empty, null).EndsWith("Empty party slot 1. Use Up or Down to select a character"),
            "Announce the empty slot before the navigation hint");
        check(details.Read(party with { State=0x13 }, new() { new(99,102,220,0,"Non selezionabile") },
            new())?.Text == "Non selezionabile", "Italian empty party slot notice");
        foreach (var (state,index,x,help,label) in new (uint,byte,int,string,string)[] {
            (3,0,50,"Junction!","Junction"), (3,1,105,"Elimina Junction","Remove junctions"),
            (3,2,153,"Junction automatico magie","Auto junction"), (3,3,189,"Configura Abilità","Ability"),
            (0x26,0,141,"Junction G.F.","GF"), (0x26,1,175,"Junction magie","Magic"),
            (0xf,0,134,"Eliminazione Junction magie","Remove magic junctions"), (0xf,1,176,"Eliminazione Junction G.F. e magie","Remove all junctions"),
            (0xb,0,122,"Junction magie priorità FRZ","Attack"), (0xb,1,158,"Junction magie priorità MAG","Magic"),
            (0xb,2,195,"Junction magie priorità HP","Defense") })
        {
            var tabOwner = party with { Update=0x4da9b0, State=state };
            var tab = PartyMenuDetails.JunctionCommand(tabOwner, new(x,13), help, "Squall", index);
            check(tab?.Text == label && (x != 50 || tab?.Context.Contains("Squall") == true),
                "Italian Junction tab " + help);
        }

        var top = party with { Update=0x4da9b0, State=3 };
        check(PartyMenuDetails.JunctionSelectionOffset(3) == 0x4e &&
            PartyMenuDetails.JunctionSelectionOffset(0x26) == 0x4a &&
            PartyMenuDetails.JunctionSelectionOffset(0xf) == 0x4b &&
            PartyMenuDetails.JunctionSelectionOffset(0xb) == 0x4c &&
            PartyMenuDetails.JunctionSelectionOffset(0x29) == 0, "Junction tab selection bytes");
        check(PartyMenuDetails.JunctionCommand(top, new(50,13), "Junctioning", "Squall", 2) == null &&
            PartyMenuDetails.JunctionCommand(top, new(153,13), "", "Squall", 2) == null &&
            PartyMenuDetails.JunctionCommand(top, new(153,13), "Auto", "Squall", 4) == null,
            "Reject stale, incomplete and out-of-range Junction selections");

        var owner = new MenuOwner(0x4a22c0, 0, 0x4f02f0, 0xd);
        var rows = new List<MenuText>
        {
            new(40,38,185,0,"Ice magic damage/one enemy"),
            new(212,67,262,0,"Blizzard"), new(294,67,302,0,"7")
        };
        var cursor = new List<MenuCursor> { new(199,67) };
        var spell = details.Read(owner, rows, cursor).Value;
        var prior = new MenuFocus(owner,50,13,"Use magic");
        string Say(MenuFocus focus) => MenuSpeech.FocusMessage(focus, prior with { Owner = focus.Owner });
        check(Say(spell) == "Blizzard, 7. Ice magic damage/one enemy" &&
            MenuSpeech.FocusMessage(spell,null) == "Magic. Blizzard, 7. Ice magic damage/one enemy",
            "Magic names the selection and quantity before the rendered help");
        var same = spell with { Text = "Blizzara, 9" };
        check(MenuSpeech.FocusMessage(same,spell) == "Blizzara, 9. Ice magic damage/one enemy" &&
            Say(spell with { Text="Sleep, 16.", Context="Cause Sleep" }) == "Sleep, 16. Cause Sleep",
            "Each new spell keeps its description and one sentence break");
        var junction = owner with { Update=0x4da9b0, State=0x3b };
        check(Say(new MenuFocus(junction,90,63,"Blizzard, 7. Strength, 18","Ice magic damage/one enemy")) ==
            "Blizzard, 7. Strength, 18. Ice magic damage/one enemy",
            "Retain Junction stat previews before the spell description");
        check(Say(new MenuFocus(junction with { State=0x2c },136,103,"Yes","Changes current HP. OK?")) ==
            "Changes current HP. OK? Yes" &&
            Say(new MenuFocus(default,0,0,"No","Continue?")) == "Continue? No",
            "Dialog questions stay before their answers");
        var ability = details.Read(owner with { Update=0x4e77a0 },rows,cursor).Value;
        check(Say(ability) == "Blizzard, 7. Ice magic damage/one enemy" &&
            Say(ability with {Text="Guard",Context=null})=="Guard",
            "Ability rows follow the same order and omit missing help");
        var gf = new MenuFocus(junction with { State=0x29 },212,63,"Quezacotl, level 14",
            "Choose GF to junction. Use Left and Right to change Guardian Force pages.") { SelectionHelp=true };
        check(MenuSpeech.FocusMessage(gf with { Text="Shiva, level 32" }, gf) == "Shiva, level 32",
            "The GF paging hint is shared across selections");
        var menu = new MenuFocus(owner,0,0,"Second","Page 1.");
        check(MenuSpeech.FocusMessage(menu,menu with { Text="First" })=="Second",
            "Unchanged page headings stay quiet between selections");

        const int stride=36, cells=0x198, center=cells+0x28+8;
        byte[] frame = new byte[512];
        void Deal()
        {
            Array.Clear(frame);
            for (int i=0; i<10; i++)
            {
                int at=i*stride;
                frame[at]=(byte)(i%5);
                frame[at+4]=1;
                frame[at+8]=frame[at+12]=(byte)(i/5);
                frame[at+14]=(byte)(i%5);
            }
        }
        void Place(int slot, int row, int col, byte ownerSide)
        {
            int at=slot*stride, cell=cells+40*row+8*col;
            frame[at+8]=ownerSide;
            frame[at+12]=2; frame[at+13]=(byte)col; frame[at+14]=(byte)row;
            frame[cell]=2; frame[cell+2]=frame[at]; frame[cell+3]=(byte)slot; frame[cell+4]=ownerSide;
        }
        int lookups=0;
        string Label(byte id, string control)
        {
            lookups++;
            return "CardName" + id + (control==null ? "" : ". "+control) + ". Top 1";
        }
        MenuFocus? Read(int zone,int col,int row,uint rules=1) =>
            TripleTriadSpeech.DescribeMatch(default,zone,col,row,rules,frame,Label);
        Deal();
        check(Read(2,0,0)?.Text=="Your hand. Card 1. CardName0. Top 1" &&
            Read(1,0,0)?.Text=="Opponent's hand. Card 1. CardName0. Top 1",
            "Identical cards in opposite hands keep distinct labels");
        frame[0]=255;
        lookups=0;
        var hidden=Read(1,0,0,0).Value;
        check(lookups==5 && hidden.Text=="Opponent's hand. Card 1. face down" &&
            hidden.Context.Contains("Face-down cards, 5") && !hidden.Context.Contains("CardName"),
            "Closed hands never resolve a hidden card name or rank");
        frame[23]=8;
        check(Read(1,0,0)?.Text.EndsWith("face down")==true,
            "Open still respects the visible face of a turning card");
        Deal();
        Place(5,1,1,0);
        Place(0,0,1,1);
        var turn=Read(2,0,1).Value;
        check(turn.Context.Contains("Cards on the board.") &&
            turn.Context.Contains("Row 2, middle. CardName0. You played it. Your opponent controls it.") &&
            turn.Context.Contains("Row 1, middle. CardName0. Your opponent played it. You control it.") &&
            turn.Context.Contains("Score 5 to 5"), "Captures in both directions follow the object and current color");
        check(Read(3,1,1)?.Text=="Row 2, middle. CardName0. You played it. Your opponent controls it. Top 1" &&
            Read(1,0,0,0)==null, "The board cursor and turn summary agree and ignore a vacated slot");
        frame[center+6]=255;
        check(Read(3,1,1,0x81)?.Text.EndsWith("Elemental modifier minus one")==true &&
            !Read(3,1,1).Value.Text.Contains("modifier"), "Only show modifiers under Elemental");
        frame[center+4]=1;
        check(Read(3,1,1)==null,"Skip a partially flipped card");
        frame[5*stride+8]=1;
        frame[5*stride+1]=3;
        check(Read(3,1,1)==null,"Wait for the flip to finish even after the color changes");
        frame[5*stride+1]=0;
        check(Read(3,1,1)?.Text=="Row 2, middle. CardName0. You control it. Top 1",
            "A recaptured card uses the current owner");
        frame[center+3]=0;
        check(Read(3,1,1)==null,"Reject the wrong object even if its card ID matches");
        Deal();
        frame[5*stride+8]=0;
        check(Read(2,0,0)==null,"Ignore inconsistent hand colors");
        Deal();
        frame[center]=2;
        check(Read(3,1,1)==null,"A pending placement is never described as an empty square");
    }
}
