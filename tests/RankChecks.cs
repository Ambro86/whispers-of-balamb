using System;
using System.Collections.Generic;
using Ff8.Accessibility.Menus;

internal static class RankChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var owner = new MenuOwner(0x4a22c0,0x1d76c40,0x4c0cf0,3);
        var rows = new List<MenuText>{ new(329,183,329,0x39d2,":"), new(281,205,337,0x39d2,"5000") };
        string Rank(short points, byte valid=1, byte party=0) => MenuSpeech.PanelRank(owner,rows,valid,party,points);
        check(Rank(450)==null && Rank(3099)==null && Rank(3100)=="A", "Only A can replace a numeric row with an icon");
        rows.Add(new(329,194,345,0x39d2,"4"));
        check(Rank(450)=="4" && Rank(500)==null && Rank(3100)==null && Rank(450,0)==null &&
            Rank(450,1,1)==null, "Ignore stale or hidden SeeD ranks");
        check(MenuSpeech.PanelRank(owner with { State=10 },rows,1,0,450)=="4" &&
            MenuSpeech.PanelRank(owner with { Update=0x4ce080 },rows,1,0,450)==null,
            "Keep rank on main character selection, never the detailed stats page");
        check(MenuSpeech.PanelRank(owner with { State=1 },rows,1,0,450)==null &&
            MenuSpeech.PanelRank(owner with { State=2 },rows,1,0,450)==null &&
            MenuSpeech.PanelRank(owner with { State=0x13 },rows,1,0,450)==null,
            "Opening frames and the cannot-select dialog never announce a stale rank");
        rows.RemoveAt(0);
        check(Rank(450)==null,"An incomplete panel cannot announce rank");
        var row = new MenuFocus(owner,277,12,"Junction") { SeeDRank="4" };
        var stats = row with { Y=48, Text="Status" };
        check(MenuSpeech.AnnounceRank(row,null) && !MenuSpeech.AnnounceRank(row with { Y=24 },row) &&
            MenuSpeech.AnnounceRank(stats,row) && !MenuSpeech.AnnounceRank(stats,stats) &&
            MenuSpeech.AnnounceRank(stats with { SeeDRank="A" },stats) &&
            !MenuSpeech.AnnounceRank(stats with { SeeDRank=null },stats),
            "Rank follows panel appearance, Status focus and visible changes without repeating per row");
    }
}
