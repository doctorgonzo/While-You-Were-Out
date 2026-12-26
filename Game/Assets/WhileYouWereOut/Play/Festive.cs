using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Christmas on the houses we keep: lights along the roof, a wreath, candy canes, and something nice or awful on the lawn. (Andy's props_christmas)</summary>
    sealed class Festive : MonoBehaviour
    {
        const float Top = -0.03f, Blinks = 0.9f; // seconds on, and then seconds off

        readonly List<Mesh> _made = new List<Mesh>();
        static readonly Material[] Bulbs = new Material[3]; // two that take turns, and one that's always on
        static Festive _first; // whoever's doing the blinking, since everybody's bulbs are the same two materials

        /// <summary>Puts it all up on a house that's been built on this lot.</summary>
        public static void Dress(Transform house, HouseLayout layout, int lot, System.DateTime utc)
        {
            if (layout.Business != null || !Season.IsChristmas(utc)) return;
            // New Year's Day still goes with the year before.
            var spirit = Season.Of(lot, utc.Month == 1 ? utc.Year - 1 : utc.Year);
            if (!spirit.Any) return;
            var festive = new GameObject("Christmas").AddComponent<Festive>();
            festive.transform.SetParent(house, false);
            if (spirit.Lights) festive.HangLights(house, layout);
            bool hasDoor = layout.TryGetFrontDoor(out var door, out var outward);
            bool facesStreet = hasDoor && outward.Z < -0.5f;
            if (hasDoor && festive.Put("wreath", door.Center.ToUnity() + outward.ToUnity() * 0.05f + Vector3.up * 1.55f, Quaternion.LookRotation(outward.ToUnity()).eulerAngles.y) is { } wreath)
            {
                // On the door itself, so it swings with it.
                var hinge = house.GetComponentsInChildren<Transform>().FirstOrDefault(t => t.name == "Hinge" && (house.InverseTransformPoint(t.parent.position) - door.Center.ToUnity()).sqrMagnitude < 0.05f);
                if (hinge) wreath.SetParent(hinge, true);
            }
            if (spirit.Canes && facesStreet)
                for (float z = -2.5f; z < door.Center.Z - 0.7f; z += 1.1f)
                    foreach (int side in new[] { -1, 1 })
                        festive.Put("candy_cane", new Vector3(door.Center.X + side * 0.68f, Top, z), side < 0 ? 180 : 0);
            if (!(spirit.Lawn is { } piece)) return;
            if (Season.RoomFor(piece, Taken(layout)) is { } spot && festive.Put(piece.Model, new Vector3(spot.x, Top, spot.z), 180) is { } thing)
            {
                var size = piece.Model.StartsWith("lawn_sign") ? new Vector3(piece.Half * 2, 1.1f, 0.12f) : new Vector3(piece.Half * 1.7f, 1.1f, piece.Deep * 1.5f);
                Look.Box("Solid", thing, Vector3.up * size.y / 2, size, Color.gray).GetComponent<Renderer>().enabled = false;
            }
        }

        /// <summary>What's already on the front lawn, for Season.RoomFor.</summary>
        internal static List<(float, float, float)> Taken(HouseLayout layout)
        {
            bool facesStreet = layout.TryGetFrontDoor(out var door, out var outward) && outward.Z < -0.5f;
            // The bushes are where HouseView puts them.
            var taken = new List<(float, float, float)> { (1.2f, -0.9f, 0.6f), (2.4f, -1.1f, 0.6f), (FrontYard.Light.X, FrontYard.Light.Y, 0.2f) };
            taken.AddRange(FrontYard.Trees(layout).Select(t => (t.at.X, t.at.Y, 0.5f)));
            if (FrontYard.Mailbox(layout) is { } box) taken.Add((box.X, box.Y, 0.25f));
            if (facesStreet) for (float z = -3; z < door.Center.Z; z += 0.5f) taken.Add((door.Center.X, z, 0.75f));
            taken.AddRange(layout.Rooms.Where(t => t.Y == 0 && t.Z < 5).Select(t => (t.Center.X, t.Center.Z, 0.6f)));
            taken.AddRange(layout.Fences.Where(f => f.Line.Z < 0).Select(f => (f.Line.Center.X, f.Line.Center.Z, 0.45f)));
            taken.AddRange(layout.Furniture.Select(f => (f.Position.X, f.Position.Z, 0.6f)).Where(f => f.Z < 5));
            return taken;
        }

        /// <summary>Lights along the roof of somebody's own house, if they've put them up.</summary>
        public static void LightRoof(Transform house, HouseLayout layout)
        {
            var festive = new GameObject("Christmas").AddComponent<Festive>();
            festive.transform.SetParent(house, false);
            festive.HangLights(house, layout);
        }

        /// <summary>Lights up whatever on a model glows, or puts it out again.</summary>
        public static void Light(GameObject model, bool on)
        {
            foreach (var part in model.GetComponentsInChildren<Renderer>(true))
            {
                if (!part.name.EndsWith("_glow")) continue;
                if (on) Light(part, 2);
                else if (_painted) part.sharedMaterial = _painted;
            }
        }

        static Material _painted; // what the bulbs look like when they're out

        Transform Put(string model, Vector3 at, float yaw)
        {
            if (!HouseView.Model(model)) return null;
            var thing = new GameObject(model).transform;
            thing.SetParent(transform, false);
            thing.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            HouseView.AddModel(HouseView.Model(model), thing, Vector3.zero, Color.white);
            Light(thing.gameObject, true);
            return thing;
        }

        static void Light(Renderer part, int which)
        {
            if (!Bulbs[which] || part.sharedMaterial != Bulbs[which]) part.sharedMaterial = Bulb(which, _painted = part.sharedMaterial);
            part.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>Lit up in whatever colors the model has.</summary>
        static Material Bulb(int which, Material painted)
        {
            if (Bulbs[which]) return Bulbs[which];
            var bulb = new Material(Look.Material(Color.white, "Glow")) { name = "Christmas lights " + which, mainTexture = painted.mainTexture };
            bulb.SetTexture("_EmissionMap", painted.mainTexture);
            return Bulbs[which] = bulb;
        }

        /// <summary>A meter at a time along every edge of the roof that's toward the street, all in one piece for each kind of bulb.</summary>
        void HangLights(Transform house, HouseLayout layout)
        {
            var model = HouseView.Model("roof_lights");
            if (!model) return;
            var places = new List<Matrix4x4>();
            foreach (var edge in house.GetComponentsInChildren<Transform>().Where(t => t.name == Roofs.Edge))
            {
                float length = edge.localScale.x;
                int pieces = Mathf.Max(1, Mathf.RoundToInt(length));
                var along = house.worldToLocalMatrix * Matrix4x4.TRS(edge.position, edge.rotation, Vector3.one);
                for (int i = 0; i < pieces; i++)
                    places.Add(along * Matrix4x4.TRS(new Vector3((i + 0.5f) * length / pieces - length / 2, 0, 0), Quaternion.identity, new Vector3(length / pieces, 1, 1)));
            }
            // With a flat roof, along the top of the wall.
            if (places.Count == 0)
                foreach (var t in layout.Rooms.Where(t => !layout.Rooms.Contains(t.Above) && !layout.Rooms.Contains(new Tile(t.X, t.Z - 1, t.Y))))
                    places.Add(Matrix4x4.Translate(new Vector3(t.X + 0.5f, (t.Y + 1) * HouseLayout.StoryHeight - 0.06f, t.Z - 0.14f)));
            if (places.Count == 0) return;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!filter.sharedMesh || !filter.sharedMesh.isReadable) continue;
                var from = model.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var mesh = new Mesh { name = filter.name };
                mesh.CombineMeshes(places.Select(p => new CombineInstance { mesh = filter.sharedMesh, transform = p * from }).ToArray(), true, true);
                _made.Add(mesh);
                var run = new GameObject(filter.name);
                run.transform.SetParent(transform, false);
                run.AddComponent<MeshFilter>().sharedMesh = mesh;
                var shown = run.AddComponent<MeshRenderer>();
                shown.sharedMaterial = filter.GetComponent<MeshRenderer>().sharedMaterial;
                shown.shadowCastingMode = ShadowCastingMode.Off;
                if (filter.name.EndsWith("_glow")) Light(shown, filter.name.EndsWith("_a_glow") ? 0 : 1);
            }
        }

        void Update()
        {
            if (!_first) _first = this;
            if (_first != this) return;
            bool turn = Mathf.Repeat(Time.time, Blinks * 2) < Blinks;
            for (int i = 0; i < 2; i++) if (Bulbs[i]) Bulbs[i].SetColor("_EmissionColor", Color.white * (turn == (i == 0) ? 2.5f : 0.25f));
        }

        void OnDestroy()
        {
            foreach (var mesh in _made) Destroy(mesh);
        }
    }
}
