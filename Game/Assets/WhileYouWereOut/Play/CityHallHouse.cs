using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// City Hall, from Andy's plan. The walls are where the rules say, so the server agrees about what's in the way. What's in the rooms
    /// only shows when you're near. (docs/plan-map.md, step 4)
    /// </summary>
    public sealed class CityHallHouse : MonoBehaviour
    {
        const float SeeInside = 75, SeeLamps = 48;
        public const string Marble = "Marble";

        static Building It => CityHall.Building;

        readonly List<Light> _lamps = new List<Light>();
        readonly List<GameObject> _glows = new List<GameObject>();
        readonly List<(AudioSource loop, string name)> _rooms = new List<(AudioSource, string)>();
        Transform _inside, _left, _right;
        AutoDoors _doors;
        int _room = -1;
        bool _riding, _beeped;
        float _slid;
        Vector3 _here;

        public static CityHallHouse Build(Transform street)
        {
            var hall = new GameObject("City Hall").AddComponent<CityHallHouse>();
            hall.transform.SetParent(street, false);
            hall.transform.localPosition = new Vector3(It.Middle.X, 0, It.Middle.Y);
            hall._inside = new GameObject("Inside").transform;
            hall._inside.SetParent(hall.transform, false);
            hall._doors = new AutoDoors(hall.transform, "cityhall_door");
            hall.BuildWalls();
            hall.BuildSections();
            hall.Furnish();
            hall.BuildLift();
            hall.Light();
            hall._inside.gameObject.SetActive(false);
            return hall;
        }

        static void Solid(Transform parent, string name, Building.Box box, int layer = Layers.Solid) =>
            Look.Box(name, parent, new Vector3((box.X0 + box.X1) / 2, (box.Bottom + box.Tall) / 2, (box.Z0 + box.Z1) / 2), new Vector3(box.X1 - box.X0, box.Tall - box.Bottom, box.Z1 - box.Z0), Color.gray, layer)
                .GetComponent<Renderer>().enabled = false;

        /// <summary>All of it that's bumped into. None of it's seen: that's the models.</summary>
        void BuildWalls()
        {
            foreach (var wall in It.Walls) Solid(transform, "Wall", wall);
            foreach (var over in It.Lintels) Solid(transform, "Wall", over);
            // The rest you can see around or over, or it's too thin to hide anybody.
            foreach (var thing in It.Things) Solid(transform, "Thing", thing, thing.Tall > 1.6f && thing.X1 - thing.X0 > 0.5f && thing.Z1 - thing.Z0 > 0.5f ? Layers.Solid : Layers.Glass);
            float x = It.Half.X, z = It.Half.Y;
            Solid(transform, Marble, new Building.Box(-x, -z - 2, x, z, 0, -0.4f));
            Solid(transform, "Roof", new Building.Box(-x, -z, x, z, 10.4f, 10));
        }

        void BuildSections()
        {
            foreach (var (model, x, z) in CityHallPlan.Sections)
            {
                var section = Put(model, transform, new Vector3(x, 0, z), 180);
                if (!section) continue;
                Transform Part(string name) => section.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
                if (Part(model + "_windows_glow") is { } glow && glow)
                {
                    glow.GetComponent<Renderer>().sharedMaterial = Look.Material(new Color(1, 0.86f, 0.6f), "Glow");
                    _glows.Add(glow.gameObject);
                }
                if (Part(model + "_lights") is { } lights && lights) lights.GetComponent<Renderer>().sharedMaterial = Look.Material(new Color(1, 0.95f, 0.84f), "Glow");
                if (model != "city_front") continue;
                foreach (var door in It.Doors.Where(d => d.Along && d.At.Y == -28))
                {
                    string leaf = "city_front_" + door.Name.Replace(' ', '_');
                    _doors.Add(new Vector3(door.At.X, 0, door.At.Y), Vector3.right, door.Wide, (Part(leaf + "_left"), 1), (Part(leaf + "_right"), -1));
                }
            }
        }

        static Transform Put(string model, Transform parent, Vector3 at, float yaw)
        {
            if (!HouseView.Model(model)) return null;
            var spot = new GameObject(model).transform;
            spot.SetParent(parent, false);
            spot.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            HouseView.AddModel(HouseView.Model(model), spot, Vector3.zero, Color.white);
            return spot;
        }

        void Furnish()
        {
            // A piece of the building at a time, so what's behind you isn't drawn.
            var groups = CityHallPlan.Sections.Select(s =>
            {
                var group = new GameObject(s.model + " things").transform;
                group.SetParent(_inside, false);
                return (group, at: new Vector2(s.x, s.z));
            }).ToList();
            foreach (var (model, x, z, yaw, up) in CityHallPlan.Furniture)
            {
                bool door = model.StartsWith("civic_door") || model.StartsWith("steel_door") || model == "jail_door_steel";
                var group = z < -14 ? groups[0].group : z > 14 ? groups[4].group : groups.Skip(1).Take(3).OrderBy(g => Mathf.Abs(g.at.x - x)).First().group;
                var piece = Put(model, door ? transform : group, new Vector3(x, up + 0.005f, z), yaw);
                if (!piece || !door) continue;
                Transform Leaf(string side) => piece.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == model + side);
                var along = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                if (model == "jail_door_steel") _doors.Add(new Vector3(x, 0, z) - along * -0.74f, along, 1.5f, (piece, 1));
                else _doors.Add(new Vector3(x, 0, z), along, model.EndsWith("wide") ? 3 : 2, (Leaf("_left"), 1), (Leaf("_right"), -1));
            }
            foreach (var (group, _) in groups)
                foreach (int _ in group.gameObject.AddComponent<Merged>().TakeIn(new HashSet<Transform>())) { }
        }

        static readonly Color Steel = new Color(0.62f, 0.64f, 0.66f), Brass = new Color(0.72f, 0.55f, 0.2f), Stone = new Color(0.86f, 0.85f, 0.8f), Ink = new Color(0.16f, 0.14f, 0.12f);

        /// <summary>The one elevator that works, which is only for whoever works there. The two that Andy put in are out of order.</summary>
        void BuildLift()
        {
            var lift = new GameObject("Elevator").transform;
            lift.SetParent(transform, false);
            lift.localPosition = new Vector3(CityHall.LiftX, 0, CityHall.LiftFront);
            const float half = CityHall.LiftWide / 2, door = CityHall.LiftDoor / 2, tall = CityHall.LiftTall, high = 2.3f, thick = 0.1f, deep = CityHall.LiftBack - CityHall.LiftFront;
            void Box(string name, float x0, float y0, float z0, float x1, float y1, float z1, Color color, string kind = "Solid") =>
                Look.Box(name, lift, new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new Vector3(x1 - x0, y1 - y0, z1 - z0), color, kind: kind, collides: false);
            foreach (int side in new[] { -1, 1 })
            {
                Box("Side", Mathf.Min(side * half, side * (half - thick)), 0, 0, Mathf.Max(side * half, side * (half - thick)), tall, deep, Stone);
                Box("Front", Mathf.Min(side * half, side * door), 0, 0, Mathf.Max(side * half, side * door), tall, thick, Stone);
                Box("Frame", side * (door + 0.05f) - 0.05f, 0, -0.03f, side * (door + 0.05f) + 0.05f, high + 0.1f, 0, Brass);
            }
            Box("Over", -door, high, 0, door, tall, thick, Stone);
            Box("Frame", -door - 0.1f, high, -0.03f, door + 0.1f, high + 0.1f, 0, Brass);
            Box("Top", -half - 0.05f, tall, -0.05f, half + 0.05f, tall + 0.1f, deep, Stone);
            Box("Back", -half + thick, 0, deep - thick, half - thick, tall, deep, new Color(0.45f, 0.3f, 0.2f));
            Box("Light", -0.4f, tall - 0.06f, 0.6f, 0.4f, tall - 0.02f, 1.2f, new Color(1, 0.95f, 0.84f), "Glow");
            Box("Button", door + 0.2f, 1.1f, -0.03f, door + 0.3f, 1.3f, 0, Brass);
            StreetSign.Write(lift, "Staff only", 0.02f, 1.6f, 0.16f, Ink, (Vector3.back, high + 0.32f));
            Transform Leaf(int side)
            {
                var leaf = Look.Box("Door", lift, new Vector3(side * door / 2, high / 2, 0.14f), new Vector3(door, high, 0.05f), Steel, collides: false).transform;
                return leaf;
            }
            (_left, _right) = (Leaf(-1), Leaf(1));
        }

        void Light()
        {
            void Lamp(float x, float up, float z)
            {
                var lamp = new GameObject("Light").AddComponent<Light>();
                lamp.transform.SetParent(_inside, false);
                lamp.transform.localPosition = new Vector3(x, up - 0.8f, z);
                (lamp.type, lamp.intensity, lamp.range, lamp.color, lamp.shadows) = (LightType.Point, up > 6 ? 15 : 6, up > 6 ? 19 : 12, new Color(1, 0.95f, 0.84f), LightShadows.None);
                lamp.enabled = false;
                _lamps.Add(lamp);
            }
            foreach (var (x, up, z) in CityHallPlan.Lamps) Lamp(x, up, z);
            // The chandeliers, the long hall, and up around the dome.
            foreach (float x in new[] { -7f, 0, 7 }) Lamp(x, 4.2f, -23.5f);
            for (float x = -39; x < 40; x += 13) Lamp(x, 4.7f, -16.5f);
            foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 }) Lamp(x * 6, 9.6f, z * 6);
        }

        /// <summary>Every so often.</summary>
        public void Mind(Vector3 here, bool dark)
        {
            _here = here - transform.localPosition;
            float x = Mathf.Max(0, Mathf.Abs(_here.x) - It.Half.X), z = Mathf.Max(0, Mathf.Abs(_here.z) - It.Half.Y), away = Mathf.Sqrt(x * x + z * z);
            bool near = away < SeeInside;
            _room = _here.y < 10 ? It.RoomAt(new System.Numerics.Vector2(here.x, here.z)) : -1;
            if (_inside.gameObject.activeSelf != near) _inside.gameObject.SetActive(near);
            foreach (var glow in _glows) if (glow.activeSelf != (dark && !near)) glow.SetActive(dark && !near);
            if (!near) return;
            foreach (var lamp in _lamps)
            {
                var off = lamp.transform.localPosition - _here;
                off.y = 0;
                bool on = off.sqrMagnitude < SeeLamps * SeeLamps;
                if (lamp.enabled != on) lamp.enabled = on;
            }
        }

        static string SoundOf(int room) => room < 0 ? null : It.Rooms[room].Name switch
        {
            "RECORDS" => "cityhall_records_inside",
            "LOBBY" or "THE MARBLE MILE" or "ROTUNDA" or "BACK HALL" or "COUNCIL CHAMBER" => "cityhall_rotunda_inside",
            _ => "cityhall_office_inside",
        };

        void Update()
        {
            if (!_inside || !_inside.gameObject.activeSelf) return;
            float dt = Time.deltaTime;
            if (_rooms.Count == 0)
                foreach (string name in new[] { "cityhall_rotunda_inside", "cityhall_office_inside", "cityhall_records_inside" }) _rooms.Add((Sounds.FlatLoop(name, _inside), name));
            string sound = SoundOf(_room);
            foreach (var (loop, name) in _rooms)
            {
                if (!loop.isPlaying) loop.Play(); // it stops whenever the inside's put away
                Sounds.Fade(loop, name, sound == name, dt);
            }
            _doors.Run(dt);
            RunLift(dt);
            // It goes off for you. It would.
            bool through = Mathf.Abs(_here.x) < 0.7f && Mathf.Abs(_here.z + 25.6f) < 0.6f && _here.y < 3;
            if (through && !_beeped) Sounds.Play("metal_detector_beep", transform.TransformPoint(new Vector3(0, 2, -25.6f)));
            _beeped = through;
        }

        /// <summary>Its doors open for whoever's coming out or going in, and they're shut before anybody's gone.</summary>
        void RunLift(float dt)
        {
            bool open = false;
            foreach (var walker in SwingGate.Walkers)
            {
                var off = transform.InverseTransformPoint(walker.position) - new Vector3(CityHall.LiftX, 0, CityHall.LiftFront);
                if (Mathf.Abs(off.x) > 0.5f || off.z < -1.2f || off.z > 0.85f || walker.GetComponent<RobberMotor>()) continue;
                open = true;
                break;
            }
            if (open && !_riding) Sounds.Play("now_serving_ding", _left.position);
            _riding = open;
            _slid = Mathf.MoveTowards(_slid, open ? 1 : 0, dt * 3);
            const float door = CityHall.LiftDoor / 2, slides = (CityHall.LiftWide - CityHall.LiftDoor) / 2 - 0.1f;
            // They're as wide as there's room for beside them, so they fold up a little as they go.
            foreach (var (leaf, side) in new[] { (_left, -1), (_right, 1) })
            {
                float wide = Mathf.Lerp(door, slides, _slid);
                leaf.localPosition = new Vector3(side * (Mathf.Lerp(0, door, _slid) + wide / 2), leaf.localPosition.y, leaf.localPosition.z);
                leaf.localScale = new Vector3(wide, leaf.localScale.y, leaf.localScale.z);
            }
        }
    }
}
