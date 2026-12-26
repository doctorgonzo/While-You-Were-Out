using System;
using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The cops walking people to their cells and back out. Where each one goes is settled before they set off, so every game works it out
    /// for itself, and only has to be told where it began and how long ago. (JailWalk, and docs/plan-seamless.md, step 4)
    /// </summary>
    public sealed class JailEscorts : MonoBehaviour
    {
        const float StaysFor = 3; // seconds without hearing about one

        sealed class Escort
        {
            public OnlineHouse.WalkText Told;
            public JailWalk Way;
            public RideClock Clock;
            public RobberBody Cop;
            public float Heard, StrideLeft;
            public Vector3 Last;
            public bool HasThem => Clock.Now < Way.Takes;
        }

        readonly Dictionary<int, Escort> _escorts = new Dictionary<int, Escort>();
        readonly List<int> _gone = new List<int>();
        Neighborhood _street;

        /// <summary>It's night, so they've got their flashlights out.</summary>
        public bool Dark { get; set; }

        public static JailEscorts Open(Transform on, Neighborhood street)
        {
            var escorts = new GameObject("Jail escorts").AddComponent<JailEscorts>();
            escorts.transform.SetParent(on, false);
            escorts._street = street;
            return escorts;
        }

        public void Hear(OnlineHouse.WalkText[] walks)
        {
            foreach (var now in walks ?? Array.Empty<OnlineHouse.WalkText>())
            {
                if (!_escorts.TryGetValue(now.id, out var escort))
                    _escorts[now.id] = escort = new Escort { Way = new JailWalk(new System.Numerics.Vector2(now.fromX, now.fromZ), now.cell, now.spot, now.isOut), Clock = new RideClock(now.so) };
                escort.Clock.Hear(now.so);
                (escort.Told, escort.Heard) = (now, _street.Passersby.News.Now);
            }
            _gone.Clear();
            foreach (int id in _escorts.Keys) if (walks == null || !Array.Exists(walks, w => w.id == id)) _gone.Add(id);
            foreach (int id in _gone) Forget(id);
        }

        void Forget(int id)
        {
            if (_escorts[id].Cop) Destroy(_escorts[id].Cop.gameObject);
            _escorts.Remove(id);
        }

        /// <summary>Before anybody's drawn, so whoever's being walked and whoever's walking them keep in step.</summary>
        public void Run(float dt)
        {
            _gone.Clear();
            foreach (var (id, escort) in _escorts)
            {
                // Yours isn't over till the server says so. A slow answer would have you in the cell, and back out of it with the next one.
                if (!escort.Told.mine && _street.Passersby.News.Now - escort.Heard > StaysFor)
                {
                    _gone.Add(id); // the server's gone
                    continue;
                }
                escort.Clock.Run(dt);
                ShowCop(id, escort, dt);
            }
            foreach (int id in _gone) Forget(id);
        }

        void ShowCop(int id, Escort escort, float dt)
        {
            if (!escort.Cop)
            {
                escort.Cop = new GameObject("Jail escort").AddComponent<RobberBody>();
                escort.Cop.transform.SetParent(transform, false);
                escort.Cop.Build($"{(id % 2 == 0 ? "male" : "female")}_police_officer_{1 + id % 3}");
                escort.Cop.EmptyHanded = true;
                escort.Cop.gameObject.SetActive(true); // they're built switched off
            }
            var (at, yaw) = escort.Way.CopAt(escort.Clock.Now);
            var world = OnMap(at);
            var flags = Dark && !Jail.IsInside(at) ? RobberFlags.Light : 0;
            escort.Cop.Show(new EntityState { Position = world.ToRules(), Yaw = yaw + _street.Turn, State = (int)flags }, dt);
            float moved = Vector3.Distance(world, escort.Last);
            escort.Last = world;
            if (moved > 1 || (escort.StrideLeft -= moved) > 0) return;
            escort.StrideLeft = 1.5f;
            Sounds.Play(RobberPlayer.Underfoot(world), world);
        }

        Vector3 OnMap(System.Numerics.Vector2 at) => _street.transform.TransformPoint(new Vector3(at.X, Jail.IsInside(at) ? 0.03f : 0, at.Y));

        /// <summary>Whether a gate's standing open for one of them. Nobody else gets through it.</summary>
        public bool Opens(int gate)
        {
            foreach (var escort in _escorts.Values) if (escort.Way.Opens(gate, escort.Clock.Now)) return true;
            return false;
        }

        /// <summary>Where somebody else is, if they're being walked right now.</summary>
        public bool Find(int key, out Vector3 at, out float yaw, out bool cuffed)
        {
            foreach (var escort in _escorts.Values)
                if (escort.Told.key == key && escort.HasThem) return Where(escort, out at, out yaw, out cuffed);
            (at, yaw, cuffed) = (default, 0, false);
            return false;
        }

        /// <summary>Where you are, if you're the one. It's for as long as the server says so, even if they've got you there already.</summary>
        public bool FindMine(out Vector3 at, out float yaw, out bool cuffed)
        {
            foreach (var escort in _escorts.Values)
                if (escort.Told.mine) return Where(escort, out at, out yaw, out cuffed);
            (at, yaw, cuffed) = (default, 0, false);
            return false;
        }

        bool Where(Escort escort, out Vector3 at, out float yaw, out bool cuffed)
        {
            var (on, heads) = escort.Way.At(escort.Clock.Now);
            (at, yaw, cuffed) = (OnMap(on), heads, !escort.Way.IsOut);
            return true;
        }
    }
}
