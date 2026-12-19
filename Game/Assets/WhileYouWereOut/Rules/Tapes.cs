using System.Collections.Generic;

namespace WhileYouWereOut.Rules
{
    /// <summary>Everything that happened, sampled over time. Stays on the server; players never get it.</summary>
    public sealed class Recording
    {
        public sealed class Frame
        {
            public float Time;
            public EntityState[] States;
            public uint[] SeenBy; // one bit per camera, for each entity
        }

        public readonly List<Frame> Frames = new List<Frame>();

        public void Add(BreakIn breakIn, uint[] seenBy) => Frames.Add(new Frame
        {
            Time = breakIn.Time,
            States = (EntityState[])breakIn.States.Clone(),
            SeenBy = (uint[])seenBy.Clone(),
        });
    }

    /// <summary>What one camera saw, and nothing else.</summary>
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

        /// <summary>Copies out only the moments and objects this camera could see.</summary>
        public static Tape Cut(Recording recording, BreakIn breakIn, int camera)
        {
            var tape = new Tape { Camera = camera, Name = breakIn.House.Cameras[camera].Name };
            int cameraId = breakIn.Id(EntityKind.Camera, camera);
            foreach (var source in recording.Frames)
            {
                var frame = new Frame { Time = source.Time, Signal = source.States[cameraId].State == 0 };
                tape.Frames.Add(frame);
                if (!frame.Signal) continue;
                for (int id = 0; id < source.States.Length; id++)
                {
                    if ((source.SeenBy[id] & (1u << camera)) == 0) continue;
                    frame.Seen.Add(new Sighting(id, source.States[id]));
                    if (id == 0) frame.SawRobber = true;
                }
            }
            return tape;
        }
    }
}
