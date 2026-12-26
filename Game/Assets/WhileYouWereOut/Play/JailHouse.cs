using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The jail, which is the police station too, from Andy's plan. The walls and gates are where the rules say, so the server agrees about
    /// what's in the way. What's in the rooms only shows when you're near. (docs/plan-station.md, and docs/plan-map.md, step 4)
    /// </summary>
    public sealed class JailHouse : MonoBehaviour
    {
        const float SeeInside = 75, SeeLamps = 34, SlideCell = 1.4f, SlideGate = 2.35f, DoorOpen = 98;
        static readonly Vector3 BellAt = new Vector3(-3, 2.7f, -20.9f), SergeantAt = new Vector3(6.5f, 0.01f, -24.3f);

        static Building It => Jail.Building;

        /// <summary>A gate that slides, or a door that swings.</summary>
        sealed class Way
        {
            public int Gate;
            public bool Swings;
            public Transform Leaf;
            public Vector3 Shut, Slides;
            public Quaternion Turned;
            public Collider Solid;
            public float Open;
            public bool Lets;
        }

        readonly List<Light> _lamps = new List<Light>();
        readonly List<GameObject> _glows = new List<GameObject>();
        readonly List<Transform> _searchlights = new List<Transform>();
        readonly List<(AudioSource loop, string name)> _rooms = new List<(AudioSource, string)>();
        readonly List<Way> _ways = new List<Way>();
        readonly Dictionary<int, (Vector3 at, float stepped, bool wondering)> _cops = new Dictionary<int, (Vector3, float, bool)>();
        Transform _inside, _pane, _broken, _box;
        AutoDoors _front;
        RobberBody _sergeant;
        Renderer _bellGlow;
        Light _bellLight;
        AudioSource _bell, _siren;
        Transform _rope, _charge;
        readonly List<Transform> _mouths = new List<Transform>(); // both ends of the tunnel
        readonly List<(int gate, Transform shut, Transform open)> _gone = new List<(int, Transform, Transform)>(); // the wall and the fence, before and after
        readonly List<Renderer> _panels = new List<Renderer>();
        readonly List<(Transform light, Vector3 rests, Quaternion turned, Light beam, int which)> _beams = new List<(Transform, Vector3, Quaternion, Light, int)>();
        float _allAt = -99, _nextBeep, _nextYell;
        bool _dark;
        const float LeverWave = 0.12f; // seconds from one cell to the next

        /// <summary>What time it is there, which the lights and whoever looks in on solitary go by.</summary>
        public System.DateTime Town { get; private set; }

        /// <summary>The searchlights are on.</summary>
        public bool Lights => _dark && !(Now?.dark > 0);
        readonly Dictionary<int, Transform> _loose = new Dictionary<int, Transform>(); // the bit of wall behind each poster
        readonly Dictionary<int, Transform> _posters = new Dictionary<int, Transform>();
        static readonly Vector3 SpeakerAt = new Vector3(0, 4, -18.5f);
        long _paged = -1;
        int _room = -1;
        float _ringing;
        bool _heard;
        Vector3 _here;

        /// <summary>The cell whose gate's shut for you, even if somebody else in there has it open. -1 if you're free.</summary>
        public int Holds = -1;

        /// <summary>Whether a gate's standing open for a cop walking somebody through. It's still shut to everybody else.</summary>
        public System.Func<int, bool> LetsBy = _ => false;

        /// <summary>The cell whose poster you've got hold of, or -1.</summary>
        public int Lifts = -1;

        /// <summary>What the server says about the back of the place, or null from too far off to be told.</summary>
        public OnlineHouse.StationText Now { get; private set; }
        public JailRound.Noise Noise { get; private set; }
        public bool IsNear => _inside && _inside.gameObject.activeSelf;

        static bool IsOpen(OnlineHouse.StationText now, int gate) => now != null && Jail.IsOpen(gate, now.cells, now.gates);

        public void Hear(OnlineHouse.StationText now)
        {
            var was = Now;
            Now = now is { on: true } ? now : null;
            foreach (var (gate, shut, open) in _gone)
            {
                if (shut) shut.gameObject.SetActive(!IsOpen(Now, gate));
                if (open) open.gameObject.SetActive(IsOpen(Now, gate));
            }
            if (_rope) _rope.gameObject.SetActive(Now?.rope == true);
            foreach (var mouth in _mouths) mouth.gameObject.SetActive(IsHole(Jail.Solitary));
            if (_charge) _charge.gameObject.SetActive(Now?.fuse > 0);
            bool powered = !(Now?.dark > 0);
            foreach (var panel in _panels) panel.sharedMaterial = powered ? Look.Material(new Color(0.93f, 1, 0.92f), "Glow") : Look.Material(new Color(0.2f, 0.22f, 0.2f), "Solid");
            foreach (var (cell, wall) in _loose) if (wall.gameObject.activeSelf == IsHole(cell)) wall.gameObject.SetActive(!IsHole(cell));
            if (Now == null)
            {
                _heard = false;
                return;
            }
            Noise = new JailRound.Noise(now.noise, new System.Numerics.Vector2(now.fromX, now.fromZ));
            if (_heard && now.window && was?.window != true) Sounds.Play("smash_glass", transform.parent.TransformPoint(new Vector3(Jail.OutsideWindow.X, 1.9f, Jail.OutsideWindow.Y)));
            bool all = _heard && now.all && was?.all != true, shutAll = _heard && !now.all && was?.all == true;
            if (all)
            {
                _allAt = Time.time;
                Sounds.Play("jail_buzzer", transform.TransformPoint(new Vector3(0, 3, -8)));
                Sounds.Play("jail_all_cells_open", transform.TransformPoint(new Vector3(_here.x < 0 ? -30 : 30, 3, -4)));
            }
            if (_heard && now.dark > 0 != was?.dark > 0) Sounds.PlayFlat(now.dark > 0 ? "power_off" : "power_on");
            if (_heard && now.rope && was?.rope != true && _rope) Sounds.Play("sheet_climb", _rope.position + Vector3.up * 2);
            if (_heard)
                foreach (var way in _ways)
                    if (way.Gate < Jail.Cells && (all || shutAll)) continue; // that's one noise, and not two dozen
                    else if (way.Gate == Jail.WeakWallNumber || way.Gate == Jail.CutFenceNumber) Breaks(way, IsOpen(was, way.Gate), IsOpen(now, way.Gate));
                    else if (IsOpen(now, way.Gate) is var open && open != IsOpen(was, way.Gate) && way.Gate == Jail.DockNumber) Sounds.Play("jail_roller_door", way.Solid.transform.position);
                    else if (open != IsOpen(was, way.Gate))
                        Sounds.Play(way.Swings ? open ? "jail_door_steel_open" : "jail_door_steel_shut" : way.Gate >= Jail.Cells ? open ? "jail_gate_open" : "jail_gate_close" : open ? "cell_gate_open" : "cell_gate_close", way.Solid.transform.position);
            if (_heard && now.alarm && was?.alarm != true)
            {
                Page("jail_pa_escape");
                Sounds.Play("inmate_cheer", transform.TransformPoint(new Vector3(-30, 3, -2)));
            }
            _heard = true;
            _pane.gameObject.SetActive(!now.window);
            _broken.gameObject.SetActive(now.window);
            _box.gameObject.SetActive(now.box);
        }

        void Breaks(Way way, bool was, bool now)
        {
            if (was || !now) return;
            var at = way.Solid.transform.position;
            if (way.Gate == Jail.CutFenceNumber)
            {
                Sounds.Play("wire_cut", at);
                return;
            }
            Sounds.Play("wall_breach", at);
            Burst.Dust(transform, new Vector3(at.x, 1.8f, at.z), Vector3.forward);
            float far = Vector3.Distance(at, transform.TransformPoint(_here));
            if (far < 60) Jolt.Shake(Mathf.Lerp(0.12f, 0.01f, far / 60));
        }

        bool IsHole(int cell) => Now != null && (Now.holes & 1 << cell) != 0;

        /// <summary>Over the speakers, wherever you are in there.</summary>
        void Page(string says)
        {
            if (!IsNear || _room < 0) return;
            Sounds.PlayFlat("jail_pa_click");
            Sounds.PlayFlat(says, 0.6f);
        }

        /// <summary>The laundry comes and goes by the clock, and so does dinner.</summary>
        public void RunLaundry(LaundryTruck laundry, System.DateTime town, float dt)
        {
            Town = town;
            if (Now?.dark > 0) Now.dark = Mathf.Max(0.01f, Now.dark - dt);
            if (!laundry) return;
            if (Now != null && Now != _told) laundry.Hear(_told = Now);
            laundry.Run(town, _here + transform.localPosition, dt);
            var (trip, into) = LaundryRun.Now(town);
            if (trip % 4 != 1 || into < 45 || into > 47 || _paged == trip) return;
            _paged = trip;
            if (Now?.alarm != true) Page(trip % 8 == 1 ? "jail_pa_dinner" : "jail_pa_visiting");
        }

        OnlineHouse.StationText _told;

        /// <summary>The same as it was, for changing one thing in.</summary>
        OnlineHouse.StationText Same() => new OnlineHouse.StationText { on = true, window = Now.window, box = Now.box, noise = Now.noise, fromX = Now.fromX, fromZ = Now.fromZ, hours = Now.hours, gates = Now.gates, cells = Now.cells, mates = Now.mates, holes = Now.holes, alarm = Now.alarm, rope = Now.rope, all = Now.all, lever = Now.lever, dark = Now.dark, fuse = Now.fuse, trip = Now.trip, last = Now.last, next = Now.next };

        /// <summary>You've just done that yourself. Gates is which one it was, if it was one.</summary>
        public void Opened(string what, int gates)
        {
            if (Now == null) return;
            var now = Same();
            now.window |= what == "window";
            now.gates |= gates;
            now.rope |= what == "rope";
            if (what == Breakout.Charge) now.fuse = Breakout.Fuse;
            if (what == Breakout.Breaker) now.dark = Breakout.DarkFor;
            if (what == Breakout.Lever) (now.all, now.lever, now.alarm, now.cells) = (true, false, true, (1 << Jail.Cells) - 1);
            Hear(now);
        }

        /// <summary>You've just let everybody of yours out of that one.</summary>
        public void Freed(int cell)
        {
            if (Now == null) return;
            var now = Same();
            now.mates &= ~(1 << cell);
            now.cells |= 1 << cell;
            Hear(now);
            Ring();
        }

        public void Emptied()
        {
            if (Now != null) Now.box = false;
            _box.gameObject.SetActive(false);
        }

        /// <summary>You can hear both of them coming.</summary>
        public void HearSteps(Officer cop)
        {
            var at = transform.parent.TransformPoint(new Vector3(cop.X, 0, cop.Z));
            _cops.TryGetValue(cop.Id, out var was);
            float moved = Vector3.Distance(at, was.at), stepped = moved > 1 ? 0 : was.stepped + moved;
            bool wondering = cop.Doing == "radio_talk";
            if (wondering && !was.wondering && moved <= 1) Sounds.Play("hall_who" + JailRound.VoiceOf(cop.Id), at + Vector3.up * 1.6f); // they've just heard a window break
            if (stepped >= 0.75f)
            {
                stepped = 0;
                Sounds.Play("officer_step", at);
            }
            _cops[cop.Id] = (at, stepped, wondering);
        }

        /// <summary>Whichever of them's nearer says something, from wherever they are.</summary>
        public void Say(string line, Vector3 to)
        {
            if (_cops.Count == 0) return;
            var (id, cop) = _cops.OrderBy(c => Vector3.Distance(c.Value.at, to)).First();
            Sounds.Play(line + JailRound.VoiceOf(id), cop.at + Vector3.up * 1.6f);
        }

        /// <summary>Somebody's just opened a cell.</summary>
        public void Ring() => _ringing = 12;

        public static JailHouse Build(Transform street)
        {
            var jail = new GameObject("Jail").AddComponent<JailHouse>();
            jail.transform.SetParent(street, false);
            jail.transform.localPosition = new Vector3(It.Middle.X, 0, It.Middle.Y);
            jail._inside = new GameObject("Inside").transform;
            jail._inside.SetParent(jail.transform, false);
            jail._front = new AutoDoors(jail.transform, "jail_door_steel");
            jail.BuildWalls();
            jail.BuildSections();
            jail.Furnish();
            jail.BuildEvidence();
            jail.Light();
            jail._inside.gameObject.SetActive(false);
            return jail;
        }

        static Collider Solid(Transform parent, string name, Building.Box box, int layer = Layers.Solid)
        {
            var made = Look.Box(name, parent, new Vector3((box.X0 + box.X1) / 2, (box.Bottom + box.Tall) / 2, (box.Z0 + box.Z1) / 2), new Vector3(box.X1 - box.X0, box.Tall - box.Bottom, box.Z1 - box.Z0), Color.gray, layer);
            made.GetComponent<Renderer>().enabled = false;
            return made.GetComponent<Collider>();
        }

        /// <summary>All of it that's bumped into. None of it's seen: that's the models.</summary>
        void BuildWalls()
        {
            foreach (var wall in It.Walls) Solid(transform, "Wall", wall, wall.SeeThrough ? Layers.Glass : Layers.Solid);
            foreach (var over in It.Lintels) Solid(transform, "Wall", over, over.SeeThrough ? Layers.Glass : Layers.Solid);
            // The rest you can see around or over, or it's too thin to hide anybody.
            foreach (var thing in It.Things) Solid(transform, "Thing", thing, thing.Tall > 1.6f && thing.X1 - thing.X0 > 0.5f && thing.Z1 - thing.Z0 > 0.5f ? Layers.Solid : Layers.Glass);
            foreach (var (gate, box) in It.Shut) _ways.Add(new Way { Gate = gate, Solid = Solid(transform, "Gate", box, box.SeeThrough ? Layers.Glass : Layers.Solid) });
            float x = It.Half.X, z = It.Half.Y;
            Solid(transform, "Path", new Building.Box(-x, -z - 1, x, z, 0, -0.4f)); // concrete
            // One over each part of it, for anybody who's flying.
            Solid(transform, "Roof", new Building.Box(-x, -z, x, -16, 8.4f, 8));
            Solid(transform, "Roof", new Building.Box(-x, -16, -16, 12, 9.4f, 9));
            Solid(transform, "Roof", new Building.Box(16, -16, x, 12, 9.4f, 9));
            Solid(transform, "Roof", new Building.Box(-16, -16, 16, 12, 6.6f, 6.2f));
            Solid(transform, "Roof", new Building.Box(-x, 12, x, 16, 5, 4.6f));
        }

        static Transform Part(Transform piece, string name) => piece.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        void BuildSections()
        {
            foreach (var (model, x, z) in JailPlan.Sections)
            {
                var section = Put(model, transform, new Vector3(x, 0, z), 180);
                if (!section) continue;
                if (Part(section, model + "_windows_glow") is { } glow && glow)
                {
                    glow.GetComponent<Renderer>().sharedMaterial = Look.Material(new Color(1, 0.9f, 0.7f), "Glow");
                    _glows.Add(glow.gameObject);
                }
                if (Part(section, model + "_lights") is { } lights && lights)
                {
                    _panels.Add(lights.GetComponent<Renderer>());
                    _panels[_panels.Count - 1].sharedMaterial = Look.Material(new Color(0.93f, 1, 0.92f), "Glow");
                }
                foreach (var (part, name, slides) in new[] { ("_truck_gate", "truck gate", new Vector3(0, 0, 5.3f)), ("_loading_dock", "loading dock", new Vector3(0, 3.35f, 0)) })
                    if (Part(section, model + part) is { } leaf && leaf && _ways.Find(w => w.Gate == It.Doors.First(d => d.Name == name).Gate) is { } way)
                        (way.Leaf, way.Shut, way.Slides) = (leaf, leaf.localPosition, leaf.parent.InverseTransformVector(transform.TransformVector(slides)));
                if (model == "jail_cellblock")
                    for (int cell = x < 0 ? 0 : 12, end = cell + 12; cell < end; cell++)
                        if (Vents.Has(cell) && Part(section, model + "_loose_wall_" + (cell % 12 + 1)) is { } loose && loose) _loose[cell] = loose;
                // Nobody's blown the wall or cut the fence yet.
                foreach (var (part, gate) in new[] { ("_breach", Jail.WeakWallNumber), ("_fence_cut", Jail.CutFenceNumber) })
                    if (Part(section, model + part + "_open") is { } gone && gone)
                    {
                        gone.gameObject.SetActive(false);
                        _gone.Add((gate, Part(section, model + part + "_shut"), gone));
                    }
                if (model != "jail_front") continue;
                var door = It.Doors.First(d => d.Name == "front door");
                _front.Add(new Vector3(door.At.X, 0, door.At.Y), Vector3.right, door.Wide, (Part(section, "jail_front_front_door_left"), 1), (Part(section, "jail_front_front_door_right"), -1));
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
            var groups = JailPlan.Sections.Select(s =>
            {
                var group = new GameObject(s.model + " things").transform;
                group.SetParent(_inside, false);
                return (group, at: new Vector2(s.x, s.z));
            }).ToList();
            var moves = new HashSet<Transform>();
            foreach (var (model, x, z, yaw, up) in JailPlan.Furniture)
            {
                if (model is "laundry_truck" or "jail_laundry_cart") continue; // LaundryTruck has those
                bool gate = model == "jail_gate" || model == "jail_cell_front", door = model == "jail_door_steel", tower = model == "jail_tower";
                bool outer = Mathf.Abs(x) > It.Half.X - 0.5f || tower; // a door in an outside wall's seen from the street
                var group = z < -16.5f ? groups[0].group : z > 15 ? groups[5].group : z > 12 ? groups[4].group : x < -16 ? groups[1].group : x > 16 ? groups[2].group : groups[3].group;
                var piece = Put(model, outer ? transform : group, new Vector3(x, up + 0.005f, z), yaw);
                if (!piece) continue;
                if (tower)
                {
                    if (Part(piece, "jail_tower_searchlight_glow") is { } glow && glow)
                    {
                        glow.GetComponent<Renderer>().sharedMaterial = Look.Material(new Color(1, 0.97f, 0.85f), "Glow");
                        _glows.Add(glow.gameObject);
                        _searchlights.Add(glow);
                        _searchlights.Add(Part(piece, "jail_tower_searchlight"));
                        if (z > 0) Beam(glow, x < 0 ? 0 : 1);
                    }
                    continue;
                }
                if (model == "bedsheet_rope" || model == "tunnel_mouth")
                {
                    if (model == "tunnel_mouth") _mouths.Add(piece);
                    else _rope = piece;
                    piece.gameObject.SetActive(false);
                    moves.Add(piece);
                    continue;
                }
                if (model == "cell_poster")
                {
                    var spot = It.Middle + new System.Numerics.Vector2(x, z);
                    for (int cell = 1; cell < Jail.Cells; cell += 3) if (System.Numerics.Vector2.Distance(Vents.Hole(cell), spot) < 0.5f) _posters[cell] = piece;
                    moves.Add(piece);
                }
                if (!gate && !door) continue;
                // Whichever way through it's nearest is the one it's in.
                var across = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                var middle = new System.Numerics.Vector2(x, z) + (door ? new System.Numerics.Vector2(-across.x, -across.z) * 0.74f : default);
                var at = It.Doors.OrderBy(d => System.Numerics.Vector2.Distance(d.At, middle)).First();
                var leaf = door ? piece : Part(piece, model + "_slide");
                if (!leaf) continue;
                moves.Add(leaf);
                var way = _ways.Find(w => w.Gate == at.Gate) ?? new Way { Gate = -1 };
                (way.Swings, way.Leaf, way.Shut, way.Turned) = (door, leaf, leaf.localPosition, leaf.localRotation);
                // From the hall they slide to the right.
                way.Slides = leaf.parent.InverseTransformVector(piece.TransformVector(Vector3.left * (model == "jail_gate" ? SlideGate : SlideCell)));
                if (door)
                {
                    // Into the room, which is on the east of every one of those, and out of the building.
                    var into = at.Along ? Vector3.forward * (z < -18.5f ? -1 : 1) : Vector3.right * (x < 1 - It.Half.X ? -1 : 1);
                    way.Open = Mathf.Sign(Vector3.Dot(Quaternion.Euler(0, 90, 0) * -across, into)) * DoorOpen;
                }
                if (at.Gate < 0) Show(way, 1); // it always stands open
            }
            // Nobody's in the cells upstairs, so the way up's shut. (Issue 126)
            foreach (var (group, at) in groups.Where(g => g.group.name.StartsWith("jail_cellblock")))
                foreach (float side in new[] { -5.29f, 5.29f })
                    if (Put("jail_gate", group, new Vector3(at.x + side, 0.005f, at.y - 3.62f), 0) is { } shut) shut.localScale = new Vector3(0.5f, 1, 1);
            foreach (var (group, _) in groups)
                foreach (int _ in group.gameObject.AddComponent<Merged>().TakeIn(moves)) { }
            foreach (var way in _ways.Where(w => !w.Leaf && w.Gate != Jail.WeakWallNumber && w.Gate != Jail.CutFenceNumber)) Debug.LogWarning("Nothing's drawn for a gate: " + It.Doors.First(d => d.Gate == way.Gate).Name);
        }

        /// <summary>One that follows its spot along the wall. Whichever way its glass faces is the way it points.</summary>
        void Beam(Transform glow, int which)
        {
            var glass = glow.GetComponent<MeshFilter>();
            if (!glass) return;
            var rests = glow.TransformVector(glass.sharedMesh.bounds.center).normalized;
            var beam = new GameObject("Beam").AddComponent<Light>();
            beam.transform.SetParent(transform, false);
            beam.transform.position = glow.position;
            (beam.type, beam.color, beam.shadows, beam.enabled) = (LightType.Spot, new Color(1, 0.97f, 0.85f), LightShadows.None, false);
            foreach (var part in new[] { glow, _searchlights[_searchlights.Count - 1] }) if (part) _beams.Add((part, rests, part.rotation, part == glow ? beam : null, which));
        }

        void RunBeams()
        {
            foreach (var (part, rests, turned, beam, which) in _beams)
            {
                if (beam && beam.enabled != Lights) beam.enabled = Lights;
                if (!Lights) continue;
                var spot = Breakout.LightAt(which, Town);
                var way = new Vector3(spot.X, 0, spot.Y) - part.position;
                part.rotation = Quaternion.FromToRotation(new Vector3(rests.x, 0, rests.z), new Vector3(way.x, 0, way.z)) * turned;
                // And then down at it.
                part.rotation = Quaternion.FromToRotation(part.rotation * Quaternion.Inverse(turned) * rests, way) * part.rotation;
                if (!beam) continue;
                beam.transform.rotation = Quaternion.LookRotation(way);
                float far = way.magnitude;
                (beam.range, beam.intensity) = (far + 12, 1.6f * far * far);
                beam.spotAngle = 2 * Mathf.Atan2(Breakout.LightWide, far) * Mathf.Rad2Deg;
                beam.innerSpotAngle = beam.spotAngle * 0.8f;
            }
        }

        static void Show(Way way, float open)
        {
            open = Mathf.SmoothStep(0, 1, open);
            if (way.Swings) way.Leaf.localRotation = Quaternion.Euler(0, way.Open * open, 0) * way.Turned;
            else way.Leaf.localPosition = way.Shut + way.Slides * open;
        }

        /// <summary>The window you get in by, your box, and the bell.</summary>
        void BuildEvidence()
        {
            _pane = new GameObject("Pane").transform;
            _broken = new GameObject("Broken").transform;
            foreach (var part in new[] { _pane, _broken }) part.SetParent(transform, false);
            // The same from both sides, over one that's in the model. Nobody fits through it: climbing in is one move.
            foreach (int side in new[] { -1, 1 })
                foreach (var (model, part) in new[] { ("station_window", _pane), ("station_window_broken", _broken) })
                    if (Put(model, part, new Vector3(Jail.OutsideWindow.X - It.Middle.X, 1.27f, -It.Half.Y + side * 0.22f), 0) is { } window) window.localScale = new Vector3(1, 1.37f, 1);
            _broken.gameObject.SetActive(false);
            _box = new GameObject("Your box").transform;
            _box.SetParent(_inside, false);
            _box.localPosition = new Vector3(Jail.Box.X - It.Middle.X + 0.55f, 0.01f, Jail.Box.Y - It.Middle.Y + 0.6f); // on the floor in front of the lockers
            Put("evidence_box", _box, Vector3.zero, 82);
            _box.gameObject.SetActive(false);
            _charge = new GameObject("Charge").transform;
            _charge.SetParent(transform, false);
            _charge.localPosition = new Vector3(12, 1.1f, It.Half.Y + 0.3f);
            RobberBody.AddTool(Toolbelt.Charge, _charge).transform.localScale = Vector3.one * 1.8f;
            _charge.gameObject.SetActive(false);
            if (Put("station_bell", _inside, BellAt, 0) is { } bell) _bellGlow = bell.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.name.EndsWith("_glow"));
            _bellLight = Lamp(BellAt + new Vector3(0, -0.2f, 0.4f), 7, 12, new Color(1, 0.15f, 0.1f));
            ShowBell(false);
        }

        Light Lamp(Vector3 at, float intensity, float range, Color color)
        {
            var lamp = new GameObject("Light").AddComponent<Light>();
            lamp.transform.SetParent(_inside, false);
            lamp.transform.localPosition = at;
            (lamp.type, lamp.intensity, lamp.range, lamp.color, lamp.shadows) = (LightType.Point, intensity, range, color, LightShadows.None);
            lamp.enabled = false;
            return lamp;
        }

        void Light()
        {
            const float blockB = 60; // how far east it is of block A, which is the only one with lamps in the plan
            void Add(float x, float up, float z)
            {
                // Well below the ceiling, or it's all white.
                var (below, intensity, range) = up > 8 ? (0.9f, 11, 14) : up > 5 ? (1.5f, 9, 14) : up < 3 ? (0.8f, 2.6f, 6) : (1.5f, 4.5f, 10);
                _lamps.Add(Lamp(new Vector3(x, up - below, z), intensity, range, new Color(0.93f, 1, 0.92f)));
            }
            foreach (var (x, up, z) in JailPlan.Lamps)
            {
                Add(x, up, z);
                if (x < -16 && z > -16 && z < 12) Add(x + blockB, up, z);
            }
            // The showers and the brooms, which have none either.
            foreach (float x in new[] { -41.5f, -36.5f, -23.5f, -18.5f }) foreach (float block in new[] { 0, blockB }) Add(x + block, 2.9f, 10);
        }

        void ShowBell(bool lit)
        {
            _bellLight.enabled = lit;
            if (_bellGlow) _bellGlow.sharedMaterial = Look.Material(lit ? new Color(1, 0.12f, 0.08f) : new Color(0.35f, 0.05f, 0.04f), lit ? "Glow" : "Solid");
        }

        /// <summary>Every so often.</summary>
        public void Mind(Vector3 here, bool dark)
        {
            _here = here - transform.localPosition;
            bool near = Jail.FarFrom(new System.Numerics.Vector2(here.x, here.z)) < SeeInside;
            _room = _here.y < 10 ? It.RoomAt(new System.Numerics.Vector2(here.x, here.z)) : -1;
            if (_inside.gameObject.activeSelf != near) _inside.gameObject.SetActive(near);
            _dark = dark;
            bool power = !(Now?.dark > 0);
            foreach (var glow in _glows)
            {
                bool on = dark && power && (!near || _searchlights.Contains(glow.transform));
                if (glow.activeSelf != on) glow.SetActive(on);
            }
            if (!near) foreach (var (_, _, _, beam, _) in _beams) if (beam) beam.enabled = false;
            if (!near) return;
            if (!_sergeant)
            {
                _sergeant = new GameObject("male_police_sergeant").AddComponent<RobberBody>();
                _sergeant.transform.SetParent(_inside, false);
                _sergeant.Build("male_police_sergeant");
                _sergeant.EmptyHanded = true;
                _sergeant.gameObject.SetActive(true);
            }
            foreach (var lamp in _lamps)
            {
                var off = lamp.transform.localPosition - _here;
                off.y = 0;
                bool on = power && off.sqrMagnitude < SeeLamps * SeeLamps;
                if (lamp.enabled != on) lamp.enabled = on;
            }
        }

        static string SoundOf(int room) => room < 0 ? null : It.Rooms[room].Name switch
        {
            "THE YARD" or "SERVICE LANE" => "jail_yard_outside",
            "MESS HALL" or "KITCHEN" => "jail_mess_inside",
            "MAIN STREET" or "BACK HALL" => "jail_hall_inside",
            "SALLY PORT" or "BOOKING" or "LOBBY" or "VISITING" or "EVIDENCE" or "STAFF ROOM" or "LIBRARY" or "CONTROL ROOM" or "INFIRMARY" => "station_inside",
            _ => "jail_block_inside",
        };

        void RunSounds(float dt)
        {
            if (_rooms.Count == 0)
            {
                foreach (string name in new[] { "station_inside", "jail_hall_inside", "jail_block_inside", "jail_mess_inside", "jail_yard_outside" }) _rooms.Add((Sounds.FlatLoop(name, _inside), name));
                _bell = Sounds.Loop("station_bell", _inside, BellAt);
                (_bell.minDistance, _bell.maxDistance) = (10, 90);
            }
            string sound = SoundOf(_room);
            foreach (var (loop, name) in _rooms)
            {
                if (!loop.isPlaying) loop.Play(); // it stops whenever the inside's put away
                Sounds.Fade(loop, name, sound == name, dt);
            }
            if (!_siren)
            {
                _siren = Sounds.Loop("jail_siren_loop", _inside, SpeakerAt);
                (_siren.minDistance, _siren.maxDistance, _siren.volume) = (12, 110, 0);
            }
            bool wails = Now?.alarm == true;
            if (wails && !_siren.isPlaying) _siren.Play();
            Sounds.Fade(_siren, "jail_siren_loop", wails, dt);
            if (!wails && _siren.volume <= 0 && _siren.isPlaying) _siren.Stop();
            bool rings = (_ringing -= dt) > 0;
            bool lit = rings && Mathf.Repeat(_ringing * 2.5f, 1) < 0.5f;
            if (_bellLight.enabled != lit) ShowBell(lit);
            if (rings == _bell.isPlaying) return;
            if (rings) _bell.Play();
            else _bell.Stop();
        }

        readonly Dictionary<Way, float> _moved = new Dictionary<Way, float>();

        void Update()
        {
            if (!_inside || !_inside.gameObject.activeSelf) return;
            float dt = Time.deltaTime;
            RunSounds(dt);
            _front.Run(dt);
            RunBeams();
            if (Now?.fuse > 0)
            {
                Now.fuse = Mathf.Max(0.01f, Now.fuse - dt);
                if (Time.time > _nextBeep)
                {
                    _nextBeep = Time.time + Mathf.Clamp(Now.fuse / 10, 0.12f, 1);
                    Sounds.Play("meter_beep", _charge.position, 4);
                }
            }
            // Somebody in there's always got something to say.
            if (Time.time > _nextYell && _room >= 0 && SoundOf(_room) == "jail_block_inside")
            {
                if (_nextYell > 0) Sounds.Play(Now?.alarm == true ? "inmate_take_me" : Random.value < 0.3f ? "inmate_chant" : "inmate_in_for", transform.TransformPoint(new Vector3((_here.x < 0 ? -30 : 30) + Random.Range(-10f, 10f), Random.value < 0.5f ? 1.5f : 4.5f, Random.Range(-14f, 6f))));
                _nextYell = Time.time + Random.Range(35f, 90f);
            }
            foreach (var way in _ways)
            {
                bool open = IsOpen(Now, way.Gate), stops = !open || Holds >= 0 && way.Gate == Holds;
                if (way.Solid.enabled != stops) way.Solid.enabled = stops; // nobody's shoved by it
                if (!way.Leaf) continue;
                bool lets = LetsBy(way.Gate);
                if (lets != way.Lets && !open) Sounds.Play(way.Swings ? lets ? "jail_door_steel_open" : "jail_door_steel_shut" : way.Gate >= Jail.Cells ? lets ? "jail_gate_open" : "jail_gate_close" : lets ? "cell_gate_open" : "cell_gate_close", way.Solid.transform.position);
                way.Lets = lets;
                open |= lets;
                _moved.TryGetValue(way, out float was);
                if (open && way.Gate < Jail.Cells && Time.time < _allAt + way.Gate * LeverWave) continue; // one after another
                float now = Mathf.MoveTowards(was, open ? 1 : 0, dt * 1.8f);
                if (now == was) continue;
                Show(way, _moved[way] = now);
            }
            // Up out of the way while somebody's behind it.
            foreach (var (cell, poster) in _posters)
            {
                var turned = Quaternion.Euler(0, Vents.LooksAt(cell) + 180, 0) * Quaternion.Euler(Lifts == cell ? -70 : 0, 0, 0);
                poster.localRotation = Quaternion.RotateTowards(poster.localRotation, turned, 200 * dt);
            }
            if (_sergeant) _sergeant.Show(new EntityState { Position = transform.TransformPoint(SergeantAt).ToRules(), Yaw = 200 + transform.eulerAngles.y }, dt);
        }
    }
}
