using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Krampus, standing under a streetlight and looking at you. Where and when comes from the clock (Prowler), so it's the same for
    /// everybody. When anybody outside comes near, he's gone, and every game works that out for itself from where people are.
    /// </summary>
    public sealed class Prowling : MonoBehaviour
    {
        const float Ground = -0.03f, HeardFrom = 65, Freezes = 0.45f; // seconds he looks at you before he runs
        const float PrintLong = 0.62f, StepOut = 1.2f, StepBack = 2.24f; // meters between one pair of prints and the next, walking and running
        const string Bells = "krampus_bells";

        /// <summary>For looking at him, whatever the time.</summary>
        public Prowl? Fixed { get; set; }

        sealed class Visit
        {
            public Prowl Prowl;
            public Transform Root;
            public RobberBody Body;
            public AudioSource Bells, Voice, Hooves;
            public float NextBells, Trod; // when, and how far along the last hoofbeat was
            public float? Bolted; // how long he'd been here when somebody came too close
            public Tracks In, Out;
            public float Yaw;
        }

        /// <summary>His hoofprints one way, and how many have been made so far.</summary>
        sealed class Tracks
        {
            public Mesh Mesh;
            public readonly List<float> Far = new List<float>(); // from the light, in the order they're made
            public int Shown = -1;
        }

        Neighborhood _street;
        readonly List<Visit> _visits = new List<Visit>();
        readonly List<Vector3> _people = new List<Vector3>();
        static Material _print, _eyes;

        public static Prowling Open(Neighborhood street)
        {
            var him = new GameObject("Prowling").AddComponent<Prowling>();
            him.transform.SetParent(street.transform, false);
            him._street = street;
            return him;
        }

        /// <summary>Moves him on. People is everybody there is to look at, in the world.</summary>
        public void Run(DateTime town, Vector3 eyes, IEnumerable<Vector3> people, float dt)
        {
            var now = Fixed is { } one ? new List<Prowl> { one } : Prowler.At(town, _street.Lots.Count / 2).ToList();
            for (int i = _visits.Count - 1; i >= 0; i--)
            {
                if (now.Exists(p => p.Id == _visits[i].Prowl.Id)) continue;
                Clear(_visits[i]);
                _visits.RemoveAt(i);
            }
            if (now.Count == 0) return;
            _people.Clear();
            foreach (var p in people) _people.Add(transform.InverseTransformPoint(p));
            foreach (var prowl in now)
            {
                var visit = _visits.Find(v => v.Prowl.Id == prowl.Id);
                if (visit == null) _visits.Add(visit = Arrive(prowl));
                visit.Prowl = prowl;
                Show(visit, transform.InverseTransformPoint(eyes), dt);
            }
        }

        /// <summary>Something of his that carries, but isn't a loop.</summary>
        static AudioSource Heard(string name, Transform root, Vector3 at, float near)
        {
            var source = Sounds.Loop(name, root, at);
            (source.loop, source.minDistance, source.maxDistance) = (false, near, 45);
            return source;
        }

        Visit Arrive(Prowl prowl)
        {
            var root = new GameObject("Krampus").transform;
            root.SetParent(transform, false);
            return new Visit { Prowl = prowl, Root = root };
        }

        void Clear(Visit visit)
        {
            foreach (var tracks in new[] { visit.In, visit.Out }) if (tracks?.Mesh) Destroy(tracks.Mesh);
            Destroy(visit.Root.gameObject);
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
        static Vector3 Spot(int lot, float far) => Prowler.At(lot, far) is var at ? new Vector3(at.X, Ground, at.Y) : default;
        static float YawOf(Vector3 way) => Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;

        void Show(Visit visit, Vector3 eyes, float dt)
        {
            var prowl = visit.Prowl;
            float far = Prowler.Coming(prowl.Into);
            var here = Spot(prowl.Lot, far);
            // Somebody in a house doesn't count, so he can stand there and watch you rob it.
            if (visit.Bolted == null && prowl.Into < prowl.Lasts && _people.Exists(p => Flat(p, here) < Prowler.Shy && _street.CoverAt(p) != Cover.Building))
            {
                visit.Bolted = prowl.Into;
                visit.Voice = Heard("krampus_growl", visit.Root, here + Vector3.up * 1.7f, 8);
                visit.Voice.Play();
            }
            float left = visit.Bolted ?? prowl.Lasts, running = Mathf.Max(0, prowl.Into - left - Freezes) * Prowler.Runs, from = Prowler.Coming(left);
            bool leaving = prowl.Into >= left;
            if (leaving)
            {
                far = from + running;
                here = Spot(prowl.Lot, far);
            }
            if (Winter.IsHere)
            {
                visit.In ??= Tread(visit, StepOut, true);
                Reveal(visit.In, leaving ? from : far, true);
                if (running > 0) Reveal(visit.Out ??= Tread(visit, StepBack, false, from), far, false);
            }

            bool gone = far >= Prowler.Far && (leaving || prowl.Into > 0.1f);
            float away = Flat(eyes, here);
            bool seen = !gone && away < RenderSettings.fogEndDistance + 6, heard = !gone && away < HeardFrom;
            if (heard && !visit.Bells)
            {
                visit.Bells = Sounds.Loop(Bells, visit.Root, here + Vector3.up);
                (visit.Bells.minDistance, visit.Bells.maxDistance, visit.Bells.volume, visit.Bells.loop) = (4, HeardFrom, 0, false);
                visit.Hooves = Heard("hoof_snow", visit.Root, here, 3);
                visit.Trod = far;
            }
            if (visit.Bells)
            {
                visit.Bells.transform.localPosition = here + Vector3.up;
                bool still = leaving ? running <= 0 : far <= 0;
                Sounds.Fade(visit.Bells, Bells, !heard ? 0 : still ? 0.4f : 1, dt, 0.5f);
                if (heard && !visit.Bells.isPlaying && Time.time > visit.NextBells)
                {
                    // One jingle after another while he's moving, and only now and then when he isn't.
                    visit.Bells.clip = Sounds.Take(Bells).clip;
                    visit.Bells.Play();
                    visit.NextBells = Time.time + (visit.Bells.clip ? visit.Bells.clip.length : 1) + (still ? UnityEngine.Random.Range(1f, 4f) : 0);
                }
                visit.Hooves.transform.localPosition = here;
                if (Mathf.Abs(far - visit.Trod) >= (leaving ? StepBack : StepOut) / 2)
                {
                    visit.Trod = far;
                    if (heard && !still && Sounds.Take(Winter.IsHere ? "hoof_snow" : "hoof_wood").clip is { } hoof) visit.Hooves.PlayOneShot(hoof);
                }
            }
            if (seen && !visit.Body)
            {
                visit.Body = new GameObject("Krampus").AddComponent<RobberBody>();
                visit.Body.transform.SetParent(visit.Root, false);
                visit.Body.InHouse = true; // he goes by where he is on the street, wherever that's been put
                visit.Body.Build(Outfits.Krampus);
                Glare(visit.Body);
            }
            if (!visit.Body) return;
            if (visit.Body.gameObject.activeSelf != seen) visit.Body.gameObject.SetActive(seen);
            if (!seen) return;

            var flags = RobberFlags.None;
            float yaw = visit.Yaw;
            if (leaving && running > 0) yaw = YawOf(Spot(prowl.Lot, far + 0.3f) - here);
            else if (far > 0 && !leaving) yaw = YawOf(Spot(prowl.Lot, Mathf.Max(0, far - 0.3f)) - here);
            else if (Nearest(here) is { } you) yaw = YawOf(you - here);
            visit.Yaw = Mathf.MoveTowardsAngle(visit.Yaw, yaw, (leaving ? 540 : 120) * dt);
            float up = Vault(prowl.Lot, here, Spot(prowl.Lot, far + 0.3f) - here);
            if (up > 0.15f) flags |= RobberFlags.Airborne;
            visit.Body.Show(new EntityState { Position = (here + Vector3.up * up).ToRules(), Yaw = visit.Yaw, State = (int)flags }, dt);
        }

        /// <summary>From the far end of the street, his eyes are most of what there is to see.</summary>
        static void Glare(RobberBody body)
        {
            var eyes = body.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == "krampus_eyes_glow");
            if (!eyes) return;
            if (!_eyes)
            {
                _eyes = new Material(eyes.sharedMaterial) { name = "Krampus's eyes" };
                _eyes.SetColor("_EmissionColor", new Color(1f, 0.32f, 0.05f) * 12);
            }
            eyes.sharedMaterial = _eyes;
            var head = body.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Head");
            if (!head) return;
            var shine = new GameObject("Glare").AddComponent<Light>();
            shine.transform.SetParent(head, false);
            shine.transform.position = head.position + body.transform.forward * 0.55f + Vector3.up * 0.15f;
            (shine.type, shine.range, shine.intensity, shine.color, shine.shadows) = (LightType.Point, 2.2f, 1.6f, new Color(1f, 0.45f, 0.15f), LightShadows.None);
        }

        Vector3? Nearest(Vector3 here)
        {
            Vector3? nearest = null;
            foreach (var p in _people) if (nearest is not { } best || Flat(p, here) < Flat(best, here)) nearest = p;
            return nearest;
        }

        /// <summary>How far off the ground he has to be, to go over whatever fence is here. None of them's too high for him.</summary>
        float Vault(int lot, Vector3 at, Vector3 way)
        {
            const float Reach = 1.7f;
            if (lot >= _street.Lots.Count) return 0;
            var place = _street.Lots[lot];
            Vector3 p = place.FromStreet(at), going = (Quaternion.Euler(0, -place.Yaw, 0) * way).normalized;
            float up = 0;
            foreach (var fence in place.House.Fences)
            {
                var line = fence.Line;
                float off = line.AlongX ? p.z - line.Z : p.x - line.X, along = line.AlongX ? p.x - line.X : p.z - line.Z;
                if (Mathf.Abs(off) > Reach || along < -0.6f || along > 1.6f || Mathf.Abs(line.AlongX ? going.z : going.x) < 0.5f) continue;
                up = Mathf.Max(up, (Mathf.Max(1.4f, fence.Height) + 0.25f) * (1 - off * off / (Reach * Reach)));
            }
            return up;
        }

        /// <summary>Every print he'll leave going one way, in the order he makes them. They're only where there's snow to leave them in.</summary>
        Tracks Tread(Visit visit, float step, bool inward, float from = 0)
        {
            var tracks = new Tracks();
            var (points, uvs, order) = (new List<Vector3>(), new List<Vector2>(), new List<int>());
            for (float gone = 0; gone < (inward ? Prowler.Far : Prowler.Far - from); gone += step)
            {
                float far = inward ? Prowler.Far - gone : from + gone;
                var at = Spot(visit.Prowl.Lot, far);
                if (_street.CoverAt(at) <= Cover.Paved) continue;
                var next = Spot(visit.Prowl.Lot, inward ? Mathf.Max(0, far - 0.3f) : far + 0.3f);
                if (Flat(at, next) < 0.01f) continue;
                if (!inward) at += Quaternion.Euler(0, 90, 0) * (next - at).normalized * 0.35f; // beside the ones he made coming in
                var turn = Quaternion.Euler(0, YawOf(next - Spot(visit.Prowl.Lot, far)), 0);
                int first = points.Count;
                foreach (var (x, z) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
                {
                    points.Add(at + turn * new Vector3((x - 0.5f) * PrintLong, 0, (z - 0.5f) * PrintLong) + Vector3.up * 0.012f);
                    uvs.Add(new Vector2(x, z));
                }
                order.AddRange(new[] { first, first + 2, first + 1, first + 2, first + 3, first + 1 });
                tracks.Far.Add(far);
            }
            if (points.Count == 0) return tracks;
            tracks.Mesh = new Mesh { name = "Hoofprints", vertices = points.ToArray(), uv = uvs.ToArray(), normals = Enumerable.Repeat(Vector3.up, points.Count).ToArray(), triangles = order.ToArray() };
            if (!_print)
            {
                var picture = Resources.Load<Texture2D>("Prototype/snow_hoofprints");
                if (!picture) return tracks;
                _print = new Material(Look.Material(Color.white, "Glass")) { name = "Hoofprints", mainTexture = picture, color = new Color(1, 1, 1, 0.9f) };
                if (_print.HasProperty("_Smoothness")) _print.SetFloat("_Smoothness", 0);
            }
            var shown = new GameObject(inward ? "Tracks in" : "Tracks out");
            shown.transform.SetParent(visit.Root, false);
            shown.AddComponent<MeshFilter>().sharedMesh = tracks.Mesh;
            var drawn = shown.AddComponent<MeshRenderer>();
            (drawn.sharedMaterial, drawn.shadowCastingMode) = (_print, ShadowCastingMode.Off);
            return tracks;
        }

        static void Reveal(Tracks tracks, float far, bool inward)
        {
            if (!tracks.Mesh) return;
            int many = tracks.Far.Count(f => inward ? f >= far : f <= far);
            if (many == tracks.Shown) return;
            tracks.Shown = many;
            var around = tracks.Mesh.bounds;
            tracks.Mesh.SetSubMesh(0, new SubMeshDescriptor(0, many * 6), MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            tracks.Mesh.bounds = around;
        }
    }
}
