using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
#pragma warning disable UAL0010, UAL0013 // the list never changes, so there's nothing to clean up
    /// <summary>
    /// Everything you can put in a house that isn't part of the building. A saved house holds only the id,
    /// so nobody can save themselves a more valuable TV. Ids are the models' file names.
    /// </summary>
    public sealed class Catalog
    {
        public const string Vault = "vault", Safe = "safe";

        public readonly string Id, Name;
        public readonly Vector3 Box;
        public readonly bool IsLoot, OnWall;
        public readonly LootSize Size;
        public readonly int Value;
        public readonly float Surface; // how high things stand on it, or 0 if they can't

        Catalog(string id, string name, float w, float h, float d, float surface = 0)
        {
            Surface = surface;
            Id = id;
            Name = name;
            Box = new Vector3(w, h, d);
        }

        Catalog(string id, string name, LootSize size, int value, float w, float h, float d, bool onWall = false) : this(id, name, w, h, d)
        {
            IsLoot = true;
            Size = size;
            Value = value;
            OnWall = onWall;
        }

        public static readonly IReadOnlyList<Catalog> All = new[]
        {
            new Catalog(Vault, "Vault", 0.9f, 1.3f, 0.8f),
            new Catalog("couch", "Couch", 2f, 0.86f, 0.9f),
            new Catalog("armchair", "Armchair", 0.9f, 0.86f, 0.9f),
            new Catalog("coffee_table", "Coffee table", 1.1f, 0.42f, 0.6f, 0.42f),
            new Catalog("tv_stand", "TV stand", 1f, 0.5f, 0.44f, 0.5f),
            new Catalog("dining_table", "Table", 1.2f, 0.75f, 0.8f, 0.75f),
            new Catalog("dining_chair", "Chair", 0.44f, 0.92f, 0.44f),
            new Catalog("bed", "Bed", 1.44f, 1.05f, 2.1f),
            new Catalog("dresser", "Dresser", 1f, 0.85f, 0.5f, 0.85f),
            new Catalog("bookshelf", "Bookshelf", 0.9f, 1.8f, 0.34f, 1.8f),
            new Catalog("floor_lamp", "Lamp", 0.42f, 1.7f, 0.42f),

            new Catalog("tv_crt", "TV", LootSize.Big, 600, 0.6f, 0.5f, 0.5f),
            new Catalog(Safe, "Safe", LootSize.Big, 1000, 0.5f, 0.55f, 0.5f),
            new Catalog("painting_large", "Painting", LootSize.Big, 800, 1f, 0.7f, 0.05f, onWall: true),
            new Catalog("painting_small", "Small painting", LootSize.Medium, 350, 0.5f, 0.4f, 0.05f, onWall: true),
            new Catalog("vcr", "VCR", LootSize.Medium, 250, 0.43f, 0.09f, 0.3f),
            new Catalog("boombox", "Boombox", LootSize.Medium, 300, 0.48f, 0.33f, 0.15f),
            new Catalog("game_console", "Game console", LootSize.Medium, 200, 0.26f, 0.11f, 0.2f),
            new Catalog("jewelry_box", "Jewelry box", LootSize.Small, 400, 0.18f, 0.09f, 0.12f),
            new Catalog("watch", "Watch", LootSize.Small, 150, 0.05f, 0.02f, 0.2f),
            new Catalog("cash_stack", "Cash", LootSize.Small, 100, 0.16f, 0.04f, 0.07f),
        };

        public static Catalog Find(string id) => All.FirstOrDefault(c => c.Id == id);

        /// <summary>Puts one in a house.</summary>
        public void Place(HouseLayout house, Vector3 at, float yaw)
        {
            if (IsLoot)
                house.Loot.Add(new LootDef
                {
                    Id = Id, Name = Name, Model = Id, Size = Size, Value = Value, OnWall = OnWall, Position = at, Yaw = yaw, Box = Box,
                });
            else
                house.Furniture.Add(new FurnitureDef { Id = Id, Name = Name, Model = Id, Position = at, Yaw = yaw, Box = Box });
        }
    }
}
