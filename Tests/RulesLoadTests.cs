using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>How long the rules take. It proves nothing by itself, so it only runs when it's asked for by name.</summary>
[Explicit, NonParallelizable]
public sealed class RulesLoadTests
{
    static double Ms(Action what, int times)
    {
        for (int i = 0; i < Math.Min(times, 20); i++) what();
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < times; i++) what();
        return clock.Elapsed.TotalMilliseconds / times;
    }

    [Test]
    public void Everything()
    {
        var kinds = new List<(string name, HouseLayout house)> { ("biggest", StandIns.Biggest()), ("first job", StandIns.FirstJob()), ("stand-in 0", StandIns.All[0]()), ("stand-in 5", StandIns.All[5]()) };
        foreach (var (name, house) in kinds)
        {
            string text = HouseFile.Write(house);
            var all = new StringBuilder();
            double most = 0, total = 0;
            int runs = 0;
            for (int round = 0; round < 1; round++)
                foreach (var who in Crook.All)
                {
                    var h = HouseFile.Read(text);
                    h.Settle();
                    var referee = new Referee(h, false, 23, who.Tools, 150);
                    var clock = Stopwatch.StartNew();
                    string reports = Burglar.Rob(who, referee, 4).Reports;
                    all.Append(reports).Append(referee.Job.Outcome);
                    double ms = clock.Elapsed.TotalMilliseconds;
                    (most, total, runs) = (Math.Max(most, ms), total + ms, runs + 1);
                }
            string came = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(all.ToString())))[..12];
            var job = new BreakIn(house);
            var solids = new Solids(job);
            var kind = typeof(BreakIn).Assembly.GetType("WhileYouWereOut.Rules.DogMap");
            object map = Activator.CreateInstance(kind, job, solids, false);
            var reach = kind.GetMethod("Reach");
            object start = kind.GetMethod("NodeAt").Invoke(map, [house.Floors.First(t => t.Y == 0).Center]);
            TestContext.Out.WriteLine(FormattableString.Invariant($"{name}: a burglar {total / runs:0.0} ms, most {most:0.0}, comes out {came}; plan {Ms(() => new BreakIn(house), 200):0.000}, solids {Ms(() => new Solids(job), 200):0.000}; what's underfoot {Ms(() => { foreach (var t in house.Floors) solids.Support(t.Center); }, 200) * 1000 / house.Floors.Count:0.00} us; a dog's flood {Ms(() => reach.Invoke(map, [start, null]), 200):0.000}; {job.States.Length} things, copied in {Ms(() => job.States.Clone(), 5000):0.00000}"));
        }
    }
}
