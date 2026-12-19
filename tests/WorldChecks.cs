using System;
using System.IO;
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
