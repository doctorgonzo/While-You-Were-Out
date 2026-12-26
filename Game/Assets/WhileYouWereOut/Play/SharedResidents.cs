using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// People who've followed a burglar out of their own house, as the server has them, till they're back in it. The one at the job you're
    /// on is drawn by the job. (docs/plan-seamless.md)
    /// </summary>
    public sealed class SharedResidents : MonoBehaviour
    {
        sealed class Person
        {
            public Neighborhood.Lot Lot;
            public Transform Yard; // the lot, which stays when the house is swapped
            public RobberBody Body;
            public EntityState To, At;
            public float Heard;
        }

        const float SnapPast = 5, CatchUp = 12, GoneAfter = 4; // meters, then a second, then seconds

        readonly Dictionary<int, Person> _out = new();
        Neighborhood _street;

        public static SharedResidents For(Neighborhood street)
        {
            var residents = street.gameObject.GetComponent<SharedResidents>() ?? street.gameObject.AddComponent<SharedResidents>();
            residents._street = street;
            return residents;
        }

        public bool Shows(Neighborhood.Lot lot) => _out.Values.Any(p => p.Lot == lot);

        /// <summary>Whoever isn't on the list any more has gone in.</summary>
        public void Hear(OnlineHouse.ResidentText[] residents)
        {
            residents ??= System.Array.Empty<OnlineHouse.ResidentText>();
            foreach (int gone in _out.Keys.Where(l => !residents.Any(r => r.lot == l)).ToList()) Forget(gone);
            foreach (var r in residents)
            {
                if (r.lot < 0 || r.lot >= _street.Lots.Count) continue;
                var lot = _street.Lots[r.lot];
                if (_street.IsWithin(lot))
                {
                    Forget(r.lot);
                    continue;
                }
                var to = new EntityState { Position = new System.Numerics.Vector3(r.x, r.y, r.z), Yaw = r.yaw, State = r.state };
                if (!_out.TryGetValue(r.lot, out var who))
                {
                    var yard = new GameObject("Resident of " + r.lot).transform;
                    yard.SetParent(_street.transform, false);
                    yard.SetLocalPositionAndRotation(lot.At, Quaternion.Euler(0, lot.Yaw, 0));
                    var body = new GameObject("Resident").AddComponent<RobberBody>();
                    body.transform.SetParent(yard, false);
                    body.Build(Skins.Resident(r.lot));
                    (body.EmptyHanded, body.IsPlayer, body.InHouse) = (true, true, true);
                    body.gameObject.SetActive(true);
                    _out[r.lot] = who = new Person { Lot = lot, Yard = yard, Body = body, At = to };
                }
                if ((to.Position - who.At.Position).Length() > SnapPast) who.At = to;
                (who.To, who.Heard) = (to, _street.Passersby.News.Now);
            }
        }

        void Forget(int lot)
        {
            if (!_out.Remove(lot, out var who)) return;
            Destroy(who.Yard.gameObject);
        }

        void Update()
        {
            float k = 1 - Mathf.Exp(-CatchUp * Time.deltaTime);
            foreach (int lot in _out.Keys.ToList())
            {
                var who = _out[lot];
                if (_street.Passersby.News.Now - who.Heard > GoneAfter || _street.IsWithin(who.Lot))
                {
                    Forget(lot);
                    continue;
                }
                var at = who.At;
                at.Position = System.Numerics.Vector3.Lerp(at.Position, who.To.Position, k);
                at.Yaw = Mathf.LerpAngle(at.Yaw, who.To.Yaw, k);
                at.State = who.To.State;
                who.At = at;
                who.Body.Show(at, Time.deltaTime);
            }
        }

        void OnDisable()
        {
            foreach (int lot in _out.Keys.ToList()) Forget(lot); // the street's been put away, and the server says it all again
        }
    }
}
