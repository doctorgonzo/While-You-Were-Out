using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>Where the ball is in Andy's animations, 30 times a second, in meters from their feet. The numbers are his, from ball_paths.json. (Issue 80)</summary>
    public static class BallPath
    {
        public const string Dribble = "ball_dribble_idle", DribbleWalk = "ball_dribble_walk", PickUp = "ball_pick_up", Shoot = "ball_shoot";
        public const float LetsGo = 0.8f; // seconds into the shot

        /// <summary>In both hands.</summary>
        public static readonly Vector3 Held = new Vector3(0, 1.03f, 0.33f);

        static readonly float[] Idle = { 0.791f, 0.824f, 0.848f, 0.859f, 0.857f, 0.842f, 0.815f, 0.78f, 0.74f, 0.657f, 0.557f, 0.44f, 0.305f, 0.153f, 0.252f, 0.398f, 0.523f, 0.628f, 0.712f, 0.76f, 0.791f, 0.824f, 0.848f, 0.859f, 0.857f, 0.842f, 0.815f, 0.78f, 0.74f, 0.657f, 0.557f, 0.44f, 0.305f, 0.153f, 0.252f, 0.398f, 0.523f, 0.628f, 0.712f, 0.76f };
        static readonly float[] Walk = { 0.848f, 0.857f, 0.86f, 0.857f, 0.848f, 0.834f, 0.815f, 0.792f, 0.767f, 0.74f, 0.687f, 0.626f, 0.557f, 0.481f, 0.397f, 0.305f, 0.205f, 0.143f, 0.252f, 0.351f, 0.442f, 0.523f, 0.595f, 0.658f, 0.712f, 0.749f, 0.77f, 0.791f, 0.814f, 0.833f };
        static readonly (float up, float ahead)[] Picks = { (0.12f, 0.4f), (0.12f, 0.4f), (0.12f, 0.4f), (0.12f, 0.4f), (0.133f, 0.399f), (0.17f, 0.396f), (0.227f, 0.392f), (0.3f, 0.386f), (0.385f, 0.38f), (0.478f, 0.372f), (0.575f, 0.365f), (0.672f, 0.358f), (0.765f, 0.35f), (0.85f, 0.344f), (0.923f, 0.338f), (0.98f, 0.334f), (1.017f, 0.331f), (1.03f, 0.33f) };

        public static Vector3 At(string pose, float time)
        {
            float frame = Mathf.Max(0, time) * 30;
            int from = Mathf.FloorToInt(frame);
            float Between(float[] path) => Mathf.Lerp(path[from % path.Length], path[(from + 1) % path.Length], frame - from);
            switch (pose)
            {
                case Dribble: return new Vector3(0.36f, Between(Idle), 0.27f);
                case DribbleWalk: return new Vector3(0.4f, Between(Walk), 0.38f);
                case PickUp:
                    // On the ground until their hands are on it.
                    int first = Mathf.Clamp(Mathf.RoundToInt(frame) - 13, 0, Picks.Length - 1);
                    return new Vector3(0, Picks[first].up, Picks[first].ahead);
                default: return Held;
            }
        }

        /// <summary>Whether it hit the ground between these two times.</summary>
        public static bool Bounced(string pose, float was, float now)
        {
            bool Passed(float when) => was < when && now >= when;
            return pose == Dribble ? Passed(0.43f) || Passed(1.1f) : pose == DribbleWalk && Passed(0.57f);
        }
    }
}
