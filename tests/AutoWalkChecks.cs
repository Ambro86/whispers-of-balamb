using System;
using System.Linq;
using Ff8.Accessibility.Navigation;

internal static class AutoWalkChecks
{
    internal static void Run(Action<bool,string> check)
    {
        var masks = new[]{1,9,8,10,2,6,4,5};
        check(Enumerable.Range(-8,24).All(i => AutoWalk.Direction(i * 45) == masks[i & 7]),
            "Eight directions with positive and negative yaw");
        var zero = new FieldPoint(0,0,0);
        var scene = new FieldSnapshot { Id = 838, Player = new MeshLocation(zero,0) };
        var north = new FieldPoint(0,-500,0);
        var corner = new FieldPoint(500,0,0);
        var item = new FieldTarget(35, "Object", CueKind.Object, new MeshLocation(north,0),30);
        var walk = new AutoWalk();
        var street = new FieldTarget(301,"Uphill street",CueKind.Exit,new MeshLocation(north,0),6){Destination=342};
        var town = new FieldSnapshot { Id=340, StoryProgress=70, Player=new MeshLocation(new FieldPoint(-158,150,0),0) };
        var climb = new AutoWalk();
        climb.Step(town,street,new[]{north},650,100);
        check(climb.ApproachingStreetPause && climb.CanWait(200) &&
            climb.Step(town,street,new[]{north},650,2550)!=0, "Wait at the uphill event line and resume when control returns");
        town.StoryProgress=125;
        climb.Step(town,street,new[]{north},650,2600);
        check(!climb.ApproachingStreetPause, "Do not resume during the Dollet evacuation");
        town.StoryProgress=70;
        climb.Step(town,item,new[]{north},650,2700);
        check(!climb.ApproachingStreetPause, "Walking toward a different target never arms the uphill exception");
        check(walk.Step(scene,item,new[]{corner,north},1207,0)==4,"Follow the detour before the destination");
        check(walk.Step(scene,item,new[]{zero,north},500,1500)==1,"Advance beyond a reached waypoint");
        check(walk.Step(scene,item,new[]{north},500,3510)==0,"Stop on a stalled route");
        var exit = new FieldTarget(545,"Cargo bay",CueKind.Exit,new MeshLocation(zero,0),6,
            gateA:new FieldPoint(-450,-507,0),gateB:new FieldPoint(138,-507,0));
        walk = new AutoWalk();
        check(walk.Step(scene,exit,new[]{zero},0,0)==1,"Continue beyond an on-screen approach to the exit line");
        scene.Player = new MeshLocation(new FieldPoint(0,-502,0),0);
        check(walk.Step(scene,exit,new[]{zero},502,500)==1,"Maintain crossing direction after passing the waypoint");
        check(walk.Step(scene,exit,new[]{zero},502,2200)==0,"Bound a failed crossing");

        // The engine can still report the preceding triangle for a fraction
        // of a unit after a step across a seam at Balamb pier.
        var seam = new byte[48];
        Buffer.BlockCopy(new short[]{0,150,0,0, 0,-150,0,0, -210,100,0,0,
            0,150,0,0, 210,-140,0,0, 0,-150,0,0},0,seam,0,seam.Length);
        var pier = new Walkmesh(seam,new byte[]{1,0,255,255,255,255,0,0,255,255,255,255});
        var edge = new MeshLocation(new FieldPoint(0.736,72,0),0);
        var forward = new MeshLocation(new FieldPoint(22,90,0),1);
        check(pier.Contains(edge) && pier.Traversable(edge,forward,new byte[1]) &&
            pier.FindRoute(edge,forward,new byte[1]).Count == 1,
            "Do not turn back to an edge just crossed at the pier");
        check(!pier.Traversable(edge,forward,new byte[]{2}) &&
            !pier.Traversable(new MeshLocation(new FieldPoint(2,72,0),0),forward,new byte[1]),
            "Seam rounding cannot cross a locked edge or excuse a stale floor");

        // Side hangar: the waypoint clears the card player but a cardinal
        // D-pad step would catch his shoulder and stall indefinitely.
        var vertices = new byte[24];
        Buffer.BlockCopy(new short[]{-2000,-100,36,0, 2000,-100,36,0, 0,4000,36,0},0,vertices,0,24);
        scene.Mesh = new Walkmesh(vertices,new byte[6]);
        scene.Locks = new byte[1];
        scene.Reachable = scene.Mesh.Connected(0,scene.Locks);
        scene.Obstacles = new() { new FieldObstacle(103,new FieldPoint(93,398,36),48) };
        scene.Player = new MeshLocation(new FieldPoint(39,317,36),0);
        scene.FieldYaw = 128;
        var stalled = new FieldSnapshot { Id=243, StoryProgress=145, Mesh=scene.Mesh, Player=scene.Player,
            FieldYaw=128, Locks=scene.Locks, Reachable=scene.Reachable, Obstacles=new(), Targets=new() };
        var forwardLeg = new[]{new FieldPoint(39,1700,36)};
        var retry = new AutoWalk();
        check(retry.Step(stalled,item,forwardLeg,1383,0)==1 &&
            retry.Step(stalled,item,forwardLeg,1383,500)==9 &&
            retry.Step(stalled,item,forwardLeg,1383,1000)==5 &&
            retry.Step(stalled,item,forwardLeg,1383,2010)==0,
            "Stationary dormitory walks try verified diagonals without extending the stop deadline");
        stalled.Obstacles.Add(new FieldObstacle(133,new FieldPoint(145,365,36),48));
        retry = new AutoWalk();
        retry.Step(stalled,item,forwardLeg,1383,0);
        check(retry.Step(stalled,item,forwardLeg,1383,500)==1,
            "A retry may not walk into a second actor");
        var save = new FieldPoint(-367,2160,36);
        check(new AutoWalk().Step(scene,item,new[]{save},1887,0)==5,"Steer diagonally to clear Spade");
        scene.Player = new MeshLocation(new FieldPoint(17,308,36),0);
        check(new AutoWalk().Step(scene,item,new[]{save},1891,0)==5,"Keep clearance after the first diagonal step");
        scene.Obstacles.Clear();
        check(new AutoWalk().Step(scene,item,new[]{save},1887,0)==1,"Keep the direct direction if the floor is clear");
        walk = new AutoWalk();
        check(walk.CanWait(100) && walk.CanWait(3099) && !walk.CanWait(3100),
            "Temporary obstruction cannot keep a walk alive indefinitely");
        walk = new AutoWalk();
        walk.Step(scene,item,new[]{save},1887,0);
        check(walk.CanWait(700) && walk.Step(scene,item,new[]{save},1887,3300)==1 && walk.CanWait(4200),
            "A cleared path resumes the same walk without counting the pause as a stall");
        var to = new MeshLocation(new FieldPoint(17,1260,36),0);
        scene.Obstacles.Add(new FieldObstacle(101,new FieldPoint(17,420,36),48));
        scene.Obstacles.Add(new FieldObstacle(102,new FieldPoint(17,1150,36),48));
        var route = scene.Mesh.Detour(scene.Player,to,new(){to.Position},scene.Locks,scene.Reachable,scene.Obstacles,35);
        var p = scene.Player.Position;
        check(route != null && route.Count >= 3 && route.Last().Distance(to.Position)<1 &&
            route.All(pt => {bool clear = scene.Obstacles.All(body=>!body.Blocks(p,pt)); p=pt; return clear;}),
            "Two separate turns clear both people before rejoining the route");
        scene.Obstacles.Add(new FieldObstacle(108,to.Position,48));
        check(scene.Mesh.Detour(scene.Player,to,new(){to.Position},scene.Locks,scene.Reachable,scene.Obstacles,35)==null,
            "A solid body on the goal is not a legal shortcut");
        check(NavigationSpeech.Steer(70)=="Steer right." && NavigationSpeech.Steer(-20)=="Steer left." &&
            NavigationSpeech.Steer(-7)=="Straight ahead.", "Steering follows the exam car heading with a straight-ahead tolerance");
        check(!NavigationSpeech.ReadyToDrive(false,zero,zero) && NavigationSpeech.ReadyToDrive(true,zero,zero) &&
            NavigationSpeech.ReadyToDrive(false,zero,corner),
            "Wait for the driving tutorial to close or for actual travel before announcing Balamb");
        var people = new byte[3 * 612];
        var angles = new byte[258];
        for (int i = 0; i <= 128; i++)
            angles[i * 2] = (byte)Math.Round(Math.Asin(i / 128.0) * 128 / Math.PI);
        int Owner() => FieldReader.ConfirmOwner(people, 3, 0, angles);
        void SetActor(int slot, int x, int y, int z = 0, int radius = 128)
        {
            int o = slot * 612;
            BitConverter.GetBytes(x * 4096).CopyTo(people, o + 0x190);
            BitConverter.GetBytes(y * 4096).CopyTo(people, o + 0x194);
            BitConverter.GetBytes(z * 4096).CopyTo(people, o + 0x198);
            BitConverter.GetBytes((ushort)radius).CopyTo(people, o + 0x1F8);
        }

        people[0x1F6] = 48;
        SetActor(0, -1648, -3847, 481);
        SetActor(1, -1695, -3948, 481);
        people[0x241] = 224;
        check(Owner() == 1, "Garden draw point accepts Confirm well outside the sparkle stopping distance");
        people[0x241] = 96;
        check(Owner() == -1, "Do not announce an interaction behind Squall");
        SetActor(0, 0, 0);
        SetActor(1, 0, -176);
        people[0x241] = 0;
        check(Owner() == -1, "Talk distance is exclusive at the native boundary");
        SetActor(1, 0, -175, 256);
        check(Owner() == -1, "Interactions on another floor are excluded");
        SetActor(1, 0, -175, 255);
        people[0x241] = 255;
        check(Owner() == 1, "One step inside range, including angle wrap");
        people[0x241] = 64;
        check(Owner() == -1, "An actor exactly to the side cannot receive Confirm");
        people[0x241] = 0;
        SetActor(1, 10, -65);
        SetActor(2, 0, -127, radius: 80);
        people[2 * 612 + 0x160] = 10;
        check(Owner() == 2, "An active counter trigger wins over a closer off-axis actor");
        people[2 * 612 + 0x24B] = 1;
        check(Owner() == 1, "Talk-disabled triggers cannot own Confirm");
        people[2 * 612 + 0x24B] = 0;
        SetActor(1, 0, -160);
        check(Owner() == 1, "The first actor wins a facing tie");
        people[612 + 0x218] = people[612 + 0x219] = 255;
        check(Owner() == 2, "Actors without a model are ignored");
        SetActor(2, 0, 0);
        check(Owner() == -1 && FieldReader.ConfirmOwner(people, 4, 0, angles) == -1 &&
            FieldReader.ConfirmOwner(people, 3, 4, angles) == -1,
            "A coincident actor or missing actor data cannot trigger a prompt");
        var counter = new byte[12 * 612];
        void Counter(int i, byte script, bool trigger)
        {
            counter[i * 612 + 0x178] = script;
            counter[i * 612 + 0x218] = (byte)(trigger ? 13 : 12);
            counter[i * 612 + 0x160] = (byte)(trigger ? 10 : 2);
        }
        Counter(5, 123, false);
        Counter(6, 129, true);
        Counter(7, 133, true);
        Counter(8, 139, false);
        counter[7 * 612 + 0x24B] = 1;
        check(FieldReader.CounterActors(counter, 12, false) == (5, 6) &&
            FieldReader.CounterActors(counter, 12, true).Trigger == -1,
            "Early cafeteria finds the right counter and respects the closed left counter");
        Array.Clear(counter);
        Counter(1, 123, false);
        Counter(2, 129, true);
        Counter(3, 133, true);
        Counter(4, 139, false);
        check(FieldReader.CounterActors(counter, 5, false) == (1, 2) &&
            FieldReader.CounterActors(counter, 5, true) == (4, 3),
            "The smaller cafeteria cast retains both pairs");
        counter[4 * 612 + 0x160] = 8;
        check(FieldReader.CounterActors(counter, 5, true).Worker == -1,
            "A hidden worker cannot generate a new counter target");
        var draw = new FieldTarget(200, "Draw point", CueKind.Object, to, 48);
        var student = new FieldTarget(105, "Student", CueKind.Person, to, 144);
        check(!NavigationSpeech.Arrival(scene, draw).Contains("Confirm") &&
            !NavigationSpeech.Arrival(scene, student).Contains("Confirm"),
            "A short route alone cannot assert an interaction");
        draw.CanConfirm = student.CanConfirm = true;
        check(NavigationSpeech.Arrival(scene, draw) == "Reached Draw point. Press Confirm." &&
            !NavigationSpeech.Arrival(scene, exit).Contains("Confirm") &&
            !NavigationSpeech.Arrival(scene, new FieldTarget(109, "Save point", CueKind.Object, to, 72)).Contains("Confirm"),
            "Prompt on a usable draw point and preserve automatic exits and save points");
        check(NavigationSpeech.Start(scene,exit).Contains("after the crossing") &&
            NavigationSpeech.Arrival(scene,student).Contains("Confirm to talk"),
            "Auto-walk explains crossings and manual conversation");
    }
}
