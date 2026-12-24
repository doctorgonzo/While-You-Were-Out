using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The police station, in the woods' corner across the road north from the storage lot. The game builds it, and the server says who's
    /// locked up in it. Everything here is on the map, where X is east and Z is north. The front faces south, onto the road in from the
    /// west. (docs/plan-station.md)
    /// </summary>
    public static class PoliceStation
    {
        public const float Middle = -52.5f, HalfWidth = 10, Front = 10, Depth = 14, Back = Front + Depth, Height = 3.2f, Thick = 0.2f;

        // From the front door in, through the lobby, along the hall, and to the cells along the back.
        public const float DoorX = Middle - 4, DoorWide = 1.6f, DoorHigh = 2.3f, HallAt = 15.5f, CellsAt = 19, EvidenceX = Middle + 4;

        // The ways into the back: a side door at the end of the hall, and a window into the evidence room, both on the side by the crossing.
        // From the hall there's a doorway into the evidence room, with no door in it. (Step 2)
        public const float SideDoorZ = (HallAt + CellsAt) / 2, SideDoorWide = 1.5f, RoomDoorX = EvidenceX + 2.5f, RoomDoorWide = 1.5f, WindowZ = Front + 3;
        public static readonly Vector2 SideDoor = new Vector2(Middle + HalfWidth, SideDoorZ), OutsideWindow = new Vector2(Middle + HalfWidth + 0.7f, WindowZ), InsideWindow = new Vector2(Middle + HalfWidth - 0.7f, WindowZ);

        /// <summary>The shelf with everybody's boxes on it.</summary>
        public static readonly Vector2 Box = new Vector2(RoomDoorX - 0.8f, Front + 0.45f);

        /// <summary>Past the bars, where only the police and whoever they've locked up have any business being.</summary>
        public static bool IsRestricted(Vector2 at) => IsInside(at.X, at.Y) && (at.Y > HallAt || at.X > EvidenceX);

        /// <summary>In the side door's way.</summary>
        public static bool IsInSideDoor(Vector2 at) => Math.Abs(at.X - SideDoor.X) < 0.3f && Math.Abs(at.Y - SideDoorZ) < SideDoorWide / 2;

        public const int Cells = 4;
        public const float CellWide = 2 * HalfWidth / Cells;

        /// <summary>How close to a wall of the cell the middle of somebody can get. A game keeps them out by a little more than this.</summary>
        const float FromWall = 0.3f;

        /// <summary>Seconds somebody's held if they don't pay to leave. The first time's quick.</summary>
        public const int Sentence = 120, FirstSentence = 20;

        /// <summary>What it costs somebody who sat it out. The first time it's the plain fine either way.</summary>
        public static int AfterWaiting(int fine, bool first) => first ? fine : fine - fine / 2;

        /// <summary>Walls, as the west, south, east, and north sides of each. The first ones are solid, and the rest are bars.</summary>
        public static readonly IReadOnlyList<(float x0, float z0, float x1, float z1)> Walls = MakeWalls(), Bars = new[]
        {
            Along(Middle - HalfWidth, EvidenceX, HallAt), Along(Middle - HalfWidth, Middle + HalfWidth, CellsAt),
        };

        static (float, float, float, float) Along(float x0, float x1, float z) => (x0, z - Thick / 2, x1, z + Thick / 2);
        static (float, float, float, float) Deep(float x, float z0, float z1) => (x - Thick / 2, z0, x + Thick / 2, z1);

        static (float, float, float, float)[] MakeWalls()
        {
            const float west = Middle - HalfWidth, east = Middle + HalfWidth;
            var walls = new List<(float, float, float, float)>
            {
                Along(west, DoorX - DoorWide / 2, Front), Along(DoorX + DoorWide / 2, east, Front), Along(west, east, Back),
                Deep(west, Front, Back), Deep(east, Front, SideDoorZ - SideDoorWide / 2), Deep(east, SideDoorZ + SideDoorWide / 2, Back),
                Deep(EvidenceX, Front, HallAt), Along(EvidenceX, RoomDoorX - RoomDoorWide / 2, HallAt), Along(RoomDoorX + RoomDoorWide / 2, east, HallAt),
            };
            for (int i = 1; i < Cells; i++) walls.Add(Deep(west + i * CellWide, CellsAt, Back));
            return walls.ToArray();
        }

        /// <summary>The two police cars that are always out front, longways to the road, and how far each reaches from its middle.</summary>
        public static readonly IReadOnlyList<Vector2> Cars = new[] { new Vector2(Middle - 7.4f, 7.7f), new Vector2(Middle + 6, 7.7f) };
        public const float CarLong = 2.3f, CarWide = 0.95f;

        /// <summary>The building, and the walk up to it.</summary>
        public static bool Contains(float x, float z) => Math.Abs(x - Middle) < HalfWidth + 0.5f && z > Road.Edge && z < Back + 0.5f;

        /// <summary>In out of the rain.</summary>
        public static bool IsInside(float x, float z) => Math.Abs(x - Middle) < HalfWidth && z > Front && z < Back;

        /// <summary>Whether there's a wall or bars there, or near enough that nobody could stand there.</summary>
        public static bool IsSolid(Vector2 at)
        {
            if (!Contains(at.X, at.Y)) return false;
            const float close = 0.2f;
            foreach (var walls in new[] { Walls, Bars })
                foreach (var (x0, z0, x1, z1) in walls)
                    if (at.X > x0 - close && at.X < x1 + close && at.Y > z0 - close && at.Y < z1 + close) return true;
            foreach (var car in Cars)
                if (Math.Abs(at.X - car.X) < CarLong + close && Math.Abs(at.Y - car.Y) < CarWide + close) return true;
            return false;
        }

        // The gates in the bars: one in the front of each cell, and one from the hall into the lobby, which only opens from the hall. Each has a
        // bit of its own, for saying which are open. (Step 3)
        public const float GateWide = 1.5f, LobbyGateX = DoorX + 0.5f;
        public const int LobbyGate = 1 << Cells;

        /// <summary>Which gate this spot's in the way of, or 0.</summary>
        public static int GateAt(Vector2 at)
        {
            const float side = GateWide / 2 - 0.2f, deep = Thick / 2 + 0.2f;
            if (Math.Abs(at.Y - HallAt) < deep && Math.Abs(at.X - LobbyGateX) < side) return LobbyGate;
            if (Math.Abs(at.Y - CellsAt) < deep)
                for (int cell = 0; cell < Cells; cell++)
                    if (Math.Abs(at.X - CellX(cell)) < side) return 1 << cell;
            return 0;
        }

        /// <summary>The middle of a cell's gate, which is what being near the lock's measured from.</summary>
        public static Vector2 CellGate(int cell) => new Vector2(CellX(cell), CellsAt);

        /// <summary>Where the lock itself is, on the gate's west edge and the side door's south one, for looking at.</summary>
        public static Vector2 CellLock(int cell) => new Vector2(CellX(cell) - 0.65f, CellsAt);
        public static readonly Vector2 SideDoorLock = new Vector2(SideDoor.X, SideDoorZ - 0.62f);

        /// <summary>Seconds it takes to pick, how near it they have to be, how many times somebody's caught at it before they're watched, and seconds before an empty cell's noticed.</summary>
        public const float PickTakes = 10, PickReach = 1.6f, NoticedAfter = 45;
        public const int PickTries = 3;

        /// <summary>Seconds it takes a friend to open one from the hall, which rings a bell. (Step 4)</summary>
        public const float FreeTakes = 6;

        static float CellX(int cell) => Middle - HalfWidth + (cell + 0.5f) * CellWide;

        /// <summary>Where somebody's put in a cell. There's room for a few of them before anybody's standing in the same place.</summary>
        public static Vector2 InCell(int cell, int which) => new Vector2(CellX(cell) + (which % 3 - 1) * 1.1f, CellsAt + 1.6f + which / 3 % 2);

        /// <summary>
        /// Where somebody sits on the bottom bunk, on the floor under its edge, facing east. There's room for three. The bunk's in the way of
        /// anybody standing there, so being there and crouched is how everybody else's game knows they're sitting.
        /// </summary>
        public static Vector2 Seat(int cell, int which) => new Vector2(CellX(cell) - CellWide / 2 + Thick / 2 + 0.86f, Back - Thick / 2 - 1 + (which % 3 - 1) * 0.6f);
        public const float SeatYaw = 90;

        public static bool IsSeated(Vector2 at)
        {
            for (int cell = 0; cell < Cells; cell++)
                for (int which = 0; which < 3; which++)
                    if (Vector2.Distance(at, Seat(cell, which)) < 0.1f) return true;
            return false;
        }

        /// <summary>The nearest spot to this that's in that cell, for a game that says it's somewhere else.</summary>
        public static Vector2 KeepIn(int cell, Vector2 at)
        {
            const float side = CellWide / 2 - Thick / 2 - FromWall + 0.1f;
            return new Vector2(Math.Clamp(at.X, CellX(cell) - side, CellX(cell) + side), Math.Clamp(at.Y, CellsAt + Thick / 2 + FromWall - 0.1f, Back - Thick / 2 - FromWall + 0.1f));
        }

        public static bool IsInCell(int cell, Vector2 at) => Vector2.Distance(KeepIn(cell, at), at) < 0.5f;

        /// <summary>Just inside the front door, where they're let go, looking at the way out.</summary>
        public static readonly Vector2 WayOut = new Vector2(DoorX, Front + 1.6f);

        /// <summary>At the curb out front, where their van's waiting: how far along the road, and to the left.</summary>
        public const float VanAlong = Middle + 5, VanLeft = 2.95f, VanYaw = 270;
    }
}
