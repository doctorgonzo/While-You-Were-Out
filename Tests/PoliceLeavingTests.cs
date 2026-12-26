using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using WhileYouWereOut.Rules;
using NUnit.Framework;

/// <summary>Police cars drive off when they're done, rather than vanishing at the curb.</summary>
public class PoliceLeavingTests // the second car always comes the usual way
{
    static readonly Vector3 Van = new HouseLayout().Van;

    static (Vector2 at, float yaw) OnMap(int lot, Vector3 at, float yaw)
    {
        var map = Road.OutOfLot(lot, at.X, at.Z);
        return (map, yaw + Road.Lot(lot).yaw);
    }

    static float Between(float a, float b) => MathF.Abs((a - b + 540 + 720) % 360 - 180);

    public static IEnumerable<object[]> Every()
    {
        foreach (int lot in Enumerable.Range(0, 24))
            foreach (bool otherWay in new[] { false, true })
                foreach (float behind in otherWay ? new[] { 0f } : new[] { 0f, BreakIn.SecondCar }) yield return new object[] { lot, otherWay, behind };
    }

    [TestCaseSource(nameof(Every))]
    public void ItStartsWhereItParked(int lot, bool otherWay, float behind)
    {
        var parked = Police.Coming(lot, Van, 0, otherWay, out float was, behind);
        var at = Police.Leaving(lot, Van, 0, otherWay, out float yaw, behind);
        Assert.IsTrue(Vector3.Distance(parked, at) < 0.05f, $"{parked} and {at}");
        Assert.IsTrue(Between(was, yaw) < 1, $"{was} and {yaw}");
    }

    [TestCaseSource(nameof(Every))]
    public void ItNeverHopsOrSpins(int lot, bool otherWay, float behind)
    {
        const float step = 0.05f;
        var last = Police.Leaving(lot, Van, 0, otherWay, out float turned, behind);
        for (float t = step; t < 25; t += step)
        {
            var at = Police.Leaving(lot, Van, t, otherWay, out float yaw, behind);
            Assert.IsTrue(Vector3.Distance(last, at) < 14 * step, $"{Vector3.Distance(last, at)} m at {t}");
            Assert.IsTrue(Between(turned, yaw) < 8, $"{Between(turned, yaw)} degrees at {t}");
            (last, turned) = (at, yaw);
        }
    }

    [TestCaseSource(nameof(Every))]
    public void ItEndsUpFarAwayInItsOwnLane(int lot, bool otherWay, float behind)
    {
        var start = Police.Leaving(lot, Van, 0, otherWay, out _, behind);
        var at = Police.Leaving(lot, Van, 25, otherWay, out _, behind);
        Assert.IsTrue(Vector3.Distance(start, at) > 60, $"only {Vector3.Distance(start, at)} m");
        var map = Road.OutOfLot(lot, at.X, at.Z);
        Assert.That(MathF.Abs(Road.From(map.X, map.Y).left), Is.InRange(0.5f, 1.5f));
    }

    [TestCaseSource(nameof(Every))]
    public void ItMissesTheVan(int lot, bool otherWay, float behind)
    {
        var (van, vanYaw) = OnMap(lot, Van, 270);
        for (float t = 0; t < 12; t += 0.05f)
        {
            var at = Police.Leaving(lot, Van, t, otherWay, out float yaw, behind);
            var (car, carYaw) = OnMap(lot, at, yaw);
            Assert.IsFalse(Parking.Overlap(van, vanYaw, car, carYaw), $"into the van at {t}");
        }
    }

    [TestCaseSource(nameof(Every))]
    public void TheTwoCarsMissEachOther(int lot, bool otherWay, float behind)
    {
        if (behind > 0) return;
        for (float t = 0; t < 25; t += 0.05f)
        {
            var one = Police.Leaving(lot, Van, Math.Max(0, t - Police.AfterTheSecond), otherWay, out float yawOne);
            var two = Police.Leaving(lot, Van, t, false, out float yawTwo, BreakIn.SecondCar);
            var (a, aYaw) = OnMap(lot, one, yawOne);
            var (b, bYaw) = OnMap(lot, two, yawTwo);
            Assert.IsFalse(Parking.Overlap(a, aYaw, b, bYaw), $"into each other at {t}");
        }
    }
}
