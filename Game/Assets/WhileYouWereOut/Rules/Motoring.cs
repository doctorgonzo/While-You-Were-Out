using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    public enum TripKind { Patrol, Motorist, Truck }

    /// <summary>
    /// Something that's driving along the street, where its timetable has it right now. Along and Left are along the road, Way is which way
    /// it's going (1 or -1), and Speed is how fast it would like to be. Nothing, while it's meant to be standing there.
    /// </summary>
    public struct Trip
    {
        public TripKind Kind;
        public int Id;
        public float Along, Left, Speed, HalfWide, HalfLong;
        public int Way;

        /// <summary>What a crew's put out around its truck: how far that goes past the front and the back of it, and out into the road. (CrewTruck.Cones)</summary>
        public float Before, Behind, Beside;
    }

    /// <summary>Anything else on wheels, on the map: a van, a parked car, or the police after somebody.</summary>
    public struct InTheRoad
    {
        public Vector2 At, Going;
        public float Yaw, HalfWide, HalfLong;

        /// <summary>It's got a siren going, so everybody stops for it.</summary>
        public bool Siren;
    }

    /// <summary>
    /// What everybody who drives through does about what's in front of them: they slow down, stop, honk, and go around. Each has a timetable that
    /// every game knows, so all this has to say is how far behind it they are, and how far to the side. The server runs it wherever there's
    /// somebody to see it. (Issue 22)
    /// </summary>
    public sealed class Motoring
    {
        const float Tick = 0.1f;
        const float Pulls = 2.8f, Brakes = 7, Hurries = 1.2f; // meters a second, each second, and how much faster they go when they're late
        const float SeesTo = 30, SeesComing = 42, SeesPeople = 16; // meters
        const float Close = 0.1f, Squeeze = 0.03f, Berth = 0.35f; // from the side of whatever they're passing, at the least, if they've had to wait, and if there's room
        const float StopsShort = 2.6f, StopsForPeople = 1.8f, Backs = 1.3f;
        const float HonksAfter = 1.4f, HonksAgain = 4.5f, GoesAroundPeopleAfter = 4, OverCurbAfter = 3, Curb = 0.9f;
        const float TurnsAfter = 18, Swings = 3, GivesUpAfter = 70; // seconds. The last is for giving up on the rest of the traffic, if they've got themselves in a knot
        const float SirenWithin = 45;
        const float JammedAfter = 7, JammedWithin = 150; // seconds, and meters
        const float GivesFor = 8, MakesRoom = 10; // seconds, and meters
        const float TurnsMost = 28, TurnsBy = 70; // degrees, and degrees a second
        const float CatchesUp = 0.6f, Hiccup = 5; // seconds: the most it drives them on at once, and the longest gap that they stand still for the rest of

        public sealed class Car
        {
            public TripKind Kind { get; internal set; }
            public int Id { get; internal set; }

            /// <summary>Seconds behind its timetable, and meters to the left of where that has it.</summary>
            public float Late { get; internal set; }
            public float Side { get; internal set; }
            public float Speed { get; internal set; }

            /// <summary>Goes up each time it honks.</summary>
            public int Honks { get; internal set; }

            /// <summary>Goes up each time somebody runs into it.</summary>
            public int Bumps { get; internal set; }

            /// <summary>How long it's been stood there with something in the way.</summary>
            public float Waits { get; internal set; }

            /// <summary>There was no way through, so it's going back the way it came.</summary>
            public bool Turned { get; internal set; }

            /// <summary>It's had enough of waiting for the rest of the traffic.</summary>
            public bool GivenUp { get; internal set; }

            /// <summary>Near enough to somebody that it's minding the road, and where that has it on the map.</summary>
            public bool Shown => Going && Here;
            public Vector2 Where => At;

            /// <summary>Waiting out of sight until there's room for it. Anybody drawing it needs to know how late that makes it.</summary>
            public bool Held { get; internal set; }

            /// <summary>It turned around and drove off the end of the street, and won't be back for a while. Anybody drawing it needs to know that, too, or it's on its way back in already.</summary>
            public bool Gone { get; internal set; }
            public float Facing => Yaw + Turn;
            public InTheRoad Box => new InTheRoad { At = At, Yaw = Yaw, HalfWide = Trip.HalfWide, HalfLong = Trip.HalfLong, Going = Ahead(Yaw) * Speed };

            internal float Swing, NextHonk, Stunned, Knocked, Seen;
            internal float Gives; // how much longer it's making room for whoever it's nose to nose with
            internal bool Going, Here, Beside; // the last is if it's going past something that's parked
            internal Trip Trip;
            internal Vector2 At;
            internal float Yaw, Turn; // the way the road goes, and how much it's steering, which is only as far as its corners have room for
            internal int Way => Trip.Way;
        }

        readonly Dictionary<(TripKind, int), Car> _cars = new Dictionary<(TripKind, int), Car>();
        readonly List<Car> _here = new List<Car>();
        readonly List<Box> _boxes = new List<Box>();
        float _time;

        /// <summary>Every one that isn't just where its timetable has it.</summary>
        public IEnumerable<Car> Cars => _cars.Values;

        public Car Find(TripKind kind, int id) => _cars.TryGetValue((kind, id), out var car) ? car : null;

        /// <summary>One that's done with its trip starts the next one on time.</summary>
        public void Forgive(TripKind kind, int id)
        {
            if (Find(kind, id) is { Going: false }) _cars.Remove((kind, id));
        }

        /// <summary>Whether one that's got where it's going is still out in the road, next to whatever's in its spot.</summary>
        public bool IsBeside(TripKind kind, int id) => Find(kind, id) is { Here: true } car && Math.Abs(car.Side) > 0.02f;
        public float LateBy(TripKind kind, int id) => Find(kind, id)?.Late ?? 0;

        /// <summary>Where a trip is with its car off to the side by this much.</summary>
        public static (Vector2 at, float yaw) On(in Trip trip, float side) => (Road.At(trip.Along, trip.Left + side), Road.Turned(trip.Along, trip.Way > 0 ? 90 : 270));

        /// <summary>
        /// Moves everybody on. trips says where they are, given how late each is. people are whoever's on foot, and isNear is whether
        /// there's anybody around to see a spot: nobody has to go around anything where there isn't.
        /// </summary>
        public void Run(float dt, Func<Func<TripKind, int, float>, IEnumerable<Trip>> trips, IReadOnlyList<InTheRoad> others, IReadOnlyList<(Vector2 at, Vector2 going)> people, Func<Vector2, bool> isNear)
        {
            if (dt > CatchesUp && dt < Hiccup)
                foreach (var car in _cars.Values)
                    if (car.Here) car.Late += dt - CatchesUp;
            for (float left = Math.Min(dt, CatchesUp); left > 0.001f; left -= Tick)
            {
                // A step starts from where they were back then. From where they'd be by now, they'd jump whenever two gaps weren't the same.
                float ago = left;
                Step(Math.Min(left, Tick), trips((kind, id) => LateBy(kind, id) + ago), others, people, isNear);
            }
        }

        void Step(float dt, IEnumerable<Trip> trips, IReadOnlyList<InTheRoad> others, IReadOnlyList<(Vector2 at, Vector2 going)> people, Func<Vector2, bool> isNear)
        {
            _time += dt;
            _here.Clear();
            foreach (var car in _cars.Values) (car.Going, car.Held) = (false, false);
            foreach (var given in trips)
            {
                var trip = given;
                bool had = _cars.TryGetValue((trip.Kind, trip.Id), out var car);
                if (had && car.Turned) (trip.Way, trip.Left) = (-trip.Way, -trip.Left);
                var (at, yaw) = On(trip, had ? car.Side : 0);
                bool near = isNear(at);
                if (near && !(had && car.Here) && (IsTaken(trip, at, others) || IsJammed(at)))
                {
                    // Nobody's seen it yet, so it hangs back until there's room for it.
                    if (!had) _cars[(trip.Kind, trip.Id)] = car = new Car { Kind = trip.Kind, Id = trip.Id };
                    (car.Trip, car.At, car.Yaw, car.Going, car.Here, car.Seen, car.Speed) = (trip, at, yaw, true, false, _time, 0);
                    car.Late += dt;
                    car.Held = true;
                    continue;
                }
                if (!had)
                {
                    if (!near) continue;
                    _cars[(trip.Kind, trip.Id)] = car = new Car { Kind = trip.Kind, Id = trip.Id, Speed = trip.Speed };
                }
                if (had && near && car.Here)
                {
                    // Its own lane can be somewhere else by now, if it's pulling in. It gets there by driving there.
                    car.Side += car.Trip.Left - trip.Left;
                    (at, yaw) = On(trip, car.Side);
                }
                (car.Trip, car.At, car.Yaw, car.Going, car.Here, car.Seen) = (trip, at, yaw, true, near, _time);
                if (near) _here.Add(car);
                else
                {
                    // Nobody's looking. It goes on by itself, back on its own side of the road.
                    (car.Side, car.Speed, car.Waits, car.GivenUp, car.Turned, car.Swing) = (car.Turned ? 0 : Toward(car.Side, 0, 2 * dt), given.Speed, 0, false, false, 0);
                }
            }
            foreach (var car in _cars.Values)
                if (car.Going) car.Gone = false;
                else if (car.Turned) (car.Turned, car.Here, car.Side, car.Late, car.Gone) = (false, false, 0, car.Late + 60, true); // off the end of the street. It'll try again
            foreach (var gone in _cars.Where(c => !c.Value.Going && _time - c.Value.Seen > 600).Select(c => c.Key).ToList()) _cars.Remove(gone);
            foreach (var car in _here)
            {
                float along = car.Trip.Along, left = car.Trip.Left + car.Side;
                int way = car.Way;
                _boxes.Clear(); // it might not look, if it isn't going anywhere
                Drive(car, others, people, dt);
                Steer(car, (car.Trip.Along - along) * way, car.Trip.Left + car.Side - left, way, dt);
            }
        }

        /// <summary>Turns it the way it's just gone, as far as that leaves its corners out of everything.</summary>
        void Steer(Car car, float moved, float over, int way, float dt)
        {
            if (car.Way != way || car.Swing > 0) car.Turn = 0;
            else if (car.Trip.Speed < 0.05f) car.Turn = Toward(car.Turn, 0, TurnsBy * dt);
            else if (Math.Abs(moved) > 0.01f)
            {
                float to = moved < 0 ? 0 : Math.Clamp(MathF.Atan2(over, moved) * 180 / MathF.PI, -TurnsMost, TurnsMost);
                car.Turn = Toward(car.Turn, -way * to, TurnsBy * dt);
            }
            // One that's stopped halfway around, too, if somebody's coming by.
            while (car.Turn != 0 && Clips(car, moved, car.Turn)) car.Turn = Math.Abs(car.Turn) > 0.5f ? car.Turn * 0.8f : 0;
        }

        /// <summary>Whether a corner's in something, once it's gone that far and turned that much.</summary>
        bool Clips(Car car, float moved, float turn)
        {
            float lean = -car.Way * turn * MathF.PI / 180, cos = MathF.Cos(lean), sin = MathF.Sin(lean), half = car.Trip.HalfWide + 0.05f, front = car.Trip.HalfLong;
            float deep = front * cos + half * Math.Abs(sin), wide = half * cos + front * Math.Abs(sin), mine = car.Trip.Left + car.Side;
            foreach (var box in _boxes)
            {
                if (box.Crosses || box.Siren || car.GivenUp && box.IsTraffic) continue;
                float spare = box.Car == null ? 0 : box.Car.Trip.HalfLong * MathF.Sin(Math.Abs(box.Car.Turn) * MathF.PI / 180); // that one's corners, too
                float from = box.From + Math.Min(0, box.Speed - car.Speed) * 0.25f; // and it's nearer in a moment
                float on = (from + box.To) / 2 - moved, to = (box.Low + box.High) / 2 - mine, far = (box.To - from) / 2, side = (box.High - box.Low) / 2 + spare;
                if (Math.Abs(on) < far + deep && Math.Abs(to) < side + wide && Math.Abs(on * cos + to * sin) < front + far * cos + side * Math.Abs(sin) &&
                    Math.Abs(to * cos - on * sin) < half + side * cos + far * Math.Abs(sin)) return true;
            }
            return false;
        }

        /// <summary>Whether there's a line of them getting nowhere by here already. Nobody else would join it.</summary>
        bool IsJammed(Vector2 at)
        {
            int stood = 0;
            foreach (var car in _cars.Values)
                if (car.Here && _time - car.Seen < 0.3f && car.Waits > JammedAfter && Vector2.Distance(car.At, at) < JammedWithin && ++stood >= 2) return true;
            return false;
        }

        bool IsTaken(in Trip trip, Vector2 at, IReadOnlyList<InTheRoad> others)
        {
            foreach (var car in _cars.Values)
                if (car.Here && _time - car.Seen < 0.3f && Vector2.Distance(car.At, at) < car.Trip.HalfLong + trip.HalfLong + 1.5f && (car.Trip.Way == trip.Way || car.Kind == TripKind.Truck || trip.Kind == TripKind.Truck)) return true;
            foreach (var one in others)
                if (Vector2.Distance(one.At, at) < trip.HalfWide + one.HalfWide) return true;
            return false;
        }

        /// <summary>Something ahead, as whoever's driving sees it: how far on its near and far ends are, and what it takes up of the road from side to side.</summary>
        struct Box
        {
            public float From, To, Low, High, Speed; // Speed is along the way they're going
            public bool IsPerson, IsTraffic, Crosses, Siren;
            public Car Car;
            public Vector2 At, Going;
        }

        void Drive(Car car, IReadOnlyList<InTheRoad> others, IReadOnlyList<(Vector2 at, Vector2 going)> people, float dt)
        {
            var trip = car.Trip;
            if (car.Knocked != 0)
            {
                float slide = Math.Clamp(car.Knocked, -2.5f * dt, 2.5f * dt);
                car.Knocked -= slide;
                float to = Math.Clamp(trip.Left + car.Side + slide, -Road.Half + trip.HalfWide, Road.Half - trip.HalfWide);
                car.Side = to - trip.Left;
            }
            if (car.Stunned > 0)
            {
                (car.Stunned, car.Speed) = (car.Stunned - dt, 0);
                car.Late += dt;
                if (car.Stunned <= 0) Honk(car);
                return;
            }
            if (trip.Speed < 0.05f)
            {
                // Stopped where it means to be.
                (car.Speed, car.Waits) = (0, 0);
                if (car.Side == 0) return;
                // The rest of the way over to the curb, unless somebody's in the spot.
                float over = Toward(car.Side, 0, 0.4f * dt);
                Look(car, others, people);
                if (car.Kind == TripKind.Truck || !Hits(car, trip, trip.Left + over + Math.Sign(over - car.Side) * Close)) car.Side = over;
                return;
            }
            Look(car, others, people);
            if (car.Swing > 0)
            {
                car.Swing -= dt;
                (car.Speed, car.Late) = (0, car.Late + dt);
                car.Yaw += 180 * Math.Clamp(car.Swing / Swings, 0, 1);
                return;
            }

            float mine = trip.Left + car.Side, half = trip.HalfWide, front = trip.HalfLong;
            float limit = Road.Half - half + 0.05f + (car.Waits > OverCurbAfter ? Curb : 0);
            float fastest = trip.Speed * (car.Late > 0.5f ? Hurries : 1);

            // Everybody pulls over for a siren.
            float wants = trip.Left;
            if (MathF.Abs(Road.YawAt(trip.Along + car.Way * 9) - Road.YawAt(trip.Along - car.Way * 4)) > 1) wants -= car.Way * 1.1f; // a wide berth on a bend
            if (car.Kind != TripKind.Patrol)
                foreach (var box in _boxes)
                    if (box.Siren && box.To > -SirenWithin && box.From < SirenWithin && box.Going.Length() > 1)
                    {
                        wants = -car.Way * (Road.Half - half);
                        // Over first, and then stop. One that's right behind would run into anybody who did it the other way around.
                        fastest = Math.Abs(mine - wants) < 0.4f ? 0 : box.To < 0 ? fastest : Math.Min(fastest, 3);
                    }

            // The nearest way through to where they'd like to be. If nothing gets past all of it, then past what's next.
            float best = mine;
            bool found = false;
            foreach (float far in Looks)
                if (found = WayPast(car, wants, mine, limit, far, out best)) break;

            // As fast as lets them stop for what's still in front of them.
            float most = fastest;
            bool blocked = false, person = false;
            float nearest = float.MaxValue;
            float meets = float.MaxValue; // how far off whoever's coming the other way is
            bool queued = false; // behind somebody who's backing up
            car.Beside = false;
            foreach (var box in _boxes)
                if (!box.IsPerson && !box.Siren && !box.Crosses && (box.Car == null || box.Car.Trip.Speed < 0.05f) && box.From < front + 1.5f && box.To > -front && Math.Max(box.Low - mine, mine - box.High) < half + 1) car.Beside = true;
            float low = Math.Min(mine, found ? best : mine) - half, high = Math.Max(mine, found ? best : mine) + half;
            foreach (var box in _boxes)
            {
                float gap = box.From - front;
                bool now = box.High > mine - half - 0.02f && box.Low < mine + half + 0.02f;
                bool clears = found && (box.Low > best + half || box.High < best - half);
                if (box.IsPerson)
                {
                    if (box.To < front * 0.5f || box.Low > high + 0.5f || box.High < low - 0.5f || clears && !now && car.Waits > GoesAroundPeopleAfter) continue;
                    if (car.Waits > GoesAroundPeopleAfter && clears && gap > 0.6f) { most = Math.Min(most, 1.5f); continue; }
                    float safe = Safe(gap - StopsForPeople);
                    if (safe < most) (most, blocked, person) = (safe, true, true);
                    nearest = Math.Min(nearest, gap);
                    continue;
                }
                if (box.To < -front || box.Siren && !now) continue;
                if (car.GivenUp && box.IsTraffic) continue;
                if (box.Crosses)
                {
                    if (!GivesWay(car, box)) continue;
                    float safe = Safe(box.From - front - 1.2f);
                    if (safe < most) (most, blocked) = (safe, true);
                    continue;
                }
                if (!now) continue;
                if (box.Car != null && box.Car.Trip.Speed > 0 && gap > -1)
                {
                    if (box.Car.Way != car.Way)
                    {
                        meets = Math.Min(meets, gap);
                        if (gap < 9 && !clears && car.Waits > 1.5f && box.Car.Speed < 0.5f && box.Car.Gives <= 0 && car.Gives <= 0 && Yields(car, box.Car)) car.Gives = GivesFor;
                    }
                    else if (gap < 4 && box.Car.Gives > 0) queued = true;
                }
                if (gap < 0 && box.To < front) continue; // beside them already
                if (box.Speed > 0.5f)
                {
                    // Behind somebody who's going the same way.
                    float follow = Math.Max(0, box.Speed + (gap - StopsShort - box.Speed * 0.5f) * 0.9f);
                    if (follow < most) (most, nearest) = (follow, Math.Min(nearest, gap));
                    continue;
                }
                // It's still got to be steered around, and that takes some road. Any nearer than that and it's time to creep.
                float stop = Safe(gap - (box.Speed < -0.5f ? StopsShort + 2 : clears ? 0.45f : StopsShort));
                if (clears)
                {
                    float across = Math.Min(Math.Abs(best + half - box.Low), Math.Abs(box.High - (best - half)));
                    float needs = Math.Max(0, now ? Math.Min(mine + half - box.Low, box.High - (mine - half)) + Close : across);
                    stop = Math.Min(stop, Math.Max(0.9f, gap / Math.Max(0.1f, needs) * 1.1f));
                    if (gap < 0.5f) stop = 0;
                }
                if (stop < most) (most, blocked) = (stop, true);
                nearest = Math.Min(nearest, gap);
            }

            float clear = KeepsClear(car);
            if (clear < most) (most, blocked) = (clear, true);
            car.Speed = most > car.Speed ? Math.Min(most, car.Speed + Pulls * dt) : Math.Max(most, car.Speed - Brakes * 1.4f * dt);
            // Stood right up against it, so there's no turning out. They back up first.
            float moves = car.Speed;
            if (car.Speed < 0.2f && blocked && found && nearest < 2.2f && car.Waits > (person ? GoesAroundPeopleAfter + 0.3f : 1) && CanBack(car)) moves = -Backs;
            // Nose to nose with somebody, and it's this one that makes room. It stays back until they're through.
            car.Gives = meets > MakesRoom + 4 ? 0 : Math.Max(0, car.Gives - dt);
            bool gives = car.Gives > 0 || queued;
            bool turns = !gives && car.Waits > TurnsAfter && !car.Turned && !person && car.Kind != TripKind.Truck && IsClear(car, -11, -trip.HalfLong);
            if (turns && !IsClear(car, trip.HalfLong, trip.HalfLong + 2.2f)) (moves, car.Speed) = (-Backs, 0);
            else if (turns)
            {
                // Round it goes. From here on, it's the other way that's forward.
                (car.Turned, car.Swing, car.Speed, car.Waits, car.Late) = (true, Swings, 0, 0, car.Late + dt);
                (trip.Way, trip.Left) = (-trip.Way, -trip.Left);
                (car.Trip, car.Side) = (trip, mine - trip.Left);
                return;
            }
            if (gives) (moves, car.Speed) = ((queued || meets < MakesRoom) && CanBack(car) ? -Backs : 0, 0);

            float slope = Math.Abs(moves) < 2.5f ? 0.95f : 0.42f;
            float side = Toward(mine, gives ? trip.Left : found ? best : mine, (gives ? Math.Abs(moves) : Math.Max(0, moves)) * slope * dt);
            var next = trip;
            next.Along += trip.Way * moves * dt;
            if (Hits(car, next, side))
            {
                // Straight on, if it's the turn that's the trouble.
                if (!Hits(car, next, mine)) side = mine;
                else (moves, car.Speed, side) = (0, 0, mine);
            }
            car.Side = side - trip.Left;
            car.Late += dt * (1 - (car.Turned ? -moves : moves) / trip.Speed);
            if (car.Late < 0) car.Late = 0;
            car.Trip = next;
            car.At = Road.At(next.Along, side);

            if (fastest > 0 && (Math.Abs(moves) < 0.3f || gives))
            {
                car.Waits += dt;
                if (car.Waits > HonksAfter && _time > car.NextHonk && (blocked || nearest < 6)) Honk(car);
                if (car.Waits > GivesUpAfter) car.GivenUp = true;
            }
            else if (moves > 1 || moves < 0 && !turns)
            {
                car.Waits = Math.Max(0, car.Waits - 3 * dt);
                if (car.Waits <= 0) car.GivenUp = false;
            }
        }

        static readonly float[] Looks = { SeesTo, 16, 10, 6, 3, 1 };

        bool WayPast(Car car, float wants, float mine, float limit, float far, out float best)
        {
            float half = car.Trip.HalfWide, front = car.Trip.HalfLong, least = float.MaxValue;
            best = mine;
            for (int i = 0; i <= 200; i++)
            {
                float to = wants + (i % 2 == 0 ? 1 : -1) * ((i + 1) / 2) * 0.05f;
                if (Math.Abs(to) > limit && Math.Abs(to) > Math.Abs(wants) + 0.01f) continue;
                float cost = Math.Abs(to - wants) + 0.4f * Math.Abs(to - mine);
                bool free = true;
                foreach (var box in _boxes)
                {
                    if (box.From - front > far && box.Speed > -0.5f || !IsGoneAround(car, box)) continue;
                    float room = Math.Max(box.Low - (to + half), to - half - box.High);
                    // Whoever's coming the other way goes by on the usual side.
                    if (box.Speed < -0.5f && (car.Way > 0 ? to > box.Low : to < box.High)) room = -1;
                    if (room < (car.Waits > 2 ? Squeeze : Close))
                    {
                        free = false;
                        break;
                    }
                    if (room < Berth) cost += (Berth - room) * 1.5f;
                }
                if (free && cost < least) (best, least) = (to, cost);
            }
            return least < float.MaxValue;
        }

        void Honk(Car car)
        {
            car.Honks++;
            car.NextHonk = _time + HonksAgain * (0.8f + Math.Abs(car.Id % 7) * 0.1f) * (1 + car.Waits * 0.12f); // even they get tired of it
        }

        /// <summary>Fast enough to still stop in this much road.</summary>
        static float Safe(float room) => room <= 0 ? 0 : MathF.Sqrt(2 * Brakes * 0.7f * room);

        /// <summary>Whether it's something to steer around, and not to wait behind.</summary>
        static bool IsGoneAround(Car car, in Box box)
        {
            if (box.Crosses || box.Siren) return false;
            if (box.IsPerson) return car.Waits > GoesAroundPeopleAfter && box.To > -car.Trip.HalfLong;
            if (car.GivenUp && box.IsTraffic) return false;
            if (box.To < -car.Trip.HalfLong - 0.3f) return false;
            if (box.Speed < -0.5f) return true; // coming the other way
            // Whoever's only stopped for a moment gets waited for.
            if (box.Car != null && box.Car.Way == car.Way && box.Car.Trip.Speed > 0) return box.From < car.Trip.HalfLong && box.To > -car.Trip.HalfLong;
            return box.Speed < 0.5f;
        }

        /// <summary>Where the road crosses itself: whoever's nearer goes first.</summary>
        static bool GivesWay(Car car, in Box box)
        {
            if (box.To < car.Trip.HalfLong) return false;
            float half = car.Trip.HalfWide + 0.4f, mine = car.Trip.Left + car.Side;
            bool there = box.High > mine - half && box.Low < mine + half;
            if (box.Car == null) return there;
            if (there && box.Car.Speed < 0.3f && box.Car.Waits > 0.3f) return true;
            float ours = box.From - car.Trip.HalfLong, theirs = Math.Max(0, Math.Min(Math.Abs(box.Low - mine), Math.Abs(box.High - mine)) - half);
            if (there) return true;
            bool closing = (box.Low > mine) == (Vector2.Dot(box.Going, Left(car)) < 0) && box.Going.Length() > 0.3f;
            if (!closing || theirs > 16) return false;
            return theirs < ours - 0.5f || Math.Abs(theirs - ours) <= 0.5f && box.Car.Id < car.Id;
        }

        /// <summary>How fast it can go without ending up stopped where the road crosses itself.</summary>
        float KeepsClear(Car car)
        {
            const float box = Road.Half + 1;
            float front = car.Trip.HalfLong, near = float.MaxValue;
            int square = Road.StreetAt(car.Trip.Along) / Road.Sides;
            for (int s = Math.Max(0, square - 1); s <= square + 1 && s < Road.MostSquares; s++)
                foreach (float along in new[] { Road.CrossingIn(s), Road.CrossingOut(s) })
                    if ((along - car.Trip.Along) * car.Way is var on && on - box > front - 0.5f && on < near) near = on;
            if (car.Trip.Along < Road.JoinsAt + SeesTo)
                foreach (var cross in Road.Junctions)
                    if (Road.IsMain(cross.B))
                        foreach (float along in new[] { cross.A, cross.B })
                            if ((along - car.Trip.Along) * car.Way is var on && on - box > front - 0.5f && on < near) near = on;
            if (near > SeesTo) return float.MaxValue;
            float mine = car.Trip.Left + car.Side, half = car.Trip.HalfWide;
            foreach (var one in _boxes)
                if (!one.Crosses && one.Car != null && one.Speed is < 1 and > -1 && one.To > near - box && one.From < near + box + 2 * front && one.High > mine - half && one.Low < mine + half)
                    return Safe(near - box - front);
            return float.MaxValue;
        }

        static Vector2 Left(Car car)
        {
            float turn = Road.YawAt(car.Trip.Along) * MathF.PI / 180;
            return new Vector2(-MathF.Cos(turn), MathF.Sin(turn));
        }

        /// <summary>
        /// Whoever's already in the tight bit gets to come out of it. If that's both of them or neither, it's whichever is further over from
        /// its own side of the road.
        /// </summary>
        static bool Yields(Car car, Car other)
        {
            if (car.Beside != other.Beside) return !car.Beside;
            float mine = Math.Abs(car.Side), theirs = Math.Abs(other.Side);
            return Math.Abs(mine - theirs) > 0.3f ? mine > theirs : car.Id > other.Id;
        }

        /// <summary>Whether there's nothing on the road between there and there, going forward.</summary>
        bool IsClear(Car car, float from, float to)
        {
            foreach (var box in _boxes)
                if (box.To > from && box.From < to && box.High > -Road.Half + 1.6f && box.Low < Road.Half - 1.6f) return false;
            return true;
        }

        bool CanBack(Car car)
        {
            foreach (var box in _boxes)
                            if (box.To < 0 && box.To > -car.Trip.HalfLong - 1.2f && box.High > car.Trip.Left + car.Side - car.Trip.HalfWide && box.Low < car.Trip.Left + car.Side + car.Trip.HalfWide) return false;
            return true;
        }

        /// <summary>Whether moving there puts it into something it isn't in already.</summary>
        bool Hits(Car car, in Trip to, float left)
        {
            float moved = (to.Along - car.Trip.Along) * to.Way, half = to.HalfWide, front = to.HalfLong, mine = car.Trip.Left + car.Side;
            foreach (var box in _boxes)
            {
                if (box.Crosses || box.Siren || car.GivenUp && box.IsTraffic) continue;
                bool In(float ahead, float side) => box.From < ahead + front && box.To > ahead - front && box.Low < side + half && box.High > side - half;
                if (In(moved, left) && !In(0, mine)) return true;
            }
            return false;
        }

        void Look(Car car, IReadOnlyList<InTheRoad> others, IReadOnlyList<(Vector2 at, Vector2 going)> people)
        {
            _boxes.Clear();
            foreach (var one in others) Add(car, one.At, one.Yaw, one.Going, one.HalfWide, one.HalfLong, null, one.Siren);
            foreach (var one in _here)
                if (one != car)
                {
                    // With whatever's been put out around it. That's on the road's side, which is on the left of anybody parked on the right.
                    var trip = one.Trip;
                    var ahead = Ahead(one.Yaw);
                    var at = one.At + ahead * ((trip.Before - trip.Behind) / 2) + new Vector2(-ahead.Y, ahead.X) * (trip.Beside / 2);
                    Add(car, at, one.Yaw, ahead * one.Speed, trip.HalfWide + trip.Beside / 2, trip.HalfLong + (trip.Before + trip.Behind) / 2, one, false);
                }
            foreach (var (at, going) in people)
                if (Vector2.Distance(at, car.At) < SeesPeople && Place(car, at, out float ahead, out float left, out _))
                {
                    var side = Left(car);
                    float drift = Vector2.Dot(going, side) * 0.7f; // where they'll be in a moment
                    _boxes.Add(new Box { From = ahead - 0.35f, To = ahead + 0.35f, Low = left - 0.35f + Math.Min(0, drift), High = left + 0.35f + Math.Max(0, drift), IsPerson = true, At = at, Going = going });
                }
        }

        void Add(Car car, Vector2 at, float yaw, Vector2 going, float halfWide, float halfLong, Car other, bool siren)
        {
            float away = Vector2.Distance(at, car.At);
            if (away > (siren ? SirenWithin + 5 : SeesComing + 5)) return;
            if (siren)
            {
                bool placed = Place(car, at, out float on, out float over, out _);
                _boxes.Add(new Box { From = (placed ? on : away) - halfLong, To = (placed ? on : away) + halfLong, Low = over - halfWide, High = over + halfWide, Siren = true, Going = going, At = at });
                return;
            }
            if (!Place(car, at, out float ahead, out float left, out float roadYaw)) return;
            float turn = (yaw - roadYaw) * MathF.PI / 180, sin = Math.Abs(MathF.Sin(turn)), cos = Math.Abs(MathF.Cos(turn));
            float deep = halfLong * cos + halfWide * sin, wide = halfWide * cos + halfLong * sin;
            float way = roadYaw * MathF.PI / 180, speed = Vector2.Dot(going, new Vector2(MathF.Sin(way), MathF.Cos(way))) * car.Way;
            if (ahead > SeesTo && speed > -0.5f || ahead < -12) return;
            bool crosses = sin > 0.7f && (other != null || going.Length() > 1);
            if (!crosses && Math.Abs(left) - wide > Road.Half + 1) return;
            _boxes.Add(new Box
            {
                From = ahead - deep, To = ahead + deep, Low = left - wide, High = left + wide, Speed = speed, Crosses = crosses, IsTraffic = other != null, Car = other, At = at, Going = going,
            });
        }

        /// <summary>How far on a spot is, by the road, and how far to the left of the middle. False if this road doesn't go by it.</summary>
        static bool Place(Car car, Vector2 at, out float ahead, out float left, out float yaw)
        {
            float best = float.MaxValue;
            (ahead, left, yaw) = (0, 0, 0);
            // Along the road from here, a bit at a time, since it bends, and crosses itself.
            for (float on = -12; on <= SeesComing; on += 3)
            {
                float along = car.Trip.Along + car.Way * on;
                float far = Vector2.DistanceSquared(Road.At(along, 0), at);
                if (far < best) (best, ahead) = (far, on);
            }
            if (best > 14 * 14) return false;
            for (int i = 0; i < 2; i++)
            {
                float along = car.Trip.Along + car.Way * ahead;
                yaw = Road.YawAt(along);
                float turn = yaw * MathF.PI / 180;
                var off = at - Road.At(along, 0);
                ahead += car.Way * Vector2.Dot(off, new Vector2(MathF.Sin(turn), MathF.Cos(turn)));
                left = Vector2.Dot(off, new Vector2(-MathF.Cos(turn), MathF.Sin(turn)));
            }
            return true;
        }

        static Vector2 Ahead(float yaw)
        {
            float turn = yaw * MathF.PI / 180;
            return new Vector2(MathF.Sin(turn), MathF.Cos(turn));
        }

        static float Toward(float from, float to, float most) => Math.Abs(to - from) <= most ? to : from + Math.Sign(to - from) * most;

        /// <summary>
        /// A van's run into one, going this fast. It gets shoved over, and stands there a moment. False if there's no such car, or it's only just been hit.
        /// </summary>
        public bool Bump(TripKind kind, int id, Vector2 from, Vector2 going)
        {
            if (Find(kind, id) is not { Here: true } car || car.Stunned > 1) return false;
            float hard = Math.Min(10, (going - Ahead(car.Yaw) * car.Speed).Length());
            if (hard < 1) return false;
            car.Knocked = Math.Clamp(Vector2.Dot(going, Left(car)) * 0.12f, -1, 1);
            (car.Stunned, car.Speed) = (0.8f + hard * 0.15f, 0);
            car.Bumps++;
            return true;
        }

        /// <summary>Whichever of them is at a spot on the map, if one is.</summary>
        public Car At(Vector2 at, float margin = 0)
        {
            foreach (var car in _here)
            {
                var ahead = Ahead(car.Yaw);
                var off = at - car.At;
                if (Math.Abs(Vector2.Dot(off, ahead)) < car.Trip.HalfLong + margin && Math.Abs(Vector2.Dot(off, new Vector2(ahead.Y, -ahead.X))) < car.Trip.HalfWide + margin) return car;
            }
            return null;
        }
    }
}
