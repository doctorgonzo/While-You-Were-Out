using System;
using System.Collections.Generic;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>Somebody who takes up room: where they are, how far their middle has to be from yours, and how tall they are.</summary>
    public readonly struct Bystander
    {
        public readonly Vector3 At;
        public readonly float Room, Tall;

        /// <summary>
        /// They make you step back when they walk into you. That's never another player, or anybody could shove you onto your own bear trap: their
        /// game's what stops them.
        /// </summary>
        public readonly bool Pushes;

        /// <summary>How long you have to lean on them before they let you by.</summary>
        public readonly float Patience;

        public Bystander(Vector3 at, float room, float tall, bool pushes, float patience) => (At, Room, Tall, Pushes, Patience) = (at, room, tall, pushes, patience);
    }

    /// <summary>
    /// Keeps you from walking through people. You slide around them, and if you're stuck and keep trying, you squeeze by, so nobody can pin
    /// anybody in a doorway. It only ever moves you, and never faster than you were going anyway, so the server has nothing to say about it.
    /// </summary>
    public sealed class ElbowRoom
    {
        public const float StepsBack = 1.5f; // meters a second

        float _leaning;
        bool _squeezing;

        /// <summary>Squeezing by somebody who wouldn't move.</summary>
        public bool Squeezing => _squeezing;

        /// <summary>
        /// Where you end up instead of there, on the floor. walks is whether you're trying to go anywhere.
        /// </summary>
        public Vector3 Step(Vector3 from, Vector3 to, IReadOnlyList<Bystander> others, bool walks, float dt)
        {
            Vector2 was = new Vector2(from.X, from.Z), meant = new Vector2(to.X, to.Z), at = meant;
            float patience = float.MaxValue;
            bool near = false;
            // Twice, since getting out of one person's way can be into another's.
            for (int pass = 0; pass < 2; pass++)
                foreach (var one in others)
                {
                    if (to.Y > one.At.Y + one.Tall || to.Y < one.At.Y - 1.5f) continue; // over their head, or on another floor
                    var them = new Vector2(one.At.X, one.At.Z);
                    if (Vector2.Distance(meant, them) < one.Room + 0.1f) near = true;
                    var out_ = at - them;
                    float far = out_.Length();
                    if (far >= one.Room) continue;
                    if (_squeezing) continue;
                    // Already closer than that, since they walked up to you: no closer, and back a bit if they're the one who's pushing.
                    float least = Math.Min(one.Room, Vector2.Distance(was, them) + (one.Pushes ? StepsBack * dt : 0));
                    if (far >= least) continue;
                    if (walks) patience = Math.Min(patience, one.Patience);
                    var way = far > 0.001f ? out_ / far : was != them ? Vector2.Normalize(was - them) : Vector2.UnitX;
                    at = them + way * least;
                }
            if (!near) _squeezing = false;

            // Not getting anywhere much is leaning on them. Sliding around them isn't.
            float tried = Vector2.Distance(was, meant), went = tried > 0 ? Vector2.Dot(at - was, (meant - was) / tried) : 0;
            if (patience < float.MaxValue && tried > 0.2f * dt && went < tried * 0.4f)
            {
                _leaning += dt;
                if (_leaning >= patience) (_squeezing, _leaning) = (true, 0);
            }
            else _leaning = Math.Max(0, _leaning - dt);

            // Never farther than you'd have gone, or than a step back takes you.
            var moved = at - was;
            float most = Math.Max(tried, StepsBack * dt), length = moved.Length();
            if (length > most) at = was + moved / length * most;
            return new Vector3(at.X, to.Y, at.Y);
        }
    }
}
