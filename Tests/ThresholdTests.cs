using System.Numerics;
using System.Text.RegularExpressions;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Going through a door is only walking through it. (docs/plan-one-body.md, step 3c)</summary>
public sealed class ThresholdTests
{
    const float NearestToAWall = 0.1f + 0.25f; // half a wall, and somebody's own width

    static IEnumerable<HouseLayout> Houses() => Enumerable.Range(0, 60).Select(l => StandIns.For(l)).Where(h => h.TryGetFrontDoor(out _, out _));

    [Test]
    public void YouGoInOnceAndOutOnce()
    {
        foreach (var house in Houses())
        {
            house.TryGetFrontDoor(out var door, out var outward);
            bool inside = false;
            var turns = new List<float>();
            for (int i = 0; i <= 400; i++) // from a meter out to a meter in, and back
            {
                float past = i <= 200 ? i / 100f - 1 : 3 - i / 100f;
                bool now = Threshold.IsIn(house, door.Center - outward * past, inside);
                if (now != inside) turns.Add(past);
                inside = now;
            }
            Assert.That(turns, Has.Count.EqualTo(2));
            Assert.That(turns[0], Is.EqualTo(Threshold.Past).Within(0.02f));
            Assert.That(turns[1], Is.EqualTo(-Threshold.Past).Within(0.02f));
        }
    }

    [Test]
    public void StandingInTheDoorwayPicksOneSide()
    {
        var random = new Random(3);
        foreach (var house in Houses())
            foreach (bool from in new[] { false, true })
            {
                house.TryGetFrontDoor(out var door, out var outward);
                bool inside = from;
                for (int i = 0; i < 600; i++) // ten seconds of shuffling about on it
                {
                    var feet = door.Center + outward * ((random.NextSingle() - 0.5f) * 0.55f);
                    Assert.That(inside = Threshold.IsIn(house, feet, inside), Is.EqualTo(from));
                }
            }
    }

    /// <summary>However they got there, a window or a hole in the wall included, nobody can be left on the wrong side of it.</summary>
    [Test]
    public void NobodyIsLeftOnTheWrongSide()
    {
        int tried = 0;
        foreach (var house in Houses())
            for (int story = 0; story < 2; story++)
                for (float x = -HouseLayout.Yard + 0.5f; x < HouseLayout.LotSize + HouseLayout.Yard - 0.5f; x += 0.37f)
                    for (float z = -HouseLayout.Yard + 0.5f; z < HouseLayout.LotSize + HouseLayout.Yard - 0.5f; z += 0.37f)
                    {
                        var feet = new Vector3(x, story * HouseLayout.StoryHeight, z);
                        bool there = house.IsInside(feet);
                        // As near to an outside wall as anybody can stand.
                        if (new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.Any(w => house.IsInside(feet + new Vector3(w.Item1, 0, w.Item2) * NearestToAWall) != there)) continue;
                        tried++;
                        Assert.That((Threshold.IsIn(house, feet, false), Threshold.IsIn(house, feet, true)), Is.EqualTo((there, there)), $"{feet}");
                    }
        Assert.That(tried, Is.GreaterThan(10000));
    }

    /// <summary>
    /// With one body, "is it still the same walker?" is always yes. Whoever waits for something asks whether they've moved instead.
    /// BeginVisiting changes along with the rest of step 3b.
    /// </summary>
    [Test]
    public void NobodyWaitsOnAWalker()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "Game", "Assets", "WhileYouWereOut", "Play"))) folder = folder.Parent;
        var found = new List<string>();
        foreach (string file in Directory.GetFiles(Path.Combine(folder!.FullName, "Game", "Assets", "WhileYouWereOut", "Play"), "*.cs"))
        {
            string method = "";
            foreach (string line in File.ReadLines(file))
            {
                if (Regex.Match(line, @"^        (?:\w+ )*?async [\w.<>]+ (\w+)\(") is { Success: true } begins) method = begins.Groups[1].Value;
                if (Regex.IsMatch(line, @"\b(Walker|Player) [!=]= (walker|outside|you)\b")) found.Add($"{Path.GetFileName(file)}, {method}: {line.Trim()}");
            }
        }
        Assert.That(found, Is.Empty);
    }

    /// <summary>You outlive every door now, so whatever's hung straight on you stays there for good. (docs/plan-one-body.md, step 3c)</summary>
    [Test]
    public void ADoorOnlyChangesWhatYouCanDo()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "Game", "Assets", "WhileYouWereOut", "Play"))) folder = folder.Parent;
        var found = new List<string>();
        foreach (string file in Directory.GetFiles(Path.Combine(folder!.FullName, "Game", "Assets", "WhileYouWereOut", "Play"), "*.cs"))
        {
            string code = File.ReadAllText(file);
            bool part = Regex.IsMatch(code, @"class (StreetPlayer|RobberPlayer)\b");
            foreach (string line in code.Split('\n'))
                if (Regex.IsMatch(line, @"Destroy\((Walker|Player|walker|player)\.gameObject\)")
                    || part && Regex.IsMatch(line, @"(Loop\([^,]+, |new VanRadio\()(Eyes\.)?transform\b|SetParent\((Eyes|You)\.transform\b")) found.Add($"{Path.GetFileName(file)}: {line.Trim()}");
        }
        Assert.That(found, Is.Empty);
    }
}
