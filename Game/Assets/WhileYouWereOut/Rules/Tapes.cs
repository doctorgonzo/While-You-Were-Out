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
        }

        public int Camera;
        public string Name;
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
                    foreach (var s in f.Seen) text.Append("see ").Append(s.Entity).Append(' ').Append(StateText.Write(s.State)).Append('\n');
                }
            }
            return text.ToString();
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
        readonly EntityState?[][] _last; // what each camera last saw of each thing
        float _next;

        public List<Tape> Tapes { get; } = new List<Tape>();

        public TapeDeck(BreakIn job, Solids solids = null)
        {
            _job = job;
            _solids = solids ?? new Solids(job);
            for (int c = 0; c < job.House.Cameras.Count; c++) Tapes.Add(new Tape { Camera = c, Name = job.House.Cameras[c].Name });
            _last = Tapes.Select(_ => job.States.Select(s => (EntityState?)s).ToArray()).ToArray();
        }

        public void Watch()
        {
            if (_job.Time < _next && !_job.Over) return;
            _next = _job.Time + Interval;
            for (int c = 0; c < Tapes.Count; c++) Watch(c, _job.Over);
        }

        /// <summary>Makes every tape run to the end, even if nothing was happening.</summary>
        public void Finish()
        {
            for (int c = 0; c < Tapes.Count; c++) Watch(c, true);
        }

        void Watch(int c, bool keep)
        {
            var frames = Tapes[c].Frames;
            var before = frames.Count > 0 ? frames[frames.Count - 1] : null;
            var frame = new Tape.Frame { Time = _job.Time, Signal = _job.StateOf(EntityKind.Camera, c) == 0 && _job.Powered };
            for (int id = 0; id < _job.States.Length && frame.Signal; id++)
            {
                var state = _job.States[id];
                bool same = _last[c][id] is EntityState last && last.State == state.State && last.Position == state.Position && last.Yaw == state.Yaw;
                if (same && id != 0) continue;
                if (!Sees(c, id))
                {
                    // An owner or a dog that's walked out of shot isn't standing where they were last seen.
                    if (id != _job.OtherId && id != _job.DogId || _last[c][id] is { } seen && (seen.State & (int)RobberFlags.Absent) != 0) continue;
                    state = new EntityState { Position = state.Position, State = (int)RobberFlags.Absent };
                }
                frame.Seen.Add(new Tape.Sighting(id, state));
                _last[c][id] = state;
                if (id == 0) frame.SawRobber = true;
            }
            if (keep || before == null || frame.Seen.Count > 0 || frame.SawRobber != before.SawRobber || frame.Signal != before.Signal ||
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
            var def = _job.House.Cameras[camera];
            var ahead = Vector3.Normalize(def.LookAt - def.Position);
            var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, ahead));
            var up = Vector3.Cross(ahead, right);
            var off = point - def.Position;
            float far = Vector3.Dot(off, ahead), length = off.Length();
            if (far < 0.05f || length > Range) return false;
            float tall = MathF.Tan(def.FieldOfView * 0.5f * MathF.PI / 180) * far;
            if (Math.Abs(Vector3.Dot(off, up)) > tall || Math.Abs(Vector3.Dot(off, right)) > tall * Aspect) return false;
            // Stop just short, so nothing hides behind the thing it's standing on.
            return length < 0.3f || !_solids.Hides(def.Position, point - off / length * 0.3f);
        }
    }
}
