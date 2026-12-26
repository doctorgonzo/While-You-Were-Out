using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Whoever's died on a job, lying where they fell until the server stops naming them. The job's done with them the moment they're dead, so
    /// they're only partway down by then, and this goes on from there. Nobody's told about their own. (docs/plan-seamless.md, step 4)
    /// </summary>
    public sealed class Bodies : MonoBehaviour
    {
        const float Same = 0.05f, AgoOff = 3; // meters, and how many seconds out the news can be before it's another fall

        sealed class Body
        {
            public RobberBody Shown;
            public float Fell;
            public OnlineHouse.BodyText Told;
        }

        readonly Dictionary<int, Body> _bodies = new Dictionary<int, Body>();
        Neighborhood _street;

        public static Bodies Open(Transform on, Neighborhood street)
        {
            var bodies = new GameObject("Bodies").AddComponent<Bodies>();
            bodies.transform.SetParent(on, false);
            bodies._street = street;
            return bodies;
        }

        public void Hear(OnlineHouse.BodyText[] told)
        {
            told ??= Array.Empty<OnlineHouse.BodyText>();
            foreach (int key in _bodies.Keys.Where(k => !Array.Exists(told, t => t.key == k && IsSame(_bodies[k], t))).ToList())
            {
                Destroy(_bodies[key].Shown.gameObject);
                _bodies.Remove(key);
            }
            foreach (var one in told)
                if (!_bodies.ContainsKey(one.key)) _bodies[one.key] = Lay(one);
        }

        /// <summary>Somebody can wake up, go back in, and die again before anybody's heard they were awake.</summary>
        static bool IsSame(Body body, OnlineHouse.BodyText told) => told.outfit == body.Told.outfit && Mathf.Abs(Time.unscaledTime - told.so - body.Fell) < AgoOff
            && (new Vector3(told.x, told.y, told.z) - new Vector3(body.Told.x, body.Told.y, body.Told.z)).sqrMagnitude < Same * Same;

        Body Lay(OnlineHouse.BodyText told)
        {
            var shown = new GameObject("Body").AddComponent<RobberBody>();
            shown.transform.SetParent(transform, false);
            shown.Build(string.IsNullOrEmpty(told.outfit) ? Skins.Burglar : Outfits.Worn(told.outfit));
            (shown.IsPlayer, shown.EmptyHanded) = (true, true); // what they had is on the floor
            shown.gameObject.SetActive(true); // they're built switched off
            var at = transform.TransformPoint(Neighborhood.OnStreet(told.x, told.y, told.z));
            // Only the once: from here on, a dead body falls the rest of the way by itself.
            shown.Show(new EntityState { Position = at.ToRules(), Yaw = told.yaw + _street.Turn, State = (int)RobberFlags.Dead }, told.so);
            return new Body { Shown = shown, Told = told, Fell = Time.unscaledTime - told.so };
        }
    }
}
