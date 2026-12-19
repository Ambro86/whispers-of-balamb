using System;
using System.Collections.Generic;

namespace Ff8.Accessibility.Navigation;

internal readonly record struct FieldPoint
{
    internal readonly double X, Y, Z;

    internal FieldPoint(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    internal double PlanarDistance(FieldPoint other)
    {
        double x = X - other.X, y = Y - other.Y;
        return Math.Sqrt(x * x + y * y);
    }

    internal double Distance(FieldPoint other)
    {
        double planar = PlanarDistance(other), z = Z - other.Z;
        return Math.Sqrt(planar * planar + z * z);
    }

    internal static FieldPoint Between(FieldPoint a, FieldPoint b, double t) =>
        new FieldPoint(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

    internal static double Side(FieldPoint edgeStart, FieldPoint edgeEnd, FieldPoint p) =>
        (edgeEnd.X - edgeStart.X) * (p.Y - edgeStart.Y) - (edgeEnd.Y - edgeStart.Y) * (p.X - edgeStart.X);

    internal static FieldPoint ClosestOnLine(FieldPoint a, FieldPoint b, FieldPoint p)
    {
        double x = b.X - a.X, y = b.Y - a.Y;
        double lengthSquared = x * x + y * y;
        if (lengthSquared < 0.01) return a;
        double t = ((p.X - a.X) * x + (p.Y - a.Y) * y) / lengthSquared;
        return Between(a, b, Math.Max(0, Math.Min(1, t)));
    }
}

internal readonly struct MeshLocation
{
    internal readonly FieldPoint Position;
    internal readonly int Triangle;

    internal MeshLocation(FieldPoint position, int triangle)
    {
        Position = position;
        Triangle = triangle;
    }
}

internal readonly record struct FieldObstacle(int Id, FieldPoint Position, int Radius)
{
    internal bool Blocks(FieldPoint from, FieldPoint to)
    {
        FieldPoint closest = FieldPoint.ClosestOnLine(from, to, Position);
        return Math.Abs(closest.Z - Position.Z) < 128 && closest.PlanarDistance(Position) < Radius + 16;
    }
}

internal sealed class Walkmesh
{
    private const double EdgeTolerance = 0.0001;
    private readonly Triangle[] triangles;

    internal Walkmesh(byte[] vertices, byte[] neighbors)
    {
        triangles = new Triangle[vertices.Length / 24];
        for (int i = 0; i < triangles.Length; i++)
        {
            var points = new FieldPoint[3];
            for (int j = 0; j < points.Length; j++)
            {
                int offset = 24 * i + 8 * j;
                points[j] = new FieldPoint(BitConverter.ToInt16(vertices, offset),
                    BitConverter.ToInt16(vertices, offset + 2), BitConverter.ToInt16(vertices, offset + 4));
            }
            triangles[i] = new Triangle(points);
        }

        // Resolve each native neighbor to its shared edge. This also distinguishes
        // overlapping floors whose triangles project onto the same X/Y coordinates.
        for (int i = 0; i < triangles.Length; i++)
        {
            Triangle node = triangles[i];
            for (int j = 0; j < 3; j++)
            {
                int neighbor = BitConverter.ToInt16(neighbors, 6 * i + 2 * j);
                if (neighbor < 0 || neighbor >= triangles.Length || neighbor == i) continue;
                Triangle adjacent = triangles[neighbor];
                for (int edge = 0; edge < 3; edge++)
                {
                    if (adjacent.HasVertex(node.Vertices[edge]) && adjacent.HasVertex(node.Vertices[(edge + 1) % 3]))
                        node.Neighbors[edge] = neighbor;
                }
            }
        }
    }

    internal bool Contains(MeshLocation point)
    {
        return point.Triangle >= 0 && point.Triangle < triangles.Length &&
            triangles[point.Triangle].TryHeight(point.Position, out double height) &&
            Math.Abs(height - point.Position.Z) <= 64;
    }

    internal bool TryResolvePlayer(MeshLocation reported, byte[] locks, out MeshLocation player)
    {
        player = reported;
        if (Contains(reported)) return true;
        int native = reported.Triangle;
        if (native < 0 || native >= triangles.Length || !triangles[native].Valid) return false;

        // Spawn and collision adjustment can leave the previous triangle
        // index behind. Search nearby unlocked triangles on the same floor.
        var visited = new HashSet<int> { native };
        var frontier = new HashSet<int> { native };
        for (int hop = 0; hop < 3 && frontier.Count != 0; hop++)
        {
            var neighbors = new HashSet<int>();
            foreach (int current in frontier)
                foreach (int next in triangles[current].Neighbors)
                    if (next >= 0 && !Locked(locks, next) && visited.Add(next))
                        neighbors.Add(next);
            if (TryLocate(reported.Position, locks, neighbors, out player)) return true;
            frontier = neighbors;
        }
        return false;
    }

    internal bool TryLocate(FieldPoint point, byte[] locks, ISet<int> reachable, out MeshLocation location,
        double maxHeightDifference = 32)
    {
        location = default;
        double best = maxHeightDifference + 0.0001;
        foreach (int index in reachable)
        {
            if (Locked(locks, index) || !triangles[index].TryHeight(point, out double height)) continue;
            double d = Math.Abs(height - point.Z);
            if (d >= best) continue;
            best = d;
            location = new MeshLocation(new FieldPoint(point.X, point.Y, height), index);
        }
        return best <= maxHeightDifference;
    }

    internal HashSet<int> Connected(int start, byte[] locks)
    {
        var seen = new HashSet<int> { start };
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.Count != 0)
        {
            foreach (int next in triangles[queue.Dequeue()].Neighbors)
            {
                if (next >= 0 && !Locked(locks, next) && triangles[next].Valid && seen.Add(next))
                    queue.Enqueue(next);
            }
        }
        return seen;
    }

    internal bool Traversable(MeshLocation start, MeshLocation end, byte[] locks)
    {
        int node = start.Triangle;
        double progress = 0;
        for (int step = 0; step <= triangles.Length; step++)
        {
            Triangle triangle = triangles[node];
            if (node == end.Triangle && triangle.TryHeight(end.Position, out _)) return true;

            int crossed = -1;
            double first = double.PositiveInfinity;
            for (int edge = 0; edge < 3; edge++)
            {
                FieldPoint a = triangle.Vertices[edge], b = triangle.Vertices[(edge + 1) % 3];
                double from = triangle.Sign * FieldPoint.Side(a, b, start.Position);
                double to = triangle.Sign * FieldPoint.Side(a, b, end.Position);
                if (to >= -EdgeTolerance || from <= to) continue;
                // Match TryHeight's one-unit tolerance on the initial seam.
                // An outward step can already be fractionally over the edge.
                // Still require the actual unlocked neighbor below.
                if (step == 0 && from < 0 && from >= -a.PlanarDistance(b)) from = 0;
                double crossing = from / (from - to);
                if (crossing < progress - EdgeTolerance || crossing >= first) continue;
                first = crossing;
                crossed = edge;
            }
            if (crossed < 0) return false;
            int next = triangle.Neighbors[crossed];
            if (next < 0 || Locked(locks, next) || !triangles[next].Valid) return false;
            node = next;
            progress = first;
        }
        return false;
    }

    internal List<FieldPoint> FindRoute(MeshLocation start, MeshLocation end, byte[] locks, ISet<int> reachable,
        FieldPoint[] waypoints)
    {
        if (waypoints == null) return FindRoute(start, end, locks);

        var route = new List<FieldPoint>();
        MeshLocation from = start;
        foreach (FieldPoint waypoint in waypoints)
        {
            if (!TryLocate(waypoint, locks, reachable, out MeshLocation via) ||
                FindRoute(from, via, locks) is not { } leg) return FindRoute(start, end, locks);
            route.AddRange(leg);
            from = via;
        }
        if (FindRoute(from, end, locks) is not { } last) return FindRoute(start, end, locks);
        route.AddRange(last);
        return route;
    }

    internal List<FieldPoint> FindRoute(MeshLocation start, MeshLocation end, byte[] locks)
    {
        if (Traversable(start, end, locks)) return new List<FieldPoint> { end.Position };

        // The field mesh has at most a few hundred nodes. A linear open set keeps
        // this search small and avoids heap state per game snapshot.
        var open = new List<int> { start.Triangle };
        var previous = new int[triangles.Length];
        var costs = new double[triangles.Length];
        for (int i = 0; i < previous.Length; i++)
        {
            previous[i] = -1;
            costs[i] = double.PositiveInfinity;
        }
        costs[start.Triangle] = 0;
        while (open.Count != 0)
        {
            int best = 0;
            double bestScore = double.PositiveInfinity;
            for (int i = 0; i < open.Count; i++)
            {
                double score = costs[open[i]] + triangles[open[i]].Center.Distance(triangles[end.Triangle].Center);
                if (score >= bestScore) continue;
                best = i;
                bestScore = score;
            }
            int current = open[best];
            open.RemoveAt(best);
            if (current == end.Triangle) break;
            Triangle node = triangles[current];
            foreach (int next in node.Neighbors)
            {
                if (next < 0 || Locked(locks, next) || !triangles[next].Valid) continue;
                double cost = costs[current] + node.Center.Distance(triangles[next].Center);
                if (cost >= costs[next]) continue;
                costs[next] = cost;
                previous[next] = current;
                if (!open.Contains(next)) open.Add(next);
            }
        }
        if (previous[end.Triangle] < 0) return null;

        var corridor = new List<MeshLocation> { end };
        for (int child = end.Triangle; child != start.Triangle; child = previous[child])
        {
            int parent = previous[child];
            Triangle node = triangles[parent];
            int edge = Array.IndexOf(node.Neighbors, child);
            FieldPoint mid = FieldPoint.Between(node.Vertices[edge], node.Vertices[(edge + 1) % 3], 0.5);
            corridor.Add(new MeshLocation(triangles[child].Center, child));
            corridor.Add(new MeshLocation(mid, parent));
        }
        corridor.Reverse();

        // Only shorten across edges when the actual adjacency permits the straight
        // segment. The remaining turns stay inside the connected corridor.
        var result = new List<FieldPoint>();
        MeshLocation anchor = start;
        for (int index = 0; index < corridor.Count;)
        {
            int candidate = corridor.Count - 1;
            for (; candidate > index; candidate--)
            {
                if (Traversable(anchor, corridor[candidate], locks)) break;
            }
            anchor = corridor[candidate];
            result.Add(anchor.Position);
            index = candidate + 1;
        }
        return result;
    }

    internal List<FieldPoint> Detour(MeshLocation start, MeshLocation end, List<FieldPoint> route,
        byte[] locks, ISet<int> reachable, IReadOnlyList<FieldObstacle> obstacles, int targetId)
    {
        FieldObstacle? blocking = FirstObstacle(start.Position, route);
        if (blocking == null) return route;

        FieldObstacle obstacle = blocking.Value;
        // Nearby turns work for most pedestrians. Large obstacles can need a
        // wider turn so both legs clear the body from a close starting point.
        return FindTurn(obstacle.Radius + 68) ?? FindTurn(3 * obstacle.Radius + 68) ?? AroundGroup();

        // A single turn can clear one pedestrian but still hit the next.
        // Join a bounded set of nearby turns and the original corridor. Every
        // edge has to fit both the live walkmesh and all current actors.
        List<FieldPoint> AroundGroup()
        {
            var nodes = new List<MeshLocation> { start, end };
            foreach (var point in route)
            {
                if (nodes.Count >= 18) break;
                if (point.Distance(end.Position) > 1 && TryLocate(point, locks, reachable, out var floor, 16))
                    nodes.Add(floor);
            }
            AddCircle(obstacle);
            int count = 1;
            foreach (var body in obstacles)
            {
                if (body.Id == targetId || body.Id == obstacle.Id ||
                    Math.Abs(body.Position.Z - obstacle.Position.Z) > 192 ||
                    body.Position.PlanarDistance(obstacle.Position) > 900) continue;
                AddCircle(body);
                if (++count == 4) break;
            }
            var cost = new double[nodes.Count];
            var previous = new int[nodes.Count];
            var visited = new bool[nodes.Count];
            Array.Fill(cost, double.PositiveInfinity);
            cost[0] = 0;
            while (true)
            {
                int current = -1;
                double best = double.PositiveInfinity;
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (visited[i] || double.IsInfinity(cost[i])) continue;
                    double estimate = cost[i] + nodes[i].Position.Distance(end.Position);
                    if (estimate < best) { best = estimate; current = i; }
                }
                if (current < 0) return null;
                if (current == 1) break;
                visited[current] = true;
                var from = nodes[current];
                for (int i = 1; i < nodes.Count; i++)
                {
                    if (visited[i]) continue;
                    var to = nodes[i];
                    double distance = cost[current] + from.Position.Distance(to.Position);
                    if (distance >= cost[i] || SegmentObstacle(from.Position, to.Position) != null ||
                        !Traversable(from, to, locks)) continue;
                    cost[i] = distance;
                    previous[i] = current;
                }
            }
            var result = new List<FieldPoint>();
            for (int i = 1; i != 0; i = previous[i]) result.Add(nodes[i].Position);
            result.Reverse();
            return result;

            void AddCircle(FieldObstacle body)
            {
                double radius = body.Radius + 72;
                for (int i = 0; i < 12; i++)
                {
                    double angle = i * Math.PI / 6;
                    var p = new FieldPoint(body.Position.X + radius * Math.Cos(angle),
                        body.Position.Y + radius * Math.Sin(angle), body.Position.Z);
                    if (TryLocate(p, locks, reachable, out var floor, 96)) nodes.Add(floor);
                }
            }
        }

        List<FieldPoint> FindTurn(double radius)
        {
            List<FieldPoint> shortest = null;
            double shortestLength = double.PositiveInfinity;
            for (int sample = 0; sample < 16; sample++)
            {
                double angle = sample * Math.PI / 8;
                FieldPoint check = new(obstacle.Position.X + radius * Math.Cos(angle),
                    obstacle.Position.Y + radius * Math.Sin(angle), obstacle.Position.Z);
                if (!TryLocate(check, locks, reachable, out MeshLocation turn, 96)) continue;

                var approach = FindRoute(start, turn, locks);
                if (approach == null || FirstObstacle(start.Position, approach) != null) continue;
                var onward = FindRoute(turn, end, locks);
                if (onward == null || FirstObstacle(turn.Position, onward) != null) continue;

                approach.AddRange(onward);
                double length = 0;
                FieldPoint last = start.Position;
                foreach (FieldPoint next in approach)
                {
                    length += last.Distance(next);
                    last = next;
                }
                if (length >= shortestLength) continue;
                shortestLength = length;
                shortest = approach;
            }
            return shortest;
        }

        FieldObstacle? FirstObstacle(FieldPoint point, List<FieldPoint> path)
        {
            foreach (FieldPoint waypoint in path)
            {
                if (SegmentObstacle(point, waypoint) is FieldObstacle body) return body;
                point = waypoint;
            }
            return null;
        }

        FieldObstacle? SegmentObstacle(FieldPoint point, FieldPoint waypoint)
        {
            foreach (FieldObstacle candidate in obstacles)
            {
                if (candidate.Id == targetId || !candidate.Blocks(point, waypoint)) continue;
                // Allow the party to step out when a moving body has
                // already entered the extra clearance around the player.
                FieldPoint closest = FieldPoint.ClosestOnLine(point, waypoint, candidate.Position);
                if (closest.PlanarDistance(point) < 1 &&
                    waypoint.PlanarDistance(candidate.Position) > point.PlanarDistance(candidate.Position)) continue;
                return candidate;
            }
            return null;
        }
    }

    internal static bool Locked(byte[] locks, int triangle) =>
        triangle / 8 < locks.Length && (locks[triangle / 8] & (1 << (triangle % 8))) != 0;

    private sealed class Triangle
    {
        internal readonly FieldPoint[] Vertices;
        internal readonly int[] Neighbors = { -1, -1, -1 };
        internal readonly FieldPoint Center;
        internal readonly double Sign;
        internal bool Valid => Sign != 0;

        internal Triangle(FieldPoint[] points)
        {
            Vertices = points;
            Center = FieldPoint.Between(FieldPoint.Between(points[0], points[1], 0.5), points[2], 1.0 / 3);
            Sign = Math.Sign(FieldPoint.Side(points[0], points[1], points[2]));
        }

        internal bool HasVertex(FieldPoint point)
        {
            foreach (FieldPoint vertex in Vertices)
                if (vertex.X == point.X && vertex.Y == point.Y && vertex.Z == point.Z) return true;
            return false;
        }

        internal bool TryHeight(FieldPoint point, out double height)
        {
            height = 0;
            if (!Valid) return false;
            FieldPoint a = Vertices[0], b = Vertices[1], c = Vertices[2];
            double pa = Sign * FieldPoint.Side(b, c, point);
            double pb = Sign * FieldPoint.Side(c, a, point);
            double pc = Sign * FieldPoint.Side(a, b, point);
            // One unit of slope-aware tolerance covers the native fixed-point
            // rounding on a triangle seam without snapping to a different floor.
            if (pa < -b.PlanarDistance(c) || pb < -c.PlanarDistance(a) || pc < -a.PlanarDistance(b))
                return false;
            height = (pa * a.Z + pb * b.Z + pc * c.Z) / (pa + pb + pc);
            return true;
        }
    }
}

