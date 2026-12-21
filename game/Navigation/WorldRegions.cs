using System;
using System.Collections.Generic;
using Ff8.Accessibility.Menus;

namespace Ff8.Accessibility.Navigation;

// The sector name comes from the same place table as the main menu.
// Terrain comes from the actual collision face, independently of encounters.
internal static class WorldRegions
{
    private static readonly string[] Names = { null, "Forest", "Plains", "Desert", "Snowfield",
        "Beach", "High ground", "Railway", "Road", "Paved ground", "Water" };

    internal static byte Kind(byte material) => material switch
    {
        <= 5 => 1,
        6 or 7 => 2,
        8 => 3,
        9 or 17 => 4,
        10 => 5,
        14 or 15 or 16 or 18 or 23 or 24 => 6,
        27 => 7,
        28 => 8,
        12 or 25 => 9,
        31 or 32 or 33 or 34 => 10,
        _ => 0
    };

    internal static int Key(int area, int kind) =>
        area is > 0 and < 64 && kind > 0 && kind < Names.Length ? 10000 + area * 16 + kind : -1;

    internal static string Label(int key, string area) =>
        string.IsNullOrWhiteSpace(area) ? null : Names[key & 15] + ", " + area;

    internal static int Sector(FieldPoint p) =>
        (((int)Math.Floor(p.X / 8192) + 16) & 31) + 32 * (((int)Math.Floor(p.Y / 8192) + 36) % 24);
}

internal sealed partial class WorldArchive
{
    private readonly byte[] kinds = new byte[Width * Height];

    // Reuse the current movement component. Keep alternatives in case a
    // nearer sample is on a blocked ledge or a streamed replacement face.
    internal Dictionary<int, List<FieldPoint>> RegionSamples(FieldPoint origin, byte mask,
        byte flags, byte[] areas)
    {
        var samples = new Dictionary<int, List<FieldPoint>>();
        if (areas?.Length != 768) return samples;
        if (!TryPath(origin, origin, mask, flags, out _, avoidEntrances: true) && mask != 0) return samples;
        int count = mask == 0 ? kinds.Length : visited;
        for (int i = 0; i < count; i++)
        {
            int cell = mask == 0 ? i : queue[i];
            if (kinds[cell] == 0) continue;
            int x = cell % Width, y = cell / Width;
            int key = WorldRegions.Key(areas[(y / 32) * 32 + x / 32], kinds[cell]);
            if (key < 0) continue;
            var point = new FieldPoint((x - Width / 2) * 256, (y - Height / 2) * 256, 0);
            if (!samples.TryGetValue(key, out var choices)) samples[key] = choices = new(4);
            double distance = point.PlanarDistance(origin);
            int pos = choices.Count;
            while (pos > 0 && distance < choices[pos-1].PlanarDistance(origin)) pos--;
            if (pos == 4) continue;
            if (choices.Count == 4) choices.RemoveAt(3);
            choices.Insert(pos, point);
        }
        return samples;
    }
}

internal sealed partial class WorldTerrain
{
    private const uint WorldAreaTable = 0x020400bc;
    internal uint RegionMode => vehicle << 8 | events;

    private bool Areas(out uint table) => memory.Dword(WorldAreaTable, out table) &&
        table is >= 0x400000 and <= 0x7ffff000;

    internal bool InRegion(FieldPoint point, int key)
    {
        int sector = WorldRegions.Sector(point);
        return sector is >= 0 and < 768 && Areas(out uint table) &&
            memory.Byte(table + (uint)sector, out byte area) &&
            TrySurface(point, out _, out var face) && !face.Entrance &&
            WorldRegions.Key(area, WorldRegions.Kind(face.GroundId)) == key;
    }

    // The region planner avoids automatic entrances throughout the route.
    // Normal navigation still has to be able to walk directly onto them.
    private bool regionRoute;
    internal WorldTerrain ForRegions() =>
        new WorldTerrain(memory, sectors, vehicle, archive, events) { regionRoute = true };

    internal FieldTarget RegionTarget(FieldPoint player, int selected, int direction)
    {
        var areas = new byte[768];
        if (archive == null || !Areas(out uint table) || !memory.Read(table, areas, areas.Length))
            return null;
        var places = new TextWindowReader(memory);
        foreach (var target in Regions(player, areas, places.AreaName, selected, direction))
        {
            if (!Areas(out uint live) || live != table || !memory.Dword(0x020409e0, out uint current) ||
                current != vehicle || !memory.Byte(0x02036bb6, out byte now) || now != events) return null;
            return target;
        }
        return null;
    }

    // The Garden can reach hundreds of pairs. Check the next candidate's
    // full route before announcing it, skipping blocked alternatives lazily.
    internal IEnumerable<FieldTarget> Regions(FieldPoint player, byte[] areas, Func<ushort, string> name,
        int selected = -1, int direction = 1)
    {
        bool flying = vehicle == 50;
        FieldPoint origin = player;
        if (archive == null || areas?.Length != 768 || !flying && !TryGridPoint(player, out origin)) yield break;
        var groups = archive.RegionSamples(origin, flying ? (byte)0 : Mask, events, areas);
        // A narrow path under the party can fall between grid samples.
        if (TrySurface(player, out _, out var here) && !here.Entrance)
        {
            int key = WorldRegions.Key(areas[WorldRegions.Sector(player)], WorldRegions.Kind(here.GroundId));
            if (key >= 0) groups[key] = new() { player };
        }
        var keys = new List<int>(groups.Keys);
        keys.Sort((a, b) =>
        {
            int order = player.PlanarDistance(groups[a][0]).CompareTo(player.PlanarDistance(groups[b][0]));
            return order != 0 ? order : a.CompareTo(b);
        });
        int current = keys.IndexOf(selected);
        if (direction == 0 && selected >= 0 && current < 0) yield break;
        int step = direction < 0 ? -1 : 1;
        int index = current < 0 ? 0 : (current + direction + keys.Count) % keys.Count;
        int count = direction == 0 && current >= 0 ? 1 : keys.Count;
        for (int i = 0; i < count; i++, index = (index + step + keys.Count) % keys.Count)
        {
            int key = keys[index];
            string label = WorldRegions.Label(key, name((ushort)((key - 10000) / 16)));
            if (label == null) continue;
            foreach (var point in groups[key])
            {
                if (!TrySurface(point, out var ground, out var face) || face.Entrance ||
                    WorldRegions.Kind(face.GroundId) != (key & 15)) continue;
                var end = flying ? new FieldPoint(point.X, point.Y, player.Z) : ground;
                if (!flying && FindRoute(player, end) == null) continue;
                yield return new FieldTarget(key, label, CueKind.Object, new MeshLocation(end, -1), 0);
                break;
            }
        }
    }
}
