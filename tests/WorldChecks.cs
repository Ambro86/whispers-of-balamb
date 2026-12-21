using System;
using System.IO;
using System.Linq;
using System.Text;
using Ff8.Accessibility.Navigation;

internal static class WorldChecks
{
    internal static void Run(Action<bool,string> check)
    {
        string root = Directory.CreateTempSubdirectory("Whispers-terrain-").FullName;
        string file = Path.Combine(root, "main.zzz");
        try
        {
            check(WorldArchive.Open(root, null) == null, "Unavailable archive falls back to resident terrain");
            // A synthetic U-shaped footpath with a gap in the middle and an
            // island beyond it. No installed files are needed for these tests.
            const int mesh = 1024, size = 835 * WorldArchive.SectorSize;
            using (var writer = new BinaryWriter(File.Create(file)))
            {
                void Entry(string name, long offset, int bytes)
                {
                    writer.Write(name.Length);
                    writer.Write(Encoding.ASCII.GetBytes(name));
                    writer.Write(offset);
                    writer.Write(bytes);
                }
                const string name = @"c:\field\world\dat\wmx.obj";
                writer.Write(3);
                Entry(@"data\world.fi", 512, 12);
                Entry(@"data\world.fl", 524, name.Length);
                Entry(@"data\world.fs", mesh, size);
                writer.BaseStream.Position = 512;
                writer.Write(size);
                writer.Write(0L);
                writer.Write(Encoding.ASCII.GetBytes(name));
                writer.BaseStream.SetLength(mesh + size);
                foreach (int sector in new[] { 400, 401 })
                {
                    long start = mesh + sector * WorldArchive.SectorSize;
                    foreach (int block in sector == 400 ? new[] { 0,2,4,5,6 } : new[] { 0 })
                    {
                        writer.BaseStream.Position = start + 4 + block * 4;
                        writer.Write(68);
                    }
                    writer.BaseStream.Position = start + 68;
                    writer.Write(new byte[] { 2,4,0,0 });
                    foreach (int i in new[] { 0,1 })
                    {
                        var face = new byte[16];
                        face[0] = 0;
                        face[1] = (byte)(1 + i);
                        face[2] = (byte)(2 + i);
                        face[14] = 8;
                        face[15] = 128;
                        writer.Write(face);
                    }
                    foreach (var (x,y) in new[] { (0,0), (2048,0), (2048,-2048), (0,-2048) })
                    {
                        writer.Write((short)x);
                        writer.Write((short)0);
                        writer.Write((short)y);
                        writer.Write((short)0);
                    }
                }
            }
            var archive = WorldArchive.Open(root, null);
            var foot = new WorldTerrain(null, new(), 128, archive, 0);
            var startPoint = new FieldPoint(1000, 1000, 0);
            var gate = new FieldPoint(5100, 1000, 0);
            check(!foot.IsResident(gate) && foot.TryGround(gate, out _, out bool warp) && warp &&
                !foot.Traversable(startPoint,gate), "Unloaded gate is real but a straight walk across the gap is unsafe");
            var path = foot.FindRoute(startPoint,gate);
            bool clear = path is { Count: > 1 };
            if (clear)
            {
                var at = startPoint;
                foreach (var next in path)
                {
                    clear &= foot.Traversable(at, next);
                    at = next;
                }
                clear &= at == gate;
            }
            check(clear && foot.FindRoute(gate,startPoint) != null, "Off-screen route detours in both directions");
            var island = new FieldPoint(9200, 1000, 0);
            check(foot.TryGround(island,out _,out _) && foot.FindRoute(startPoint,island) == null,
                "Disconnected entrance is excluded");
            check(!new WorldTerrain(null,new(),32,archive,0).TryGround(gate,out _,out _),
                "A car cannot take the pedestrian route");
            check(GameNavigation.NextGroup(0,true,true)==4 &&
                GameNavigation.NextGroup(4,true,true)==GameNavigation.RegionGroup &&
                GameNavigation.NextGroup(3,false,true)==GameNavigation.RegionGroup &&
                GameNavigation.NextGroup(3,false,false)==4 && GameNavigation.NextGroup(4,true,false)==3,
                "Regions is world-only and preserves the Story shortcut");
            var areas = new byte[768];
            areas[400] = 1;
            areas[401] = 2;
            check(foot.ForRegions().Regions(startPoint,areas, _ => "Coast").Count()==0,
                "Entrances never become region destinations");
            using (var update = new BinaryWriter(File.OpenWrite(file)))
            {
                foreach (int sector in new[]{400,401})
                for(int i=0;i<2;++i)
                {
                    update.BaseStream.Position=mesh+sector*WorldArchive.SectorSize+72+16*i+13;
                    update.Write(new byte[]{(byte)(i==0?6:4),128,128});
                }
            }
            // Give only the connecting block an automatic transfer. Other
            // blocks share their face data, so first copy it to a new offset.
            using (var world = File.Open(file, FileMode.Open, FileAccess.ReadWrite))
            {
                int sector = mesh+400*WorldArchive.SectorSize;
                world.Position = sector + 68;
                var bridge = new byte[68];
                world.ReadExactly(bridge);
                bridge[4+14] = bridge[4+16+14] = 8;
                world.Position = sector + 160;
                world.Write(bridge);
                world.Position = sector + 4 + 5*4;
                world.Write(BitConverter.GetBytes(160));
            }
            var land = WorldArchive.Open(root,null);
            var terrain = new WorldTerrain(null,new(),128,land,0);
            var pairs = terrain.ForRegions().Regions(new FieldPoint(1280,512,0),areas, id => id==1 ? "Coast" : "Island").ToList();
            check(pairs.Count==2 && pairs[0].Label=="Plains, Coast" && pairs[1].Label=="Forest, Coast" &&
                pairs[0].Id!=pairs[1].Id, "Merge repeated terrain by named area, nearest first, with no route across water");
            var plan = terrain.ForRegions();
            var point = new FieldPoint(1280,512,0);
            check(plan.Regions(point, areas, _ => "Coast", pairs[0].Id, 1).First().Id == pairs[1].Id &&
                plan.Regions(point, areas, _ => "Coast", pairs[0].Id, -1).First().Id == pairs[1].Id &&
                plan.Regions(point, areas, _ => "Coast", pairs[1].Id, 0).Single().Id == pairs[1].Id &&
                !plan.Regions(point, areas, _ => "Coast", 12345, 0).Any(),
                "Cycle pairs in either direction and never replace a missing beacon selection");
            check(plan.FindRoute(point, gate) == null && terrain.FindRoute(point, gate) != null,
                "Region routing avoids automatic entrances and never blocks normal exit navigation");
            check(terrain.ForRegions().Regions(startPoint,areas,_ => null).Count()==0 &&
                terrain.ForRegions().Regions(startPoint,new byte[2],_ => "Coast").Count()==0, "No ambiguous area names");
            var air = new WorldTerrain(null,new(),50,land,0);
            check(air.ForRegions().Regions(startPoint,areas,id=>id==1?"Coast":"Island").Count()==4 &&
                terrain.ForRegions().Regions(startPoint,areas,id=>id==1?"Coast":"Island").Count()==2,
                "Airship landing sites and walking components stay separate");
            check(WorldRegions.Sector(new FieldPoint(27204,-27363,-454))==275 &&
                WorldRegions.Key(0,3)==-1 && WorldRegions.Kind(34)==10 && WorldRegions.Kind(29)==0,
                "Current sector wraps with the world and unlabelled terrain stays hidden");
            using (var truncated = File.OpenWrite(file)) truncated.SetLength(256);
            check(WorldArchive.Open(root,null) == null, "Truncated world data fails closed");
        }
        finally
        {
            File.Delete(file);
            Directory.Delete(root);
        }
    }
}
