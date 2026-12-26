using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Whether somebody could have run from one spot at the jail to another in the time they went without saying anything, through the gates
/// that are open. A few seconds of bad internet shouldn't cost anybody a real escape, and nobody gets out through a wall.
/// </summary>
public static class JailReach
{
    const float Step = 0.4f, Runs = 6.5f, Room = 4; // meters, meters a second, and meters for whatever was slow getting here

    public static bool CouldHave(Vector2 from, Vector2 to, double seconds, int cells, int gates)
    {
        float most = Runs * (float)seconds + Room;
        if (Vector2.Distance(from, to) > most) return false;
        if (!Jail.IsInside(from)) return true;
        // Out of the building by the shortest way, and straight there after that.
        var far = new Dictionary<(int x, int y), float> { [(0, 0)] = 0 };
        var next = new PriorityQueue<(int x, int y), float>();
        next.Enqueue((0, 0), 0);
        while (next.TryDequeue(out var here, out _))
        {
            var at = from + new Vector2(here.x, here.y) * Step;
            float so = far[here];
            if (!Jail.IsInside(at) || Vector2.Distance(at, to) < Step) return true;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0) continue;
                    var there = (here.x + x, here.y + y);
                    var spot = from + new Vector2(there.Item1, there.Item2) * Step;
                    float goes = so + Step * MathF.Sqrt(x * x + y * y), left = Vector2.Distance(spot, to);
                    if (goes + left > most || far.TryGetValue(there, out float was) && was <= goes) continue;
                    if (Jail.IsSolid(spot, cells, gates) || Jail.IsSolid((at + spot) / 2, cells, gates)) continue;
                    far[there] = goes;
                    next.Enqueue(there, goes + left);
                }
        }
        return false;
    }
}
