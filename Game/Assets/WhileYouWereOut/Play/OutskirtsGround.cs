using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>What's along the roads west of town: lights, power lines, signs, woods, and two lots that nothing's been built on yet. (docs/plan-map.md, step 3)</summary>
    public sealed partial class Neighborhood
    {
        static Rect RectOf((float x0, float z0, float x1, float z1) lot) => Rect.MinMaxRect(lot.x0, lot.z0, lot.x1, lot.z1);

        /// <summary>Somebody mows these.</summary>
        static readonly Rect[] Lawns = { RectOf(Road.CityHall), RectOf(Road.Jail) };

        /// <summary>The two places where the main road out there crosses itself.</summary>
        static readonly Road.Junction[] WestCrossings = Road.Junctions.Where(j => Road.IsMain(j.B)).ToArray();

        /// <summary>On whichever way through a crossing out there is the other one from this spot's.</summary>
        static bool OnOtherPass(System.Numerics.Vector2 at, float over)
        {
            foreach (var crossing in WestCrossings)
            {
                var from = at - Road.At(crossing.A, 0);
                if (from.Length() > 20) continue;
                float Off(float along) => Mathf.Abs(System.Numerics.Vector2.Dot(from, Road.At(along, 1) - Road.At(along, 0)));
                // Nearer than the edge of both is on the other one too, whichever of them it's asking about.
                return Mathf.Max(Off(crossing.A), Off(crossing.B)) < RoadHalf + Mathf.Max(over, 0.05f) && Mathf.Min(Off(crossing.A), Off(crossing.B)) < RoadHalf + over;
            }
            return false;
        }

        bool IsByJunction(float along, float gap) => Road.Junctions.Any(j => Mathf.Abs(j.A - along) < gap || Mathf.Abs(j.B - along) < gap);

        void BuildOutskirts()
        {
            var post = new Vector3(0.1f, 2.4f, 0.1f);
            // Whoever's coming from town, or going back to it, has already been over it once. They stop.
            foreach (var crossing in WestCrossings)
            {
                foreach (int way in new[] { -1, 1 })
                {
                    PutBy("stop_sign", crossing.B + way * 9.4f, way * (RoadHalf + 0.6f), way > 0 ? 90 : 270, post);
                    foreach (float along in new[] { crossing.A, crossing.B })
                        for (float across = -3.2f; across < 3.5f; across += 0.8f)
                            if (PutBy("crosswalk_stripe", along + way * 7.6f, across, 90) is { } stripe) stripe.transform.localPosition += Vector3.up * TarmacUp;
                    var sign = Put("street_sign", OnStreet(crossing.A + way * 6, Top, way * (RoadHalf + 1)), 0, new Vector3(0.1f, 2.6f, 0.1f));
                    if (!sign) continue;
                    // Each blade has what the road's called on the way out of there, so the two are never the same.
                    bool eastWest = Mathf.Abs(Mathf.Sin(Road.YawAt(crossing.A) * Mathf.Deg2Rad)) > 0.7f;
                    string one = Road.NameAt(crossing.A + 20), other = Road.NameAt(crossing.B - 20);
                    StreetSign.Write(sign.transform, eastWest ? one : other, eastWest ? other : one);
                }
            }

            var roads = Road.SidesFor(_perSide).Where(r => r.Index > 4).Prepend(Road.West).ToList();
            int n = 0;
            foreach (var road in roads)
                for (float along = road.Starts + 25; along < road.Ends - 8; along += 55)
                {
                    float at = along;
                    for (int tries = 0; tries < 8 && IsByJunction(at, 11); tries++) at += 3; // not in the middle of one
                    if (at > road.Ends - 6 || IsByJunction(at, 11)) continue;
                    LightUp(at, n++ % 2 == 0 ? 1 : -1);
                    if (n % 4 == 0) PutBy("fire_hydrant", at + 5, -road.Half - 0.5f, 0, new Vector3(0.35f, 0.75f, 0.35f));
                }

            ComingSoon("City Hall", new Vector3((Road.CityHall.x0 + Road.CityHall.x1) / 2, Top, Road.CityHall.z0 + 1), 0);
            ComingSoon("County Jail", new Vector3(Road.Jail.x1 - 1, Top, (Road.Jail.z0 + Road.Jail.z1) / 2), 270);
        }

        /// <summary>The same light there is in front of every house.</summary>
        void LightUp(float along, int left)
        {
            var root = PutBy("streetlight", along, left * (Road.Edge - 0.4f), left > 0 ? 180 : 0, new Vector3(0.2f, 4, 0.2f));
            if (!root) return;
            var lamp = new GameObject("Streetlight").AddComponent<Light>();
            lamp.transform.SetParent(root.transform, false);
            lamp.transform.localPosition = new Vector3(0, 4.1f, 1.3f);
            (lamp.type, lamp.color, lamp.intensity, lamp.range, lamp.shadows) = (LightType.Point, new Color(1, 0.72f, 0.42f), 14, 22, LightShadows.None);
            if (Application.isPlaying) lamp.gameObject.AddComponent<UniversalAdditionalLightData>().additionalLightsShadowResolutionTier =
                UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
            Lamps.Add(lamp, false);
        }

        /// <summary>A board out front, until there's something behind it.</summary>
        void ComingSoon(string what, Vector3 at, float yaw)
        {
            var sign = new GameObject("Coming soon").transform;
            sign.SetParent(transform, false);
            sign.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            var wood = new Color(0.5f, 0.36f, 0.22f);
            foreach (float x in new[] { -1.3f, 1.3f }) Play.Look.Box("Stake", sign, new Vector3(x, 1.1f, 0), new Vector3(0.12f, 2.2f, 0.1f), wood);
            Play.Look.Box("Board", sign, new Vector3(0, 1.6f, 0), new Vector3(3.2f, 1.2f, 0.12f), new Color(0.95f, 0.94f, 0.88f));
            var ink = new Color(0.1f, 0.14f, 0.3f);
            foreach (var (words, height, tall) in new[] { (what, 1.82f, 0.34f), ("Coming soon", 1.3f, 0.2f) })
                StreetSign.Write(sign, words, 0.066f, 2.8f, tall, ink, (Vector3.back, height), (Vector3.forward, height));
        }

        /// <summary>Woods between the roads, thick in some places and thin in others, and none on the two lots.</summary>
        void PlantOutskirts(Action<float, float> plant)
        {
            const float apart = 9;
            var random = new System.Random(1993);
            float Any() => (float)random.NextDouble();
            var areas = Road.Areas(_perSide);
            for (float x = areas.Min(a => a.x0); x < Road.TownWest; x += apart)
                for (float z = areas.Min(a => a.z0); z < areas.Max(a => a.z1); z += apart)
                {
                    var at = new Vector2(x + Any() * apart, z + Any() * apart);
                    bool grows = Mathf.PerlinNoise(at.x * 0.021f + 71, at.y * 0.021f + 19) + Any() * 0.4f > 0.72f;
                    if (!grows || at.x > Road.TownWest || !Road.IsInside(at.x, at.y, _perSide) || Lawns.Any(l => Gap(l, at) < 3) || IsBySideRoad(at.x, at.y, 3)) continue;
                    plant(at.x, at.y);
                }
        }
    }
}
