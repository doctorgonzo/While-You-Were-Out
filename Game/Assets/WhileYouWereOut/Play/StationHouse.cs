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
            Blue = new Color(0.1f, 0.17f, 0.36f), Wood = new Color(0.36f, 0.25f, 0.16f), Blanket = new Color(0.33f, 0.36f, 0.3f), Pale = new Color(0.93f, 0.92f, 0.88f);

        readonly List<Light> _outside = new List<Light>();
        readonly List<(RobberBody body, Vector3 at, float yaw)> _officers = new List<(RobberBody, Vector3, float)>();
        Transform _inside;

        public static StationHouse Build(Transform street)
        {
            var station = new GameObject("Police station").AddComponent<StationHouse>();
            station.transform.SetParent(street, false);
            station.BuildOutside();
            station._inside = new GameObject("Inside").transform;
            station._inside.SetParent(station.transform, false);
            station.BuildInside();
            foreach (var part in new[] { station.transform, station._inside })
                foreach (int _ in part.gameObject.AddComponent<Merged>().TakeIn(new HashSet<Transform> { station._inside })) { }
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
            Box("Band", transform, west - half - 0.02f, tall - 0.5f, front - half - 0.02f, east + half + 0.02f, tall - 0.3f, back + half + 0.02f, Blue);
            // Windows that are only lit up: nobody sees in, and nobody gets in.
            foreach (float x in new[] { west + 1.9f, door + 3.6f, door + 6.2f, east - 2.6f })
            {
                Box("Frame", transform, x - 0.85f, 1, front - half - 0.03f, x + 0.85f, 2.2f, front - half, Pale);
                Box("Window", transform, x - 0.78f, 1.07f, front - half - 0.04f, x + 0.78f, 2.13f, front - half - 0.01f, new Color(0.5f, 0.52f, 0.46f), kind: "Glow");
                for (float bar = -0.52f; bar < 0.6f; bar += 0.26f) Box("Bar", transform, x + bar - 0.012f, 1.07f, front - half - 0.07f, x + bar + 0.012f, 2.13f, front - half - 0.045f, Steel);
            }
            // The step, the frame around the door, and a canopy with a lamp on either side.
            foreach (int side in new[] { -1, 1 })
            {
                float x = door + side * (wide + 0.06f);
                Box("Door frame", transform, x - 0.06f, 0, front - half - 0.05f, x + 0.06f, PoliceStation.DoorHigh + 0.08f, front + half + 0.05f, Blue);
                Box("Lamp", transform, x + side * 0.3f - 0.1f, 2, front - half - 0.25f, x + side * 0.3f + 0.1f, 2.3f, front - half, new Color(0.35f, 0.5f, 1), kind: "Glow");
            }
            Box("Canopy", transform, door - 1.5f, PoliceStation.DoorHigh + 0.12f, front - 1.3f, door + 1.5f, PoliceStation.DoorHigh + 0.24f, front - half, Blue, true);
            var sign = new GameObject("Sign").transform;
            sign.SetParent(transform, false);
            sign.localPosition = new Vector3(PoliceStation.Middle + 1.4f, 0, front - half);
            Look.Box("Board", sign, new Vector3(0, 2.85f, -0.05f), new Vector3(4.6f, 0.75f, 0.08f), Blue, collides: false);
            StreetSign.Write(sign, "Police", 0.1f, 4, 0.5f, Pale, (Vector3.back, 2.85f));

            foreach (var car in PoliceStation.Cars)
            {
                Put("police_car", transform, new Vector3(car.X, 0, car.Y), 90);
                Solid(transform, car.X - PoliceStation.CarLong, car.Y - PoliceStation.CarWide, car.X + PoliceStation.CarLong, car.Y + PoliceStation.CarWide, 1.4f, Layers.Glass);
            }
            _outside.Add(Lamp(transform, new Vector3(door, 2.1f, front - 1), 9, 9, new Color(0.7f, 0.8f, 1)));
            _outside.Add(Lamp(transform, new Vector3(PoliceStation.Middle + 5, 2.9f, front - 2), 8, 10, new Color(1, 0.85f, 0.6f)));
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
                else Box("Lining", _inside, x0 - thin, 0, front + half, x0, tall, back - half, Plaster);
            }
            Box("Ceiling", _inside, west + half, tall - 0.06f, front + half, east - half, tall - 0.01f, back - half, Pale * 0.75f);
            foreach (var (x0, z0, x1, z1) in PoliceStation.Bars) BuildBars(x0, x1, (z0 + z1) / 2, z1 - z0);

            // The front desk, with whoever's on behind it.
            Box("Desk", _inside, DeskAt - 1.7f, 0, DeskZ - 0.35f, DeskAt + 1.7f, 1.05f, DeskZ + 0.35f, Wood, true);
            Box("Desk top", _inside, DeskAt - 1.8f, 1.05f, DeskZ - 0.42f, DeskAt + 1.8f, 1.1f, DeskZ + 0.42f, Wood * 0.7f);
            Box("Papers", _inside, DeskAt - 0.9f, 1.1f, DeskZ - 0.2f, DeskAt - 0.6f, 1.13f, DeskZ + 0.2f, Pale);
            Put("corkboard", _inside, new Vector3(west + half + 0.05f, 1.5f, front + 2.8f), 90);
            Box("Bench", _inside, west + 1.4f, 0.4f, hall - 0.75f, west + 4.6f, 0.47f, hall - 0.3f, Wood);
            foreach (float x in new[] { west + 1.6f, west + 4.3f }) Box("Leg", _inside, x, 0, hall - 0.7f, x + 0.1f, 0.4f, hall - 0.35f, Steel);
            Solid(_inside, west + 1.4f, hall - 0.75f, west + 4.6f, hall - 0.3f, 0.47f, Layers.Glass);
            // Where the evidence goes. Nobody gets in there yet.
            Box("Evidence door", _inside, PoliceStation.EvidenceX + 2, 0, hall + half, PoliceStation.EvidenceX + 3, 2.1f, hall + half + 0.05f, Steel);
            var evidence = new GameObject("Evidence sign").transform;
            evidence.SetParent(_inside, false);
            evidence.localPosition = new Vector3(PoliceStation.EvidenceX + 2.5f, 0, hall + half);
            StreetSign.Write(evidence, "Evidence", 0.03f, 1.3f, 0.16f, Blue, (Vector3.forward, 2.35f));

            for (int cell = 0; cell < PoliceStation.Cells; cell++)
            {
                float left = west + cell * PoliceStation.CellWide + half, right = left + PoliceStation.CellWide - 2 * half;
                // Two bunks, one over the other, along the wall and clear of where people are put.
                foreach (float y in new[] { 0.42f, 1.5f })
                {
                    Box("Bunk", _inside, left, y, back - 2.1f, left + 0.75f, y + 0.06f, back - half, Steel, true);
                    Box("Mattress", _inside, left + 0.03f, y + 0.06f, back - 2.07f, left + 0.72f, y + 0.17f, back - half - 0.03f, Blanket);
                    Box("Pillow", _inside, left + 0.1f, y + 0.17f, back - half - 0.45f, left + 0.65f, y + 0.25f, back - half - 0.08f, Pale * 0.8f);
                }
                foreach (float z in new[] { back - 2.1f, back - half - 0.06f }) Box("Post", _inside, left + 0.69f, 0, z, left + 0.75f, 1.9f, z + 0.06f, Steel);
                if (Put("toilet", _inside, new Vector3(right - 0.55f, 0.01f, back - 0.55f), 180)) Solid(_inside, right - 0.8f, back - 0.95f, right - 0.3f, back - half, 0.8f, Layers.Glass);
                Lamp(_inside, new Vector3((left + right) / 2, tall - 0.5f, (cells + back) / 2), 4.5f, 6, new Color(0.85f, 0.95f, 0.85f));
                Box("Tube", _inside, (left + right) / 2 - 0.6f, tall - 0.12f, (cells + back) / 2 - 0.06f, (left + right) / 2 + 0.6f, tall - 0.06f, (cells + back) / 2 + 0.06f, new Color(0.85f, 0.95f, 0.85f), kind: "Glow");
            }
            foreach (var at in new[] { new Vector3(west + 4, tall - 0.5f, (front + hall) / 2), new Vector3(DeskAt, tall - 0.5f, (front + hall) / 2), new Vector3(PoliceStation.Middle, tall - 0.5f, (hall + cells) / 2) })
            {
                Lamp(_inside, at, 6, 9, new Color(0.95f, 1, 0.92f));
                Box("Tube", _inside, at.x - 0.7f, tall - 0.12f, at.z - 0.06f, at.x + 0.7f, tall - 0.06f, at.z + 0.06f, new Color(0.9f, 1, 0.9f), kind: "Glow");
            }
        }

        /// <summary>Floor to ceiling, with a frame where the way through is. It's all one thing to bump into, and you can see past it.</summary>
        void BuildBars(float x0, float x1, float z, float thick)
        {
            const float apart = 0.14f, thin = 0.014f, tall = PoliceStation.Height;
            for (float x = x0 + apart / 2; x < x1; x += apart) Box("Bar", _inside, x - thin, 0, z - thin, x + thin, tall, z + thin, Steel);
            foreach (float y in new[] { 0.12f, 1.1f, 2.15f }) Box("Rail", _inside, x0, y - 0.025f, z - 0.02f, x1, y + 0.025f, z + 0.02f, Steel);
            for (float middle = x0 + PoliceStation.CellWide / 2; middle < x1; middle += PoliceStation.CellWide)
            {
                foreach (int side in new[] { -1, 1 }) Box("Gate", _inside, middle + side * 0.5f - 0.035f, 0, z - 0.035f, middle + side * 0.5f + 0.035f, 2.15f, z + 0.035f, Steel);
                Box("Lock", _inside, middle + 0.34f, 0.95f, z - 0.05f, middle + 0.5f, 1.2f, z + 0.05f, Steel * 0.7f);
            }
            Solid(_inside, x0, z - thick / 2, x1, z + thick / 2, tall, Layers.Glass);
        }

        void PostOfficers()
        {
            foreach (var (skin, x, z, yaw) in new[] { ("male_police_sergeant", DeskAt + 0.3f, DeskZ + 0.85f, 190f), ("female_police_officer_2", PoliceStation.Middle + 1.5f, (PoliceStation.HallAt + PoliceStation.CellsAt) / 2, 335f) })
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
            foreach (var lamp in _outside) lamp.enabled = dark && away < SeeLamps;
            bool near = away < SeeInside;
            if (_inside.gameObject.activeSelf != near) _inside.gameObject.SetActive(near);
            if (near && _officers.Count == 0) PostOfficers();
        }

        void Update()
        {
            if (!_inside || !_inside.gameObject.activeSelf) return;
            float turn = transform.eulerAngles.y;
            foreach (var (body, at, yaw) in _officers)
                body.Show(new EntityState { Position = transform.TransformPoint(at).ToRules(), Yaw = yaw + turn }, Time.deltaTime);
        }
    }
}
