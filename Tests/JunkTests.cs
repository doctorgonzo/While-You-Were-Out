using System.Globalization;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Whatever a made-up game says, the referee only ever refuses it.</summary>
public sealed class JunkTests
{
    static readonly string[] Verbs = ["move", "helping", "help", "door", "window", "camera", "check", "take", "throw", "saw", "pick", "smash", "wedge", "steak", "eat", "pet", "wear", "flip", "cut", "plank",
        "lift", "climb", "crack", "use", "open", "drop", "tools", "shove", "shovecop", "load", "pockets", "drive", "walk", "getin", "getout", "roll", "sit", "", "nonsense"];

    /// <summary>A line with anything at all after the word, mostly numbers that are nearly right.</summary>
    static string Line(Random luck, string verb)
    {
        string Word() => luck.Next(12) switch
        {
            0 => "-1", 1 => "2147483647", 2 => "-2147483648", 3 => "NaN", 4 => "Infinity", 5 => "1e39", 6 => "", 7 => "x", 8 => luck.Next(-3, 700).ToString(),
            9 => (luck.NextDouble() * 20000 - 10000).ToString("0.###", CultureInfo.InvariantCulture), _ => luck.Next(0, 24).ToString(),
        };
        return string.Join(" ", new[] { verb }.Concat(Enumerable.Range(0, luck.Next(0, 9)).Select(_ => Word())));
    }

    [Test]
    public void JunkNeverBreaksTheReferee([Range(0, 7)] int seed)
    {
        var luck = new Random(seed);
        var houses = new[] { StandIns.Biggest(), StandIns.FirstJob(), StandIns.All[seed % StandIns.All.Count]() };
        for (int job = 0; job < 12; job++)
        {
            var house = houses[job % 3];
            house.Settle();
            var referee = new Referee(house, false, 2, string.Join(",", Toolbelt.All.Select(t => t.Id + " 3")), 600);
            Assert.That(referee.Job.Tools, Is.Not.Empty);
            referee.Job.Me.DrivesAway = job % 4 > 1;
            bool somebodysHome = job % 2 == 1;
            if (somebodysHome) referee.WalkIn(luck.Next(2) == 0 ? null : referee.Job.House.Start, 0);
            // Next to something each time, or it's all too far away to get anywhere.
            for (int n = 0; n < 250 && !referee.Job.Over; n++)
            {
                if (n % 5 == 0) referee.StartAt(referee.Job.States[luck.Next(referee.Job.States.Length)].Position, 0);
                string line = Line(luck, Verbs[luck.Next(Verbs.Length)]);
                Assert.DoesNotThrow(() => referee.Hear(line + "\n", 1), $"\"{line}\"");
                if (somebodysHome) Assert.DoesNotThrow(() => referee.HearOwner(line + "\n", 1, out _), $"\"{line}\" from the owner");
            }
        }
    }
}
