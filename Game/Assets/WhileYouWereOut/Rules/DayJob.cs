using System;
using System.Collections.Generic;

namespace WhileYouWereOut.Rules
{
    public enum DayJobKind { DataEntry, Register, Filing }

#pragma warning disable UAL0010, UAL0013 // the lists never change, so there's nothing to clean up
    /// <summary>
    /// The boring work you can always go back to. A shift is ten small questions made from a number, so the
    /// server can mark the answers without having to send any.
    /// </summary>
    public static class DayJob
    {
        public const int Tasks = 10, Pay = 60, ShiftsADay = 8;

        /// <summary>Nobody gets through a shift faster than this.</summary>
        public const float FastestShift = 8;

        static readonly string[] First = { "Gary", "Linda", "Doug", "Barb", "Ron", "Cheryl", "Keith", "Debbie", "Walt", "Peggy", "Randy", "Donna" };
        static readonly string[] Last = { "Pruitt", "Kowalski", "Hanley", "Bickle", "Dorsey", "Fenwick", "Mullins", "Ostrander", "Grubb", "Tully", "Vance", "Whitlock" };
        static readonly string[] Things = { "staplers", "toner", "desk fans", "beige paint", "paper clips", "fax rolls", "ring binders", "floppy disks", "carpet tiles", "coffee filters" };
        static readonly string[] Forms =
        {
            "{0} {1} needs {2} {3}", "Re: {3}, see {1}, {0}", "{2} {3} for {0}", "Per my last memo, {0}", "{1} returned {2} {3}", "Do not give {0} any {3}", "{0} {1} is out until day {2}",
        };

        public static string NameOf(DayJobKind kind) => kind == DayJobKind.DataEntry ? "Data entry" : kind == DayJobKind.Register ? "Cash register" : "Filing";

        public static string HowTo(DayJobKind kind) => kind == DayJobKind.DataEntry ? "Type exactly what it says, then Enter" :
            kind == DayJobKind.Register ? "Type how much change they get, then Enter" : "Type 1 or 2 for whichever comes first in the alphabet, then Enter";

        public static List<(string question, string answer)> Shift(DayJobKind kind, int seed)
        {
            // Not System.Random, which isn't promised to be the same in the game and on the server.
            uint state = unchecked((uint)seed * 2654435761u + 12345);
            if (state == 0) state = 1;
            int Any(int below)
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return (int)(state % (uint)below);
            }
            string One(string[] of) => of[Any(of.Length)];

            var tasks = new List<(string, string)>();
            while (tasks.Count < Tasks)
            {
                if (kind == DayJobKind.DataEntry)
                {
                    string line = string.Format(One(Forms), One(First), One(Last), Any(88) + 12, One(Things));
                    tasks.Add((line, line));
                }
                else if (kind == DayJobKind.Register)
                {
                    int price = Any(46) + 3, paid = price < 10 && Any(2) == 0 ? 10 : price < 20 ? 20 : 50;
                    tasks.Add(($"That's ${price}. They hand you ${paid}.", (paid - price).ToString()));
                }
                else
                {
                    string a = One(Last) + ", " + One(First), b = One(Last) + ", " + One(First);
                    int order = string.CompareOrdinal(a, b);
                    if (order != 0) tasks.Add(($"1   {a}\n2   {b}", order < 0 ? "1" : "2"));
                }
            }
            return tasks;
        }

        /// <summary>Capitals and stray spaces don't matter. The boss isn't that thorough.</summary>
        public static bool IsRight(string answer, string given) => string.Equals(answer, (given ?? "").Trim().TrimStart('$'), StringComparison.OrdinalIgnoreCase);
    }
}
