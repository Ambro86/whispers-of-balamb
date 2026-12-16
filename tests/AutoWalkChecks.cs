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
        var save = new FieldPoint(-367,2160,36);
        check(new AutoWalk().Step(scene,item,new[]{save},1887,0)==5,"Steer diagonally to clear Spade");
        scene.Player = new MeshLocation(new FieldPoint(17,308,36),0);
        check(new AutoWalk().Step(scene,item,new[]{save},1891,0)==5,"Keep clearance after the first diagonal step");
        scene.Obstacles.Clear();
        check(new AutoWalk().Step(scene,item,new[]{save},1887,0)==1,"Keep the direct direction if the floor is clear");
    }
}
