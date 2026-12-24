using System.Collections;
using System.Diagnostics;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WhileYouWereOut.Play;
using WhileYouWereOut.Rules;
using Debug = UnityEngine.Debug;

/// <summary>How long a big house takes to build, to show, and to change. It proves nothing by itself, so it only runs when it's asked for by name.</summary>
[Explicit]
public sealed class Timings
{
    static double Ms(System.Action what, int times = 1)
    {
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < times; i++) what();
        return clock.Elapsed.TotalMilliseconds / times;
    }

    static void Say(string what, double ms) => Debug.Log(System.FormattableString.Invariant($"TIMING {what}: {ms:0.000} ms"));

    [UnityTest, Timeout(100000)]
    public IEnumerator ABigHouse()
    {
        AudioListener.volume = 0;
        string text = HouseFile.Write(StandIns.Biggest());
        for (int round = 0; round < 2; round++) // the first one's mostly loading models
        {
            string when = round == 0 ? " (first time)" : "";
            // An edit in the builder: what it works out, and then the house it makes again.
            var house = HouseFile.Read(text);
            Say("builder, working out the rules" + when, Ms(() =>
            {
                HouseFile.Write(house);
                HouseRules.Blocks(HouseFile.Read(text), house);
                HouseRules.Problems(house);
                HouseRules.Floating(house);
                house.Enclosed();
            }, 3));
            for (int story = 0; story < 3; story++)
            {
                HouseView built = null;
                var plan = new BreakIn(house);
                // Piece by piece, to see where it goes: the yard, the floors, the walls a few at a time, the paint, and so on.
                built = HouseView.Begin(plan, story, true);
                var pieces = new System.Collections.Generic.List<double>();
                var going = built.Steps(plan);
                for (bool more = true; more;) pieces.Add(Ms(() => more = going.MoveNext()));
                Say($"builder, story {story}{when}", pieces.Sum());
                Debug.Log($"TIMING builder, story {story}, by piece{when}: {string.Join(" ", pieces.Select(p => p.ToString("0.0")))}");
                Say($"builder, story {story}, showing it{when}", Ms(() =>
                {
                    built.Show(plan.States);
                    built.Settle();
                    built.HideOtherStories();
                }));
                yield return null;
                Object.Destroy(built.gameObject);
                yield return null;
            }

            // On a job: the slowest piece of putting it up, everything shown again each frame, and a wall sawed open.
            var job = new BreakIn(HouseFile.Read(text));
            var view = HouseView.Begin(job, onStreet: true);
            double worst = 0, all = 0;
            int n = 0, slowest = 0;
            var steps = view.Steps(job);
            for (bool more = true; more; n++)
            {
                double ms = Ms(() => more = steps.MoveNext());
                all += ms;
                if (ms > worst) (worst, slowest) = (ms, n);
            }
            Say($"putting it up, {n} pieces{when}", all);
            Say($"putting it up, the slowest piece, number {slowest}{when}", worst);
            yield return null;
            void ShowAll()
            {
                for (int id = 1; id < job.States.Length; id++)
                    if (job.Entities[id].Kind != EntityKind.Robber && id != job.OtherId && id != job.DogId) view.Show(id, job.States[id]);
            }
            ShowAll();
            Say($"every frame, {job.States.Length} things{when}", Ms(ShowAll, 200));
            foreach (var kind in job.Entities.Select(e => e.Kind).Distinct().Where(k => k != EntityKind.Robber && k != EntityKind.Other && k != EntityKind.Dog).ToList())
            {
                var those = Enumerable.Range(1, job.States.Length - 1).Where(id => job.Entities[id].Kind == kind).ToArray();
                Say($"every frame, {those.Length} of {kind}{when}", Ms(() => { foreach (int id in those) view.Show(id, job.States[id]); }, 200));
            }
            yield return null;
            for (int i = 0; i < 3; i++)
            {
                int wall = job.Id(EntityKind.Wall, i * 7);
                var sawn = job.States[wall];
                sawn.State = 1;
                Say($"sawing a wall{when}", Ms(() => view.Show(wall, sawn)));
                yield return null;
            }
            Object.Destroy(view.gameObject);
            yield return null;
        }
    }
}
