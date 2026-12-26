using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The county jail, which is also the police station: who's locked up where, which gates open, and the ways in and out. The game builds it,
    /// and the server says who's in it. Every spot here is on the map, where X is east and Z is north. The front faces south.
    /// (docs/plan-station.md, and docs/plan-map.md, step 4)
    /// </summary>
    public static class Jail
    {
        // Every way through that opens and shuts. The cells come first, then the three that anybody opens, the two that open for the laundry truck, and the five that take tools. The rest stay shut.
        public const int Cells = 24;
        const int LobbyGateNumber = Cells, WestDoorNumber = Cells + 1, EastDoorNumber = Cells + 2;
        public const int DockNumber = Cells + 4, WeakWallNumber = Cells + 8, CutFenceNumber = Cells + 9;
        static readonly string[] Gates = Enumerable.Range(0, Cells).Select(c => "cell " + NameOf(c)).Concat(new[]
        {
            "lobby gate", "west side door", "east side door", "truck gate", "loading dock",
            "yard gate", "block A, north gate", "block B, north gate", "the weak bit of wall", "cut fence panel", "staff door", "booking gate", "visitors", "solitary 2",
        }).ToArray();

        /// <summary>A bit for each of those ten, for saying which are open. Which cells are has a number of its own, with a bit for each.</summary>
        public const int LobbyGate = 1, WestDoor = 2, EastDoor = 4, TruckGate = 8, Dock = 16, YardGate = 32, NorthGateA = 64, NorthGateB = 128, WeakWall = 256, CutFence = 512, SideDoors = WestDoor | EastDoor;

        public static readonly Building Building = Build();

        static Building Build()
        {
            var lot = Road.Jail;
            return new Building(new Vector2((lot.x0 + lot.x1) / 2, (lot.z0 + lot.z1) / 2), new Vector2(lot.x1 - lot.x0, lot.z1 - lot.z0), JailPlan.Rooms, JailPlan.Walls, JailPlan.Openings, JailPlan.Solids.Where(StaysPut), JailPlan.Bars, Gates, 6);
        }

        /// <summary>The laundry's truck and its carts come and go, so they aren't part of the building.</summary>
        static bool StaysPut((float x0, float z0, float x1, float z1, float tall) solid) =>
            !JailPlan.Furniture.Any(f => f.model is "laundry_truck" or "jail_laundry_cart" && f.x > solid.x0 && f.x < solid.x1 && f.z > solid.z0 && f.z < solid.z1);

        static Vector2 On(float x, float z) => Building.Middle + new Vector2(x, z);

        /// <summary>The middle one out in the yard, for anybody they've caught three times. It isn't one of the cells: nothing opens it. (docs/plan-jailbreak.md, step 3)</summary>
        public const int Solitary = Cells;

        /// <summary>A1 to A12, and then B1 to B12.</summary>
        public static string NameOf(int cell) => cell == Solitary ? "solitary" : (cell < Cells / 2 ? "A" : "B") + (cell % (Cells / 2) + 1);

        // The ways into the back: the door at either end of the hall, and a window into the evidence room, on the front of the building.
        public static readonly Vector2 DoorOut = On(0, -33), WestSideDoor = On(-44, -18.5f), EastSideDoor = On(44, -18.5f), LobbyGateAt = On(0, -21), OutsideWindow = On(30, -33.8f), InsideWindow = On(30, -32.2f), EvidenceDoor = On(30, -21);

        /// <summary>The locks on the two side doors, for looking at.</summary>
        public static readonly Vector2 WestLock = On(-44, -17.88f), EastLock = On(44, -17.88f);

        /// <summary>The locker with everybody's boxes in it, and where to stand to get at it.</summary>
        public static readonly Vector2 Box = On(26.6f, -29.6f), AtBox = On(27.6f, -29.6f);

        /// <summary>Which of the two side doors is nearer, as its bit, and where that is.</summary>
        public static (int door, Vector2 at) NearestSideDoor(Vector2 to) => to.X < Building.Middle.X ? (WestDoor, WestSideDoor) : (EastDoor, EastSideDoor);

        /// <summary>In out of the rain, or anywhere else inside its walls.</summary>
        public static bool IsInside(Vector2 at) => Math.Abs(at.X - Building.Middle.X) < Building.Half.X && Math.Abs(at.Y - Building.Middle.Y) < Building.Half.Y;

        static readonly Building.Room Lobby = Building.Rooms.First(r => r.Name == "LOBBY");

        /// <summary>Past the bars, where only the police and whoever they've locked up have any business being. That's all of it but the lobby.</summary>
        public static bool IsRestricted(Vector2 at) => IsInside(at) && !Lobby.Contains(at - Building.Middle);

        /// <summary>In the yard, or out by the trucks.</summary>
        public static bool IsOutdoors(Vector2 at) => at.Y - Building.Middle.Y > 16;

        /// <summary>How far outside its walls that is, or 0.</summary>
        public static float FarFrom(Vector2 at) => Vector2.Max(Vector2.Abs(at - Building.Middle) - Building.Half, Vector2.Zero).Length();

        /// <summary>Whether the gate with that number is open, with these cells and gates open.</summary>
        public static bool IsOpen(int gate, int cells, int gates) => gate < Cells ? (cells & 1 << gate) != 0 : gate <= CutFenceNumber && (gates & 1 << gate - Cells) != 0;

        /// <summary>Whether there's a wall there, or bars, or a gate that isn't one of these.</summary>
        public static bool IsSolid(Vector2 at, int cells, int gates) => Building.IsSolid(at) && !(Building.GateAt(at) is >= 0 and var gate && IsOpen(gate, cells, gates));

        /// <summary>Seconds somebody's held if they don't pay to leave. The first time's quick.</summary>
        public const int Sentence = 120, FirstSentence = 20;

        /// <summary>What it costs somebody who sat it out. The first time it's the plain fine either way.</summary>
        public static int AfterWaiting(int fine, bool first) => first ? fine : fine - fine / 2;

        /// <summary>Seconds it takes to pick, how near it they have to be, how many times somebody's caught at it before they're watched, and seconds before an empty cell's noticed.</summary>
        public const float PickTakes = 10, PickReach = 1.6f, NoticedAfter = 45;
        public const int PickTries = 3;

        /// <summary>Seconds it takes a friend to open one from the hall, which rings a bell.</summary>
        public const float FreeTakes = 6;

        // The cells. The ones on the west of a block have their bars to the east, and the ones across the hall have theirs to the west.

        readonly struct Cell
        {
            public readonly Building.Room Room;
            public readonly float Bars, Out; // where they are, and which way's the hall
            public readonly Vector2 Gate;
            public Cell(Building.Room room, bool east, Vector2 gate) => (Room, Bars, Out, Gate) = (room, east ? room.X0 : room.X1, east ? -1 : 1, gate);
        }

        static readonly Cell[] All = Enumerable.Range(0, Cells).Select(c => new Cell(Building.Rooms.First(r => r.Name == NameOf(c)), c % 12 >= 6, Building.GateSpot(c)))
            .Append(new Cell(new Building.Room("solitary", -34.5f, 23.5f, -31.5f, 27), false, Building.GateSpot(Array.IndexOf(Gates, "solitary 2")))).ToArray();

        /// <summary>All of a cell, in meters from the middle of the jail.</summary>
        public static Building.Room RoomOf(int cell) => All[cell].Room;

        /// <summary>The middle of a cell's gate, which is what being near the lock's measured from.</summary>
        public static Vector2 CellGate(int cell) => All[cell].Gate;

        /// <summary>Where the lock itself is, on the edge that opens, for looking at.</summary>
        public static Vector2 CellLock(int cell) => All[cell].Gate - new Vector2(0, All[cell].Out * 0.65f);

        /// <summary>Right at the lock, from inside, and as far out in the hall.</summary>
        public static Vector2 AtLock(int cell) => All[cell].Gate - new Vector2(All[cell].Out * 0.7f, 0);
        public static Vector2 OutsideCell(int cell) => All[cell].Gate + new Vector2(All[cell].Out * 1.2f, 0);

        /// <summary>Which way somebody at the bars faces, to look out.</summary>
        public static float LooksOut(int cell) => cell == Solitary ? 180 : All[cell].Out > 0 ? 90 : 270;

        /// <summary>Where somebody's put in a cell. There's room for a few of them before anybody's standing in the same place.</summary>
        public static Vector2 InCell(int cell, int which) => cell == Solitary ? On(-33.9f + which % 3 * 0.9f, 24.3f) : Building.Middle + new Vector2(All[cell].Bars - All[cell].Out * (1 + which % 3 * 1.1f), All[cell].Room.Z0 + 1.7f + which / 3 % 2 * 1.1f);

        /// <summary>
        /// Where somebody sits on the bottom bunk, on the floor under its edge, facing north. There's room for three. The bunk's in the way of
        /// anybody standing there, so being there and crouched is how everybody else's game knows they're sitting.
        /// </summary>
        public static Vector2 Seat(int cell, int which) => Building.Middle + new Vector2(All[cell].Bars - All[cell].Out * 3.8f + (which % 3 - 1) * 0.6f, All[cell].Room.Z0 + 0.96f);
        public const float SeatYaw = 0;

        public static bool IsSeated(Vector2 at)
        {
            if (!IsInside(at)) return false;
            for (int cell = 0; cell < Cells; cell++)
                for (int which = 0; which < 3; which++)
                    if (Vector2.Distance(at, Seat(cell, which)) < 0.1f) return true;
            return false;
        }

        /// <summary>The nearest spot to this that's in that cell, for a game that says it's somewhere else.</summary>
        public static Vector2 KeepIn(int cell, Vector2 at)
        {
            const float fromWall = 0.3f; // about as near as a game lets anybody
            var room = All[cell].Room;
            return Vector2.Clamp(at, On(room.X0 + fromWall, room.Z0 + fromWall), On(room.X1 - fromWall, room.Z1 - fromWall));
        }

        public static bool IsInCell(int cell, Vector2 at) => Vector2.Distance(KeepIn(cell, at), at) < 0.5f;

        /// <summary>Just inside the front door, where they're let go, looking at the way out.</summary>
        public static readonly Vector2 WayOut = On(0, -31);

        /// <summary>At the curb out front, where their van's waiting: how far along the road, and to the left.</summary>
        public static readonly float VanAlong = Road.From(Building.Middle.X + 5, Road.Jail.z0).along;
        public const float VanLeft = 2.95f, VanYaw = 270;
    }
}
