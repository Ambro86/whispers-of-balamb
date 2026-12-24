using System;
using System.Linq;
using Ff8.Accessibility.Navigation;
using Ff8.Accessibility.Menus;

internal static class StoryChecks
{
    internal static void Run(Action<bool, string> check)
    {
        FieldTarget Target(int id, string label, CueKind kind, int script = -1, int destination = -1, int x = 0) =>
            new(id, label, kind, new MeshLocation(new FieldPoint(x, 0, 100), 0), 6)
            { Script = script, Destination = destination };
        FieldSnapshot Scene(int id, int story, params FieldTarget[] targets) => new()
        {
            Id = id, StoryProgress = story, Targets = targets.ToList(),
            Player = new MeshLocation(new FieldPoint(0, 0, 100), 0)
        };
        FieldTarget Door(int id, int dest, int x = 0) => Target(id, "Exit", CueKind.Exit, destination: dest, x: x);
        var toRoom = Door(301,241);
        var common = Door(300,243);
        var partyDoor = Target(500,"Dormitory exit",CueKind.Exit,56);
        var friend = Target(101,"Selphie",CueKind.Person,30);
        var commonRoom = Scene(243,145,Door(300,242),friend,toRoom,partyDoor);
        check(!StoryNavigation.Targets(commonRoom).Any(),"Unknown outfit never guesses the party route");
        commonRoom.DormitoryCostume = 1;
        check(StoryNavigation.Targets(commonRoom).Single() == toRoom &&
            NavigationSpeech.Start(commonRoom,toRoom).Contains("SeeD uniform"),"Before the party go to Squall's room");
        var change = Target(400,"Bed",CueKind.Object);
        var partyBedroom = Scene(241,145,common,change);
        partyBedroom.DormitoryCostume = 1;
        check(StoryNavigation.Targets(partyBedroom).Single() == change &&
            NavigationSpeech.Arrival(partyBedroom,change).Contains("choose Get changed"),"Use the bed instead of looping back");
        partyBedroom.Targets.Remove(change);
        check(!StoryNavigation.Targets(partyBedroom).Any(),"Inactive bed and unrelated exit stay out of Story");
        partyBedroom.DormitoryCostume = 2;
        partyBedroom.Targets.Add(change);
        check(StoryNavigation.Targets(partyBedroom).Single() == common &&
            !NavigationSpeech.Arrival(partyBedroom,change).Contains("Get changed"),"Return to Selphie in the same story stage");
        partyBedroom.Id = 242;
        partyBedroom.DormitoryCostume = 1;
        check(StoryNavigation.Targets(partyBedroom).Single() == common,"Leave the other bedroom through the common room");
        commonRoom.DormitoryCostume = 2;
        check(StoryNavigation.Targets(commonRoom).Single() == friend,"Talk to the active Selphie in uniform");
        commonRoom.Targets.Remove(friend);
        check(StoryNavigation.Targets(commonRoom).Single() == partyDoor,"Only the active party exit substitutes for Selphie");
        var scout = Target(501, "Scout behind the cars", CueKind.Exit, 69);
        scout.StoryOnly = true;
        var captain = Target(102, "Seifer", CueKind.Person, 29);
        var dog = Target(105, "Dog", CueKind.Person, 48);
        var searching = Scene(330,81,captain,dog,scout);
        check(StoryNavigation.Targets(searching).Single() == scout &&
            !GameNavigation.Browse(searching, 1).Contains(scout) && !searching.CanPlayProximity(scout) &&
            StoryNavigation.Targets(Scene(330,81,captain,dog)).Count == 0,
            "Only an active scouting line can lead Story behind the cars");
        check(StoryNavigation.Targets(Scene(330,82,captain,dog,scout)).Single() == captain &&
            !NavigationSpeech.Arrival(searching, dog).Contains("Confirm"),
            "After scouting return to Seifer and avoid offering a conversation with the moving dog");
        check(StoryNavigation.Targets(Scene(330,83,captain,dog,scout)).Count == 0 &&
            ZoneAnnouncements.WaitHint(330,83) != null && ZoneAnnouncements.WaitHint(330,82) == null &&
            ZoneAnnouncements.WaitHint(332,84) == null, "Wait cue is confined to standby");
        var follow = Target(102, "Seifer", CueKind.Person, 42);
        var bridge = Target(400, "Bridge", CueKind.Exit);
        check(StoryNavigation.Targets(Scene(332,84,bridge,follow)).Single() == follow &&
            StoryNavigation.Targets(Scene(332,92,bridge,follow)).Single() == bridge &&
            StoryNavigation.Targets(Scene(321,92,Door(301,322))).Single().Destination == 322,
            "Second view of Central Square, bridge and mountain route follow the order to move out");
        check(ZoneAnnouncements.Departure(220,38) != null && ZoneAnnouncements.Departure(159,38) != null &&
            ZoneAnnouncements.Departure(220,36) == null && ZoneAnnouncements.Departure(159,33) == null,
            "SeeD departure uses the two scripted fields only at the exam stage");
        check(PartyMenuDetails.IsLearning(87,87,"GFHP+10%","GFHP+10%") &&
            !PartyMenuDetails.IsLearning(87,83,"GFHP+10%","SumMag+10%") &&
            !PartyMenuDetails.IsLearning(87,87,"GFHP+10%","SumMag+10%") &&
            !PartyMenuDetails.IsLearning(87,83,"GFHP+10%","GFHP+10%") &&
            !PartyMenuDetails.IsLearning(255,255,"",""), "Learn selection requires both matching ids and rendered labels");
        check(WorldArchive.Sector(274,0) == 274 && WorldArchive.Sector(274,8) == 827 &&
            WorldArchive.Sector(275,8) == 828 && WorldArchive.Sector(276,8) == 276 &&
            WorldArchive.Sector(572,1) == 823 && WorldArchive.Sector(246,32) == 832 &&
            WorldArchive.Sector(361,64) == 834, "World story flags select the active terrain including Garden");
        var teacher = Target(102, "Quistis", CueKind.Person, 89, x: 165);
        var lot = Target(500,"Parking lot",CueKind.Exit);
        check(StoryNavigation.Targets(Scene(175,36,lot,teacher)).Single()==lot,
            "After Cid's briefing, meet the squad at the parking lot");
        var town = Target(683,"Balamb",CueKind.Exit);
        var car = Scene(-2,40,town);
        car.ExamCar = true;
        car.OnFoot = false;
        check(StoryNavigation.Targets(car).Single()==town && StoryNavigation.Targets(Scene(-2,40)).Count==0,
            "Manual exam drive uses only the loaded Balamb entrance");
        var deck = Target(400,"Deck door",CueKind.Exit);
        check(StoryNavigation.Targets(Scene(260,60,deck)).Single()==deck &&
            StoryNavigation.Targets(Scene(260,60)).Count==0 && StoryNavigation.Targets(Scene(260,45,deck)).Count==0,
            "After the order to go outside, Story requires an active deck door");
        var stairs = Target(400,"Stairway",CueKind.Object);
        var street = Door(300,340);
        check(StoryNavigation.Targets(Scene(315,65,stairs,street)).Single()==street &&
            StoryNavigation.Targets(Scene(315,65,street)).Single()==street &&
            StoryNavigation.Targets(Scene(315,70,street)).Single()==street &&
            StoryNavigation.Targets(Scene(315,65,stairs)).Single()==stairs,
            "Continue past the stairs, keep the street at the save point and after battle, respect a closed exit");
        check(StoryNavigation.Targets(Scene(340,70,Door(300,315),Door(301,342))).Single().Destination==342 &&
            StoryNavigation.Targets(Scene(342,70,Door(300,340),Door(301,344))).Single().Destination==344 &&
            StoryNavigation.Targets(Scene(342,70,Door(300,340))).Count==0 &&
            StoryNavigation.Targets(Scene(344,75,Door(300,342),Door(301,330))).Single().Destination==330,
            "Story points up the Dollet streets before encounter triggers and never sends the party backwards");
        var student = Target(103, "Trepe Groupie 3", CueKind.Person, 118);
        var desk = Target(504, "Study panel", CueKind.Object, 209);
        var hall = Door(300, 139);
        var room = Scene(232, 14, student, desk, hall, teacher);
        check(FieldCast.Find(232, 89, 10) == "Quistis" && FieldCast.Find(232, 89, 5) == null &&
            FieldCast.Find(232, 83, 10) == null && FieldCast.Find(231, 89, 10) == null,
            "Names use field, actor script and local model together");
        check(FieldCast.Find(232, 132, 14) == "Trepe Groupie 2" && FieldCast.Find(232, 118, 13) == student.Label &&
            FieldCast.Find(232, 147, 15) == "Classmate", "Classroom roles are stable with a different actor order");
        check(FieldCast.Find(251, 76, 9) == "Headmaster Cid" && FieldCast.Find(139, 46, 9) == "Mr. Aki" &&
            FieldCast.Find(137, 76, 10) == "Student by the elevator", "Garden roles preserve introductions");
        check(GameNavigation.Browse(room, 4).Single() == teacher, "Only Quistis is required before her classroom conversation");
        check(GameNavigation.Browse(room, 2).SequenceEqual(new[] {student, teacher}) &&
            GameNavigation.Browse(room, 0).Count == 4 && GameNavigation.Browse(room, 3).Single() == desk &&
            GameNavigation.Browse(room, 1).Single() == hall, "Story preserves previous groups and distance order");
        room.StoryProgress = 16;
        check(StoryNavigation.Targets(room).Single() == hall, "Classroom changes to the hallway without reloading");
        room.StoryProgress = -1;
        check(StoryNavigation.Targets(room).Count == 0, "Unreadable story state cannot reuse the last goal");
        check(StoryNavigation.Targets(Scene(232, 14, hall, desk, student)).Count == 0, "No invented story target");
        var aisle = Target(500, "Aisle to the front of the classroom", CueKind.Exit, 155);
        aisle.StoryOnly = true;
        room = Scene(232, 14, desk, aisle);
        check(StoryNavigation.Targets(room).Single() == aisle &&
            GameNavigation.Browse(room, 0).Single() == desk, "Use only the forward classroom aisle from Squall's desk");
        var corridor = Scene(139, 17, Door(300, 143), Door(301, 137));
        check(StoryNavigation.Targets(corridor).Single().Destination == 137 &&
            GameNavigation.Browse(corridor, 1).Count == 2, "Scrolling does not merge side exits into Story");
        var hidden = Target(106, "Quistis", CueKind.Person, 89);
        hidden.StoryOnly = true;
        room = Scene(232, 14, hidden);
        check(StoryNavigation.Targets(room).Single() == hidden && GameNavigation.Browse(room, 2).Count == 0 &&
            StoryNavigation.Targets(Scene(232, 16, hidden)).Count == 0, "An announced conversation cannot leak into People or a later phase");
        var along = Target(500, StoryNavigation.SceneCrossing(139, 112, 17), CueKind.Exit, 112);
        along.StoryOnly = true;
        var lift = Door(302, 137);
        room = Scene(139, 17, Door(301, 232), Door(300, 143), lift, along);
        check(StoryNavigation.Targets(room).SequenceEqual(new[] {along,lift}), "Active scene comes before only the forward exit");
        check(GameNavigation.Browse(room, 0).Count == 3 && GameNavigation.Browse(room, 1).Count == 3,
            "Scene crossings do not duplicate ordinary exits");
        check(StoryNavigation.Targets(Scene(139, 135, along)).Count == 0, "Old hallway scene disappears after the exam");
        var up = Target(501, "Elevator", CueKind.Exit, 89);
        check(StoryNavigation.Targets(Scene(137, 17, student, up)).Single() == up,
            "Scripted elevator is eligible without the optional card conversation");
        var near = Door(300, 163, 100);
        var far = Door(301, 163, 200);
        room = Scene(165, 17, far, Door(302, 172), near);
        check(StoryNavigation.Targets(room).Single() == near && StoryNavigation.Targets(room, far.Id).Single() == far,
            "Adjoining gate lines collapse and the selected crossing stays stable");
        var facultyA = Target(109, "Garden faculty member", CueKind.Person, 46, x: 25);
        var facultyB = Target(110, "Garden faculty member", CueKind.Person, 54, x: -30);
        room = Scene(129, 20, facultyA, facultyB, Door(300, 131), Door(301, 136));
        var data = new byte[40];
        data[1] = data[9] = data[17] = 16;
        data[36] = 100;
        room.Camera = new FieldCamera(data, 160, 112);
        check(room.SpokenLabel(facultyA).Contains("rightmost") && room.SpokenLabel(facultyB).Contains("leftmost"),
            "Identical roles are distinguished by projected screen location");
        check(StoryNavigation.Targets(room).SequenceEqual(new[]{facultyA,facultyB}), "Both visible examiners are current before the test");
        room.StoryProgress = 21;
        check(StoryNavigation.Targets(room).Single().Destination == 131, "Leave the examiners for the cavern once the test starts");
        room.StoryProgress = 30;
        check(StoryNavigation.Targets(room).Single().Destination == 136, "Leave the cavern after Ifrit");
        room = Scene(133, 23, Door(300, 134), Door(301, 132));
        check(StoryNavigation.Targets(room).Single().Destination == 134, "Forward path across an intermediate room");
        room.StoryProgress = 30;
        check(StoryNavigation.Targets(room).Single().Destination == 132, "Return path reverses on the same map");
        var onward = Door(300, 132, 1100);
        var returning = Door(301, 129, -1100);
        var remote = Target(111, "Person", CueKind.Person, x: 900);
        var draw = Target(200, "Draw point", CueKind.Object, x: 600);
        var cavern = Scene(131, 22, onward, returning, remote, draw);
        cavern.Camera = new FieldCamera(data, 160, 112);
        check(!cavern.CanPlayProximity(onward) && !cavern.CanPlayProximity(remote) &&
            !cavern.CanPlayProximity(draw) && GameNavigation.Browse(cavern, 0).Count == 4 &&
            GameNavigation.Browse(cavern, 1).Count == 2 && GameNavigation.Browse(cavern, 2).Single() == remote &&
            GameNavigation.Browse(cavern, 3).Single() == draw && GameNavigation.Browse(cavern, 4).Single() == onward,
            "Fire Cavern first room keeps both exits and quiet offscreen targets");
        cavern.Camera = new FieldCamera(data, -950, 112);
        check(cavern.CanPlayProximity(onward) && !cavern.CanPlayProximity(returning) &&
            StoryNavigation.Targets(cavern, 300).Single() == onward, "Scrolling changes cues without losing the selected path");
        cavern.Targets.Remove(onward);
        check(StoryNavigation.Targets(cavern, 300).Count == 0, "A deactivated exit cannot be kept alive by selection");
        cavern.StoryProgress = 30;
        check(StoryNavigation.Targets(cavern).Single() == returning && FieldReader.GardenLine(136, 53).Item1 == "World map",
            "Return route leads outside after the exam");
        check(!MenuSpeech.DirectoryInteractive(0x30) && !MenuSpeech.DirectoryInteractive(0x20) &&
            MenuSpeech.DirectoryInteractive(0x10) && MenuSpeech.DirectoryInteractive(0), "Directory tour never reads a dormant selection");
        MenuFocus? Tab(uint state, int x, byte index, string help) => PartyMenuDetails.JunctionCommand(
            new MenuOwner(0x4a22c0, 1, 0x4da9b0, state), new MenuCursor(x, 13), help, "Quistis", index);
        check(Tab(3, 50, 0, "Junctioning") is { Text: "Junction", Context: "Quistis. Use Left or Right to choose, then Confirm to open" } &&
            Tab(3, 105, 1, "Removes all junctioned items")?.Text == "Remove junctions" &&
            Tab(3, 171, 3, "Sets ability")?.Text == "Ability" &&
            Tab(3, 135, 2, "Junctions magic automatically")?.Text == "Auto junction", "Four Junction commands and active character");
        check(Tab(0x26, 141, 0, "Junction GF")?.Text == "GF" && Tab(0x26, 167, 1, "Junction Magic")?.Text == "Magic" &&
            Tab(0xf, 116, 0, "Remove all junctioned magic")?.Text == "Remove magic junctions" &&
            Tab(0xf, 149, 1, "Remove all junctioned GF & magic")?.Text == "Remove all junctions" &&
            Tab(3, 50, 0, "Sets ability") == null && Tab(0x26, 141, 0, "Junction Magic") == null,
            "Active submenu hand must match its current help");
        check(PartyMenuDetails.JunctionGuardian(new() { new(212, 63, 269, 1, "Shiva"), new(328, 63, 341, 1, "11"),
            new(278, 63, 315, 1, "Attack"),
            new(338, 76, 341, 1, "2"), new(209, 128, 245, 1, "Squall") },
            new MenuFocus(default, 212, 63, "Shiva, 11")) == "Shiva, level 11, junctioned to Squall",
            "GF levels are identified from the selected row");
        var garden = Target(700, "Balamb Garden", CueKind.Exit);
        var cave = Target(701, "Fire Cavern", CueKind.Exit);
        room = Scene(-2, 17, garden, cave);
        garden.InWorldCamera = true;
        check(GameNavigation.Browse(room, 4).Single() == cave && !room.CanPlayProximity(cave),
            "Story can select the off-camera Fire Cavern without an ambient cue");
        check(GameNavigation.Browse(room, 0).SequenceEqual(new[] { garden, cave }) &&
            GameNavigation.Browse(room, 1).SequenceEqual(new[] { garden, cave }) && room.CanPlayProximity(garden),
            "All targets and Exits include both sides of the party");
        garden.InWorldCamera = false;
        cave.InWorldCamera = true;
        check(!room.CanPlayProximity(garden) && room.CanPlayProximity(cave) &&
            GameNavigation.Browse(room, 4).Single() == cave && GameNavigation.Browse(room, 1).Count == 2,
            "Turning changes ambient eligibility without losing a world destination");
        room.Targets.Remove(cave);
        check(GameNavigation.Browse(room, 4).Count == 0 && GameNavigation.Browse(room, 1).Single() == garden,
            "A missing world entrance cannot be reconstructed from its story name");
        room.Targets.Add(cave);
        room.StoryProgress = 30;
        check(StoryNavigation.Targets(room).Single() == garden, "World goal changes after the test");
        room.StoryProgress = 33;
        check(StoryNavigation.Targets(room).Single() == garden, "Leaving Garden before changing still points back to Garden");
        room.StoryProgress = 30;
        room.Targets.Clear();
        room.ContinuedBeacon = garden;
        check(StoryNavigation.Targets(room).Count == 0 && StoryNavigation.Targets(room, 700).Single() == garden &&
            StoryNavigation.Targets(room, 701).Count == 0, "A continued world beacon is private to its selection");
        foreach (int from in new[] {159,160,161,162,163})
        {
            int to = from == 163 ? 165 : from + 1;
            var inward = Door(300, to, 6500);
            var back = Door(301, from == 159 ? 220 : from - 1, 30);
            check(GameNavigation.Browse(Scene(from, 33, back, inward), 4).Single() == inward &&
                StoryNavigation.Targets(Scene(from, 33, back)).Count == 0,
                "After Quistis, walk through Garden entrance " + from + " without a shortcut through the parking lot");
        }
        var dorm = Target(400, "Dormitory entrance", CueKind.Exit);
        var leaveDorm = Target(400, "Dormitory exit", CueKind.Exit);
        var northHall = Target(500, "North hallway", CueKind.Exit, 89);
        var dormHall = Target(503, "Dormitory corridor", CueKind.Exit, 124);
        check(StoryNavigation.Targets(Scene(165, 33, Door(300, 163), Door(304,170))).Single().Destination == 170 &&
            StoryNavigation.Targets(Scene(170, 33, Door(300,174), Door(301,165))).Single().Destination == 174 &&
            StoryNavigation.Targets(Scene(174, 33, Door(300,168), dormHall)).Single() == dormHall &&
            StoryNavigation.Targets(Scene(228, 33, Door(300,174), dorm)).Single() == dorm &&
            StoryNavigation.Targets(Scene(237, 33, Door(300,238), Door(301,240), leaveDorm)).Single().Destination == 240,
            "Walk through Garden Hall to the scripted dorm entrance and Squall's room");
        check(StoryNavigation.Targets(Scene(237,34, Door(301,240), leaveDorm)).Single() == leaveDorm &&
            StoryNavigation.Targets(Scene(228,34, dorm, northHall, Door(300,174,400))).Single() == northHall &&
            StoryNavigation.Targets(Scene(228,34, dorm)).Count == 0,
            "After changing into uniform, follow only the active return route to the lobby");
        var zones = new ZoneCues();
        FieldPoint origin = new(0,0,0);
        check(!zones.Arrive(-1,159,0) && zones.TryApproach(100,origin) && !zones.TryApproach(101,origin) &&
            zones.Arrive(159,160,165) && !zones.Arrive(160,160,200),
            "Doorway and arrival are independent, with no echo on resume or first load");
        zones.SetLanding(origin);
        check(!zones.TryApproach(210,new FieldPoint(20,0,0)) && zones.TryApproach(550,new FieldPoint(1550,0,0)) &&
            zones.Arrive(160,159,1100) && zones.Arrive(159,-2,1200) && zones.Arrive(-2,159,1500),
            "Suppress overlapping return segments while allowing other exits and quick area changes");
        var behind = Door(301, 159, 120);
        check(cavern.CanPlayProximity(behind) && !cavern.CanPlayProximity(returning) && !cavern.CanPlayProximity(along),
            "A nearby off-camera doorway can sound, with distant and Story-only cues excluded");
        var pressed = new System.Collections.Generic.HashSet<int>();
        var keyboard = new NavigationKeys(pressed.Contains);
        long time = 100;
        bool Tap(int key, NavigationAction expected)
        {
            keyboard.Sample(159,time++);
            pressed.Add(key);
            keyboard.Sample(159,time+=5);
            keyboard.Sample(159,time+=5);
            pressed.Clear();
            keyboard.Sample(159,time+=5);
            return keyboard.Take(out var value) && value == expected && !keyboard.Take(out _);
        }
        check(Tap(0x24,NavigationAction.PreviousCategory) && Tap(0x23,NavigationAction.NextCategory) &&
            Tap(0x21,NavigationAction.PreviousTarget) && Tap(0x22,NavigationAction.NextTarget),
            "Retain taps shorter than one field poll without repeating held commands");
        check(Tap(0x67,NavigationAction.PreviousCategory) && Tap(0x61,NavigationAction.NextCategory) &&
            Tap(0x69,NavigationAction.PreviousTarget) && Tap(0x63,NavigationAction.NextTarget),
            "Num Lock keypad navigation follows Home, End, Page Up and Page Down");
        pressed.Add(0x24);
        keyboard.Sample(159,time+=5);
        keyboard.Sample(160,time+=5);
        keyboard.Reset();
        keyboard.Sample(160,time+=5);
        check(!keyboard.Take(out _), "Drop keyboard edges and held keys on a room or focus change");
        pressed.Clear();
        pressed.Add(0x10);
        check(Tap(0x2e, NavigationAction.AutoWalk) && Tap(0x2e, NavigationAction.Toggle),
            "Preserve Shift Delete and Delete while retaining keyboard taps");
        pressed.Add(0x11);
        pressed.Add(0x21);
        keyboard.Sample(159,time+=5);
        pressed.Remove(0x11);
        keyboard.Sample(159,time+=5);
        check(!keyboard.Take(out _), "Modifier shortcuts stay out of navigation even when released first");
        check(StoryNavigation.Targets(Scene(240, 33, Target(400, "Bed", CueKind.Object))).Count == 1 &&
            StoryNavigation.Targets(Scene(240, 34, Door(300, 237))).Count == 1, "Change clothes and return to the lobby");
        check(StoryNavigation.Targets(Scene(805, 434, Target(425, "Central platform", CueKind.Object))).Count == 1 &&
            StoryNavigation.Targets(Scene(825, 3002, Target(500, "Hatch controls", CueKind.Object, 27))).Count == 1 &&
            StoryNavigation.Targets(Scene(597, 4000, Target(500, "Beach", CueKind.Exit, 37))).Count == 1,
            "Prison, Ragnarok and beach actions are phase specific");
        check(StoryNavigation.Targets(Scene(825, 3003, Target(500, "Hatch controls", CueKind.Object, 27))).Count == 0,
            "Past hatch interaction is removed");
    }
}
