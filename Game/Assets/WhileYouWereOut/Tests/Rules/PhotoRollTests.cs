using System;
using System.Linq;
using NUnit.Framework;
using WhileYouWereOut.Rules;

public sealed class PhotoRollTests
{
    static string At(int minute) => PhotoRoll.NameFor(new DateTime(2026, 12, 21, 20, 0, 0).AddMinutes(minute));

    [Test]
    public void TheRollIsNewestFirstAcrossHouses()
    {
        var roll = PhotoRoll.Newest(new[] { (3, At(1)), (PhotoRoll.Street, At(5)), (0, At(3)) });
        Assert.That(roll.Select(p => p.Lot), Is.EqualTo(new[] { PhotoRoll.Street, 0, 3 }));
    }

    [Test]
    public void AFullRollLosesTheOldestWhicheverHouseItsOf()
    {
        var photos = Enumerable.Range(0, PhotoRoll.Most + 2).Select(i => (i % 7, At(i))).ToList();
        var over = PhotoRoll.Over(photos);
        Assert.That(over.Select(p => p.Item2), Is.EquivalentTo(new[] { At(0), At(1) }));
    }

    [Test]
    public void NothingGoesBeforeTheRollIsFull()
    {
        var photos = Enumerable.Range(0, PhotoRoll.Most).Select(i => (0, At(i)));
        Assert.That(PhotoRoll.Over(photos), Is.Empty);
    }

    [Test]
    public void ANameSaysWhenItWasTaken()
    {
        Assert.That(PhotoRoll.TryTaken(At(90), out var taken), Is.True);
        Assert.That(taken, Is.EqualTo(new DateTime(2026, 12, 21, 21, 30, 0)));
        Assert.That(PhotoRoll.TryTaken("holiday", out _), Is.False);
    }
}
