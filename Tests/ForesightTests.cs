using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Houses that are put up before anybody asks for them. (docs/plan-one-body.md, step 3d)</summary>
public sealed class ForesightTests
{
    const int Lots = 96;

    /// <summary>What the server would send about one of ours, made the way Robberies.Begin does.</summary>
    static HouseLayout Told(int lot, Action<HouseLayout>? changed = null)
    {
        var house = HouseFile.Read(HouseFile.Write(StandIns.For(lot)));
        changed?.Invoke(house);
        house = HouseFile.Read(HouseFile.Write(house));
        house.VaultCash = Shop.StandInCash;
        house.Settle();
        int stacks = HouseLayout.StacksFor(house.VaultCash);
        return Foresight.AsTold(new Referee(house, false, 12).HouseForBurglar(), stacks);
    }

    [Test]
    public void OursAreAlwaysGuessedRight()
    {
        for (int lot = 0; lot < Lots; lot++) Assert.That(Foresight.WasRight(Foresight.Guess(lot), Told(lot)), $"lot {lot}");
    }

    [Test]
    public void AnythingMissingIsNoticed()
    {
        for (int lot = 0; lot < Lots; lot++)
            Assert.That(Foresight.WasRight(Foresight.Guess(lot), Told(lot, h => h.Loot.RemoveAt(h.Loot.FindIndex(l => l.Inside == null && !l.IsSafe)))), Is.False, $"lot {lot}");
    }

    [Test]
    public void SoIsADogThatWasntThere()
    {
        int lot = Enumerable.Range(0, Lots).First(l => StandIns.For(l).Dog == null && StandIns.For(l).Business == null);
        Assert.That(Foresight.WasRight(Foresight.Guess(lot), Told(lot, h => Dogs.MoveIn(h))), Is.False);
    }

    [Test]
    public void SoIsAnythingOfYours()
    {
        var told = Told(0);
        told.Loot[0].Yours = true;
        Assert.That(Foresight.WasRight(Foresight.Guess(0), told), Is.False);
    }

    [Test]
    public void SoIsHowFullTheVaultLooks()
    {
        var told = Told(0);
        told.VaultShown = HouseLayout.MostStacks;
        Assert.That(Foresight.WasRight(Foresight.Guess(0), told), Is.False);
    }

    /// <summary>Whether there's something in a safe is for whoever opens it to find out.</summary>
    [Test]
    public void AGuessGivesNothingAway()
    {
        for (int lot = 0; lot < Lots; lot++)
            Assert.That(Foresight.Guess(lot).Loot.Where(l => l.Inside != null).Select(l => l.Id), Is.All.EqualTo(Catalog.UnknownSlot), $"lot {lot}");
    }

    [Test]
    public void WhereTheyStartDoesntMatter()
    {
        var told = Told(3);
        told.WalkIn();
        Assert.That(Foresight.WasRight(Foresight.Guess(3), told));
    }
}
