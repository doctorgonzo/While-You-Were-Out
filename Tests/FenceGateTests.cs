using System.Collections.Generic;
using NUnit.Framework;
using WhileYouWereOut.Rules;

/// <summary>A gate looks like the fence it's in. (Issue 101)</summary>
public class FenceGateTests
{
    static Fence Along(int x, FenceStyle style) => new(new Edge(x, 0, true, EdgeKind.Wall), style);
    static Fence Up(int x, int z, FenceStyle style) => new(new Edge(x, z, false, EdgeKind.Wall), style);
    static FenceStyle Like(Fence gate, params Fence[] others) => Fence.GateLike(new List<Fence>(others) { gate }, gate.Line);

    [Test]
    public void ItMatchesTheFenceOnEitherSide([Values(FenceStyle.Wood, FenceStyle.Chain, FenceStyle.Picket, FenceStyle.Hedge)] FenceStyle style, [Values(4, 6)] int beside)
    {
        Assert.That(Like(Along(5, FenceStyle.Gate), Along(beside, style)), Is.EqualTo(style));
        Assert.That(Like(Up(0, 5, FenceStyle.Gate), Up(0, beside, style)), Is.EqualTo(style));
    }

    [Test]
    public void GatesSideBySideMatch()
    {
        var one = Along(5, FenceStyle.Gate);
        var two = Along(6, FenceStyle.Gate);
        var fence = Along(7, FenceStyle.Chain);
        Assert.That((Like(one, two, fence), Like(two, one, fence)), Is.EqualTo((FenceStyle.Chain, FenceStyle.Chain)));
    }

    [Test]
    public void AFenceInLineCountsMoreThanACorner() =>
        Assert.That(Like(Along(5, FenceStyle.Gate), Up(5, 0, FenceStyle.Hedge), Along(6, FenceStyle.Picket)), Is.EqualTo(FenceStyle.Picket));

    [Test]
    public void ACornerWillDo([Values(5, 6)] int x, [Values(0, -1)] int z) =>
        Assert.That(Like(Along(5, FenceStyle.Gate), Up(x, z, FenceStyle.Hedge)), Is.EqualTo(FenceStyle.Hedge));

    [Test]
    public void OneAloneIsWood() => Assert.That(Like(Along(5, FenceStyle.Gate), Along(9, FenceStyle.Chain), Up(7, 0, FenceStyle.Chain)), Is.EqualTo(FenceStyle.Wood));
}
