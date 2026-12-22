using System;
using System.Linq;

namespace WhileYouWereOut.Rules
{
    /// <summary>The neighborhood news. It never says whose house it was, or who did it.</summary>
    public static class Newsroom
    {
        /// <summary>Seconds until nobody cares anymore.</summary>
        public const long OldNews = 7 * 24 * 3600;

        /// <summary>One break-in, as they'd put it. Stolen is a line for each thing, with what it's worth first.</summary>
        public static string Report(float hoursAgo, string outcome, string stolen, string crew = "")
        {
            string when = hoursAgo < 1 ? "JUST IN" : hoursAgo < 24 ? "TODAY" : "THIS WEEK";
            if (!string.IsNullOrEmpty(crew)) return CrewReport(when, outcome, stolen, crew.ToUpperInvariant());
            if (outcome == nameof(Outcome.Busted)) return when + ": POLICE CATCH A BURGLAR RED HANDED";
            if (outcome == nameof(Outcome.Died)) return when + ": BURGLAR DOES NOT MAKE IT OUT. HOMEOWNER \"NOT SORRY\"";
            var things = stolen.Split('\n').Where(l => !l.EndsWith(Shop.Returned)).Select(l => l.Split(new[] { ' ' }, 2)).Where(w => w.Length == 2 && int.TryParse(w[0], out _)).Select(w => (worth: int.Parse(w[0]), name: w[1])).ToList();
            if (things.Count == 0) return when + ": BREAK-IN LEAVES EVERYTHING WHERE IT WAS. POLICE BAFFLED";
            string best = things.OrderByDescending(t => t.worth).First().name.ToUpperInvariant();
            return FormattableString.Invariant($"{when}: ${things.Sum(t => t.worth):n0} GONE FROM ONE HOUSE. {best} STILL MISSING");
        }

        /// <summary>Somebody's painted something. It says which street, but not whose wall. Where is a street's name, a shop's, or the storage lot. (0.8.10)</summary>
        public static string Painted(float hoursAgo, string piece, string where, bool shop)
        {
            string when = hoursAgo < 1 ? "JUST IN" : hoursAgo < 24 ? "TODAY" : "THIS WEEK";
            return $"{when}: \"{piece.ToUpperInvariant()}\" APPEARS ON {(shop ? "" : "A HOUSE ON ")}{where.ToUpperInvariant()}. {(shop ? "NOBODY SAW A THING" : "OWNER \"SPEECHLESS\"")}";
        }

        /// <summary>A crew's job makes the news under the crew's name. Nobody in it is ever named. (Crews)</summary>
        static string CrewReport(string when, string outcome, string stolen, string crew)
        {
            if (outcome == nameof(Outcome.Busted)) return $"{when}: ONE OF {crew} CAUGHT. ACCOMPLICES STILL AT LARGE";
            if (outcome == nameof(Outcome.Died)) return $"{when}: {crew} LOSE ONE OF THEIR OWN IN A BREAK-IN";
            int worth = stolen.Split('\n').Where(l => !l.EndsWith(Shop.Returned)).Select(l => l.Split(new[] { ' ' }, 2)).Where(w => w.Length == 2 && int.TryParse(w[0], out _)).Sum(w => int.Parse(w[0]));
            return worth == 0 ? $"{when}: {crew} BREAK IN, LEAVE EMPTY-HANDED" : FormattableString.Invariant($"{when}: {crew} STRIKE AGAIN. ${worth:n0} GONE");
        }
    }
}
