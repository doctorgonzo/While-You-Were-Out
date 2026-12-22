using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>Something a wire can be joined to: what's on a tile's floor, a door in a wall, a box on a tile's wall, or what's hanging over it.</summary>
    public readonly struct Node : IEquatable<Node>
    {
        public const int OnFloor = 0, DoorAlongX = 1, DoorAlongZ = 2, OnWall = 3, OnCeiling = 4;
        public readonly Tile Tile;
        public readonly int Part;

        public Node(Tile tile, int part) => (Tile, Part) = (tile, part);
        public static implicit operator Node(Tile tile) => new Node(tile, OnFloor);
        public static Node Of(Edge door) => new Node(door.Front, door.AlongX ? DoorAlongX : DoorAlongZ);

        public Vector3 Point => Part == DoorAlongX ? new Vector3(Tile.X + 0.5f, Tile.Center.Y, Tile.Z) : Part == DoorAlongZ ? new Vector3(Tile.X, Tile.Center.Y, Tile.Z + 0.5f) : Tile.Center;

        public bool Equals(Node other) => Part == other.Part && Tile.Equals(other.Tile);
        public override bool Equals(object other) => other is Node node && Equals(node);
        public override int GetHashCode() => Tile.GetHashCode() * 4 + Part;
    }

    /// <summary>Carries a signal one way, from what sets it off to what it does.</summary>
    public readonly struct Wire
    {
        public readonly Node From, To;
        public Wire(Node from, Node to) => (From, To) = (from, to);
    }

    /// <summary>A line across a tile at ankle height. It works once.</summary>
    public readonly struct Tripwire
    {
        public readonly Tile Tile;
        public readonly bool AlongX;
        public Tripwire(Tile tile, bool alongX) => (Tile, AlongX) = (tile, alongX);
    }

    /// <summary>
    /// Switch: on or off, for whoever finds it. Timer: waits, then passes it on. Both: needs everything wired to it at once.
    /// Not: on while nothing's coming in. Blackout: puts the lights out. Breaker: turns off everything electric.
    /// Decoy: looks like a breaker box, and isn't one.
    /// Gas: lets it out, once. Sensor: goes off when somebody walks in front of it.
    /// Floodlight, Strobe, Beacon, Searchlight: lit for as long as something's coming in, and nobody can hide in the light.
    /// </summary>
    public enum GearKind { Switch, Timer, Both, Not, Blackout, Breaker, Decoy, Gas, Sensor, Smoke, Floodlight, Strobe, Beacon, Searchlight }

    /// <summary>A box on a wall. A tile has room for one, on the wall behind it when it faces this way.</summary>
    public readonly struct Gear
    {
        public const float Height = 1.4f;
        public const int LongestWait = 30, Most = 60;
        public readonly GearKind Kind;
        public readonly Tile Tile;
        public readonly int Turn, Seconds;

        public Gear(GearKind kind, Tile tile, int turn, int seconds = 0) => (Kind, Tile, Turn, Seconds) = (kind, tile, turn & 3, seconds);

        public Node Node => new Node(Tile, Node.OnWall);
        public float Yaw => Turn * 90;
        public Vector3 Mount => Kind == GearKind.Smoke ? Tile.Center - HouseLayout.Facing(Yaw) * 0.3f : Kind == GearKind.Searchlight ? Tile.Center // those two sit on the floor
            : Tile.Center - HouseLayout.Facing(Yaw) * 0.4f + Vector3.UnitY * (IsLight ? LightHeight : Height);
        const float LightHeight = 2.2f;

        public bool IsLight => Kind is GearKind.Floodlight or GearKind.Strobe or GearKind.Beacon or GearKind.Searchlight;

        /// <summary>How far off it shows somebody up, in meters. The floodlight and the searchlight only light what's in front of them.</summary>
        public float Lights => Kind switch { GearKind.Floodlight => 6, GearKind.Searchlight => 8, GearKind.Strobe => 4, GearKind.Beacon => 3, _ => 0 };
        public bool OnlyAhead => Kind is GearKind.Floodlight or GearKind.Searchlight;

        /// <summary>Where its light comes from.</summary>
        public Vector3 Lamp => Mount + HouseLayout.Facing(Yaw) * 0.2f + Vector3.UnitY * (Kind == GearKind.Searchlight ? 1.33f : 0);

        /// <summary>Against the wall it's in front of, for checking there's still a wall there: a smoke machine sits out from it on the floor. (Issue 32)</summary>
        public Vector3 OnWall => Tile.Center - HouseLayout.Facing(Yaw) * 0.4f + Vector3.UnitY * Height;

        /// <summary>Fills the room with something once it's set off: gas, or smoke from a machine.</summary>
        public bool Fills => Kind == GearKind.Gas || Kind == GearKind.Smoke;

        /// <summary>The breaker box isn't wired to anything, because it's wired to everything.</summary>
        public bool Sends => Kind != GearKind.Blackout && !Fills && !IsLight && !LooksLikeBreaker;
        public bool Listens => Kind != GearKind.Switch && Kind != GearKind.Sensor && !LooksLikeBreaker;
        public bool ByHand => Kind == GearKind.Switch || LooksLikeBreaker;
        public bool LooksLikeBreaker => Kind == GearKind.Breaker || Kind == GearKind.Decoy;
    }

    public static class DoorState { public const int Shut = 0, Open = 1, Locked = 2, Wedged = 3, Smashed = 4; }

    /// <summary>Added together, for anything on a floor. On is pressed, snapped, live or open, depending on what it is.</summary>
    public static class FloorState { public const int On = 1, Planked = 2, Spent = 2, Cut = 4; }
}
