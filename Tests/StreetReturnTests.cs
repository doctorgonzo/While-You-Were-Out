using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>What has to change on a street that was only hidden. (docs/plan-seamless.md, step 5)</summary>
public class StreetReturnTests
{
    [Test]
    public void TheStreetsTheSameTillItGrowsOrTheyMove()
    {
        int side = Patrols.SideOf(2), last = 2;
        while (Patrols.SideOf(last + 1) == side) last++;
        Assert.That(StreetReturn.IsSame(side, 2, 2, 2));
        Assert.That(StreetReturn.IsSame(side, 2, last, 2), "somebody moved in, with room to spare");
        Assert.That(StreetReturn.IsSame(side, 2, last + 1, 2), Is.False, "the street's longer now");
        Assert.That(StreetReturn.IsSame(side, 2, last, 4), Is.False, "they live somewhere else now");
    }

    [Test]
    public void OnlyWhatChangedGoesUpAgain()
    {
        (string, bool, int)? none = null;
        Assert.That(StreetReturn.IsNew(none, none, false), Is.False, "one of ours, like it was");
        Assert.That(StreetReturn.IsNew(("104", false, 3), ("104", false, 3), false), Is.False, "nobody's touched it");
        Assert.That(StreetReturn.IsNew(("104", false, 3), ("104", false, 4), false), "they've changed something");
        Assert.That(StreetReturn.IsNew(none, ("104", false, 1), false), "somebody's moved in");
        Assert.That(StreetReturn.IsNew(("104", false, 1), none, false), "they've moved out");
        Assert.That(StreetReturn.IsNew(("104", false, 1), ("104", true, 1), false), "it's their shop now");
        Assert.That(StreetReturn.IsNew(none, none, true), "it was the inside of it that was up");
    }
}
