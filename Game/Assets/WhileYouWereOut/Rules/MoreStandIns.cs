using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>The second set of houses of ours, for a street that's four blocks long, and how to turn any of them around.</summary>
    public static partial class StandIns
    {
        /// <summary>A student's. Two rooms, no traps, no cameras, and not much to take. Somebody's first real job.</summary>
        static HouseLayout Rental()
        {
            var h = Start(5, 5, 11, 10);
            Line(h, 9, 5, 10, false);
            Put(h, EdgeKind.FrontDoor, 7, 5, true);
            Put(h, EdgeKind.Window, 5, 5, true);
            Put(h, EdgeKind.Window, 7, 10, true);
            Put(h, EdgeKind.Window, 11, 7, false);
            Put(h, EdgeKind.Doorway, 9, 6, false);

            Add(h, "couch", 5.57f, 0, 7.6f, 90);
            Add(h, "tv_stand", 8.65f, 0, 8.4f, 270);
            Add(h, "tv_crt", 8.6f, 0.5f, 8.2f, 270);
            Add(h, "game_console", 8.65f, 0.5f, 8.72f, 270);
            Add(h, "guitar", 5.5f, 0, 9.5f, 135);
            Add(h, "bed", 10.16f, 0, 8.8f, 180);
            Add(h, "boombox", 9.4f, 0, 8, 90);
            Add(h, "vault", 10.4f, 0, 5.53f, 0);
            Panel(h, 8.5f, 5.1f);
            Lights(h, 2.4f, (7, 7.5f), (10, 7.5f));
            h.Walls = WallStyle.Siding;
            return Finish(h);
        }

        /// <summary>One room wide and three deep, so there's only one way through it.</summary>
        static HouseLayout Shotgun()
        {
            var h = Start(5, 2, 10, 14);
            Line(h, 5, 6, 10, true);
            Line(h, 5, 10, 10, true);
            Put(h, EdgeKind.FrontDoor, 8, 2, true);
            Put(h, EdgeKind.Window, 6, 2, true);
            Put(h, EdgeKind.Window, 10, 7, false);
            Put(h, EdgeKind.Window, 5, 12, false);
            Put(h, EdgeKind.Doorway, 6, 6, true);
            Put(h, EdgeKind.Doorway, 8, 10, true);
            Trap(h, new Tile(7, 8), new Tile(8, 9), new Tile(8, 10));

            Add(h, "couch", 5.57f, 0, 4, 90);
            Add(h, "rug_small", 7.4f, 0, 4, 90);
            Add(h, "tv_stand", 9.65f, 0, 4.4f, 270);
            Add(h, "tv_crt", 9.6f, 0.5f, 4.4f, 270);
            Add(h, "family_photo", 5.1f, 1.5f, 4, 90);
            Add(h, "bed", 8.8f, 0, 6.84f, 270);
            Add(h, "nightstand", 9.68f, 0, 7.85f, 270);
            Add(h, "watch", 9.68f, 0.55f, 7.85f, 270);
            Add(h, "dresser", 5.37f, 0, 9, 90);
            Add(h, "boombox", 5.37f, 0.85f, 9, 90);
            Add(h, "dining_table", 6.4f, 0, 11.6f, 0);
            Add(h, "silverware", 6.4f, 0.75f, 11.6f, 0);
            Add(h, "counter", 7, 0, 13.58f, 180);
            Add(h, "counter_sink", 8, 0, 13.58f, 180);
            Add(h, "stove", 8.9f, 0, 13.56f, 180);
            Add(h, "fridge", 9.53f, 0, 12.3f, 270);
            Add(h, "vault", 5.7f, 0, 13.47f, 180);
            h.Cameras.Add(CameraDef.Indoor("Kitchen", 80, new Vector3(9.9f, 2.45f, 10.9f), 270, new Vector3(6.5f, 0.8f, 12)));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(5, 11), 1));
            Panel(h, 9.5f, 2.1f);
            Lights(h, 2.4f, (7.5f, 4), (7.5f, 8), (7.5f, 12));
            h.Walls = WallStyle.Plain;
            DemoHouse.FenceIn(h, FenceStyle.Chain);
            return Finish(h);
        }

        /// <summary>Everything he owns plugs into something.</summary>
        static HouseLayout Bachelor()
        {
            var h = Start(3, 4, 13, 11);
            Line(h, 9, 4, 11, false);
            Line(h, 9, 8, 13, true);
            Put(h, EdgeKind.FrontDoor, 5, 4, true);
            foreach (int x in new[] { 7, 11 }) Put(h, EdgeKind.Window, x, 4, true);
            Put(h, EdgeKind.Window, 3, 6, false);
            Put(h, EdgeKind.Window, 13, 9, false);
            Put(h, EdgeKind.Doorway, 9, 6, false);
            Put(h, EdgeKind.Doorway, 11, 8, true);
            Trap(h, new Tile(10, 6), new Tile(11, 7), new Tile(11, 8));

            Add(h, "big_screen_tv", 6, 0, 10.57f, 180);
            Add(h, "couch", 6, 0, 7.4f, 0);
            Add(h, "coffee_table", 6, 0, 8.6f, 0);
            Add(h, "game_console", 6.2f, 0.42f, 8.6f, 0);
            Add(h, "arcade_cabinet", 3.53f, 0, 9.4f, 90);
            Add(h, "stereo_system", 8.7f, 0, 9.5f, 270);
            Add(h, "bed", 12.16f, 0, 5.17f, 0);
            Add(h, "golf_clubs", 9.4f, 0, 4.4f, 45);
            Add(h, "dresser", 10, 0, 7.63f, 180);
            Add(h, "baseball_cards", 9.9f, 0.85f, 7.6f, 180);
            Add(h, "desk", 9.8f, 0, 10.58f, 180);
            Add(h, "computer_pc", 9.8f, 0.75f, 10.58f, 180);
            Add(h, "vault", 12.4f, 0, 10.47f, 180);
            h.Cameras.Add(CameraDef.Indoor("Living room", 80, new Vector3(8.9f, 2.45f, 4.8f), 270, new Vector3(5, 0.8f, 8)));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(10, 8), 0));
            Panel(h, 4.5f, 4.1f);
            Lights(h, 2.4f, (6, 6), (6, 9), (11, 6), (11, 9.5f));
            h.Walls = WallStyle.Plain;
            h.FlatRoof = true;
            return Finish(h);
        }

        /// <summary>Four rooms, a porcelain cat, and a terrier who doesn't care for strangers.</summary>
        static HouseLayout Grandmas()
        {
            var h = Start(4, 4, 12, 12);
            Line(h, 8, 4, 12, false);
            Line(h, 4, 8, 12, true);
            Put(h, EdgeKind.FrontDoor, 5, 4, true);
            Put(h, EdgeKind.Window, 7, 4, true);
            Put(h, EdgeKind.Window, 9, 4, true);
            Put(h, EdgeKind.Window, 12, 6, false);
            Put(h, EdgeKind.Window, 4, 10, false);
            Put(h, EdgeKind.Doorway, 8, 5, false);
            Put(h, EdgeKind.Doorway, 10, 8, true);
            Put(h, EdgeKind.Doorway, 8, 9, false);
            var plate = new Tile(7, 9);
            var cans = new Hanging(HangingKind.Cans, new Tile(6, 9), 1);
            h.Plates.Add(plate);
            h.Hangings.Add(cans);
            h.Wires.Add(new Wire(plate, cans.Node));

            Add(h, "couch", 6.6f, 0, 7.43f, 180);
            Add(h, Dogs.Bed, 4.7f, 0, 7.45f, 180);
            Add(h, "armchair", 4.57f, 0, 6, 90);
            Add(h, "tv_stand", 7.4f, 0, 4.34f, 0);
            Add(h, "tv_crt", 7.4f, 0.5f, 4.4f, 0);
            Add(h, "dining_table", 10, 0, 6.2f, 0);
            Add(h, "dining_chair", 10, 0, 5.5f, 0);
            Add(h, "dining_chair", 10, 0, 6.95f, 180);
            Add(h, "silverware", 10, 0.75f, 6.2f, 0);
            Add(h, "dresser", 11.3f, 0, 4.37f, 0);
            Add(h, "porcelain_cat", 11.3f, 0.85f, 4.4f, 0);
            Add(h, "accordion", 11.6f, 0, 7.6f, 225);
            Add(h, "counter", 8.65f, 0, 11.58f, 180);
            Add(h, "counter_sink", 9.65f, 0, 11.58f, 180);
            Add(h, "stove", 10.55f, 0, 11.56f, 180);
            Add(h, "fridge", 11.45f, 0, 11.53f, 180);
            Add(h, "microwave", 8.65f, 0.9f, 11.6f, 180);
            Add(h, "washing_machine", 11.53f, 0, 9.4f, 270);
            Add(h, "bed", 5, 0, 10.83f, 180);
            Add(h, "nightstand", 6.1f, 0, 11.68f, 180);
            Add(h, "jewelry_box", 6.1f, 0.55f, 11.68f, 180);
            Add(h, "family_photo", 5.5f, 1.5f, 8.1f, 0);
            Add(h, "vault", 7.4f, 0, 11.47f, 180);
            Add(h, Dogs.Sign, 7.5f, 0, -0.5f, 180);
            h.Dog = new DogDef("dog_terrier_scruffy", "Peanut");
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(4, 8), 1));
            Panel(h, 6.5f, 4.1f);
            Lights(h, 2.4f, (6, 6), (10, 5), (10, 10), (6, 10.5f));
            h.Walls = WallStyle.Brick;
            DemoHouse.FenceIn(h, FenceStyle.Picket);
            return Finish(h);
        }

        /// <summary>A music teacher's, with the good things upstairs, past a hole in the floor.</summary>
        static HouseLayout Music()
        {
            var h = Start(5, 4, 12, 11, 2);
            Line(h, 5, 8, 12, true);
            Put(h, EdgeKind.FrontDoor, 10, 4, true);
            Put(h, EdgeKind.Window, 7, 4, true);
            Put(h, EdgeKind.Window, 5, 6, false);
            Put(h, EdgeKind.Window, 10, 11, true);
            Put(h, EdgeKind.Doorway, 7, 8, true);
            h.Stairs.Add(new Stairs(new Tile(11, 4), 0));
            Line(h, 9, 4, 11, false, 1);
            Line(h, 5, 8, 9, true, 1);
            foreach (int x in new[] { 6, 10 }) Put(h, EdgeKind.Window, x, 4, true, 1);
            Put(h, EdgeKind.Window, 5, 9, false, 1);
            Put(h, EdgeKind.Doorway, 9, 9, false, 1);
            Put(h, EdgeKind.Doorway, 6, 8, true, 1);
            Pit(h, 8, 9, 1);

            Add(h, "couch", 5.57f, 0, 6, 90);
            Add(h, "rug_large", 7.6f, 0, 6, 0);
            Add(h, "stereo_system", 8.8f, 0, 7.7f, 180);
            Add(h, "guitar", 9.6f, 0, 7.6f, 180);
            Add(h, "accordion", 5.5f, 0, 4.5f, 45);
            Add(h, "counter", 5.65f, 0, 10.58f, 180);
            Add(h, "counter_sink", 6.65f, 0, 10.58f, 180);
            Add(h, "stove", 7.55f, 0, 10.56f, 180);
            Add(h, "fridge", 8.6f, 0, 10.53f, 180);
            Add(h, "dining_table", 11.2f, 0, 9.5f, 90);
            Add(h, "silverware", 11.2f, 0.75f, 9.5f, 90);

            Add(h, "bed", 6.17f, 3, 10.15f, 90);
            Add(h, "dresser", 8.38f, 3, 8.37f, 0);
            Add(h, "coin_collection", 8.4f, 3.85f, 8.4f, 0);
            Add(h, "vault", 5.6f, 3, 4.53f, 0);
            Add(h, "desk", 8.2f, 3, 4.42f, 0);
            Add(h, "computer_pc", 8, 3.75f, 4.42f, 0);
            Add(h, "trophy", 8.6f, 3.75f, 4.42f, 0);
            Add(h, "guitar", 5.4f, 3, 7.6f, 135);
            Add(h, "camcorder", 8.7f, 3, 7.5f, 270);
            h.Cameras.Add(CameraDef.Indoor("Landing", 75, new Vector3(9.1f, 5.45f, 10.6f), 90, new Vector3(11, 3.8f, 8.5f)));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(8, 6, 1), 3));
            Panel(h, 9.4f, 4.1f);
            Lights(h, 2.4f, (7.5f, 6), (7.5f, 9.5f));
            Lights(h, 5.4f, (7, 6), (7, 9.5f), (10.5f, 9.5f));
            h.Walls = WallStyle.Siding;
            DemoHouse.FenceIn(h, FenceStyle.Hedge);
            return Finish(h);
        }

        /// <summary>He's been getting ready for something since 1974.</summary>
        static HouseLayout Bunker()
        {
            var h = Start(4, 4, 12, 12);
            Line(h, 4, 7, 12, true);
            Line(h, 4, 10, 12, true);
            for (int x = 4; x < 12; x++) Put(h, EdgeKind.SteelWall, x, 10, true);
            Put(h, EdgeKind.FrontDoor, 5, 4, true);
            Put(h, EdgeKind.Window, 10, 4, true);
            Put(h, EdgeKind.Doorway, 10, 7, true);
            Put(h, EdgeKind.Doorway, 5, 10, true);
            h.Plates.Add(new Tile(8, 7));
            Trap(h, new Tile(9, 8), new Tile(7, 7), new Tile(7, 8), new Tile(7, 9));
            foreach (var t in h.ElectricFloors) h.Wires.Add(new Wire(h.Plates[0], t));
            Pit(h, 8, 10);
            Pit(h, 8, 11);

            Add(h, "couch", 7.5f, 0, 6.43f, 180);
            Add(h, "tv_stand", 7.5f, 0, 4.34f, 0);
            Add(h, "tv_crt", 7.5f, 0.5f, 4.4f, 0);
            Add(h, "telescope", 11.2f, 0, 4.8f, 180);
            Add(h, "trophy", 11.6f, 0, 6.6f, 225);
            Add(h, "bookshelf", 11.71f, 0, 9, 270);
            Add(h, "bookshelf", 9.2f, 0, 9.71f, 180);
            Add(h, "bed", 5.17f, 0, 7.84f, 90);
            Add(h, "vault", 11.4f, 0, 11.47f, 180);
            Add(h, "safe", 9.6f, 0, 11.6f, 180);
            var safe = h.Loot.Last();
            foreach (string id in new[] { "cash_stack", "cash_stack", "coin_collection" }) h.Store(safe, Catalog.Find(id));
            Add(h, "desk", 6.8f, 0, 11.58f, 180);
            Add(h, "cell_phone", 6.8f, 0.75f, 11.6f, 180);
            h.Cameras.Add(CameraDef.Indoor("Front", 80, new Vector3(11.9f, 2.45f, 5.5f), 270, new Vector3(6, 0.8f, 5.5f)));
            h.Cameras.Add(CameraDef.Indoor("Middle", 80, new Vector3(4.1f, 2.45f, 9.2f), 90, new Vector3(9, 0.8f, 8.5f)));
            h.Cameras.Add(CameraDef.Indoor("Back", 80, new Vector3(11.9f, 2.45f, 10.5f), 270, new Vector3(6, 0.8f, 11)));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(10, 11), 2));
            h.Gears.Add(new Gear(GearKind.Decoy, new Tile(4, 5), 1));
            Panel(h, 6.5f, 4.1f);
            Lights(h, 2.4f, (8, 5.5f), (8, 8.5f), (6, 11), (10.5f, 11));
            h.Walls = WallStyle.Plain;
            h.FlatRoof = true;
            DemoHouse.FenceIn(h, FenceStyle.Chain);
            return Finish(h);
        }

        /// <summary>
        /// Five stories of somebody's bonus. There's a big-screen TV on the first floor and another on the second, in case. The vault is
        /// at the very top, and everything on the way up there wants to kill you. The front and one side step in as it goes up, which leaves
        /// the stairs standing as a turret, and roofs going every which way.
        /// </summary>
        static HouseLayout McMansion()
        {
            const int top = HouseLayout.MaxStories;
            var h = Start(2, 3, 14, 14, top);
            for (int y = 0; y < top; y++)
            {
                // A hall with the stairs in it up the right side, two big rooms on the left, and one behind the hall.
                Line(h, 9, 3, 14, false, y);
                Line(h, 2, 9, 9, true, y);
                Line(h, 9, 10, 14, true, y);
                Put(h, EdgeKind.Doorway, 9, 8, false, y);
                Put(h, EdgeKind.Doorway, 5, 9, true, y);
                Put(h, EdgeKind.Doorway, 13, 10, true, y);
                int side = y < 3 ? 2 : 4, front = y < 2 ? 3 : y < 4 ? 5 : 6, back = y < 3 ? 14 : 10;
                if (front > 3) Cut(h, 2, 3, 9, front, y);
                if (side > 2) Cut(h, 2, 3, side, 14, y);
                if (back < 14) Cut(h, 9, back, 14, 14, y);
                // As many windows as there was room for, not all of them lined up.
                foreach (int x in new[] { 3, 5, 7 })
                    if (x >= side) Put(h, EdgeKind.Window, x, front, true, y);
                foreach (int x in new[] { 10, 12 })
                    if (y > 0 || x != 12) Put(h, EdgeKind.Window, x, 3, true, y);
                Put(h, EdgeKind.Window, y % 2 == 0 ? 7 : 5, 14, true, y);
                Put(h, EdgeKind.Window, 11, back, true, y);
                Put(h, EdgeKind.Window, side, y < 2 ? 5 : 7, false, y);
                Put(h, EdgeKind.Window, 14, y % 2 == 0 ? 7 : 5, false, y);
                if (y < top - 1) h.Stairs.Add(new Stairs(new Tile(y % 2 == 0 ? 10 : 12, 4, y), 0));
                Lights(h, y * HouseLayout.StoryHeight + 2.4f, (6, 7.2f), (11.5f, 8.8f));
            }
            Lights(h, 2.4f, (5.5f, 11.5f));
            Lights(h, 14.4f, (5.5f, 11.5f));
            Put(h, EdgeKind.FrontDoor, 12, 3, true);

            // First floor: the one for company.
            Add(h, "big_screen_tv", 4, 0, 8.57f, 180);
            Add(h, "rug_large", 4, 0, 6.6f, 0);
            Add(h, "couch", 4, 0, 5.2f, 0);
            Add(h, "armchair", 2.6f, 0, 7, 90);
            Add(h, "stereo_system", 7, 0, 8.7f, 180);
            Add(h, "wine_rack", 8.73f, 0, 6, 270);
            Add(h, "painting_large", 8.9f, 1.5f, 4.6f, 270);
            Add(h, "floor_lamp", 2.4f, 0, 3.4f, 0);
            Add(h, "floor_lamp", 8.6f, 0, 3.4f, 0);
            Add(h, "counter", 2.65f, 0, 13.58f, 180);
            Add(h, "counter_sink", 3.65f, 0, 13.58f, 180);
            Add(h, "stove", 4.55f, 0, 13.56f, 180);
            Add(h, "fridge", 5.4f, 0, 13.53f, 180);
            Add(h, "fridge", 6.2f, 0, 13.53f, 180);
            Add(h, "dining_table", 4.5f, 0, 11.6f, 0);
            Add(h, "silverware", 4.5f, 0.75f, 11.6f, 0);
            foreach (float x in new[] { 3.6f, 5.4f }) Add(h, "dining_chair", x, 0, 11.6f, x < 4 ? 90 : 270);
            Add(h, "bathtub", 9.53f, 0, 13.07f, 0);
            Add(h, "toilet", 10.8f, 0, 13.5f, 180);
            Add(h, "bathroom_sink", 12.4f, 0, 13.65f, 180);

            // Second: the home theater, and the room with the machines in it.
            Add(h, "big_screen_tv", 4, 3, 8.57f, 180);
            Add(h, "couch", 4, 3, 5.9f, 0);
            Add(h, "couch", 4, 3, 4, 0);
            Add(h, "tape_collection", 2.5f, 3, 8.6f, 180);
            Add(h, "arcade_cabinet", 7, 3, 8.47f, 180);
            Add(h, "arcade_cabinet", 2.53f, 3, 12.5f, 90);
            Add(h, "coffee_table", 5.5f, 3, 11.8f, 0);
            Add(h, "game_console", 5.5f, 3.42f, 11.8f, 0);
            Add(h, "golf_clubs", 8.6f, 3, 13.6f, 225);
            Add(h, "bed", 10.4f, 3, 12.83f, 180);

            // Third: the children.
            Add(h, "bed", 3, 6, 6.17f, 0);
            Add(h, "bed", 6.4f, 6, 6.17f, 0);
            Add(h, "desk", 3.2f, 6, 8.58f, 180);
            Add(h, "computer_pc", 3.2f, 6.75f, 8.58f, 180);
            Add(h, "boombox", 8.72f, 6, 6.2f, 270);
            Add(h, "dresser", 2.37f, 6, 12.5f, 90);
            Add(h, "trophy", 2.37f, 6.85f, 12.2f, 90);
            Add(h, "trophy", 2.37f, 6.85f, 12.5f, 90);
            Add(h, "trophy", 2.37f, 6.85f, 12.8f, 90);
            Add(h, "bathtub", 9.53f, 6, 13.07f, 0);
            Add(h, "bathroom_sink", 12.4f, 6, 13.65f, 180);

            // Fourth: the library. The books came with it.
            foreach (float x in new[] { 4.55f, 6.7f, 7.7f }) Add(h, "bookshelf", x, 9, 8.71f, 180);
            Add(h, "armchair", 6, 9, 6.8f, 180);
            Add(h, "telescope", 4.7f, 9, 5.7f, 180);
            Add(h, "porcelain_cat", 8.6f, 9, 5.4f, 315);
            Add(h, "desk", 5, 9, 13.58f, 180);
            Add(h, "cell_phone", 5, 9.75f, 13.6f, 180);
            Add(h, "painting_small", 4.1f, 10.5f, 11.5f, 90);
            Add(h, "accordion", 8.5f, 9, 13.5f, 225);

            // Top: theirs.
            Add(h, "bed", 5.17f, 12, 7, 90);
            Add(h, "nightstand", 4.32f, 12, 8.5f, 90);
            Add(h, "watch", 4.32f, 12.55f, 8.5f, 90);
            Add(h, "dresser", 7.5f, 12, 8.63f, 180);
            Add(h, "jewelry_box", 7.5f, 12.85f, 8.6f, 180);
            Add(h, "fur_coat", 8.6f, 12, 6.5f, 270);
            Add(h, "vault", 4.7f, 12, 13.47f, 180);
            Add(h, "safe", 6.8f, 12, 13.6f, 180);
            var safe = h.Loot.Last();
            foreach (string id in new[] { "cash_stack", "cash_stack", "cash_stack", "coin_collection", "jewelry_box" }) h.Store(safe, Catalog.Find(id));
            Add(h, "painting_large", 8.9f, 13.5f, 12.5f, 270);

            // Just inside, a grand piano. It's not on the floor.
            var mat = new Tile(11, 8);
            var piano = new Hanging(HangingKind.Piano, mat, 0);
            h.Plates.Add(mat);
            h.Hangings.Add(piano);
            h.Wires.Add(new Wire(mat, piano.Node));
            // The quick way around the stairs on the third floor turns the bottom step on.
            Trap(h, new Tile(11, 6, 2), new Tile(11, 3, 2), new Tile(10, 3, 2));
            // On the fourth, it's paint cans.
            var step = new Tile(11, 6, 3);
            var cans = new Hanging(HangingKind.Cans, new Tile(11, 5, 3), 0);
            h.Plates.Add(step);
            h.Hangings.Add(cans);
            h.Wires.Add(new Wire(step, cans.Node));
            Pit(h, 5, 9, 4);

            h.Cameras.Add(CameraDef.Indoor("Foyer", 80, new Vector3(13.9f, 2.45f, 9.5f), 270, new Vector3(11, 0.8f, 6)));
            h.Cameras.Add(CameraDef.Indoor("Great room", 80, new Vector3(2.1f, 2.45f, 3.4f), 90, new Vector3(6, 0.8f, 7)));
            h.Cameras.Add(CameraDef.Indoor("Theater", 80, new Vector3(8.9f, 5.45f, 3.4f), 270, new Vector3(4, 3.8f, 7)));
            h.Cameras.Add(CameraDef.Indoor("Third floor", 80, new Vector3(13.9f, 8.45f, 9.5f), 270, new Vector3(11, 6.8f, 5)));
            h.Cameras.Add(CameraDef.Indoor("Library", 80, new Vector3(4.1f, 11.45f, 8.4f), 90, new Vector3(7, 9.8f, 5)));
            h.Cameras.Add(CameraDef.Indoor("Bedroom", 80, new Vector3(8.9f, 14.45f, 6.4f), 270, new Vector3(5, 12.8f, 8)));
            h.Cameras.Add(CameraDef.Indoor("Vault", 80, new Vector3(8.9f, 14.45f, 13.5f), 270, new Vector3(4, 12.8f, 11)));
            h.Gears.Add(new Gear(GearKind.Breaker, new Tile(8, 10, 4), 3));
            h.Gears.Add(new Gear(GearKind.Decoy, new Tile(13, 12), 3));
            Panel(h, 13.5f, 3.1f);
            Add(h, Dogs.House, 0.2f, 0, 9, 90);
            Add(h, Dogs.Sign, 10.5f, 0, -1, 180);
            // It came with a landscaping allowance.
            foreach (var (x, z, yaw) in new[] { (3f, 1f, 200f), (3.7f, -0.6f, 160), (4.5f, 1.5f, 185), (5.4f, 0f, 220), (6.3f, 1.4f, 150), (7.2f, 0.3f, 190), (8.1f, 1.5f, 170) }) Add(h, "lawn_flamingo", x, 0, z, yaw);
            foreach (var (x, z, yaw) in new[] { (11.2f, -0.6f, 140f), (11.2f, 0.6f, 140), (11.2f, 1.8f, 140), (13.8f, -0.6f, 220), (13.8f, 0.6f, 220), (13.8f, 1.8f, 220), (0.4f, 10.4f, 90) }) Add(h, "lawn_gnome", x, 0, z, yaw);
            h.Dog = new DogDef("dog_lab_yellow", "Duke");
            h.Walls = WallStyle.Brick;
            DemoHouse.FenceIn(h, FenceStyle.Hedge);
            return Finish(h);
        }

        /// <summary>Takes a rectangle off one story, and walls up what's left where it was.</summary>
        static void Cut(HouseLayout h, int x0, int z0, int x1, int z1, int y)
        {
            h.Floors.RemoveAll(t => t.Y == y && t.X >= x0 && t.X < x1 && t.Z >= z0 && t.Z < z1);
            var left = new HashSet<Tile>(h.Floors);
            h.Edges.RemoveAll(e => e.Y == y && !left.Contains(e.Front) && !left.Contains(e.Back));
            for (int x = x0; x < x1; x++)
                foreach (int z in new[] { z0, z1 })
                    if (left.Contains(new Tile(x, z == z0 ? z - 1 : z, y))) Put(h, EdgeKind.Wall, x, z, true, y);
            for (int z = z0; z < z1; z++)
                foreach (int x in new[] { x0, x1 })
                    if (left.Contains(new Tile(x == x0 ? x - 1 : x, z, y))) Put(h, EdgeKind.Wall, x, z, false, y);
        }

        /// <summary>The same house facing the same street, with its left and right swapped, in different siding behind a different fence.</summary>
        public static HouseLayout Flipped(HouseLayout h)
        {
            const int size = HouseLayout.LotSize;
            static int Turn(int turn) => (4 - turn) & 3;
            static float Yaw(float yaw) => (360 - yaw) % 360;
            static Vector3 At(Vector3 p) => new Vector3(size - p.X, p.Y, p.Z);
            static Tile On(Tile t) => new Tile(size - 1 - t.X, t.Z, t.Y);
            static Edge Along(Edge e) => new Edge(size - (e.AlongX ? 1 : 0) - e.X, e.Z, e.AlongX, e.Kind, e.Y);
            // A door in a wall that runs along Z is named for the tile on its far side, which is the near side once it's turned around.
            static Node To(Node n) => new Node(n.Part == Node.DoorAlongZ ? new Tile(size - n.Tile.X, n.Tile.Z, n.Tile.Y) : On(n.Tile), n.Part);
            static void Each<T>(List<T> all, Func<T, T> turn)
            {
                for (int i = 0; i < all.Count; i++) all[i] = turn(all[i]);
            }

            foreach (var tiles in new[] { h.Floors, h.Pits, h.Plates, h.ElectricFloors, h.Trapdoors, h.Snares }) Each(tiles, On);
            Each(h.Tripwires, t => new Tripwire(On(t.Tile), t.AlongX));
            Each(h.Gears, g => new Gear(g.Kind, On(g.Tile), Turn(g.Turn), g.Seconds));
            Each(h.Hangings, o => new Hanging(o.Kind, On(o.Tile), Turn(o.Turn)));
            Each(h.Wires, w => new Wire(To(w.From), To(w.To)));
            Each(h.Edges, Along);
            Each(h.Stairs, s => new Stairs(On(s.Foot), Turn(s.Turn), s.Spiral));
            Each(h.Lights, At);
            foreach (var thing in h.Furniture.Cast<Placed>().Concat(h.Loot)) (thing.Position, thing.Yaw) = (At(thing.Position), Yaw(thing.Yaw));
            for (int i = 0; i < h.Cameras.Count; i++)
                if (h.Cameras[i] is { Smashable: true } c) h.Cameras[i] = CameraDef.Indoor(c.Name, c.FieldOfView, At(c.Mount), Yaw(c.MountYaw), At(c.LookAt));
            (h.AlarmPanel, h.AlarmPanelYaw) = (At(h.AlarmPanel), Yaw(h.AlarmPanelYaw));
            // Chain link doesn't go around just anywhere, and hedges don't turn into gates.
            Each(h.Fences, f => new Fence(Along(f.Line), f.Style switch { FenceStyle.Wood => FenceStyle.Hedge, FenceStyle.Hedge => FenceStyle.Picket, FenceStyle.Chain => FenceStyle.Wood, _ => f.Style }));
            h.Walls = (WallStyle)(((int)h.Walls + 1) % 3);
            return Finish(h);
        }
    }
}
