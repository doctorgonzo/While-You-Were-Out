using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Moving your own things around by hand. Something in your hands shows where it would go. Until it's put down, it's
    /// still where it was as far as the house is concerned, so it can't get lost on the way.
    /// </summary>
    public sealed class Arranging
    {
        const float Far = 2.6f, WallFace = 0.1f, Lowest = 0.35f, Highest = 2.5f;
        static readonly Color Good = new Color(0.3f, 1f, 0.45f, 0.16f), Wrong = new Color(1f, 0.25f, 0.2f, 0.4f);

        readonly BreakIn _job;
        readonly Transform _parent;
        readonly HouseView _view;
        Rearranged _reach; // null if the house needs proving anyway
        GameObject _ghost;
        int _held = -1;
        float _yaw;

        /// <summary>It's in its new place.</summary>
        public Action Done = () => { };

        public Arranging(BreakIn job, HouseView view, Transform parent) => (_job, _view, _parent) = (job, view, parent);

        HouseLayout House => _job.House;

        /// <summary>What's offered for something that could be picked up, and with nothing in your hands.</summary>
        public (string prompt, Action lift) OfferLift(Usable target)
        {
            if (_job.Held >= 0 || target.Entity <= 0) return default;
            var info = _job.Entities[target.Entity];
            int index = info.Kind == EntityKind.Loot ? info.Index : -1;
            // With the safe open, it's what's inside that you're after.
            var box = _job.BoxAt(target.Entity);
            bool open = box != null && _job.IsOpened(box) && (_job.Contents(box).Any() || box.Id == Catalog.Safe);
            if (open) index = _job.Contents(box).DefaultIfEmpty(-1).First();
            if (index < 0 || !_job.CanLiftOwn(index)) return default;
            string name = House.Loot[index].Name;
            return (open ? $"Take out the {name}" : $"Pick up the {name}", () =>
            {
                if (!_job.TryLiftOwn(index)) return;
                _yaw = House.Loot[index].Yaw;
                _reach = House.Proved ? new Rearranged(House) : null;
                Sounds.Play("take", target.transform.position);
            });
        }

        Func<System.Threading.Tasks.Task<bool>> _claim; // asks the server for something that's come in from the van, before it's put anywhere
        bool _claiming;

        /// <summary>You came in with this one in your arms. Claim is asked once, when it's put down, and says whether it's really yours to put there.</summary>
        public void BroughtIn(int index, Func<System.Threading.Tasks.Task<bool>> claim)
        {
            _job.BringIn(index);
            (_yaw, _claim) = (House.Loot[index].Yaw, claim);
            _reach = House.Proved ? new Rearranged(House) : null;
        }

        async void PutIt(Action put)
        {
            if (_claiming) return;
            if (_claim != null)
            {
                _claiming = true;
                bool yours;
                try
                {
                    yours = await _claim();
                }
                finally
                {
                    _claiming = false;
                }
                if (!yours || !_parent) return;
                _claim = null;
            }
            put();
        }

        /// <summary>Somewhere to put what you're holding, if it's small enough.</summary>
        public (string prompt, Action use) OfferStow(Placed box, Transform at)
        {
            var kind = Catalog.Find(House.Loot[_job.Held].Id);
            if (kind == null || !kind.FitsInSafe || box == House.Loot[_job.Held]) return default;
            string name = NameOf(box);
            if (House.Loot.Where((l, i) => l.Inside == box && i != _job.Held).Count() >= box.Room) return (box.Room > 1 ? $"The {name}'s full" : $"There's already something in the {name}", null);
            return ($"{(box.Room > 1 ? "Put" : "Hide")} the {kind.Name} in the {name}", () => PutIt(() =>
            {
                if (_job.TryStow(box)) Finish("take", at.position);
            }));
        }

        /// <summary>What somebody would call the part that things go in.</summary>
        public static string NameOf(Placed box) => Appliance.Of(box.Id)?.Hides ?? "safe";

        /// <summary>The safe's door, for the owner.</summary>
        public (string prompt, Action use) OfferSafe(int index, Transform at)
        {
            bool open = _job.IsCracked(index);
            return (open ? "Close the safe" : "Open the safe", () =>
            {
                if (_job.TryTurnOwnSafe(index)) Sounds.Play(open ? "door_close" : "vault_open", at.position);
            });
        }

        /// <summary>Turns what you're holding, a step at a time.</summary>
        public void Turn(float degrees) => _yaw = Mathf.Repeat(_yaw + degrees, 360);

        /// <summary>Shows where it would go. Returns what to say, and how to put it there if it fits.</summary>
        public (string prompt, Action use) Aim(Camera eyes, float feet)
        {
            var loot = House.Loot[_job.Held];
            if (_held != _job.Held)
            {
                Clear();
                _held = _job.Held;
                _ghost = HouseView.Ghost(loot.Model);
                if (_ghost) _ghost.transform.SetParent(_parent, false);
            }
            bool fits = FindPlace(loot, eyes, feet, out var at, out float yaw);
            var (stands, turned) = (Frame.InWorld(at.ToRules()), Quaternion.Euler(0, Frame.WorldYaw(yaw), 0)); // in the world, where the rest is in the house
            if (_ghost)
            {
                _ghost.SetActive(true);
                _ghost.transform.SetPositionAndRotation(stands, turned);
            }
            // Something big would be all you could see, so once you're looking at where it goes, that's where you see it.
            Lowered = fits && loot.Size != LootSize.Small && (loot.OnWall || Mathf.DeltaAngle(0, eyes.transform.eulerAngles.x) > 15);
            ShowHeld(!Lowered);
            var size = loot.Box.ToUnity();
            var middle = loot.OnWall ? Vector3.forward * size.z / 2 : Vector3.up * size.y / 2;
            Graphics.RenderMesh(new RenderParams(Look.Material(fits ? Good : Wrong, "Glass")), Cube, 0, Matrix4x4.TRS(stands + turned * middle, turned, size + Vector3.one * 0.03f));
            if (!fits) return (loot.OnWall ? "It needs a bit of wall" : "It doesn't fit there", null);
            string prompt = (loot.OnWall ? "Hang up the " : "Put down the ") + loot.Name;
            if (_reach != null && !_reach.CanReach(at.ToRules())) prompt += ", but you'll have to prove the house again";
            return (prompt, () => PutIt(() =>
            {
                if (_job.TryPlaceOwn(at.ToRules(), yaw)) Finish(loot.Size == LootSize.Big ? "thud" : "take", stands);
            }));
        }

        void Finish(string sound, Vector3 at)
        {
            Sounds.Play(sound, at);
            Clear();
            Done();
        }

        /// <summary>It's being shown in the place it's going to, and not in your hands.</summary>
        public bool Lowered { get; private set; }

        void ShowHeld(bool show)
        {
            if (_held < 0) return;
            var body = _view.BodyOf(_job.Id(EntityKind.Loot, _held));
            if (body) foreach (var part in body.GetComponentsInChildren<Renderer>(true)) part.forceRenderingOff = !show;
        }

        public void Clear()
        {
            ShowHeld(true);
            Lowered = false;
            if (_ghost) UnityEngine.Object.Destroy(_ghost);
            (_ghost, _held) = (null, -1);
        }

        /// <summary>Keeps the preview out of sight while you're looking at something else you could do.</summary>
        public void Hide()
        {
            if (_ghost) _ghost.SetActive(false);
            ShowHeld(true);
            Lowered = false;
        }

        static Mesh _cube;
        static Mesh Cube => _cube ? _cube : _cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        HouseFrame Frame => _view.Frame;

        /// <summary>Where it would go, in the house.</summary>
        bool FindPlace(LootDef loot, Camera eyes, float feet, out Vector3 at, out float yaw)
        {
            var (from, ahead) = (eyes.transform.position, eyes.transform.forward);
            bool hit = Physics.Raycast(from, ahead, out var seen, Far, Layers.UseMask, QueryTriggerInteraction.Ignore);
            var point = Frame.InHouse(hit ? seen.point : from + ahead * Far).ToUnity();
            seen.normal = Frame.HouseWay(seen.normal.ToRules()).ToUnity();
            float floor = HouseLayout.StoryOf(feet) * HouseLayout.StoryHeight;
            yaw = _yaw;
            return loot.OnWall ? OnWall(loot, hit, seen, point, floor, out at, ref yaw) : Standing(loot, hit, seen, point, floor, out at);
        }

        bool OnWall(LootDef loot, bool hit, RaycastHit seen, Vector3 point, float floor, out Vector3 at, ref float yaw)
        {
            at = point;
            if (!hit || Mathf.Abs(seen.normal.y) > 0.3f) return false;
            yaw = Mathf.Repeat(Mathf.Round(Mathf.Atan2(seen.normal.x, seen.normal.z) * Mathf.Rad2Deg / 90) * 90, 360);
            var turn = Quaternion.Euler(0, yaw, 0);
            var (outward, aside) = (turn * Vector3.forward, turn * Vector3.right);
            float tall = loot.Box.Y / 2;
            at.y = Mathf.Clamp(at.y, floor + Lowest + tall, floor + Highest - tall);
            if (!HouseRules.TryGetEdgeBehind(House, at.ToRules(), yaw, EdgeKind.Wall, out var edge)) return false;
            at += outward * (WallFace - Vector3.Dot(at - edge.Center.ToUnity(), outward)); // right up against it
            foreach (int end in new[] { -1, 1 })
                if (!HouseRules.TryGetEdgeBehind(House, (at + aside * end * (loot.Box.X / 2 - 0.02f)).ToRules(), yaw, EdgeKind.Wall, out _)) return false;

            var spot = at;
            bool Hits(System.Numerics.Vector3 other, float wide, float high)
            {
                var off = other.ToUnity() - spot;
                return Mathf.Abs(Vector3.Dot(off, outward)) < 0.2f && Mathf.Abs(Vector3.Dot(off, aside)) < (loot.Box.X + wide) / 2 && Mathf.Abs(off.y) < tall + high / 2;
            }
            return !House.Loot.Any(l => l != loot && l.OnWall && Hits(l.Position, l.Box.X, l.Box.Y)) &&
                !House.Furniture.Any(f => Catalog.Find(f.Id) is { } kind && (kind.OnWall || kind.OnWindow) && Hits(f.Position, f.Box.X, f.Box.Y)) &&
                !House.Gears.Any(g => Hits(g.Mount, 0.3f, 0.36f)) && !House.Cameras.Any(c => Hits(c.Mount, 0.2f, 0.2f)) &&
                !(House.HasAlarmPanel && Hits(House.AlarmPanel, 0.3f, 0.3f));
        }

        bool Standing(LootDef loot, bool hit, RaycastHit seen, Vector3 point, float floor, out Vector3 at)
        {
            var half = HouseRules.Footprint(loot.Box, _yaw).ToUnity();
            // Looking at the side of something means in front of it.
            if (hit && seen.normal.y < 0.5f)
            {
                var off = Vector3.ProjectOnPlane(seen.normal, Vector3.up).normalized;
                point += off * (Mathf.Abs(off.x) * half.x + Mathf.Abs(off.z) * half.z + 0.02f);
            }
            at = new Vector3(point.x, floor, point.z);
            var under = at.ToRules();
            var top = House.Furniture.Where(f => Catalog.Find(f.Id).Surface > 0 && HouseLayout.StoryOf(f.Position.Y) == HouseLayout.StoryOf(floor) && HouseRules.Covers(f, under))
                .OrderByDescending(f => Catalog.Find(f.Id).Surface).FirstOrDefault();
            if (top != null) at.y = top.Position.Y + Catalog.Find(top.Id).Surface;
            foreach (var nudge in Nudges)
            {
                var spot = at + nudge;
                if (top != null)
                {
                    // All of it on top, if there's room, and the middle of it if not.
                    var room = HouseRules.Footprint(top.Box, top.Yaw).ToUnity();
                    float Keep(float v, float middle, float has, float needs) => has > needs ? Mathf.Clamp(v, middle - has + needs, middle + has - needs) : middle;
                    spot.x = Keep(spot.x, top.Position.X, room.x, half.x);
                    spot.z = Keep(spot.z, top.Position.Z, room.z, half.z);
                }
                else if (!HouseRules.Fits(House, loot.Box, spot.ToRules(), _yaw)) continue;
                if (House.Loot.Any(l => l != loot && Bumps(l, spot, half, loot.Box.Y))) continue;
                at = spot;
                return true;
            }
            return false;
        }

        static bool Bumps(LootDef other, Vector3 at, Vector3 half, float tall)
        {
            if (other.InVault || other.Inside != null || other.OnWall) return false;
            var size = HouseRules.Footprint(other.Box, other.Yaw);
            return Mathf.Abs(other.Position.X - at.x) < size.X + half.x - 0.01f && Mathf.Abs(other.Position.Z - at.z) < size.Z + half.z - 0.01f &&
                other.Position.Y < at.y + tall && at.y < other.Position.Y + other.Box.Y;
        }

        /// <summary>Right there, and then a little to every side of it, nearest first.</summary>
        static readonly Vector3[] Nudges = Enumerable.Range(-9, 19).SelectMany(x => Enumerable.Range(-9, 19).Select(z => new Vector3(x, 0, z) * 0.05f)).OrderBy(v => v.sqrMagnitude).ToArray();
    }
}
