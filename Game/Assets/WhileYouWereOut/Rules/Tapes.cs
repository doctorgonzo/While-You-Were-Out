using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// What one camera saw, and nothing else. A frame is kept only when something in shot changed, and
    /// holds only what changed.
    /// </summary>
    public sealed class Tape
    {
        public readonly struct Sighting
        {
            public readonly int Entity;
            public readonly EntityState State;
            public Sighting(int entity, EntityState state) { Entity = entity; State = state; }
        }

        public sealed class Frame
        {
            public float Time;
            public bool Signal;
            public bool SawRobber;
            public List<Sighting> Seen = new List<Sighting>();

            /// <summary>On a bodycam, where the officer was and which way they faced.</summary>
            public EntityState? Eye;
        }

        public int Camera;
        public string Name;

        // Police bodycams: every officer wears one, and it films while they're there on a call. Below zero is one of those. (Issue 34, step 3.3)
        public bool IsBodycam => Camera < 0;
        public int Cop => -1 - Camera;
        public static string BodycamName(int cop) => $"Bodycam {cop + 1}";

        /// <summary>A bodycam as a camera, from where its officer was.</summary>
        public static CameraDef Bodycam(EntityState cop)
        {
            var at = cop.Position + Vector3.UnitY * 1.45f;
            return new CameraDef { Name = "Bodycam", Position = at, LookAt = at + HouseLayout.Facing(cop.Yaw) - Vector3.UnitY * 0.15f, FieldOfView = 90 };
        }

        /// <summary>Where the picture's taken from at this point in the tape. Only a bodycam moves.</summary>
        public CameraDef PoseAt(HouseLayout house, float time)
        {
            if (!IsBodycam) return house.Cameras[Camera];
            EntityState? eye = null;
            foreach (var frame in Frames)
            {
                if (frame.Eye == null) continue;
                if (frame.Time > time && eye != null) break;
                eye = frame.Eye;
            }
            return Bodycam(eye ?? new EntityState { Position = house.Start });
        }
        public readonly List<Frame> Frames = new List<Frame>();
        public float Length => Frames.Count == 0 ? 0 : Frames[Frames.Count - 1].Time;

        /// <summary>With a time, it's only what was filmed since then.</summary>
        public static string Write(IEnumerable<Tape> tapes, float after = -1)
        {
            var text = new StringBuilder();
            foreach (var tape in tapes)
            {
                text.Append(FormattableString.Invariant($"tape {tape.Camera} {tape.Name}\n"));
                foreach (var f in tape.Frames.Where(f => f.Time > after))
                {
                    text.Append(FormattableString.Invariant($"at {f.Time:0.###} {(f.Signal ? 1 : 0)} {(f.SawRobber ? 1 : 0)}\n"));
                    if (f.Eye is EntityState eye) text.Append("eye ").Append(StateText.Write(eye)).Append('\n');
                    foreach (var s in f.Seen) text.Append("see ").Append(s.Entity).Append(' ').Append(StateText.Write(s.State)).Append('\n');
                }
            }
            return text.ToString();
        }

        /// <summary>
        /// Only what was filmed from this time on, counting from there. Everything starts out where it had got to by then, so somebody else's
        /// break-in before it isn't on there. Whoever's a burglar starts out unseen.
        /// </summary>
        public static List<Tape> Since(IReadOnlyList<Tape> tapes, float from, Func<int, bool> isBurglar)
        {
            if (from <= 0) return tapes.ToList();
            var cut = new List<Tape>();
            foreach (var tape in tapes)
            {
                var rest = new Tape { Camera = tape.Camera, Name = tape.Name };
                Frame start = null;
                var last = new SortedDictionary<int, Sighting>();
                foreach (var f in tape.Frames.Where(f => f.Time <= from))
                {
                    foreach (var s in f.Seen.Where(s => !isBurglar(s.Entity))) last[s.Entity] = s;
                    start = new Frame { Signal = f.Signal, Eye = f.Eye ?? start?.Eye };
                }
                if (start != null)
                {
                    start.Seen = last.Values.ToList();
                    rest.Frames.Add(start);
                }
                foreach (var f in tape.Frames.Where(f => f.Time > from))
                    rest.Frames.Add(new Frame { Time = f.Time - from, Signal = f.Signal, SawRobber = f.SawRobber, Seen = f.Seen, Eye = f.Eye });
                if (rest.Frames.Count > 0 || !tape.IsBodycam) cut.Add(rest);
            }
            return cut;
        }

        /// <summary>
        /// The same tapes with two people's places swapped. Whoever's first is who a tape's about, and somebody who came in to shop had
        /// one further down.
        /// </summary>
        public static List<Tape> Swap(IEnumerable<Tape> tapes, int one, int other)
        {
            Sighting Of(Sighting s) => s.Entity == one ? new Sighting(other, s.State) : s.Entity == other ? new Sighting(one, s.State) : s;
            var swapped = new List<Tape>();
            foreach (var tape in tapes)
            {
                var copy = new Tape { Camera = tape.Camera, Name = tape.Name };
                foreach (var f in tape.Frames) copy.Frames.Add(new Frame { Time = f.Time, Signal = f.Signal, SawRobber = f.SawRobber, Eye = f.Eye, Seen = f.Seen.Select(Of).ToList() });
                swapped.Add(copy);
            }
            return swapped;
        }

        public static List<Tape> Read(string text)
        {
            var tapes = new List<Tape>();
            foreach (var line in text.Split('\n'))
            {
                var words = line.Split(' ');
                switch (words[0])
                {
                    case "tape": tapes.Add(new Tape { Camera = int.Parse(words[1]), Name = string.Join(" ", words.Skip(2)) }); break;
                    case "at": tapes.Last().Frames.Add(new Frame { Time = float.Parse(words[1], CultureInfo.InvariantCulture), Signal = words[2] == "1", SawRobber = words[3] == "1" }); break;
                    case "see": tapes.Last().Frames.Last().Seen.Add(new Sighting(int.Parse(words[1]), StateText.Read(words, 2))); break;
                    case "eye": tapes.Last().Frames.Last().Eye = StateText.Read(words, 1); break;
                }
            }
            return tapes;
        }
    }

    /// <summary>An entity's state as a few words of text.</summary>
    public static class StateText
    {
        public static string Write(EntityState s) => FormattableString.Invariant(
            $"{s.Position.X:0.###} {s.Position.Y:0.###} {s.Position.Z:0.###} {s.Yaw:0.#} {s.Pitch:0.#} {s.State}");

        public static EntityState Read(string[] words, int at)
        {
            float Number(int i) => float.Parse(words[at + i], CultureInfo.InvariantCulture);
            return new EntityState { Position = new Vector3(Number(0), Number(1), Number(2)), Yaw = Number(3), Pitch = Number(4), State = int.Parse(words[at + 5]) };
        }
    }

    /// <summary>Runs the cameras during a break-in. Call Watch often, and Finish at the end.</summary>
    public sealed class TapeDeck
    {
        public const float Interval = 1 / 15f, Range = 16, Aspect = 4 / 3f;
        static readonly float[] RobberHeights = { 1.6f, 1.1f, 0.5f };

        readonly BreakIn _job;
        readonly Solids _solids;
        readonly List<EntityState?[]> _last; // what each camera last saw of each thing
        float _next;
        CameraDef _def; // the camera being looked through right now

        public List<Tape> Tapes { get; } = new List<Tape>();

        public TapeDeck(BreakIn job, Solids solids = null)
        {
            _job = job;
            _solids = solids ?? new Solids(job);
            for (int c = 0; c < job.House.Cameras.Count; c++) Tapes.Add(new Tape { Camera = c, Name = job.House.Cameras[c].Name });
            _last = Tapes.Select(_ => job.States.Select(s => (EntityState?)s).ToArray()).ToList();
        }

        public void Watch()
        {
            if (_job.Time < _next && !_job.Over) return;
            _next = _job.Time + Interval;
            if (_job.PoliceHere)
                for (int cop = Tapes.Count(t => t.IsBodycam); cop < _job.CopsSent; cop++)
                {
                    Tapes.Add(new Tape { Camera = -1 - cop, Name = Tape.BodycamName(cop) });
                    _last.Add(_job.States.Select(_ => (EntityState?)null).ToArray());
                }
            for (int c = 0; c < Tapes.Count; c++) Watch(c, _job.Over);
        }

        /// <summary>
        /// Tapes over whatever was filmed before this, apart from how it had all ended up. A shop's open all day, and nobody keeps
        /// hours of people buying milk.
        /// </summary>
        public void Forget(float before)
        {
            foreach (var tape in Tapes)
            {
                int old = tape.Frames.Count(f => f.Time <= before);
                if (old < 2) continue;
                var last = new SortedDictionary<int, Tape.Sighting>();
                var start = new Tape.Frame();
                foreach (var f in tape.Frames.Take(old))
                {
                    foreach (var s in f.Seen) last[s.Entity] = s;
                    start = new Tape.Frame { Time = f.Time, Signal = f.Signal, SawRobber = f.SawRobber, Eye = f.Eye ?? start.Eye };
                }
                start.Seen = last.Values.ToList();
                tape.Frames.RemoveRange(0, old);
                tape.Frames.Insert(0, start);
            }
        }

        /// <summary>Makes every tape run to the end, even if nothing was happening.</summary>
        public void Finish()
        {
            for (int c = 0; c < Tapes.Count; c++) Watch(c, true);
        }

        void Watch(int c, bool keep)
        {
            var tape = Tapes[c];
            var frames = tape.Frames;
            var before = frames.Count > 0 ? frames[frames.Count - 1] : null;
            bool signal;
            EntityState? eye = null;
            if (tape.IsBodycam)
            {
                // It only films while they're here on the call.
                var cop = _job.Cops[tape.Cop];
                signal = _job.PoliceHere && (cop.State & (int)RobberFlags.Absent) == 0;
                if (!signal && (!keep || frames.Count == 0)) return;
                eye = new EntityState { Position = cop.Position, Yaw = cop.Yaw };
                _def = Tape.Bodycam(cop);
            }
            else
            {
                signal = _job.StateOf(EntityKind.Camera, tape.Camera) == 0 && _job.Powered;
                _def = _job.House.Cameras[tape.Camera];
            }
            var frame = new Tape.Frame { Time = _job.Time, Signal = signal, Eye = eye };
            for (int id = 0; id < _job.States.Length && frame.Signal; id++)
            {
                var state = _job.States[id];
                bool same = _last[c][id] is EntityState last && last.State == state.State && last.Position == state.Position && last.Yaw == state.Yaw;
                bool burglar = _job.Entities[id].Kind == EntityKind.Robber;
                if (same && !burglar) continue;
                if (!Sees(c, id))
                {
                    // An owner, a dog, or another burglar who's walked out of shot isn't standing where they were last seen.
                    if (id != _job.OtherId && id != _job.DogId && !(burglar && id != 0) || _last[c][id] is { } seen && (seen.State & (int)RobberFlags.Absent) != 0) continue;
                    state = new EntityState { Position = state.Position, State = (int)RobberFlags.Absent };
                }
                frame.Seen.Add(new Tape.Sighting(id, state));
                _last[c][id] = state;
                if (burglar && (state.State & (int)RobberFlags.Absent) == 0 && !_job.IsCustomer(id)) frame.SawRobber = true; // somebody buying milk isn't news
            }
            if (keep || before == null || tape.IsBodycam && signal || frame.Seen.Count > 0 || frame.SawRobber != before.SawRobber || frame.Signal != before.Signal ||
                !frame.Signal && frame.Time > before.Time + 0.5f) frames.Add(frame);
        }

        bool Sees(int camera, int id)
        {
            var state = _job.States[id];
            switch (_job.Entities[id].Kind)
            {
                case EntityKind.Robber:
                case EntityKind.Other:
                    if ((state.State & (int)RobberFlags.Absent) != 0) return false;
                    float squash = ((RobberFlags)state.State & RobberFlags.Crouched) != 0 ? 0.6f : 1;
                    foreach (float height in RobberHeights)
                        if (Sees(camera, state.Position + Vector3.UnitY * height * squash)) return true;
                    return false;
                case EntityKind.Dog:
                    return (state.State & (int)RobberFlags.Absent) == 0 && (Sees(camera, state.Position + Vector3.UnitY * 0.5f) || Sees(camera, state.Position + Vector3.UnitY * 0.2f));
                case EntityKind.Treat:
                    return (state.State & (int)RobberFlags.Absent) == 0 && Sees(camera, state.Position + Vector3.UnitY * 0.1f);
                case EntityKind.Loot:
                    if (state.State == LootState.Held) return Sees(camera, 0);
                    // Loot that vanished is noticed by whoever was watching the spot.
                    return Sees(camera, state.Position + Vector3.UnitY * 0.1f);
                case EntityKind.Gear when _job.House.Gears[_job.Entities[id].Index].Kind is GearKind.Blackout or GearKind.Gas or GearKind.Smoke:
                case EntityKind.Gear when _job.House.Gears[_job.Entities[id].Index].IsLight:
                    return true; // nobody misses the lights going out, or a room full of gas or smoke
                case EntityKind.Appliance:
                    return Sees(camera, state.Position + Vector3.UnitY * _job.Appliances[_job.Entities[id].Index].Box.Y * 0.8f);
                case EntityKind.Hanging:
                    return Sees(camera, state.Position - Vector3.UnitY * 0.3f) || Sees(camera, state.Position - Vector3.UnitY * 2.3f);
                default:
                    return Sees(camera, state.Position);
            }
        }

        bool Sees(int camera, Vector3 point)
        {
            var def = _def;
            var off = point - def.Position;
            float length = off.Length();
            // Stop just short, so nothing hides behind the thing it's standing on.
            if (InFrame(def, off) && (length < 0.3f || !_solids.Hides(def.Position, point - off / length * 0.3f))) return true;
            foreach (var mirror in Mirrors)
                if (Mirror.Shows(mirror, def.Position, point, out var glass, out var seen) && InFrame(def, seen - def.Position) && (seen - def.Position).Length() <= Range &&
                    !_solids.Hides(def.Position, glass) && !_solids.Hides(glass, point - Vector3.Normalize(point - glass) * Math.Min(0.3f, (point - glass).Length() / 2)))
                    return true;
            return false;
        }

        /// <summary>Whether a camera's frame holds this spot, as far as the lens goes. Walls are somebody else's business.</summary>
        static bool InFrame(CameraDef def, Vector3 off)
        {
            var ahead = Vector3.Normalize(def.LookAt - def.Position);
            var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ahead));
            var up = Vector3.Cross(ahead, right);
            float far = Vector3.Dot(off, ahead);
            if (far < 0.05f || off.Length() > Range) return false;
            float tall = MathF.Tan(def.FieldOfView * 0.5f * MathF.PI / 180) * far;
            return Math.Abs(Vector3.Dot(off, up)) <= tall && Math.Abs(Vector3.Dot(off, right)) <= tall * Aspect;
        }

        List<FurnitureDef> Mirrors => _mirrors ??= _job.House.Furniture.Where(f => f.Id == Catalog.Mirror).ToList();
        List<FurnitureDef> _mirrors;
    }
}
