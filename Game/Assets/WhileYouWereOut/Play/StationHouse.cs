using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The police station, in the corner by the storage lot. It's a real building that everybody sees the same, and the walls are where the
    /// rules say, so the server agrees about what's in the way. The inside only shows when you're near. (docs/plan-station.md)
    /// </summary>
    public sealed class StationHouse : MonoBehaviour
    {
        const float SeeInside = 70, SeeLamps = 90, DeskAt = PoliceStation.Middle - 0.4f, DeskZ = PoliceStation.Front + 3;
        static readonly Color Brick = new Color(0.42f, 0.25f, 0.2f), Plaster = new Color(0.6f, 0.62f, 0.58f), Steel = new Color(0.32f, 0.34f, 0.37f), Tiles = new Color(0.36f, 0.38f, 0.38f),
            Blue = new Color(0.1f, 0.17f, 0.36f), Pale = new Color(0.93f, 0.92f, 0.88f);

        readonly List<Light> _outside = new List<Light>();
        readonly List<(RobberBody body, Vector3 at, float yaw)> _officers = new List<(RobberBody, Vector3, float)>();
        Transform _inside, _sideDoor, _pane, _broken, _box;
        Renderer _bellGlow;
        Light _bellLight;
        static readonly Vector3 BellAt = new Vector3(PoliceStation.EvidenceX + 0.85f, 2.4f, PoliceStation.HallAt + PoliceStation.Thick / 2);
        Collider _sideDoorSolid;
        float _swung, _stepped;
        Vector3 _copAt;
        readonly List<(int bit, Transform leaf, Vector3 shut, Collider solid)> _gates = new List<(int, Transform, Vector3, Collider)>();

        /// <summary>The cell whose gate's shut for you, even if somebody else in there has it open. -1 if you're free.</summary>
        public int Holds = -1;
        bool _heard;

        /// <summary>What the server says about the back of the place, or null from too far off to be told.</summary>
        public OnlineHouse.StationText Now { get; private set; }
        public StationRound.Noise Noise { get; private set; }
        public bool IsNear => _inside && _inside.gameObject.activeSelf;

        public void Hear(OnlineHouse.StationText now)
        {
            var was = Now;
            Now = now is { on: true } ? now : null;
            if (Now == null)
            {
                _heard = false;
                return;
            }
            Noise = new StationRound.Noise(now.noise, now.from);
            if (_heard && now.window && was?.window != true) Sounds.Play("smash_glass", transform.TransformPoint(new Vector3(PoliceStation.SideDoor.X, 1.5f, PoliceStation.WindowZ)));
            if (_heard && now.door != (was?.door == true)) Sounds.Play(now.door ? "door_open" : "door_close", transform.TransformPoint(new Vector3(PoliceStation.SideDoor.X, 1.2f, PoliceStation.SideDoorZ)));
            int had = was?.gates ?? 0;
            if (_heard)
                foreach (var gate in _gates)
                    if ((gate.bit & now.gates) != (gate.bit & had)) Sounds.Play((gate.bit & now.gates) != 0 ? "cell_gate_open" : "cell_gate_close", transform.TransformPoint(gate.shut + Vector3.up * 1.2f));
            _heard = true;
            _pane.gameObject.SetActive(!now.window);
            _broken.gameObject.SetActive(now.window);
            _box.gameObject.SetActive(now.box);
        }

        /// <summary>You've just done that yourself.</summary>
        public void Opened(string what)
        {
            if (Now == null) return;
            Hear(new OnlineHouse.StationText { on = true, door = Now.door || what == "door", window = Now.window || what == "window", box = Now.box, noise = Now.noise, from = Now.from, hours = Now.hours, mates = Now.mates, gates = Now.gates | (what == "gate" ? PoliceStation.LobbyGate : 0) });
        }

        /// <summary>You can hear the one in the hall coming.</summary>
        public void HearSteps(Officer cop)
        {
            var at = transform.TransformPoint(new Vector3(cop.X, 0, cop.Z));
            float moved = Vector3.Distance(at, _copAt);
            _copAt = at;
            bool wondering = cop.Doing == "radio_talk", asks = wondering && !_wondering && moved <= 1;
            _wondering = wondering;
            if (asks) Say("hall_who"); // they've just heard a window break
            if (moved > 1) return;
            if ((_stepped += moved) < 0.75f) return;
            _stepped = 0;
            Sounds.Play("officer_step", at);
        }

        bool _wondering;
        AudioSource _room, _bell;
        float _ringing;
        bool _within;

        /// <summary>The one in the hall says something, from wherever they are. She's the second of the two voices.</summary>
        public void Say(string line) => Sounds.Play(line + "_b", _copAt + Vector3.up * 1.6f);

        /// <summary>Somebody's just opened a cell.</summary>
        public void Ring() => _ringing = 12;

        void RunSounds(float dt)
        {
            if (!_room)
            {
                _room = Sounds.FlatLoop("station_inside", _inside);
                _bell = Sounds.Loop("station_bell", _inside, BellAt);
                (_bell.minDistance, _bell.maxDistance) = (6, 60);
            }
            if (!_room.isPlaying) _room.Play(); // it stops whenever the inside's put away
            Sounds.Fade(_room, "station_inside", _within, dt);
            bool rings = (_ringing -= dt) > 0;
            bool lit = rings && Mathf.Repeat(_ringing * 2.5f, 1) < 0.5f;
            if (_bellLight.enabled != lit) ShowBell(lit);
            if (rings == _bell.isPlaying) return;
            if (rings) _bell.Play();
            else _bell.Stop();
        }

        void ShowBell(bool lit)
        {
            _bellLight.enabled = lit;
            if (_bellGlow) _bellGlow.sharedMaterial = Look.Material(lit ? new Color(1, 0.12f, 0.08f) : new Color(0.35f, 0.05f, 0.04f), lit ? "Glow" : "Solid");
        }

        /// <summary>You've just let everybody of yours out of that one.</summary>
        public void Freed(int cell)
        {
            if (Now == null) return;
            Hear(new OnlineHouse.StationText { on = true, door = Now.door, window = Now.window, box = Now.box, noise = Now.noise, from = Now.from, hours = Now.hours, mates = Now.mates & ~(1 << cell), gates = Now.gates | 1 << cell });
            Ring();
        }

        public void Emptied()
        {
            if (Now != null) Now.box = false;
            _box.gameObject.SetActive(false);
        }

        public static StationHouse Build(Transform street)
        {
            var station = new GameObject("Police station").AddComponent<StationHouse>();
            station.transform.SetParent(street, false);
            station.BuildOutside();
            station._inside = new GameObject("Inside").transform;
            station._inside.SetParent(station.transform, false);
            station.BuildInside();
            station.BuildWaysIn();
            var moves = new HashSet<Transform> { station._inside, station._sideDoor, station._pane, station._broken, station._box };
            foreach (var gate in station._gates) moves.Add(gate.leaf);
            if (station._bellGlow) moves.Add(station._bellGlow.transform);
            foreach (var part in new[] { station.transform, station._inside }.Concat(station._gates.Select(g => g.leaf)))
                foreach (int _ in part.gameObject.AddComponent<Merged>().TakeIn(moves)) { }
            station._broken.gameObject.SetActive(false);
            station._box.gameObject.SetActive(false);
            station._inside.gameObject.SetActive(false);
            return station;
        }

        static GameObject Box(string name, Transform parent, float x0, float y0, float z0, float x1, float y1, float z1, Color color, bool collides = false, string kind = "Solid") =>
            Look.Box(name, parent, new Vector3((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), new Vector3(x1 - x0, y1 - y0, z1 - z0), color, kind: kind, collides: collides);

        static Transform Put(string model, Transform parent, Vector3 at, float yaw)
        {
            if (!HouseView.Model(model)) return null;
            var spot = new GameObject(model).transform;
            spot.SetParent(parent, false);
            spot.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            HouseView.AddModel(HouseView.Model(model), spot, Vector3.zero, Color.white);
            foreach (var part in spot.GetComponentsInChildren<Renderer>())
                if (part.name.EndsWith("_glow")) part.sharedMaterial = Look.Material(new Color(0.75f, 0.85f, 1), "Glow");
            return spot;
        }

        /// <summary>To bump into, for something that's a model.</summary>
        static void Solid(Transform parent, float x0, float z0, float x1, float z1, float tall, int layer = Layers.Solid) =>
            Look.Box("Solid", parent, new Vector3((x0 + x1) / 2, tall / 2, (z0 + z1) / 2), new Vector3(x1 - x0, tall, z1 - z0), Color.gray, layer).GetComponent<Renderer>().enabled = false;

        static Light Lamp(Transform parent, Vector3 at, float intensity, float range, Color color)
        {
            var lamp = new GameObject("Light").AddComponent<Light>();
            lamp.transform.SetParent(parent, false);
            lamp.transform.localPosition = at;
            (lamp.type, lamp.intensity, lamp.range, lamp.color, lamp.shadows) = (LightType.Point, intensity, range, color, LightShadows.None);
            return lamp;
        }

        void BuildOutside()
        {
            const float west = PoliceStation.Middle - PoliceStation.HalfWidth, east = PoliceStation.Middle + PoliceStation.HalfWidth, front = PoliceStation.Front, back = PoliceStation.Back,
                tall = PoliceStation.Height, half = PoliceStation.Thick / 2, door = PoliceStation.DoorX, wide = PoliceStation.DoorWide / 2;
            foreach (var (x0, z0, x1, z1) in PoliceStation.Walls)
            {
                bool outer = x0 < west || x1 > east || z0 < front || z1 > back;
                if (outer) Box("Wall", transform, x0, -0.1f, z0, x1, tall, z1, Brick, true);
            }
            Box("Lintel", transform, door - wide, PoliceStation.DoorHigh, front - half, door + wide, tall, front + half, Brick, true);
            Box("Roof", transform, west - 0.3f, tall, front - 0.3f, east + 0.3f, tall + 0.2f, back + 0.3f, Steel, true);
            // Only around the outside: in one piece, it'd be a ceiling under the ceiling.
            foreach (var (x0, z0, x1, z1) in new[]
            {
                (west - half - 0.02f, front - half - 0.02f, east + half + 0.02f, front - half), (west - half - 0.02f, back + half, east + half + 0.02f, back + half + 0.02f),
                (west - half - 0.02f, front - half, west - half, back + half), (east + half, front - half, east + half + 0.02f, back + half),
            })
                Box("Band", transform, x0, tall - 0.5f, z0, x1, tall - 0.3f, z1, Blue);
            // Windows that are only lit up: nobody sees in, and nobody gets in.
            foreach (float x in new[] { west + 1.9f, door + 3.6f, door + 6.2f, east - 2.6f })
            {
                Box("Frame", transform, x - 0.85f, 1, front - half - 0.03f, x + 0.85f, 2.2f, front - half, Pale);
                Box("Window", transform, x - 0.78f, 1.07f, front - half - 0.04f, x + 0.78f, 2.13f, front - half - 0.01f, new Color(0.5f, 0.52f, 0.46f), kind: "Glow");
                for (float bar = -0.52f; bar < 0.6f; bar += 0.26f) Box("Bar", transform, x + bar - 0.012f, 1.07f, front - half - 0.07f, x + bar + 0.012f, 2.13f, front - half - 0.045f, Steel);
            }
            // The frame around the door, and a canopy with a lamp post on either side.
            foreach (int side in new[] { -1, 1 })
            {
                float x = door + side * (wide + 0.06f);
                Box("Door frame", transform, x - 0.06f, 0, front - half - 0.05f, x + 0.06f, PoliceStation.DoorHigh + 0.08f, front + half + 0.05f, Blue);
                float post = door + side * 1.95f, step = front - 0.75f; // clear of the canopy
                Put("police_lamp", transform, new Vector3(post, 0, step), 180);
                Solid(transform, post - 0.12f, step - 0.12f, post + 0.12f, step + 0.12f, 2.6f, Layers.Glass);
            }
            Box("Canopy", transform, door - 1.5f, PoliceStation.DoorHigh + 0.12f, front - 1.3f, door + 1.5f, PoliceStation.DoorHigh + 0.24f, front - half, Blue, true);
            var sign = Put("sign_police", transform, new Vector3(PoliceStation.Middle + 1.4f, 2.46f, front - half), 180);
            if (sign) sign.localScale = Vector3.one * 1.35f; // to be read from across the road

            foreach (var car in PoliceStation.Cars)
            {
                Put("police_car", transform, new Vector3(car.X, 0, car.Y), 90);
                Solid(transform, car.X - PoliceStation.CarLong, car.Y - PoliceStation.CarWide, car.X + PoliceStation.CarLong, car.Y + PoliceStation.CarWide, 1.4f, Layers.Glass);
            }
            _outside.Add(Lamp(transform, new Vector3(door, 2.1f, front - 1), 9, 9, new Color(0.7f, 0.8f, 1)));
            _outside.Add(Lamp(transform, new Vector3(PoliceStation.Middle + 5, 2.9f, front - 2), 8, 10, new Color(1, 0.85f, 0.6f)));
        }

        /// <summary>The side door and the window, and the shelf in the evidence room.</summary>
        void BuildWaysIn()
        {
            const float east = PoliceStation.Middle + PoliceStation.HalfWidth, half = PoliceStation.Thick / 2, tall = PoliceStation.Height, high = PoliceStation.DoorHigh, hall = PoliceStation.HallAt,
                near = PoliceStation.SideDoorZ - PoliceStation.SideDoorWide / 2, far = PoliceStation.SideDoorZ + PoliceStation.SideDoorWide / 2, left = PoliceStation.RoomDoorX - PoliceStation.RoomDoorWide / 2, right = PoliceStation.RoomDoorX + PoliceStation.RoomDoorWide / 2, window = PoliceStation.WindowZ;
            Box("Lintel", transform, east - half, high, near, east + half, tall, far, Brick, true);
            Box("Lining", _inside, east - half - 0.02f, high, near, east - half, tall, far, Plaster);
            Box("Lintel", _inside, left, high, hall - half, right, tall, hall + half, Plaster, true);
            foreach (float z in new[] { near, far }) Box("Side frame", transform, east - half - 0.03f, 0, z - 0.05f, east + half + 0.03f, high + 0.05f, z + 0.05f, Steel);
            foreach (float x in new[] { left, right }) Box("Room frame", _inside, x - 0.05f, 0, hall - half - 0.03f, x + 0.05f, high + 0.05f, hall + half + 0.03f, Steel);
            Box("Step", transform, east + half, -0.1f, near - 0.1f, east + half + 0.8f, 0.01f, far + 0.1f, Pale * 0.5f, true);
            Box("Side lamp", transform, east + half, high + 0.2f, PoliceStation.SideDoorZ - 0.12f, east + half + 0.12f, high + 0.35f, PoliceStation.SideDoorZ + 0.12f, new Color(1, 0.85f, 0.6f), kind: "Glow");
            _outside.Add(Lamp(transform, new Vector3(east + 0.7f, high + 0.1f, PoliceStation.SideDoorZ), 5, 6, new Color(1, 0.85f, 0.6f)));

            // It swings out from its far side.
            _sideDoor = new GameObject("Side door").transform;
            _sideDoor.SetParent(transform, false);
            _sideDoor.localPosition = new Vector3(east, 0, far);
            float wide = PoliceStation.SideDoorWide;
            var leaf = Look.Box("Leaf", _sideDoor, new Vector3(0, high / 2, -wide / 2), new Vector3(0.07f, high, wide - 0.04f), Steel);
            leaf.GetComponent<Renderer>().enabled = false; // only to bump into
            _sideDoorSolid = leaf.GetComponent<Collider>();
            Put("station_side_door", _sideDoor, Vector3.zero, 90);

            // The window, the same from both sides. The wall behind it stays, and climbing through is one move.
            _pane = new GameObject("Pane").transform;
            _broken = new GameObject("Broken").transform;
            foreach (var part in new[] { _pane, _broken }) part.SetParent(transform, false);
            foreach (int side in new[] { -1, 1 })
            {
                var at = new Vector3(east + side * (half + 0.04f), 0.95f, window);
                Put("station_window", _pane, at, 90);
                Put("station_window_broken", _broken, at, 90);
            }

            // Everybody's things are in the one set of lockers, and you only see your own box.
            float shelfX = PoliceStation.Box.X, shelfZ = PoliceStation.Front + half + 0.3f;
            Put("evidence_lockers", _inside, new Vector3(shelfX, 0.01f, shelfZ), 0);
            Solid(_inside, shelfX - 0.6f, shelfZ - 0.25f, shelfX + 0.6f, shelfZ + 0.25f, 2, Layers.Glass);
            _box = new GameObject("Your box").transform;
            _box.SetParent(_inside, false);
            _box.localPosition = new Vector3(shelfX + 0.85f, 0.01f, shelfZ + 0.05f); // on the floor beside them
            Put("evidence_box", _box, Vector3.zero, 8);
            Lamp(_inside, new Vector3((PoliceStation.EvidenceX + east) / 2, tall - 0.5f, (PoliceStation.Front + hall) / 2), 5, 7, new Color(0.9f, 1, 0.9f));
            Box("Tube", _inside, PoliceStation.RoomDoorX - 0.6f, tall - 0.12f, window - 0.06f, PoliceStation.RoomDoorX + 0.6f, tall - 0.06f, window + 0.06f, new Color(0.9f, 1, 0.9f), kind: "Glow");
        }

        void BuildInside()
        {
            const float west = PoliceStation.Middle - PoliceStation.HalfWidth, east = PoliceStation.Middle + PoliceStation.HalfWidth, front = PoliceStation.Front, back = PoliceStation.Back,
                tall = PoliceStation.Height, half = PoliceStation.Thick / 2, hall = PoliceStation.HallAt, cells = PoliceStation.CellsAt, thin = 0.02f;
            Box("Floor", _inside, west, -0.2f, front - half, east, 0.01f, back, Tiles, true);
            foreach (var (x0, z0, x1, z1) in PoliceStation.Walls)
            {
                bool outer = x0 < west || x1 > east || z0 < front || z1 > back;
                if (!outer) Box("Wall", _inside, x0, 0, z0, x1, tall, z1, Plaster, true);
                // The brick's only for the outside.
                else if (z1 > back) Box("Lining", _inside, west + half, 0, z0 - thin, east - half, tall, z0, Plaster);
                else if (z0 < front) Box("Lining", _inside, Mathf.Max(x0, west + half), 0, z1, Mathf.Min(x1, east - half), tall, z1 + thin, Plaster);
                else if (x0 < west) Box("Lining", _inside, x1, 0, front + half, x1 + thin, tall, back - half, Plaster);
                else Box("Lining", _inside, x0 - thin, 0, Mathf.Max(z0, front + half), x0, tall, Mathf.Min(z1, back - half), Plaster);
            }
            Box("Ceiling", _inside, west + half, tall - 0.06f, front + half, east - half, tall - 0.01f, back - half, Pale * 0.75f);
            BuildBars(west, PoliceStation.EvidenceX, hall, PoliceStation.Thick, (PoliceStation.LobbyGateX, PoliceStation.LobbyGate));
            BuildBars(west, east, cells, PoliceStation.Thick, Enumerable.Range(0, PoliceStation.Cells).Select(c => (PoliceStation.CellGate(c).X, 1 << c)).ToArray());

            // The front desk, with whoever's on behind it.
            Put("booking_desk", _inside, new Vector3(DeskAt, 0.01f, DeskZ), 180);
            Solid(_inside, DeskAt - 1.28f, DeskZ - 0.42f, DeskAt + 1.28f, DeskZ + 0.42f, 1.1f, Layers.Glass);
            Put("corkboard", _inside, new Vector3(west + half + 0.05f, 1.5f, front + 2.8f), 90);
            // Two benches, with their backs to the bars.
            foreach (float x in new[] { west + 1.8f, west + 3.95f })
            {
                Put("holding_bench", _inside, new Vector3(x, 0.01f, hall - 0.35f), 180);
                Solid(_inside, x - 1, hall - 0.57f, x + 1, hall - 0.13f, 0.9f, Layers.Glass);
            }
            // Where they take your picture, on the wall past the desk.
            Put("height_chart", _inside, new Vector3(PoliceStation.EvidenceX - half, 0.01f, front + 3.4f), 270);
            var camera = new Vector3(PoliceStation.EvidenceX - 1.9f, 0.01f, front + 3.4f);
            Put("mugshot_camera", _inside, camera, 90);
            Solid(_inside, camera.x - 0.2f, camera.z - 0.2f, camera.x + 0.2f, camera.z + 0.2f, 1.6f, Layers.Glass);
            var evidence = new GameObject("Evidence sign").transform;
            evidence.SetParent(_inside, false);
            evidence.localPosition = new Vector3(PoliceStation.RoomDoorX, 0, hall + half);
            if (Put("station_bell", _inside, BellAt, 0) is { } bell) _bellGlow = bell.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name.EndsWith("_glow"));
            _bellLight = Lamp(_inside, BellAt + new Vector3(0, -0.2f, 0.4f), 7, 9, new Color(1, 0.15f, 0.1f));
            ShowBell(false);
            StreetSign.Write(evidence, "Evidence", 0.03f, 1.3f, 0.16f, Blue, (Vector3.forward, 2.55f));

            for (int cell = 0; cell < PoliceStation.Cells; cell++)
            {
                float left = west + cell * PoliceStation.CellWide + half, right = left + PoliceStation.CellWide - 2 * half;
                // Two bunks, one over the other, along the wall and clear of where people are put. The pillows are at the back.
                Put("cell_bunk", _inside, new Vector3(left + 0.44f, 0.01f, back - half - 1), 270);
                Solid(_inside, left, back - 2.08f, left + 0.86f, back - half, 1.75f, Layers.Glass);
                Put("cell_toilet", _inside, new Vector3(right - 0.55f, 0.01f, back - half - thin), 180);
                Solid(_inside, right - 0.85f, back - 0.75f, right - 0.25f, back - half, 0.95f, Layers.Glass);
                Lamp(_inside, new Vector3((left + right) / 2, tall - 0.5f, (cells + back) / 2), 4.5f, 6, new Color(0.85f, 0.95f, 0.85f));
                Box("Tube", _inside, (left + right) / 2 - 0.6f, tall - 0.12f, (cells + back) / 2 - 0.06f, (left + right) / 2 + 0.6f, tall - 0.06f, (cells + back) / 2 + 0.06f, new Color(0.85f, 0.95f, 0.85f), kind: "Glow");
            }
            foreach (var at in new[] { new Vector3(west + 4, tall - 0.5f, (front + hall) / 2), new Vector3(DeskAt, tall - 0.5f, (front + hall) / 2), new Vector3(PoliceStation.Middle, tall - 0.5f, (hall + cells) / 2) })
            {
                Lamp(_inside, at, 6, 9, new Color(0.95f, 1, 0.92f));
                Box("Tube", _inside, at.x - 0.7f, tall - 0.12f, at.z - 0.06f, at.x + 0.7f, tall - 0.06f, at.z + 0.06f, new Color(0.9f, 1, 0.9f), kind: "Glow");
            }
        }

        /// <summary>Floor to ceiling, with gates in them that slide open. You bump into it, and you can see past it.</summary>
        void BuildBars(float x0, float x1, float z, float thick, params (float x, int bit)[] gates)
        {
            const float tall = PoliceStation.Height, wide = PoliceStation.GateWide / 2, reaches = 2.4f; // each front's 4.8 m across, with the gate in the middle
            float solid = x0, drawn = x0;
            Box("Beam", _inside, x0, 3, z - 0.06f, x1, tall, z + 0.16f, Steel); // they stop short of the ceiling
            foreach (var (x, bit) in gates)
            {
                Fill(drawn, x - reaches);
                Solid(_inside, solid, z - thick / 2, x - wide, z + thick / 2, tall, Layers.Glass);
                (solid, drawn) = (x + wide, x + reaches);
                // The gate runs along just behind the rest of them.
                var leaf = new GameObject("Gate").transform;
                leaf.SetParent(_inside, false);
                leaf.localPosition = new Vector3(x, 0, z);
                if (Put("cell_front", _inside, new Vector3(x, 0.01f, z), 180) is { } front) front.GetComponentsInChildren<Transform>().First(t => t.name == "cell_front_slide").SetParent(leaf, true);
                var stops = Look.Box("Solid", _inside, new Vector3(x, tall / 2, z), new Vector3(2 * wide, tall, thick), Color.gray, Layers.Glass);
                stops.GetComponent<Renderer>().enabled = false;
                _gates.Add((bit, leaf, new Vector3(x, 0, z), stops.GetComponent<Collider>()));
            }
            Fill(drawn, x1);
            Solid(_inside, solid, z - thick / 2, x1, z + thick / 2, tall, Layers.Glass);

            // More bars, or only a post where a wall comes up to them.
            void Fill(float a, float b)
            {
                if (b - a > 0.3f) Row(_inside, a, b, z);
                else if (b > a) Box("Post", _inside, a, 0, z - 0.036f, b, 3, z + 0.036f, Steel);
            }
        }

        /// <summary>A meter at a time, squeezed a little to come out even.</summary>
        static void Row(Transform parent, float x0, float x1, float z)
        {
            int count = Mathf.CeilToInt(x1 - x0 - 0.01f);
            float each = (x1 - x0) / count;
            for (int i = 0; i < count; i++)
                if (Put("cell_bars", parent, new Vector3(x0 + (i + 0.5f) * each, 0.01f, z), 180) is { } bars) bars.localScale = new Vector3(each, 1, 1);
        }

        void PostOfficers()
        {
            // The other one, in the back, is on their round. (StationRound)
            foreach (var (skin, x, z, yaw) in new[] { ("male_police_sergeant", DeskAt + 0.3f, DeskZ + 0.85f, 190f) })
            {
                var body = new GameObject(skin).AddComponent<RobberBody>();
                body.transform.SetParent(_inside, false);
                body.Build(skin);
                body.EmptyHanded = true;
                _officers.Add((body, new Vector3(x, 0.01f, z), yaw));
            }
        }

        /// <summary>Every so often. The outside lamps are for the dark, and the inside's only there for somebody near it.</summary>
        public void Mind(Vector3 here, bool dark)
        {
            float away = Vector2.Distance(new Vector2(here.x, here.z), new Vector2(PoliceStation.Middle, (PoliceStation.Front + PoliceStation.Back) / 2));
            _within = PoliceStation.IsInside(here.x, here.z);
            foreach (var lamp in _outside) lamp.enabled = dark && away < SeeLamps;
            bool near = away < SeeInside;
            if (_inside.gameObject.activeSelf != near) _inside.gameObject.SetActive(near);
            if (near && _officers.Count == 0) PostOfficers();
        }

        void Update()
        {
            if (!_inside || !_inside.gameObject.activeSelf) return;
            RunSounds(Time.deltaTime);
            float turn = transform.eulerAngles.y;
            bool open = Now is { door: true };
            if (_sideDoorSolid.enabled == open) _sideDoorSolid.enabled = !open; // nobody's shoved by it
            _swung = Mathf.MoveTowards(_swung, open ? 1 : 0, Time.deltaTime * 3);
            _sideDoor.localRotation = Quaternion.Euler(0, -105 * Mathf.SmoothStep(0, 1, _swung), 0);
            int gates = Now?.gates ?? 0;
            foreach (var (bit, leaf, shut, solid) in _gates)
            {
                bool isOpen = (gates & bit) != 0;
                bool stops = !isOpen || Holds >= 0 && bit == 1 << Holds;
                if (solid.enabled != stops) solid.enabled = stops;
                leaf.localPosition = Vector3.MoveTowards(leaf.localPosition, shut + (isOpen ? Vector3.right * (PoliceStation.GateWide - 0.1f) : Vector3.zero), Time.deltaTime * 2.5f);
            }
            foreach (var (body, at, yaw) in _officers)
                body.Show(new EntityState { Position = transform.TransformPoint(at).ToRules(), Yaw = yaw + turn }, Time.deltaTime);
        }
    }
}
