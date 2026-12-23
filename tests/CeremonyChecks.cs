using System;
using System.Collections.Generic;
using System.Linq;
using Ff8.Accessibility.Navigation;

internal static class CeremonyChecks
{
    internal static void Run(Action<bool, string> check)
    {
        FieldPoint At(int x, int y = 0) => new(x, y, 0);
        FieldTarget Door(int id, string name, int script = -1, int dest = -1) =>
            new(id, name, CueKind.Exit, new MeshLocation(At((id % 10) * 100), 0), 6)
                { Script = script, Destination = dest };
        FieldSnapshot Room(int field, int stage, params FieldTarget[] list) => new()
        {
            Id = field, StoryProgress = stage, Targets = list.ToList(), Player = new(At(0), 0)
        };
        FieldTarget Next(int field, int stage, params FieldTarget[] list) =>
            StoryNavigation.Targets(Room(field, stage, list)).Single();
        var gateScene = Door(500, "Continue through the gate", 89);
        gateScene.StoryOnly = true;
        var entrance = Door(300, "Garden entrance", dest:160);
        check(Next(159,135,gateScene,entrance)==gateScene &&
            Next(159,135,Door(400,"World map"),entrance)==entrance &&
            Next(160,135,Door(300,"Front gate",dest:159),Door(301,"Walkway to reception",dest:161)).Destination==161 &&
            Next(161,135,Door(301,"Reception approach",dest:162)).Destination==162 &&
            Next(162,135,Door(301,"Reception",dest:163)).Destination==163 &&
            Next(163,135,Door(500,"Garden Hall",87)).Script==87, "After the gate scene take the open walking route through reception");
        var south = Door(400, "Garden Hall", 101);
        var hall = Door(501, "Garden Hall", 109);
        var west = Door(502, "Garden Hall", 118);
        var east = Door(304, "Library corridor", dest:170);
        var lift = Door(305, "Elevator", dest:172);
        var seifer = new FieldTarget(107, "Seifer", CueKind.Person, new(At(70), 0), 104);
        var back = Door(400, "Garden Hall", 147);
        var center = Door(503,"Garden Hall",155);
        center.StoryOnly = true;
        var directory = Room(165,135,center,east,lift);
        directory.Player = new(At(-347,-10895),0);
        check(StoryNavigation.Targets(directory).Single()==center, "The briefing intercepts the approach from reception");
        directory.Player = new(At(712,-7122),0);
        check(StoryNavigation.Targets(directory).Single()==east &&
            Next(175,135,south,hall,west)==hall &&
            !StoryNavigation.Targets(Room(175,135,south,west)).Any(), "Use Garden Hall 2 to leave toward Seifer without looping");
        check(Next(175,135,hall)==hall && Next(165,135,east,lift)==east &&
            Next(170,135,seifer,back)==seifer, "Return from Dollet through Garden Hall to Seifer");
        check(Next(170,140,back,seifer)==back && Next(165,140,lift,east)==lift &&
            Next(165,142,east,lift)==lift && Next(172,142,Door(400,"Elevator doors",91),back).Script==91,
            "After Seifer, follow the intercom route back to the elevator");
        var upstairs = Door(400,"Second-floor hallway",97);
        var leave = Door(500,"Elevator",89);
        check(Next(137,142,leave,upstairs)==upstairs && Next(137,145,leave,upstairs)==upstairs &&
            Next(137,142,leave,Door(501,"Classroom hallway",97)).Script==97 &&
            Next(137,17,leave,upstairs)==leave, "Hallway for both ceremony crossings, elevator on the opening visit");
        check(!StoryNavigation.Targets(Room(137,142,leave)).Any() &&
            !StoryNavigation.Targets(Room(141,142,seifer)).Any() &&
            ZoneAnnouncements.WaitHint(141,142)?.Contains("exam results")==true &&
            ZoneAnnouncements.WaitHint(141,145)==null, "Wait for the roll call only in the active results scene");
        var cid = new FieldTarget(109,"Headmaster Cid",CueKind.Person,new(At(30),0),140){ Script=76 };
        var returnDoor = Door(500,"Second-floor hallway",103);
        var ceremony = Room(251,145,cid,returnDoor,Door(300,"Elevator hallway",dest:249));
        check(StoryNavigation.Targets(ceremony).SequenceEqual(new[]{cid,returnDoor}),
            "Cid is optional and the dismissal line goes to the hallway");
        ceremony.CidGiftReceived = true;
        check(StoryNavigation.Targets(ceremony).Single()==returnDoor && ceremony.Targets.Contains(cid),
            "After the presentation, Cid remains under People without looping Story");
        var one = Door(300,"Town square",dest:102);
        var two = Door(301,"Town square",dest:102);
        var three = Door(502,"Town square",88);
        var gate = Room(106,135,three,two,one,Door(400,"World map"));
        check(gate.SpokenLabel(one)=="Town square, 1" && gate.SpokenLabel(two)=="Town square, 2" &&
            gate.SpokenLabel(three)=="Town square, 3" && gate.SpokenLabel(gate.Targets.Last())=="World map",
            "Number matching destinations consistently across script and map exits");
        gate.Targets.Reverse();
        gate.Player=new(At(250),0);
        check(NavigationSpeech.Start(gate,two).StartsWith("Auto-walk to Town square, 2.") &&
            gate.SpokenLabel(one)=="Town square, 1" && one.Label=="Town square",
            "Changing position or list order cannot rename the selected crossing");
        check(FieldReader.ExitName(106,102)=="Town square" && FieldReader.ExitName(114,116)=="Zell's room" &&
            FieldReader.ExitName(114,118)=="Back room" && FieldReader.ExitName(154,156)=="Cafeteria tables" &&
            FieldReader.ExitName(156,154)=="Cafeteria entrance" && FieldReader.GardenLine(154,213).Item1=="Cafeteria exit" &&
            FieldReader.ExitName(330,321)=="Mountain bridge" && FieldReader.ExitName(330,344)=="Downhill street",
            "Balamb, cafeteria and Dollet use known destinations");
        FieldTarget Boy(int x, int y = 0) => new(106,"Running boy",CueKind.Person,new(At(x,y),0),150)
            { Script=97, ActorModel=18 };
        var boy=Boy(500);
        var garden=Room(165,17,boy);
        var follow=new ActorFollow(garden,boy);
        check(follow.Matches(garden,Boy(620)) && !follow.Matches(Room(174,17),boy) &&
            !follow.Matches(garden,seifer), "Follow the selected person across frames only in this room");
        var replaced=Boy(610);
        replaced.Script++;
        garden.Targets[0]=replaced;
        check(!follow.Matches(garden,replaced) && !follow.CanPause(garden,50),
            "A reused actor slot ends pursuit immediately");
        garden.Targets.Clear();
        check(follow.CanPause(garden,100) && !follow.CanPause(garden,600),
            "Missing ordinary targets get only a short grace interval");
        follow.Resume();
        garden.HiddenRunner=boy.Id;
        check(follow.CanPause(garden,1000) && follow.CanPause(garden,62000) &&
            !follow.CanPause(garden,131001) && !GameNavigation.Browse(garden,2).Any(),
            "Pause between running laps without exposing a hidden person or waiting forever");
        garden.HiddenRunner=-1;
        garden.Targets.Add(boy);
        follow.Resume();
        check(!follow.Paused && !NavigationSpeech.Arrival(garden,boy).Contains("Card now"),
            "No card hint outside interaction range");
        boy.CanConfirm=true;
        check(NavigationSpeech.Arrival(garden,boy).StartsWith("Card now.") && NavigationSpeech.Start(garden,boy).Contains("card button") &&
            ActorFollow.CardRunner(167,60,11) && ActorFollow.CardRunner(174,63,11) &&
            !ActorFollow.CardRunner(142,81,14), "Offer the manual challenge only on a matching runner");
        var walk=new AutoWalk();
        var vertices=new byte[24];
        Buffer.BlockCopy(new short[]{-2000,-2000,0,0, 2000,-2000,0,0, 0,2000,0,0},0,vertices,0,24);
        garden.Mesh=new Walkmesh(vertices,new byte[]{255,255,255,255,255,255});
        garden.Locks=new byte[1]; garden.Reachable=new HashSet<int>{0}; garden.Obstacles=new();
        walk.Intercept(garden,boy,0);
        var moving=Boy(500,75);
        var lead=walk.Intercept(garden,moving,75);
        check(lead.Position.Y>75 && moving.Location.Position.Y==75 && walk.Pursuing,
            "Lead the walk on open floor while the beacon keeps the live position");
        garden.Targets.Add(new FieldTarget(340,"Gate",CueKind.Exit,new(At(500,300),0),6));
        check(walk.Intercept(garden,Boy(500,150),150).Position.Y==150,
            "Never predict a position at a doorway");
        walk.ResumePursuit();
        check(!walk.Pursuing && walk.Intercept(garden,Boy(-500),300).Position.X==-500,
            "A returning runner cannot reuse a velocity from the previous lap");
        walk.Step(garden,boy,new[]{At(500)},500,0);
        garden.Player=new(At(120),0);
        check(walk.Step(garden,Boy(700),new[]{At(700)},580,2200)!=0 &&
            walk.Step(garden,Boy(820),new[]{At(820)},700,4300)==0,
            "A moving player can chase a widening gap, but a stuck player times out");
    }
}
