using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    public enum EdgeKind { Wall, Doorway, FrontDoor, Window }

    /// <summary>
    /// One wall-sized piece on a grid line. AlongX pieces run from (X, Z) to (X + 1, Z);
    /// the others run from (X, Z) to (X, Z + 1).
    /// </summary>
    public readonly struct Edge
    {
        public readonly int X, Z;
        public readonly bool AlongX;
        public readonly EdgeKind Kind;

        public Edge(int x, int z, bool alongX, EdgeKind kind)
        {
            X = x;
            Z = z;
            AlongX = alongX;
            Kind = kind;
        }

        public Vector3 Center => AlongX ? new Vector3(X + 0.5f, 0, Z) : new Vector3(X, 0, Z + 0.5f);
        public Vector3 Normal => AlongX ? Vector3.UnitZ : Vector3.UnitX;
    }

    public readonly struct Tile
    {
        public readonly int X, Z;
        public Tile(int x, int z) { X = x; Z = z; }
        public Vector3 Center => new Vector3(X + 0.5f, 0, Z + 0.5f);

        /// <summary>True if a point is over this tile, ignoring a strip of the given width around its rim.</summary>
        public bool Contains(Vector3 p, float inset = 0) =>
            p.X >= X + inset && p.X <= X + 1 - inset && p.Z >= Z + inset && p.Z <= Z + 1 - inset;
    }

    /// <summary>Small fits a pocket, Medium takes the off hand, Big takes both hands.</summary>
    public enum LootSize { Small, Medium, Big }

    public sealed class LootDef
    {
        public string Name;
        public LootSize Size;
        public int Value;
        public Vector3 Position; // bottom center
        public Vector3 Box;
        public float HoldSeconds; // how long it takes to grab
    }

    public sealed class CameraDef
    {
        public string Name;
        public Vector3 Position, LookAt;
        public bool Smashable;
        public float FieldOfView = 75;
    }

    public sealed class FurnitureDef
    {
        public string Name;
        public Vector3 Position; // bottom center
        public Vector3 Box;
    }

    /// <summary>A house as plain data: what a player builds, and what a server would store.</summary>
    public sealed class HouseLayout
    {
        public const float StoryHeight = 3f;

        public readonly List<Tile> Floors = new List<Tile>();
        public readonly List<Tile> Pits = new List<Tile>();
        public readonly List<Tile> Plates = new List<Tile>();
        public readonly List<Tile> ElectricFloors = new List<Tile>(); // all wired to every plate
        public readonly List<Edge> Edges = new List<Edge>();
        public readonly List<LootDef> Loot = new List<LootDef>();
        public readonly List<CameraDef> Cameras = new List<CameraDef>();
        public readonly List<FurnitureDef> Furniture = new List<FurnitureDef>();
        public readonly List<Vector3> Lights = new List<Vector3>();
        public int MinX, MinZ, MaxX, MaxZ;
        public Vector3 Van, Start;

        public bool IsInside(Vector3 p) => p.X > MinX && p.X < MaxX && p.Z > MinZ && p.Z < MaxZ;
    }
}
