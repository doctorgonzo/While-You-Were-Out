using System;
using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;
using V2 = System.Numerics.Vector2;

namespace WhileYouWereOut.Play
{
    /// <summary>Every van that somebody's driving or has left on the street, and what people on foot do about them.</summary>
    public sealed class Traffic
    {
        readonly Neighborhood _street;
        readonly Dictionary<int, V2> _was = new Dictionary<int, V2>();
        readonly List<Oncoming> _vans = new List<Oncoming>();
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
        }

        /// <summary>Where somebody's drawn, on the street, so that they're never under a van. They say something about it if it was close,
        /// and dive if they've got a body that knows how.</summary>
        public Vector3 Dodge(Sidestep step, Vector3 at, float dt, out bool leaps, string says = "gasp", RobberBody body = null)
        {
            leaps = false;
            if (_vans.Count == 0 && step.Off == V2.Zero) return at;
            if (step.Step(new V2(at.x, at.z), _vans, _isBlocked, dt))
            {
                if (says != null) Sounds.Play(says, _street.transform.TransformPoint(at + Vector3.up * 1.5f));
                if (body) body.Dive(_street.transform.TransformDirection(new Vector3(step.Way.X, 0, step.Way.Y)));
            }
            leaps = step.Leaping;
            // A dive has its own way up and down.
            return at + new Vector3(step.Off.X, body && body.IsDiving ? 0 : step.Height, step.Off.Y);
        }

        /// <summary>Moves a cone on, on the map. True if a van just hit it.</summary>
        public bool Topple(Toppled cone, float size, float dt) => cone.Step(_vans, _isBlocked, size, dt);

        /// <summary>How far whoever's playing has to be shoved to be out of somebody else's van, on the street.</summary>
        public Vector3 Shove(Vector3 at)
        {
            var from = new V2(at.x, at.z);
            var to = from;
            foreach (var van in _vans) if (van.Going.Length() > 0.2f) to = Sidestep.Out(to, van, 0.3f);
            return new Vector3(to.X - from.X, 0, to.Y - from.Y);
        }
    }
}
