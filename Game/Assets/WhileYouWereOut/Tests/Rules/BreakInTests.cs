using System.Linq;
using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

public sealed class BreakInTests
{
    const int Tv = 0, Vcr = 1, Stereo = 2, Watch = 3, LivingCamera = 1;

    BreakIn _job;

    [SetUp]
    public void SetUp() => _job = new BreakIn(DemoHouse.Create());

    void Stand(float x, float z, float y = 0, RobberFlags flags = RobberFlags.None) =>
        _job.MoveRobber(new Vector3(x, y, z), 0, 0, flags, 0.1f);

    void StandBy(int loot)
    {
        var p = _job.House.Loot[loot].Position;
        Stand(p.X, p.Z - 1);
    }

    [Test]
    public void ElectricFloorIsSafeUntilThePlateIsPressed()
    {
        Stand(8.5f, 4.5f);
        Assert.IsFalse(_job.Over);
        Stand(8.5f, 6.5f);
        Stand(8.5f, 4.5f);
        Assert.AreEqual(Outcome.Died, _job.Outcome);
        Assert.AreEqual("Electrocuted", _job.CauseOfDeath);
    }

    [Test]
    public void JumpingOverAPlateOrALiveFloorIsSafe()
    {
        Stand(8.5f, 6.5f, 0.5f, RobberFlags.Airborne);
        Assert.AreEqual(0, _job.StateOf(EntityKind.Plate, 0));
        Stand(8.5f, 6.5f);
        Stand(8.5f, 4.5f, 0.5f, RobberFlags.Airborne);
        Assert.IsFalse(_job.Over);
    }

    [Test]
    public void ThePitKills()
    {
        Stand(8.5f, 10.5f, -2.5f, RobberFlags.Airborne);
        Assert.AreEqual(Outcome.Died, _job.Outcome);
    }

    [Test]
    public void ABodyIsOnTheFloorWhereTheyDied()
    {
        Assert.IsNull(_job.Body, "they're still alive");
        Stand(8.5f, 10.5f, -2.5f, RobberFlags.Airborne);
        Assert.AreEqual(new Vector3(8.5f, 0, 10.5f), _job.Body, "over the pit, where their tools end up, and not down in it");
    }

    [Test]
    public void GivingUpLeavesNoBody()
    {
        Stand(8.5f, 2.5f);
        _job.Abandon();
        Assert.AreEqual(Outcome.Died, _job.Outcome);
        Assert.IsNull(_job.Body);
    }

    [Test]
    public void DyingWhileProvingYourOwnHouseLeavesNoBody()
    {
        _job = new BreakIn(DemoHouse.Create(), proving: true);
        Stand(8.5f, 10.5f, -2.5f, RobberFlags.Airborne);
        Assert.AreEqual(Outcome.Died, _job.Outcome);
        Assert.IsNull(_job.Body);
    }

    [Test]
    public void YouAreOnlyBackAtABodyOnItsOwnFloor()
    {
        var body = new Vector3(5, 3, 5);
        Assert.IsTrue(BreakIn.IsAtBody(body, new Vector3(6, 4.6f, 5)));
        Assert.IsFalse(BreakIn.IsAtBody(body, new Vector3(5, 1.6f, 5)), "right under it");
        Assert.IsFalse(BreakIn.IsAtBody(body, new Vector3(5, 7.6f, 5)), "right over it");
        Assert.IsFalse(BreakIn.IsAtBody(body, new Vector3(8, 4.6f, 5)), "across the room");
    }

    [Test]
    public void HandsHoldOneBigOrMediumThingButPocketsAreFree()
    {
        StandBy(Vcr);
        Assert.IsTrue(_job.TryTake(Vcr));
        Assert.IsFalse(_job.TryTake(Tv), "hands are full");
        Assert.IsTrue(_job.CanJump);
        StandBy(Watch);
        Assert.IsFalse(_job.TryTake(Stereo), "hands are full");
        Assert.IsTrue(_job.TryTake(Watch));
    }

    [Test]
    public void ABigThingStopsJumpingAndSwinging()
    {
        StandBy(Tv);
        Assert.IsTrue(_job.TryTake(Tv));
        Assert.IsFalse(_job.CanJump);
        Stand(7, 4);
        Assert.IsFalse(_job.TrySmashCamera(LivingCamera));
    }

    [Test]
    public void NothingWorksFromAcrossTheHouse()
    {
        Stand(8.5f, 0);
        Assert.IsFalse(_job.TryTake(Tv));
        Assert.IsFalse(_job.TrySmashCamera(LivingCamera));
        Assert.IsFalse(_job.TryDriveOff());
        Assert.IsFalse(_job.TryDrop(new Vector3(4, 0, -5), 0));
    }

    [Test]
    public void TheFrontDoorCameraCannotBeSmashed()
    {
        Stand(8.5f, 2);
        Assert.IsFalse(_job.TrySmashCamera(0));
    }

    [Test]
    public void DyingLosesEverythingEvenWhatIsInTheVan()
    {
        StandBy(Vcr);
        _job.TryTake(Vcr);
        Stand(5, -4);
        Assert.IsTrue(_job.TryLoadVan());
        StandBy(Watch);
        _job.TryTake(Watch);
        Stand(8.5f, 10.5f, -2.5f, RobberFlags.Airborne);
        Assert.IsEmpty(_job.Stolen);
    }

    [Test]
    public void DrivingOffKeepsEverything()
    {
        StandBy(Watch);
        _job.TryTake(Watch);
        Stand(5, -4);
        Assert.IsTrue(_job.TryDriveOff());
        Assert.AreEqual(150, _job.StolenValue);
    }

    [Test]
    public void ATapeHoldsOnlyWhatItsCameraSaw()
    {
        var deck = new TapeDeck(_job);
        Stand(7, 4.5f);
        deck.Watch();
        Stand(7, 4);
        Assert.IsTrue(_job.TrySmashCamera(LivingCamera));
        deck.Watch();

        var living = deck.Tapes[LivingCamera];
        Assert.IsTrue(living.Frames[0].SawRobber);
        Assert.IsFalse(living.Frames[1].Signal);
        Assert.IsEmpty(living.Frames[1].Seen, "a smashed camera records nothing");
        Assert.IsFalse(deck.Tapes[0].Frames.Any(f => f.SawRobber), "the front door camera can't see indoors");
    }

    [Test]
    public void TheClockStartsAtFourteenMinutesPastTwo()
    {
        Assert.AreEqual("2:14:00 AM", BreakIn.Clock(0));
        Assert.AreEqual("2:15:05 AM", BreakIn.Clock(65));
        Assert.AreEqual("3:00:00 AM", BreakIn.Clock(46 * 60));
    }
}
