using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What there is to photograph about a house from outside: the ways in, and whatever watches them. Each one
    /// that's been on film buys time before the police come. The server and the game both work it out from here.
    /// </summary>
    public sealed class Casing
    {
        public const int SecondsEach = 2, MostSeconds = 20;

        /// <summary>The camera's zoom, from top to bottom, and its shape.</summary>
        public const float ZoomedView = 30, Aspect = 16 / 9f;

        /// <summary>How close it takes to show anything useful.</summary>
        public const float Farthest = 9;

        /// <summary>How far above or below the camera something can be. It takes a drone to look in upstairs, instead of up at it.</summary>
        public const float HighestAbove = 2.2f;

        public sealed class Subject
        {
            public string Id, Name;
            public Vector3 At;
            public bool InWall; // a door or a window, rather than something fixed to one side of a wall
        }

        readonly HouseLayout _house;
        readonly Solids _solids;

        public readonly List<Subject> Subjects = new List<Subject>();

        public Casing(HouseLayout house)
        {
            // Only what could be found out by walking around it, so that nobody gets paid for what's behind the curtains.
            _house = Outside.Of(house);
            _solids = new Solids(new BreakIn(_house));
            var enclosed = house.Enclosed();
            void Add(string kind, string name, Vector3 at, string where, bool inWall = false) => Subjects.Add(new Subject { Id = kind + " " + where, Name = name, At = at, InWall = inWall });
            foreach (var e in _house.Edges)
            {
                bool door = e.IsDoor;
                if (!door && e.Kind != EdgeKind.Window || enclosed.Contains(e.Front) == enclosed.Contains(e.Back)) continue;
                Add(door ? "door" : "window", e.Kind == EdgeKind.FrontDoor ? "front door" : door ? "door" : "window", e.Center + Vector3.UnitY * (door ? 1.1f : 1.5f), $"{e.X} {e.Z} {e.Y} {(e.AlongX ? 1 : 0)}", true);
            }
            if (_house.HasAlarmPanel) Add("panel", "alarm panel", _house.AlarmPanel + HouseLayout.Facing(_house.AlarmPanelYaw) * 0.1f, Place(_house.AlarmPanel));
            if (_house.AlarmBox() is { } wire) Add("wire", _house.IsMonitored ? "monitored alarm box" : "alarm box", wire.at + HouseLayout.Facing(wire.yaw) * 0.1f, Place(wire.at));
            foreach (var c in _house.Cameras) Add("camera", "security camera", c.Mount + HouseLayout.Facing(c.MountYaw) * 0.1f, Place(c.Mount));
            foreach (var g in _house.Gears)
                if (g.Kind == GearKind.Breaker || g.Kind == GearKind.Sensor) Add("box", g.Kind == GearKind.Breaker ? "breaker box" : "motion sensor", g.Mount + HouseLayout.Facing(g.Yaw) * 0.1f, $"{g.Tile.X} {g.Tile.Z} {g.Tile.Y}");
        }

        static string Place(Vector3 p) => FormattableString.Invariant($"{MathF.Round(p.X * 10)} {MathF.Round(p.Y * 10)} {MathF.Round(p.Z * 10)}");

        /// <summary>Everything that would be in a photo taken from here. Positions are from the lot's own corner, like the house's.</summary>
        public List<Subject> InFrame(Vector3 eye, float yaw, float pitch)
        {
            if (_house.IsInside(eye)) return new List<Subject>();
            const float degrees = MathF.PI / 180;
            float up = -pitch * degrees;
            var flat = HouseLayout.Facing(yaw);
            var ahead = flat * MathF.Cos(up) + Vector3.UnitY * MathF.Sin(up);
            var right = new Vector3(flat.Z, 0, -flat.X);
            var above = Vector3.Cross(ahead, right);
            float high = MathF.Tan(ZoomedView / 2 * degrees), wide = high * Aspect;
            return Subjects.Where(s =>
            {
                var off = s.At - eye;
                float far = off.Length(), deep = Vector3.Dot(off, ahead);
                if (far > Farthest || Math.Abs(off.Y) > HighestAbove || deep < 0.6f || Math.Abs(Vector3.Dot(off, right)) > deep * wide || Math.Abs(Vector3.Dot(off, above)) > deep * high) return false;
                return !_solids.Hides(eye, s.InWall ? s.At - off / far * 0.25f : s.At);
            }).ToList();
        }

        /// <summary>How much time this much casing buys. What's been moved or boarded up since doesn't count.</summary>
        public int Seconds(ICollection<string> filmed) => Math.Min(MostSeconds, Subjects.Count(s => filmed.Contains(s.Id)) * SecondsEach);

        /// <summary>As "the front door and 2 windows".</summary>
        public static string Describe(IEnumerable<Subject> subjects)
        {
            var parts = subjects.GroupBy(s => s.Name).Select(g => g.Count() == 1 ? (g.Key == "front door" || g.Key == "alarm panel" || g.Key == "breaker box" || g.Key.EndsWith("alarm box") ? "the " : "a ") + g.Key : $"{g.Count()} {g.Key}{(g.Key.EndsWith("x") ? "es" : "s")}").ToList();
            return parts.Count < 2 ? string.Concat(parts) : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts[parts.Count - 1];
        }
    }
}
