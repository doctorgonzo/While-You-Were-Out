using System;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// With more than one burglar in there, the dog and the police each keep a list of who they want most, like a boss in an MMO.
    /// Being close, being loud and carrying things put you up it, shoving the owner puts you right at the top for the police,
    /// and it all fades. Who they start on is luck. (Issue 34, step 3.3 of docs/plan-shared-world.md)
    /// </summary>
    public sealed partial class BreakIn
    {
        public const float ThreatFades = 0.08f, Sticky = 1, ShoveThreat = 25, DogNotices = 8, CopsNotice = 10;

        int _dogOn = -1, _copOn = -1;
        readonly Random _luck = new Random(34);

        /// <summary>Who the dog's after right now, as a place in Robbers.</summary>
        public int DogIsAfter => _dogOn < 0 ? 0 : _dogOn;

        /// <summary>Who the police are after right now.</summary>
        public int CopsAreAfter => _copOn < 0 ? 0 : _copOn;

        void Threaten(float speed, RobberFlags flags, float dt)
        {
            if (Robbers.Count == 1) return;
            var me = Me;
            var at = States[me.Id].Position;
            float fade = MathF.Exp(-ThreatFades * dt);
            (me.DogThreat, me.CopThreat) = (me.DogThreat * fade, me.CopThreat * fade);
            float noise = IsQuiet(speed, flags) ? 0 : 1;
            float load = (Held >= 0 ? 0.5f : 0) + me.Took.Count * 0.25f;
            float dog = HasDog ? Closeness(States[DogId].Position, at, DogNotices) * 2 : 0;
            float cops = 0;
            for (int cop = 0; cop < MostCops; cop++)
                if (IsHere(cop)) cops = Math.Max(cops, Closeness(Cops[cop].Position, at, CopsNotice) * 2);
            me.DogThreat += dt * (noise + load + dog);
            me.CopThreat += dt * (noise + load + cops);
        }

        static float Closeness(Vector3 them, Vector3 you, float notices) => Math.Max(0, 1 - (them - you).Length() / notices);

        /// <summary>Whoever's top, unless whoever they're on now is close enough to it. Somebody new to them is picked by luck.</summary>
        int Target(ref int on, Func<Robber, float> threat)
        {
            if (Robbers.Count == 1) return Acting;
            var still = Enumerable.Range(0, Robbers.Count).Where(r => !Robbers[r].Left && Robbers[r].Outcome == Outcome.InProgress).ToList();
            if (still.Count == 0) return Acting;
            if (!still.Contains(on)) on = still[_luck.Next(still.Count)];
            int top = still.OrderByDescending(r => threat(Robbers[r])).First();
            if (threat(Robbers[top]) > threat(Robbers[on]) + Sticky) on = top;
            return on;
        }
    }
}
