using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using Ff8.Accessibility.Menus;
using Ff8.Accessibility.Navigation;

internal static class ChaseChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var rows = new List<MenuText> {
            new(277,60,299,0x39d2,"Card"), new(243,60,258,0x3852,"ON"), new(315,60,337,0x39d2,"OFF")
        };
        check(PartyMenuDetails.LimitSetting(rows,60) == "OFF", "Duel-Auto ignores the covered Card row");
        rows[1] = rows[1] with { Palette = 0x39d2 };
        check(PartyMenuDetails.LimitSetting(rows,60) == null, "No choice from an ambiguous transition");
        rows[1] = rows[1] with { Palette = 0x3812 };
        rows[2] = rows[2] with { Palette = 0x3812 };
        check(PartyMenuDetails.LimitSetting(rows,60) == "unavailable", "Disabled Renzokuken Indicator");
        check(PartyMenuDetails.DuelInputs(new ushort[]{32,64,65535,0}) == "Cancel, Confirm", "End of Duel sequence");
        check(PartyMenuDetails.DuelInputs(new ushort[]{0x4100,0x4000,0x4000,0x4000,32}) ==
            "Down, Down, Down, Down, Cancel", "Five input slots including repeated directions and flags");
        check(PartyMenuDetails.DuelInputs(new ushort[]{0x0860}) == "Cancel + Confirm" &&
            PartyMenuDetails.DuelInputs(new ushort[]{0x0060}) == null, "Simultaneous inputs require paired icons");
        check(PartyMenuDetails.DuelInputs(new ushort[]{0}) == null, "Unknown Duel icon is silent");

        var data = new byte[40];
        foreach (int anchor in new[] {0,8,16}) BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(anchor),4096);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(28),1000);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(36),100);
        var frame = new FieldSnapshot {
            Id=321, StoryProgress=125, Player=new MeshLocation(new FieldPoint(0,0,18),0),
            Camera=new FieldCamera(data,160,112), Targets=new List<FieldTarget>(), FieldYaw=128
        };
        var chase = new DolletChase();
        check(DolletChase.MachineActor(321,12,54) && !DolletChase.MachineActor(321,12,61)
            && !DolletChase.MachineActor(342,12,54), "Chase actor identity requires field, model and script");
        var walk = new AutoWalk();
        var end = new FieldPoint(4252,-453,18);
        var town = new FieldTarget(400,"Central Square",CueKind.Exit,new MeshLocation(end,0),6){Destination=333};
        var back = new FieldTarget(401,"Mountain path",CueKind.Exit,frame.Player,6){Destination=322};
        check(DolletChase.BridgeDestination(321,86,125)==333 &&
            DolletChase.BridgeDestination(321,78,125)==null &&
            DolletChase.BridgeDestination(321,86,92)==null &&
            DolletChase.BridgeDestination(322,86,125)==null, "Only the active town line during evacuation");
        town.Script=86;
        frame.Targets.Add(town);
        check(StoryNavigation.Targets(frame).Single()==town, "Story can select the bridge crossing beyond the camera");
        frame.Targets.Clear();
        var first = chase.Update(frame,0);
        check(first.Speech.Contains("Run right") && first.Speech.Contains("You. center") && first.Beat == null,
            "Bridge position and route without announcing a hidden robot");
        frame.Machine = new FieldPoint(-4000,0,18);
        check(chase.Update(frame,50) == default, "No off-screen pursuit information");
        frame.Machine = new FieldPoint(-1000,0,18);
        var left = chase.Update(frame,100);
        check(left.Beat == ChaseBeat.Approach && left.Speech.Contains("Left") && left.Pan==12,
            "Machine to the left of the player");
        check(chase.Update(frame,150) is { Beat:null, Speech:null }, "Steady position does not flood speech or restart pulses");
        frame.MachineJump=true;
        frame.Machine = new FieldPoint(-870,0,92);
        var jump = chase.Update(frame,200);
        check(jump.Beat == ChaseBeat.Jump && jump.Speech == "Jumping right.", "Do not turn before first impact");
        frame.Machine=null;
        check(walk.BridgeRetreat(frame,town,chase.Turn,200)==null &&
            walk.Step(frame,town,new[]{end},4252,200)==8, "Keep heading to town throughout the first jump");
        check(chase.Update(frame,790)==default, "Arc leaving viewport is not a landing");
        frame.MachineJump=false;
        frame.BridgeImpact=1;
        var landing = chase.Update(frame,1530);
        check(landing.Urgent && landing.Beat == ChaseBeat.Land && landing.Speech.StartsWith("Run left"),
            "First impact cues the turn back across the bridge");
        frame.Player = new MeshLocation(new FieldPoint(1341,-453,18),0);
        check(walk.BridgeRetreat(frame,town,chase.Turn,1530)==4, "Reverse on the same update as the right impact");
        var other = new AutoWalk();
        check(other.BridgeRetreat(frame,back,chase.Turn,1530)==null, "No bridge reversal for a return trip");
        check(chase.Update(frame,1610) == default, "An impact is announced once");
        frame.BridgeImpact=0;
        frame.Machine = new FieldPoint(1120,0,18);
        chase.Update(frame,3300);
        frame.MachineJump=true;
        frame.Machine = new FieldPoint(980,0,95);
        frame.Player = new MeshLocation(new FieldPoint(-176,-453,18),0);
        check(walk.BridgeRetreat(frame,town,chase.Turn,3300)==4, "Keep going left until the second jump");
        var second = chase.Update(frame,3380);
        check(walk.BridgeRetreat(frame,town,chase.Turn,3380)==null &&
            walk.Step(frame,town,new[]{end},4428,3380)==8, "Resume toward town with fresh distance and stall budget");
        check(second.Beat == ChaseBeat.Jump && second.Speech.StartsWith("Run right"), "Turn on second jump");
        frame.Machine=null;
        frame.MachineJump=false;
        frame.BridgeImpact=-1;
        check(chase.Update(frame,4500).Speech.StartsWith("Landed left"), "Second impact is on the left");
        check(chase.Turn==BridgeTurn.Right, "The left impact does not reverse the walk again");
        chase.Reset();
        check(chase.Turn==BridgeTurn.None, "Losing control clears the bridge turn");
        foreach (int destination in new[]{330,331,333})
        {
            town.Destination=destination;
            var lost = new AutoWalk();
            check(lost.BridgeRetreat(frame,town,BridgeTurn.Left,0)==4 &&
                lost.BridgeRetreat(frame,town,BridgeTurn.Left,2000)==0, "Stop on a stalled retreat to " + destination);
        }
        frame.Player = new MeshLocation(new FieldPoint(-1570,-453,18),0);
        check(walk.BridgeRetreat(frame,town,BridgeTurn.Left,5000)==0, "Bound the retreat if no second arc is seen");
        check(chase.Update(frame,4600).Beat == null, "No stale impact after losing control");
        frame.StoryProgress=92;
        check(chase.Update(frame,4700)==default, "No evacuation cues on the outward journey");
        check(walk.BridgeRetreat(frame,town,BridgeTurn.Left,5200)==null, "No retreat on the outbound exam");
        frame.Id=328; frame.StoryProgress=125;
        var slope = new AutoWalk();
        var far = new FieldPoint(-1570,-1000,18);
        check(slope.Step(frame,back,new[]{far},547,5200)==18, "Walk downhill instead of running on the escape");
        check(slope.Step(frame,back,new[]{far},547,7400)==0, "A blocked step cannot press Cancel alone");
        check(new AutoWalk().Step(frame,town,new[]{far},547,5200)==2, "No walk modifier on another target");
        frame.StoryProgress=92;
        check(new AutoWalk().Step(frame,back,new[]{far},547,5200)==2, "No modifier on a normal visit");
        frame.StoryProgress=125;
        check(chase.Update(frame,4800).Speech.StartsWith("Walk down"), "Walking warning on the slope");
        frame.Id=326;
        frame.Targets.Add(new FieldTarget(400,"Mountain path",CueKind.Exit,frame.Player,6));
        frame.Targets.Add(new FieldTarget(300,"Communication Tower",CueKind.Exit,frame.Player,6){Destination=308});
        check(StoryNavigation.Targets(frame) is [{ Id:400 }], "Story points away from tower after fighting");
        frame.Id=322; frame.ScriptedJump=true; frame.MachineJump=true;
        frame.Machine=new FieldPoint(10,15,80);
        check(chase.Update(frame,5500).Beat==ChaseBeat.Jump && chase.Update(frame,5600) is { Beat:null, Speech:null },
            "Scripted jump can sound with no movement control or navigation");
        frame.MachineJump=false;
        check(chase.Update(frame,6000).Beat==ChaseBeat.Land, "Scripted landing follows movement state");
        static long Energy(int pan,int ear)
        {
            var tone=FieldCueAudio.MachineTone(pan,ChaseBeat.Approach);
            long total=0;
            for (int i=ear;i<tone.Length;i+=2) total+=(long)tone[i]*tone[i];
            return total;
        }
        var impact = FieldCueAudio.MachineTone(4,ChaseBeat.Land);
        check(impact.Length == 2*48*139 && impact.Skip(2*48*79).Any(x => x != 0) &&
            impact.All(x => Math.Abs((int)x)<16000), "The second landing note survives without clipping");
        check(Energy(4,1)>12*Energy(4,0) && Energy(12,0)>12*Energy(12,1) && Energy(0,0)==Energy(0,1),
            "Stereo chase direction follows the player");
        check(!FieldCueAudio.MachineTone(0,ChaseBeat.Land).SequenceEqual(FieldCueAudio.MachineTone(0,ChaseBeat.Jump))
            && !FieldCueAudio.MachineTone(0,ChaseBeat.Approach).SequenceEqual(FieldCueAudio.MachineTone(8,ChaseBeat.Approach)),
            "Distinct front, rear, takeoff and landing signals");
    }
}
