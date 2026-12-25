using System;
using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;
using V2 = System.Numerics.Vector2;

namespace WhileYouWereOut.Play
{
    /// <summary>Everything on the street that drives, players' vans, police cars, and crews' trucks, and what people on foot do about them and about each other.</summary>
    public sealed class Traffic
    {
        readonly Neighborhood _street;
        readonly Dictionary<int, V2> _was = new Dictionary<int, V2>();
        readonly List<Oncoming> _vans = new List<Oncoming>(); // players' own, which are all that knocks cones over
        readonly List<Wheels> _whose = new List<Wheels>(); // each of _others
        readonly List<Oncoming> _all = new List<Oncoming>(), _others = new List<Oncoming>();
        readonly Dictionary<Wheels, V2> _wheelsWere = new Dictionary<Wheels, V2>();
        readonly List<Wheels> _left = new List<Wheels>();
        readonly List<Stroller> _people = new List<Stroller>();
        readonly List<Oncoming> _mostly = new List<Oncoming>();
        readonly Passing _passing = new Passing();
        readonly Func<V2, V2, bool> _isBlocked;
        readonly Func<int, HouseLayout> _houses;

        public Traffic(Neighborhood street)
        {
            _street = street;
            _houses = lot => lot < _street.Lots.Count ? _street.Lots[lot].House : null;
            _isBlocked = (a, b) =>
            {
                var to = new Vector3(b.X, 0, b.Y);
                return _street.HitsCar(to) || _street.HitsMoving(to) || _street.CoverAt(to) == Cover.Building || Fence.IsInTheWay(a, b, _houses);
            };
        }

        /// <summary>Where they all are now. walker is whoever's playing, if they're out on the street.</summary>
        public void Run(StreetPlayer walker, float dt)
        {
            _vans.Clear();
            void Add(int key, Vector3 at, float yaw)
            {
                var here = new V2(at.x, at.z);
                // One that's jumped to somewhere else didn't drive there.
                var going = dt > 0 && _was.TryGetValue(key, out var was) && V2.Distance(was, here) < 3 ? (here - was) / dt : V2.Zero;
                _was[key] = here;
                _vans.Add(new Oncoming(here, yaw, going));
            }
            const int Mine = int.MinValue;
            if (walker) Add(Mine, walker.VanAt, walker.VanYaw);
            else if (_street.Passersby && _street.Passersby.JobVan is { } parked) Add(Mine, parked.At, parked.Yaw);
            else _was.Remove(Mine);
            if (_street.Passersby)
                foreach (var (key, at, yaw) in _street.Passersby.VansOut()) Add(key, at, yaw);
            _others.Clear();
            _whose.Clear();
            foreach (var wheels in Wheels.All)
            {
                var at = _street.transform.InverseTransformPoint(wheels.transform.position);
                var here = new V2(at.x, at.z);
                var going = dt > 0 && _wheelsWere.TryGetValue(wheels, out var was) && V2.Distance(was, here) < 3 ? (here - was) / dt : V2.Zero;
                _wheelsWere[wheels] = here;
                // They get moved after this, so it's where they're about to be.
                _whose.Add(wheels);
                _others.Add(new Oncoming(here + going * dt, wheels.transform.eulerAngles.y - _street.Turn, going, wheels.HalfWide, wheels.HalfLong));
            }
            _left.Clear();
            foreach (var wheels in _wheelsWere.Keys) if (!wheels || !wheels.isActiveAndEnabled) _left.Add(wheels);
            foreach (var wheels in _left) _wheelsWere.Remove(wheels);
            _all.Clear();
            _all.AddRange(_vans);
            _all.AddRange(_others);

            _passing.Step(_people, _isBlocked, dt); // from where they were a moment ago
            _people.Clear();
            // Whoever's playing goes where they like, so it's everybody else who steps around them. (Issue 84)
            if (walker && !walker.InVan) Stand(StepOf(Mine), _street.transform.InverseTransformPoint(walker.Feet), Grownup);
            if (_street.Passersby)
                foreach (var (key, feet) in _street.Passersby.PeopleOut()) Stand(StepOf(key), _street.transform.InverseTransformPoint(feet), Grownup);
        }

        readonly Dictionary<int, Sidestep> _players = new Dictionary<int, Sidestep>();
        Sidestep StepOf(int player) => _players.TryGetValue(player, out var step) ? step : _players[player] = new Sidestep();

        /// <summary>Whether a police car or a crew's truck is here, for your van to run into. (Issue 22)</summary>
        public bool HitsOther(Vector3 p)
        {
            var at = new V2(p.x, p.z);
            for (int i = 0; i < _others.Count; i++)
                if (_others[i].Covers(at))
                {
                    JustHit = i < _whose.Count ? _whose[i] : null;
                    return true;
                }
            return false;
        }

        /// <summary>The last thing HitsOther found.</summary>
        public Wheels JustHit;

        /// <summary>
        /// Where a police car on its way to a call goes, around whatever's in the road. When it gets there's settled already, so it only ever
        /// moves over. Turn is how much it's steering. (Issue 22)
        /// </summary>
        public Vector3 Swerved(Vector3 at, float yaw, Wheels own, out float turn)
        {
            var (along, left) = Road.From(at.x, at.z);
            int way = Mathf.Cos((yaw - Road.YawAt(along)) * Mathf.Deg2Rad) < 0 ? -1 : 1;
            _mostly.Clear();
            _mostly.AddRange(_vans);
            for (int i = 0; i < _others.Count; i++) if (i < _whose.Count && _whose[i] != own) _mostly.Add(_others[i]);
            foreach (var car in ParkedCars.Near(along)) if (_street.IsAtCurb(car)) _mostly.Add(new Oncoming(Road.At(car.Along, car.Left), Road.Turned(car.Along, car.Yaw), V2.Zero, car.HalfWide, car.HalfLong));
            float over = Swerve.Around(along, left, way, _mostly), soon = Swerve.Around(along + way, left, way, _mostly);
            turn = Mathf.Atan(over - soon) * way * Mathf.Rad2Deg;
            var to = Road.At(along, over);
            return new Vector3(to.X, at.y, to.Y);
        }

        /// <summary>Somebody on foot who's staying right where they are, for everybody else to go around.</summary>
        public void Stand(Sidestep step, Vector3 at, float half) => _people.Add(new Stroller(step.Id, step.Id, at.ToRules(), half, stays: true));

        // From the middle of somebody to their side.
        public const float Grownup = 0.32f, Child = 0.26f, Dog = 0.25f;

        /// <summary>Where somebody's drawn, on the street, so that they're never under a van or in the middle of somebody else. They say something
        /// about it if it was close, and dive if they've got a body that knows how. with is whoever they're out with, stays is for somebody who's
        /// busy, own is a truck they work out of, which they know their way around, and unseen is how fast a van has to be for them to miss it.</summary>
        public Vector3 Dodge(Sidestep step, Vector3 at, float dt, out bool leaps, string says = "gasp", RobberBody body = null, int with = 0, bool stays = false, bool heels = false, Vector3? own = null, float unseen = float.MaxValue)
        {
            leaps = false;
            if (_people.Count > 500) _people.Clear(); // nobody's running the street
            _people.Add(new Stroller(step.Id, with != 0 ? with : step.Id, at.ToRules(), heels ? Dog : body && body.Size < 1 ? Child : Grownup, stays, heels));
            var aside = _passing.Off(step.Id);
            at += new Vector3(aside.X, 0, aside.Y);
            var minds = _all;
            if (own is { } truck)
            {
                minds = _mostly;
                minds.Clear();
                foreach (var one in _all) if (V2.Distance(one.At, new V2(truck.x, truck.z)) > 0.5f) minds.Add(one);
            }
            if (unseen < float.MaxValue)
            {
                // Looking the other way. They'd have noticed a slow one, and it's only players who don't stop for them.
                minds = _mostly;
                minds.Clear();
                foreach (var one in _vans) if (one.Going.Length() < unseen) minds.Add(one);
                minds.AddRange(_others);
            }
            if (minds.Count == 0 && step.Off == V2.Zero) return at;
            if (step.Step(new V2(at.x, at.z), minds, _isBlocked, dt))
            {
                if (says != null) Sounds.Play(says, _street.transform.TransformPoint(at + Vector3.up * 1.5f));
                if (body) body.Dive(_street.transform.TransformDirection(new Vector3(step.Way.X, 0, step.Way.Y)));
            }
            leaps = step.Leaping;
            // A dive has its own way up and down.
            return at + new Vector3(step.Off.X, body && body.IsDiving ? 0 : step.Height, step.Off.Y);
        }

        /// <summary>Moves a cone on, on the map. True if a van just hit it.</summary>
        public bool Topple(Toppled cone, float size, float dt, V2 along = default, float reach = 0) => cone.Step(_vans, _isBlocked, size, dt, along, reach);

        /// <summary>The way out from in front of a car that's nearly here, for an animal, or null if there isn't one. (Issue 105)</summary>
        public Vector3? WayOut(Vector3 at) => Fright.WayOut(_all, new V2(at.x, at.z)) is { } way ? new Vector3(way.X, 0, way.Y) : (Vector3?)null;

        /// <summary>How far whoever's playing has to be shoved to be out of somebody else's van, or of a police car or a truck, on the street. Those aren't solid any other way, so they count standing still too.</summary>
        public Vector3 Shove(Vector3 at)
        {
            var from = new V2(at.x, at.z);
            var to = from;
            foreach (var van in _vans) if (van.Going.Length() > 0.2f) to = Sidestep.Out(to, van, 0.3f);
            if (at.y < 1) foreach (var one in _others) to = Sidestep.Out(to, one, 0.3f); // and not up on top of one
            return new Vector3(to.X - from.X, 0, to.Y - from.Y);
        }
    }
}
