using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The police after a van. They're faster than it is on a straight, and slower round a bend. One car starts, and another comes from the
    /// other way and tries to block the road. A van that's stopped with one of them beside it gets its door opened. Out of their sight for
    /// long enough, it's got away. Whoever runs the street moves this along, and everybody's told where the cars are. (docs/plan-cops.md)
    /// </summary>
    public sealed class CarChase
    {
        /// <summary>The van does 10, and takes about 2 seconds to get there.</summary>
        public const float Top = 10.9f, Corner = 5;

        const float Burst = 12.8f, Pulls = 3.4f, Brakes = 9, Turns = 4.5f, TurnsMost = 2.2f, Lane = 1; // m/s a second, twice, meters, and radians a second
        public const float SeesByDay = 85, SeesInDark = 60; // by the van's own headlights

        /// <summary>Seconds out of sight till they've lost a van, or somebody on foot.</summary>
        public const float LosesVan = 3.5f, LosesFeet = 6;

        const float LosesFeetAt = 30, StartsWithin = 20, ComesWithin = 30, Looks = 0.2f, RoundBend = 9;

        /// <summary>A van going slower than this for this long, with one of them this near, is as good as stopped.</summary>
        public const float Crawls = 1.2f, StillFor = 1, BoxedWithin = 8;

        /// <summary>How long they pull at the door for.</summary>
        public const float Drags = 1.5f;

        const float GetsAway = 2, HeldTo = 5, GetsOutWithin = 12, DoorReach = 1.9f, Catches = 1.2f, FindsVan = 4, StandsOver = 3;
        const float BackupAfter = 10, BlocksAt = 60, BlocksFor = 7, BlocksAgain = 20, LeavesAt = 7, LeavesFor = 90;

        public enum Ending { Going, Lost, InVan, OnFoot }

        /// <summary>What the street knows about whoever they're after.</summary>
        public struct Quarry
        {
            public bool Driving, Gone; // gone is their game not having said anything for a while
            public Vector2 Van;
            public float VanYaw;
            public Vector2? Feet; // null in the van, or indoors
            public float Height; // of their feet, which can be a floor or two up at a storage lot
        }

        public enum CopIs { InCar, Out, GoingBack }

        public sealed class Car
        {
            public int Id;
            public Vector2 At, CopAt;
            public float Yaw, Speed, CopYaw, CopSpeed, CopY; // the last is how high up they are, at a storage lot
            public CopIs Cop;

            /// <summary>Has them by the door, or in cuffs.</summary>
            public bool Holds;

            /// <summary>Across the road.</summary>
            public bool Blocks;

            internal bool IsBackup;
            internal float Wait, Held, BlockedFor, Rests, Stuck, Plans;
            internal float? CutsOff; // where it's going to be in front of the van
            internal Stride Stride;
            internal Vector2 Way;
            internal readonly WayRound Around = new WayRound();
            public Vector2 Eyes => Cop == CopIs.InCar ? At : CopAt;
        }

        readonly List<Car> _cars = new List<Car>();
        readonly int _most;
        Vector2 _seenAt, _sampled, _middle;
        float _seenAlong, _sampledFor, _still, _looked, _waited, _since, _over;
        int _seenWay = 1;

        // Where the backup thinks it went, once nobody can see it: the other way at the first turning after that.
        float _otherAlong;
        int _otherWay;
        bool _split;
        bool _started, _met, _sees;

        public IReadOnlyList<Car> Cars => _cars;
        public Ending End { get; private set; }

        /// <summary>One of them can see whoever they're after.</summary>
        public bool Sees => _sees;

        /// <summary>They had them, and now none of them can see where they went.</summary>
        public bool IsBlind => _met && !_sees;

        /// <summary>Seconds since any of them last could.</summary>
        public float Unseen { get; private set; }

        /// <summary>They've got to the van with nobody at the wheel, so everything in it is theirs.</summary>
        public bool HasVan { get; private set; }

        /// <summary>How fast the van's going, forward or not.</summary>
        public float VanSpeed { get; private set; }

        /// <summary>The van's been seen pulling away. Until then they're only running back to their car.</summary>
        public bool Started => _started;

        public bool Over => End != Ending.Going;

        /// <summary>Everybody's gone home.</summary>
        public bool Done => Over && _cars.Count == 0;

        /// <summary>One of them's got somebody in the back now, so it's not part of this any more. (JailRide)</summary>
        public void Drop(int id) => _cars.RemoveAll(c => c.Id == id);

        /// <param name="people">How many are in the van. A full one gets a third car.</param>
        public CarChase(int people = 1) => _most = people > 2 ? 3 : 2;

        /// <summary>The cars from another one, after the same van.</summary>
        public void Take(CarChase other)
        {
            foreach (var car in other._cars) if (_cars.Count < _most) _cars.Add(car);
            other._cars.Clear();
        }

        /// <param name="wait">Seconds until whoever drives it is back behind the wheel.</param>
        public Car Join(int id, Vector2 at, float yaw, float wait = 0, bool backup = false)
        {
            var car = new Car { Id = id, At = at, Yaw = yaw, Wait = wait, IsBackup = backup };
            _cars.Add(car);
            return car;
        }

        /// <summary>Whether anybody they caught is waiting for a car. Nobody leaves them there on their own.</summary>
        public Func<bool> Stays = () => false;

        /// <summary>The same as StreetChases has.</summary>
        public Func<Vector2, Vector2, bool> IsFenced = (_, _) => false;

        /// <param name="more">Asked for another car, given the van and which way along the road it's going. It may not have one.</param>
        /// <param name="isNear">Whether anybody's close enough to see one of them drive off.</param>
        public void Run(float dt, bool dark, Quarry them, Func<Vector2, bool> isSolid, Func<Vector2, int, (int id, Vector2 at, float yaw)?> more = null, Func<Vector2, bool> isNear = null)
        {
            if (Over)
            {
                Leave(dt, isSolid, isNear);
                return;
            }
            if (them.Gone)
            {
                Finish(Ending.InVan); // turning the game off isn't a way out of it
                return;
            }
            if (!_started)
            {
                foreach (var car in _cars) car.Wait -= dt;
                if (them.Driving) (_started, _sampled, _middle) = (true, them.Van, them.Van);
                else if ((_waited += dt) > StartsWithin) Finish(Ending.Lost);
                if (!_started) return;
            }
            Measure(them, dt);
            _since += dt;
            // Indoors, there's still the van.
            if ((them.Driving ? them.Van : them.Feet ?? (HasVan ? (Vector2?)null : them.Van)) is not { } after)
            {
                Finish(Ending.Lost);
                return;
            }
            Look(dt, dark, after, them, isSolid);
            if (_met ? Unseen > (them.Driving ? LosesVan : LosesFeet) : _since > ComesWithin)
            {
                Finish(Ending.Lost);
                return;
            }
            if (more != null && _cars.Count < _most && (_cars.Count == 0 || _since > BackupAfter * _cars.Count) && more(them.Van, _seenWay) is { } joins)
                Join(joins.id, joins.at, joins.yaw, 0, _cars.Count > 0);
            foreach (var car in _cars)
            {
                if (car.Wait > 0) car.Wait -= dt;
                else if (car.Cop == CopIs.InCar) Drive(car, them, after, dt);
                else Run(car, them, after, dt, isSolid);
                if (Over) return;
            }
        }

        void Finish(Ending how) => End = how;

        /// <summary>They've been told to leave it.</summary>
        public void CallOff()
        {
            if (!Over) Finish(Ending.Lost);
        }

        void Measure(Quarry them, float dt)
        {
            // Their game says where it is a few times a second, so it's measured over a bit longer than that.
            if ((_sampledFor += dt) >= 0.4f)
            {
                VanSpeed = Vector2.Distance(_sampled, them.Van) / _sampledFor;
                (_sampled, _sampledFor) = (them.Van, 0);
            }
            _still = VanSpeed < Crawls ? _still + dt : 0;
        }

        void Look(float dt, bool dark, Vector2 after, Quarry them, Func<Vector2, bool> isSolid)
        {
            Unseen = _sees ? 0 : Unseen + dt;
            if ((_looked -= dt) > 0) return;
            _looked = Looks;
            float reach = them.Driving ? dark ? SeesInDark : SeesByDay : LosesFeetAt;
            _sees = false;
            foreach (var car in _cars)
            {
                if (car.Wait > 0) continue;
                _sees |= Vector2.Distance(car.Eyes, after) < reach && !Hidden(car.Eyes, after, them.Driving);
                // Nobody in it, but it's still their van.
                if (!them.Driving && !HasVan) _sees |= Vector2.Distance(car.Eyes, them.Van) < reach && !Hidden(car.Eyes, them.Van, true);
            }
            // Nobody sees a van over a corner lot, with the trees and the fences. It's gone once it's round the bend.
            bool Hidden(Vector2 from, Vector2 to, bool van) => StreetChases.Hidden(from, to, van ? at => Math.Abs(Road.From(at.X, at.Y).left) > RoundBend && !StorageLot.Contains(at.X, at.Y) || isSolid(at) : isSolid);
            float along = Road.From(after.X, after.Y).along;
            if (_sees || !_met)
            {
                // Which way they're going, or it's over the radio.
                var moved = after - _seenAt;
                if (moved.Length() is > 0.3f and < 15) _seenWay = Vector2.Dot(moved, Ahead(Road.YawAt(along))) < 0 ? -1 : 1;
                (_seenAt, _seenAlong) = (after, along);
                (_otherAlong, _otherWay, _split) = (along, _seenWay, false);
                _met |= _sees;
            }
            else
            {
                // They keep on the way it was going, and hope.
                float was = _seenAlong;
                Guess(ref _seenAlong, ref _seenWay);
                _seenAt = Road.At(_seenAlong, 0);
                if (_split) Guess(ref _otherAlong, ref _otherWay);
                else if (_cars.Count > 1 && Turning(was, _seenWay) is { } other) (_otherAlong, _otherWay, _split) = (other.along, other.way, true);
                else (_otherAlong, _otherWay) = (_seenAlong, _seenWay);
            }
        }

        static void Guess(ref float along, ref int way)
        {
            if (Road.Step(along, way, 9 * Looks) is { } on) (along, way) = on;
        }

        /// <summary>The other way it could have gone, if there's a turning in the next bit of road.</summary>
        static (float along, int way)? Turning(float along, int way)
        {
            bool Passes(float at) => Road.SideAt(at) == Road.SideAt(along) && (at - along) * way is >= 0 and < 9 * Looks;
            foreach (var junction in Road.Junctions)
            {
                if (Passes(junction.A)) return (junction.B, Road.SideAt(junction.B) is { } side && junction.B > side.Starts + side.Length / 2 ? -1 : 1);
                // Out of a side road, it's the way Step wouldn't go.
                if (Passes(junction.B) && Road.Step(junction.B - way * 0.01f, way, 0.1f) is { } on && Road.SideAt(on.along) == Road.SideAt(junction.A)) return (junction.A, -on.way);
            }
            if (!Road.IsMain(along)) return null;
            int square = Road.StreetAt(along) / Road.Sides;
            if (Passes(Road.CrossingIn(square))) return (Road.CrossingOut(square), 1);
            if (Passes(Road.CrossingOut(square))) return (Road.CrossingIn(square), -1);
            return null;
        }

        /// <summary>Whether it's still worth going on to where it was going. Changing its mind halfway there only wastes the time it had.</summary>
        bool StillInTime(float car, float spot)
        {
            float far = ShortWay.Far(car, spot), theirs = ShortWay.Far(_seenAlong, spot);
            return far > 15 && theirs > 15 && ShortWay.On(_seenAlong, spot, 1).way == _seenWay && far / Top < theirs / Math.Max(VanSpeed, 5);
        }

        /// <summary>
        /// Somewhere up the road that it can get to well before the van does. There's only one of those if there's a shorter way round, or it's
        /// in front already. Null if all there is to do is go after it.
        /// </summary>
        float? CutOff(float car, float van)
        {
            for (float on = 45; on <= 240; on += 15)
            {
                if (!(Road.Step(van, _seenWay, on) is { } there)) return null;
                float far = ShortWay.Far(car, there.along);
                // Not by driving through the van to get there.
                if (far / Top + 2 < on / Math.Max(VanSpeed, 5) && far < ShortWay.Far(car, van) + on - 5) return there.along;
            }
            return null;
        }

        // At the wheel

        void Drive(Car car, Quarry them, Vector2 after, float dt)
        {
            float away = Vector2.Distance(car.At, after), toVan = Vector2.Distance(car.At, them.Van);
            bool stops = _sees && (them.Driving ? _still > StillFor && away < BoxedWithin : away < GetsOutWithin || !HasVan && toVan < BoxedWithin);
            if (stops)
            {
                car.Blocks = false;
                Roll(car, 0, dt, them.Van);
                if (car.Speed > 0.5f) return;
                var right = Right(car.Yaw);
                float side = Vector2.Dot(after - car.At, right) < 0 ? -1 : 1;
                (car.Cop, car.Speed, car.CopAt, car.CopYaw, car.Held, car.Stride) = (CopIs.Out, 0, car.At + right * side * 1.5f, car.Yaw, 0, default);
                return;
            }
            float along = Road.From(car.At.X, car.At.Y).along;
            if (Block(car, them, along, dt)) return;
            var van = Ahead(them.VanYaw);
            if (them.Driving && _sees && away < 9)
            {
                // Up beside it on whichever side there's room, and then in front.
                float past = Vector2.Dot(car.At - them.Van, van), left = Road.From(them.Van.X, them.Van.Y).left;
                var side = Right(them.VanYaw);
                // In front of it, or behind one that's hardly moving: that's where they want to be. They stop there and wait for it to.
                if (VanSpeed < (past > 3 ? HeldTo : Crawls) && Math.Abs(Vector2.Dot(car.At - them.Van, side)) < 2.6f)
                {
                    Roll(car, 0, dt, them.Van);
                    return;
                }
                if (Math.Abs(Road.From(them.Van.X + side.X, them.Van.Y + side.Y).left) > Math.Abs(left)) side = -side;
                Steer(car, past < 3 ? them.Van + van * (past + 6) + side * 2.5f : them.Van + van * (past + 6), past > 4 ? VanSpeed * 0.6f : Burst, dt, them.Van, them.VanYaw);
                return;
            }
            float seen = car.IsBackup && !_sees ? _otherAlong : _seenAlong, far = ShortWay.Far(along, seen);
            if (far < 10 && seen != _seenAlong)
            {
                // Nothing down here either.
                var (on, onWay) = (seen, _otherWay);
                if (Road.Step(seen, _otherWay, 10) is { } more) (on, onWay) = more;
                Steer(car, Road.At(on, -onWay * Lane), Top, dt, them.Van, them.VanYaw);
                return;
            }
            if (far < 10)
            {
                Steer(car, _seenAt, _still > 0 ? 5 : Top, dt, them.Van, them.VanYaw);
                return;
            }
            if (!car.IsBackup || !them.Driving) car.CutsOff = null;
            else if ((car.Plans -= dt) <= 0)
            {
                car.Plans = 0.5f;
                if (!(car.CutsOff is { } spot && StillInTime(along, spot))) car.CutsOff = _sees && VanSpeed > 3 ? CutOff(along, _seenAlong) : null;
            }
            float goes = car.CutsOff ?? seen;
            var (next, way) = ShortWay.On(along, goes, 5 + car.Speed * 0.35f);
            // They slow down for a bend before they're in it.
            var (then, thenWay) = ShortWay.On(along, goes, 6 + car.Speed * 0.6f);
            float bend = Math.Abs(Apart(car.Yaw, Road.Turned(then, thenWay > 0 ? 90 : 270)));
            // Round the end of their own roadblock, the same as everybody else.
            bool squeeze = _cars.Any(c => c != car && Vector2.Distance(c.At, car.At) < 24 && (c.Blocks || c.Speed < 1) && Vector2.Dot(c.At - car.At, Ahead(car.Yaw)) > 0);
            // On the other side, if there's somebody's car parked on this one.
            int by = squeeze && ParkedCars.Near(next).Any(c => Math.Sign(c.Left) == -way && Math.Abs(c.Along - next) < 9) ? way : -way;
            Steer(car, Road.At(next, by * (squeeze ? 3.5f : Lane)), bend > 25 ? Corner : squeeze ? 8 : Top, dt, them.Van, them.VanYaw);
        }

        /// <summary>Whether a van that kept going would come by there. Waiting for it down a side road it's driving past is no use to anybody.</summary>
        bool Passes(float van, float gap, float spot) =>
            Road.IsMain(van) && Road.IsMain(spot) || Road.Step(van, _seenWay, gap) is { } on && Road.SideAt(on.along) == Road.SideAt(spot) && Math.Abs(on.along - spot) < 15;

        /// <summary>One that's got ahead of the van stops across the road, with just about room to squeeze by at either end.</summary>
        bool Block(Car car, Quarry them, float along, float dt)
        {
            car.Rests -= dt;
            float vanAlong = Road.From(them.Van.X, them.Van.Y).along, gap = ShortWay.Far(vanAlong, along);
            bool coming = them.Driving && VanSpeed > 3 && gap > 0.5f && ShortWay.On(vanAlong, along, 1).way == _seenWay && Passes(vanAlong, gap, along);
            if (!car.Blocks)
            {
                if (!car.IsBackup || car.Rests > 0 || !coming || gap > BlocksAt || gap < 12 || !_sees) return false;
                (car.Blocks, car.BlockedFor) = (true, 0);
            }
            car.BlockedFor += dt;
            var past = Vector2.Dot(them.Van - car.At, Ahead(them.VanYaw));
            if (car.BlockedFor > BlocksFor || past > 1 && gap < 20 || !them.Driving)
            {
                (car.Blocks, car.Rests) = (false, BlocksAgain);
                return false;
            }
            Roll(car, 0, dt, them.Van);
            float across = Road.Turned(along, 0), turn = Apart(car.Yaw, across);
            if (Math.Abs(turn) > 90) turn = Apart(car.Yaw, across + 180);
            car.Yaw += Math.Clamp(turn, -110 * dt, 110 * dt);
            // Into the middle, so there's as much room on one side as on the other.
            var middle = Road.At(along, 0) - car.At;
            if (middle.Length() > 0.05f) car.At += middle * Math.Min(1, 1.5f * dt);
            return true;
        }

        /// <summary>Turns toward a spot as sharply as a car can, slowing down for it, and moves on. It never drives into the van: that's what the van's for.</summary>
        void Steer(Car car, Vector2 to, float fastest, float dt, Vector2 van, float vanYaw)
        {
            var way = to - car.At;
            float turn = way.Length() < 0.5f ? 0 : Apart(car.Yaw, Bearing(way)), sharp = Math.Clamp((Math.Abs(turn) - 10) / 50, 0, 1);
            float want = fastest + (Math.Min(fastest, Corner) - fastest) * sharp;
            if (Math.Abs(turn) > 80) want = Math.Min(want, 4);
            car.Speed = want > car.Speed ? Math.Min(want, car.Speed + Pulls * dt) : Math.Max(want, car.Speed - Brakes * dt);
            float most = Math.Min(car.Speed / Turns, TurnsMost) * dt * 180 / MathF.PI, yaw = car.Yaw + Math.Clamp(turn, -most, most);
            var at = Keep(car.At + Ahead(yaw) * car.Speed * dt);
            if (Bumps(car, at, yaw, van, vanYaw))
            {
                // Nose to tail with it, or with one of their own.
                car.Speed = Math.Max(0, Math.Min(car.Speed, VanSpeed) - Brakes * dt);
                at = Keep(car.At + Ahead(yaw) * car.Speed * dt);
                if (Bumps(car, at, yaw, van, vanYaw))
                {
                    car.Stuck += dt;
                    return;
                }
            }
            if (car.Speed > 3) car.Stuck = 0;
            (car.At, car.Yaw) = (at, (yaw + 360) % 360);
        }

        bool Bumps(Car car, Vector2 at, float yaw, Vector2 van, float vanYaw)
        {
            // Whatever it's touching already doesn't hold it there, as long as it's getting further away.
            bool Hits(Vector2 other, float otherYaw) => Parking.Overlap(at, yaw, other, otherYaw, 0.25f) &&
                (!Parking.Overlap(car.At, car.Yaw, other, otherYaw, 0.25f) || Vector2.Distance(at, other) < Vector2.Distance(car.At, other));
            return Hits(van, vanYaw) || car.Stuck < 1.5f && _cars.Any(c => c != car && Hits(c.At, c.Yaw)); // they sort it out between them
        }

        void Roll(Car car, float fastest, float dt, Vector2 van)
        {
            car.Speed = Math.Max(fastest, car.Speed - Brakes * dt);
            var at = Keep(car.At + Ahead(car.Yaw) * car.Speed * dt);
            if (Vector2.Distance(at, van) > 3.2f || Vector2.Distance(at, van) > Vector2.Distance(car.At, van)) car.At = at;
            else car.Speed = 0;
        }

        /// <summary>On the road, or a little over the curb.</summary>
        static Vector2 Keep(Vector2 at)
        {
            if (StorageLot.Contains(at.X, at.Y)) return at;
            var (along, left) = Road.From(at.X, at.Y);
            return Road.IsTarmac(at, 0.6f) ? at : Road.At(along, Math.Sign(left) * (Road.HalfAt(along) + 0.6f));
        }

        // Out of the car

        void Run(Car car, Quarry them, Vector2 after, float dt, Func<Vector2, bool> isSolid)
        {
            if (!them.Driving && !HasVan && (Vector2.Distance(car.CopAt, them.Van) < FindsVan || Vector2.Distance(car.At, them.Van) < BoxedWithin)) HasVan = true;
            bool gone = them.Driving && Vector2.Distance(car.CopAt, them.Van) > (VanSpeed > GetsAway ? DoorReach + 1 : BoxedWithin + 4);
            if (gone) car.Cop = CopIs.GoingBack;
            if (car.Cop == CopIs.GoingBack)
            {
                GoBack(car, Stride.FlatOut, dt, isSolid);
                return;
            }
            var to = after;
            if (them.Driving)
            {
                // Round to the nearest of its doors.
                var right = Right(them.VanYaw);
                to = them.Van + Ahead(them.VanYaw) * 0.9f + right * (Vector2.Dot(car.CopAt - them.Van, right) < 0 ? -1.4f : 1.4f);
                car.Holds = Vector2.Distance(car.CopAt, to) < 0.6f || Vector2.Distance(car.CopAt, them.Van) < DoorReach && VanSpeed < GetsAway;
                if (car.Holds)
                {
                    (car.CopSpeed, car.CopYaw) = (0, Bearing(them.Van - car.CopAt));
                    if ((car.Held += dt) >= Drags) Finish(Ending.InVan);
                    return;
                }
                car.Held = 0;
            }
            else if (Vector2.Distance(car.CopAt, after) < Catches && them.Feet != null && Math.Abs(car.CopY - them.Height) < StreetChases.ReachesUp)
            {
                (car.Holds, car.CopSpeed) = (true, 0);
                Finish(Ending.OnFoot);
                return;
            }
            else if (!_sees) to = _seenAt; // where they last were
            Step(car, to, car.Stride.Toward(car.Way), dt, isSolid, them.Driving ? 0 : them.Height);
        }

        void GoBack(Car car, float speed, float dt, Func<Vector2, bool> isSolid)
        {
            car.Holds = false;
            if (Vector2.Distance(car.CopAt, car.At) > 1.7f && (car.Held += dt) < 20)
            {
                Step(car, car.At, speed, dt, isSolid);
                return;
            }
            (car.Cop, car.Wait, car.Held) = (CopIs.InCar, 0.6f, 0);
        }

        void Step(Car car, Vector2 to, float speed, float dt, Func<Vector2, bool> isSolid, float height = 0)
        {
            var was = car.CopAt;
            if (!StreetChases.Climb(ref car.CopAt, ref car.CopY, ref car.CopYaw, ref to, height, speed * dt)) StreetChases.Walk(ref car.CopAt, ref car.CopYaw, car.Around.Toward(car.CopAt, to, dt, isSolid, IsFenced), speed, dt, isSolid, IsFenced);
            car.CopSpeed = speed;
            car.Way = car.CopAt - was;
            car.Stride.Went(car.Way, dt);
        }

        // Afterwards

        void Leave(float dt, Func<Vector2, bool> isSolid, Func<Vector2, bool> isNear)
        {
            _over += dt;
            bool stands = End != Ending.Lost && (_over < StandsOver || Stays());
            foreach (var car in _cars.ToList())
            {
                car.Blocks = false;
                if (stands)
                {
                    car.Speed = car.CopSpeed = 0;
                    continue;
                }
                if (car.Cop != CopIs.InCar)
                {
                    GoBack(car, 2.4f, dt, isSolid);
                    continue;
                }
                if ((car.Wait -= dt) > 0) continue;
                float along = Road.From(car.At.X, car.At.Y).along, ahead = Vector2.Dot(Ahead(car.Yaw), Ahead(Road.Turned(along, 90)));
                int way = ahead < 0 ? -1 : 1;
                // Back out to the main road, if that's not where they are.
                float next = along + way * 7;
                if (!Road.IsMain(along)) (next, way) = ShortWay.On(along, 0, 7);
                Steer(car, Road.At(next, -way * Lane), LeavesAt, dt, new Vector2(1e6f, 1e6f), 0);
                if (_over > LeavesFor || Road.IsMain(next) && next < Road.WestEnd || isNear?.Invoke(car.At) != true) _cars.Remove(car);
            }
        }

        static Vector2 Ahead(float yaw) => new Vector2(MathF.Sin(yaw * MathF.PI / 180), MathF.Cos(yaw * MathF.PI / 180));
        static Vector2 Right(float yaw) => new Vector2(MathF.Cos(yaw * MathF.PI / 180), -MathF.Sin(yaw * MathF.PI / 180));
        static float Bearing(Vector2 way) => MathF.Atan2(way.X, way.Y) * 180 / MathF.PI;

        /// <summary>How far to turn to get from one to the other, right or left.</summary>
        static float Apart(float from, float to) => ((to - from) % 360 + 540) % 360 - 180;
    }
}
