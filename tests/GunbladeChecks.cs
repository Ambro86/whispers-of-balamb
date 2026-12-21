using System;
using System.Text.Json;
using Ff8.Accessibility.Menus;
using Ff8.Accessibility.Navigation;

internal static class GunbladeChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var saved = JsonSerializer.Deserialize<AudioPreferences>("{}");
        check(saved.GunbladeCue && !(saved with { GunbladeCue=false }).GunbladeCue,
            "Older audio files inherit the timing cue");
        var cue = new GunbladeCue();
        byte[] swing = new byte[0x5a];
        swing[0x42] = swing[0x54] = 1;
        swing[0] = 4;
        check(!cue.Sample(swing,0,true) && cue.Pending, "The swing starts without a premature tone");
        swing[0] = 6;
        swing[0x4e] = 2;
        check(cue.Sample(swing,1,true) && !cue.Sample(swing,1,true) && !cue.Pending,
            "One timing cue for the normal strike including repeated video frames");
        cue.Reset();
        check(!cue.Sample(swing,1,false),"Gunblade Auto suppresses the cue");
        cue.Reset();
        swing[0x42] = 5;
        check(!cue.Sample(swing,1,true),"Renzokuken stays on its own meter reader");
        swing[0x42] = 1;
        swing[0x4c] = 1;
        check(!cue.Sample(swing,1,true),"An early player input silences the normal cue");
        swing[0x4c] = 0;
        cue.Reset();
        swing[0x4e] = 25;
        check(!cue.Sample(swing,1,true),"No misleading late trigger on return to focus");
        check(GunbladeCue.Squall(0x1d9735c,0,0,11) && GunbladeCue.Squall(0x1d972c0,0,0,1) &&
            GunbladeCue.Squall(0x1d973f8,0,0,4) && !GunbladeCue.Squall(0x1d9735c,0,0,1) &&
            !GunbladeCue.Squall(0x1d9735c,3,3,11) && !GunbladeCue.Squall(0x1d97494,0,0,15) &&
            !GunbladeCue.Squall(0x1d9735d,0,0,7), "Only Squall in an active party slot owns the timing tone");
    }
}
