using System;
using System.Collections.Generic;
using System.Linq;
using Ff8.Accessibility.Menus;
using Ff8.Launcher.Accessibility;

internal static class TrainChecks
{
    private sealed class Output : ISpeechOutput
    {
        public readonly List<(string Text,bool Interrupt)> Lines = new();
        public bool Speak(string text, bool interrupt)
        {
            Lines.Add((text,interrupt));
            return true;
        }
    }

    internal static void Run(Action<bool,string> check)
    {
        var variables = new uint[] {3,1,2,4}.SelectMany(BitConverter.GetBytes).ToArray();
        string Read(string tokens) => TrainKeypad.Decode(Convert.FromHexString(tokens),variables);
        const string digits = "3, 1, 2, 4.";
        check(Read("062202200430200431200432200433062700")==digits &&
            Read("020622042004210422042307")==digits, "Read each of four visible substitutions in order");
        check(Read("04300431004302043300")==null && Read("043004310432043300")==digits &&
            Read("0430043104320432043300")==null && Read("0430043104320433")==null &&
            Read("04300431043201043300")==null, "Reject incomplete, reordered and cross-page codes");
        variables[8]=5;
        check(Read("043004310432043300")==null,"Do not announce an invalid keypad number");

        var input = new TrainInput(italian: true);
        var spoken = new Output();
        var mapped = new TrainKeypad(new LauncherSpeech(spoken, null), null, input);
        var visible = new TrainWindows(digits, false, false, null, null, null);
        check(input.Sequence(digits) == digits, "Unknown device preserves digits");
        input.SetDevice(true);
        mapped.Update(902, visible, 0);
        input.Observe(true, false);
        mapped.Update(902, visible, 200);
        mapped.Update(902, visible with { Enter = true }, 400);
        mapped.Update(902, visible with { Enter = true }, 450);
        check(spoken.Lines.SequenceEqual(new[] { ("ics, bi, a, ipsilon.", true), ("Via. bi, ci, ics, vi.", false) }),
            "Resolve the current device at entry without replaying the visible code");
        input.Observe(false, false);
        check(input.Sequence(digits) == "bi, ci, ics, vi.", "Idle pad keeps keyboard");
        input.Bind(new[] { "select 0 90", "select 1 257", "cancel 0 -1" }, true);
        check(input.Sequence(digits) == "bi, ci, Z, vi.", "Primary keyboard binding");
        input.Observe(false, true);
        input.Bind(new[] { "card 3", "menu 4" }, false);
        check(input.Sequence(digits) == "ipsilon, bi, a, ics." && input.Diagram().StartsWith("Controller"),
            "Configured Xbox buttons and legend");
        var other = new TrainInput();
        other.SetDevice(true);
        check(other.Sequence(digits) == "X, B, A, Y.", "Use button labels outside Italian");

        var sink=new Output();
        var cues=new List<bool>();
        var keys=new TrainKeypad(new LauncherSpeech(sink,null),cues.Add);
        var code=new TrainWindows(digits,false,false,null,null,null);
        var entry=new TrainWindows(null,true,false,null,null,null);
        var warning=code with { Blue="Zell" };
        keys.Update(902,code,0);
        keys.Update(902,warning,448);
        keys.Update(902,warning,490);
        keys.Warn(false,null,520);
        keys.Update(902,default,2100);
        keys.Update(902,entry with { Red="Selphie" },2204);
        keys.Update(902,entry,2331);
        check(sink.Lines.SequenceEqual(new[]{(digits,true),("Zell",false),("Enter. "+digits,false),("Selphie",false)}) &&
            cues.SequenceEqual(new[]{false,true}), "A warning after 448 ms cannot interrupt the code or its single entry repeat");
        keys.Update(902,entry with { Enter=false,Result=true },2500);
        keys.Update(902,entry,2700);
        check(!keys.ReadingCode && sink.Lines.Count==4,"A result invalidates the previous code");
        keys.Update(902,code,2800);
        keys.Update(902,entry,3800);
        check(sink.Lines.Count==6,"Identical successive codes still speak");
        keys.Update(903,entry,3900);
        check(!keys.ReadingCode && sink.Lines.Count==6,"Discard digits at a car change");
        keys.Update(903,code,4200);
        keys.Update(903,entry,9300);
        check(!keys.ReadingCode && sink.Lines.Count==7,"Discard an expired code after an interrupted round");
        keys.Update(896,code,9600);
        keys.Update(896,entry,10200);
        keys.Reset();
        keys.Update(896,entry,10300);
        check(sink.Lines.Count==9 && sink.Lines.Last()==("Enter. "+digits,false),
            "Rehearse the entry repeat and clear it on reset");
        keys.Update(903,code,12000);
        keys.Update(903,entry,14200);
        keys.Update(903,entry,20000);
        check(keys.ReadingCode && sink.Lines.Count==11,"A held entry panel does not restart the prompt");
        keys.Update(903,default,20050);
        check(!keys.ReadingCode,"Clear an expired entry panel after it closes");
    }
}
