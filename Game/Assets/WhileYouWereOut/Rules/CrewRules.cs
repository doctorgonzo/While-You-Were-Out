using System;

namespace WhileYouWereOut.Rules
{
    /// <summary>Rules for crews that the game and the server both need (docs/plan-crews.md).</summary>
    public static class CrewRules
    {
        /// <summary>
        /// "They might talk": the chance the police trace a caught burglar's crew. A quiet job almost never comes back on them.
        /// The alarm going off, somebody getting hurt, and a long chase each make it likelier.
        /// </summary>
        public const float TalkQuiet = 0.05f, TalkEach = 0.20f, TalkMost = 0.60f;

        /// <summary>Police who've been there this long before the arrest made it a chase.</summary>
        public const float LongChase = 30;

        /// <summary>What it puts on each crewmate who gets traced, as a share of what the caught one had on them, and never less than this.</summary>
        public const int TracedLeast = 100;

        public static float TalkOdds(bool alarm, bool hurt, bool chase) =>
            Math.Min(TalkMost, TalkQuiet + TalkEach * ((alarm ? 1 : 0) + (hurt ? 1 : 0) + (chase ? 1 : 0)));

        /// <summary>Everything about a bust that makes the police dig harder.</summary>
        public static float TalkOdds(BreakIn job) => TalkOdds(job.AlarmAt >= 0, job.SomebodyGotHurt, job.PoliceAt < float.MaxValue && job.Time - job.PoliceAt > LongChase);
    }
}
