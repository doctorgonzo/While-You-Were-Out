using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The way in from the west, and the roads off it. Coming from town the main road goes past City Hall, all the way around it, and over
    /// itself. Then it's the south road, the west road, around the jail, and over itself again into the woods. It keeps counting down from
    /// where town starts, so nothing in town has moved. (docs/plan-map.md, step 3)
    /// </summary>
    public static partial class Road
    {
        /// <summary>The lots City Hall and the jail are on. West, south, east, and north.</summary>
        public static readonly (float x0, float z0, float x1, float z1) CityHall = (-234, -1, -146, 65), Jail = (-344, 173, -256, 239);

        /// <summary>Where anybody can go out there. The corners are cut off, so nowhere's too far from a road.</summary>
        static readonly (float x0, float z0, float x1, float z1)[] Outskirts =
        {
            (-432, -110, TownWest, 125), (-290, BackSouth, TownWest, -110), (-454, 125, TownWest, 205), (-400, 205, TownWest, 282),
        };

        const int FirstWest = 10000; // part numbers

        /// <summary>The main road, as far as town.</summary>
        public static Side West => Town.West;

        /// <summary>As far along as anybody can go to the west. The woods start there.</summary>
        public static float WestEnd => West.Starts;

        /// <summary>How far along people on foot come from and go to on the west side: City Hall. Nobody's walking in from the woods, it's a mile.</summary>
        public static float FootWest => _footWest ??= Out(2, (CityHall.x0 + CityHall.x1) / 2, 0);
        static float? _footWest;

        /// <summary>It's drawn from town outward, which is how the numbers go, and then turned around.</summary>
        static Side MakeWest()
        {
            var out_ = new Side();
            var pen = new Pen(out_, JoinsAt, 0, 270);
            float Top() => out_.At(out_.Ends, 0).Y;
            pen.Turn(-35, 40).Turn(35, 40);
            float city = Top();
            // Around City Hall, over itself, and along the south.
            pen.ToX(-222).Turn(90, 35).ToZ(60).Turn(90, 35).ToX(-163).Turn(90, 40).ToZ(city - 24).Turn(90, 35);
            pen.Turn(-35, 60).Turn(70, 60).Turn(-35, 60).ToX(-300);
            // North, around the jail, over itself, and out.
            pen.Turn(90, 45).Turn(-35, 50).Turn(35, 50);
            float west = out_.At(out_.Ends, 0).X;
            pen.ToZ(235).Turn(90, 30).ToX(west + 80).Turn(90, 45).ToZ(190).Turn(90, 30).ToX(west - 12).Turn(-35, 50).Turn(35, 50).Go(20);

            var road = new Side { Name = "West", Index = -1, Length = out_.Length, First = JoinsAt - out_.Length };
            for (int i = out_.Pieces.Count - 1; i >= 0; i--)
            {
                var piece = out_.Pieces[i];
                road.Pieces.Add(new Piece(piece.At(piece.Ends, 0), (piece.YawAt(piece.Ends) + 180) % 360, out_.Length - piece.Ends, piece.Length, piece.Radius, -piece.Bends));
            }
            return road;
        }

        /// <summary>A piece of it, counted from town.</summary>
        static Piece Outward(int piece) => West.Pieces[West.Pieces.Count - 1 - piece];

        /// <summary>How far along the spot on that piece is that's level with this one.</summary>
        static float Out(int piece, float x, float z) =>
            West.Starts + (Outward(piece).Beside(new Vector2(x, z)) is { } found ? found.on : throw new InvalidOperationException($"{x}, {z} isn't beside piece {piece}"));

        /// <summary>And this many degrees before the town end of a bend, or after its far end if that's less than none.</summary>
        static float Around(int piece, float degrees)
        {
            var bend = Outward(piece);
            float far = Math.Abs(degrees) * MathF.PI / 180 * bend.Radius;
            return West.Starts + (degrees > 0 ? bend.Ends - far : bend.Starts + far);
        }

        // Where the main road crosses itself, nearer town first.
        static (float a, float b) CityCrossing => (Out(2, Outward(8).From.X, 0), Out(8, 0, Outward(2).From.Y));
        static (float a, float b) JailCrossing => (Out(17, 0, Outward(23).From.Y), Out(23, Outward(17).From.X, 0));

        /// <summary>The same corner of the road around the jail, on the way down its west side and then along its front.</summary>
        public static (float a, float b) AroundJail => JailCrossing;

        const float PerpZ = 204, BailX = -219.5f, KickX = -312.1f, LoopZ = -21.6f;

        delegate Pen NewRoad(string name, float x, float z, float yaw, bool deadEnd, float half, float edge);

        static void AddOutskirts(List<Side> sides, NewRoad draw)
        {
            Pen Off(string name, Vector2 from, float yaw, bool deadEnd = false) => draw(name, from.X, from.Y, yaw, deadEnd, Half, Edge);
            Vector2 On(int piece, float x, float z) => West.At(Out(piece, x, z), 0);
            // Straight on west where Fence Post Road turns east, to the jail.
            Off("Perp Walk", new Vector2(CrossingX + Bend, SquareNorth), 270).ToX(-60).Over(24, 60).Go(12).Over(-20, 60).ToX(Outward(21).From.X);
            Off("Bail Street", new Vector2(BailX, PerpZ), 90).Turn(90, 23).ToZ(163).Over(-17, 42).ToZ(Outward(6).From.Y);
            Off("Filibuster Way", West.At(Around(7, 0.001f), 0), 90).ToX(-125).Over(-9, 34).Over(9, 34).ToX(CrossingX);
            var kick = On(4, 0, 40.5f);
            Off("Kickback Way", kick, 270).ToX(KickX + 36.8f).Turn(-90, 36.8f).ToZ(West.At(South, 0).Y);
            Off("Loophole Lane", new Vector2(KickX, LoopZ), 90, true).Go(33);
            // And straight on west from the bottom corner of town.
            float south = Outward(9).From.Y;
            Off("Slush Fund Street", new Vector2(CrossingX + Bend, CornerZ), 270).ToX(-70).Over(south - CornerZ, 70).ToX(Outward(9).From.X);
            Off("Plea Deal Drive", On(17, 0, 116.3f), 90, true).Go(29.5f).Turn(90, 21).Go(20);
            Off("Hung Jury Court", On(17, 0, 74.2f), 270, true).Go(31.6f).Turn(90, 23).Go(12);
            Off("Coffee Break Court", On(15, Outward(15).At(Outward(15).Ends, 0).X, Outward(15).At(Outward(15).Ends, 0).Y), 270, true).Go(28.4f).Turn(-90, 25).Go(20);
            Off("Dead File Lane", West.At(Around(11, 35), 0), 180, true).Go(25).Turn(-90, 23).Go(25);
        }

        /// <summary>Where Kickback Way comes out, which is partway round a bend.</summary>
        static float South
        {
            get
            {
                float turn = MathF.Asin((Outward(14).Middle.X - KickX) / Outward(14).Radius) * 180 / MathF.PI;
                return Around(14, turn);
            }
        }

        static void AddOutskirts(List<Junction> all)
        {
            Side Named(string name) => ((List<Side>)SideRoads).Find(s => s.Name == name);
            void Join(float a, float b) => all.Add(new Junction(a, b));
            Side wrong = Named("Wrong Turn"), perp = Named("Perp Walk"), bail = Named("Bail Street"), talk = Named("Filibuster Way"), kick = Named("Kickback Way"), loop = Named("Loophole Lane"), slush = Named("Slush Fund Street");
            Join(CityCrossing.a, CityCrossing.b);
            Join(JailCrossing.a, JailCrossing.b);
            Join(Legs[Sides].Starts, perp.Starts);
            Join(Legs[3].Ends, perp.Starts + 2 * Bend);
            Join(Out(21, 0, PerpZ), perp.Ends);
            // Where one curves off another, there's a way in from the side it curves away from too.
            Join(perp.Ends - (BailX - Outward(21).From.X), bail.Starts);
            Join(perp.Ends - (BailX + 21.5f - Outward(21).From.X), bail.Starts + 40 * MathF.PI / 180 * 23);
            Join(Out(6, bail.At(bail.Ends, 0).X, 0), bail.Ends);
            Join(Around(7, 0.001f), talk.Starts);
            Join(Around(7, 35), talk.Starts + 27);
            Join(Legs[3].Starts + (talk.At(talk.Ends, 0).Y - Legs[3].From.Y), talk.Ends);
            Join(Out(4, 0, 40.5f), kick.Starts);
            Join(South, kick.Ends);
            Join(kick.Ends - (LoopZ - kick.At(kick.Ends, 0).Y), loop.Starts);
            Join(Legs[2].Ends, slush.Starts);
            Join(Legs[3].Starts, slush.Starts + 2 * Bend);
            Join(wrong.Starts + Bend, slush.Starts + Bend);
            Join(Around(9, -0.001f), slush.Ends);
            Join(Around(9, -35), slush.Ends - 25);
            Join(Out(17, 0, 116.3f), Named("Plea Deal Drive").Starts);
            Join(Out(17, 0, 74.2f), Named("Hung Jury Court").Starts);
            Join(Around(15, 0.001f), Named("Coffee Break Court").Starts);
            Join(Around(11, 35), Named("Dead File Lane").Starts);
        }

        /// <summary>The streets it's made of, and where along it each one ends on the way out.</summary>
        public static IReadOnlyList<(string name, float from, float to)> WestStreets => _westStreets ??= MakeWestStreets();
        static (string, float, float)[] _westStreets;

        static (string, float, float)[] MakeWestStreets() => new[]
        {
            (NameOf(0), CityCrossing.a, JoinsAt), ("Red Tape Circle", CityCrossing.b, CityCrossing.a), ("Paper Trail", Around(14, 45), CityCrossing.b),
            ("Long Arm Road", JailCrossing.a, Around(14, 45)), ("Slammer Circle", JailCrossing.b, JailCrossing.a), ("County Line Road", WestEnd, JailCrossing.b),
        };

        static string WestName(float along)
        {
            foreach (var (name, from, _) in WestStreets) if (along >= from) return name;
            return WestStreets[^1].name;
        }
    }
}
