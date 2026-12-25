using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What stands in every yard that nobody builds: the mailbox, the trees, and the streetlight. The game puts them where this says, and
    /// the police walk around them.
    /// </summary>
    public static class FrontYard
    {
        /// <summary>Where the streetlight's post is.</summary>
        public static readonly Vector2 Light = new Vector2(11, -3.2f);

        static readonly (Vector2 at, int yaw)[] Trunks = { (new Vector2(14.5f, -1.5f), 20), (new Vector2(17.5f, 10.5f), 140), (new Vector2(-1.5f, 13.5f), 250) };

        /// <summary>Beside the walk up to the front door, if that faces the street. A shop hasn't got one.</summary>
        public static Vector2? Mailbox(HouseLayout house)
        {
            if (house.Business != null) return null;
            bool clear = house.TryGetFrontDoor(out var door, out var outward) && door.AlongX && outward.Z < -0.5f && !Enumerable.Range(0, System.Math.Max(0, door.Z)).Any(z => house.Rooms.Contains(new Tile(door.X, z)));
            return new Vector2(clear ? door.X + 1.4f : 9.4f, -2.7f);
        }

        /// <summary>A shop has none where people park.</summary>
        public static IEnumerable<(Vector2 at, int yaw)> Trees(HouseLayout house) => Trunks.Where(t => house.Business == null || t.at.Y > house.Business.Front);

        /// <summary>All of it that's too solid to walk through, and how far each reaches from its middle.</summary>
        public static IEnumerable<(Vector2 at, float half)> Posts(HouseLayout house)
        {
            if (Mailbox(house) is { } box) yield return (box, 0.15f);
            foreach (var (at, _) in Trees(house)) yield return (at, 0.15f);
            yield return (Light, 0.1f);
        }
    }
}
