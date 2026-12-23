using System.Numerics;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Things and people that get put somewhere end up in the room, and not in a wall or the couch.</summary>
public sealed class ClippingTests
{
    /// <summary>One room from 3 to 11, with a door in front, a window on the east side, and whatever's in the way of it.</summary>
    static HouseLayout Room(FurnitureDef inTheWay = null)
    {
        var house = new HouseLayout();
        for (int x = 3; x < 11; x++)
            for (int z = 3; z < 11; z++) house.Rooms.Add(new Tile(x, z));
        for (int i = 3; i < 11; i++)
        {
            house.Edges.Add(new Edge(i, 3, true, i == 6 ? EdgeKind.FrontDoor : EdgeKind.Wall));
            house.Edges.Add(new Edge(i, 11, true, EdgeKind.Wall));
            house.Edges.Add(new Edge(3, i, false, EdgeKind.Wall));
            house.Edges.Add(new Edge(11, i, false, i == 8 ? EdgeKind.Window : EdgeKind.Wall));
        }
        if (inTheWay != null) house.Furniture.Add(inTheWay);
        house.Settle();
        return house;
    }

    static FurnitureDef Piece(string id, float x, float z, float yaw)
    {
        var kind = Catalog.Find(id);
        return new FurnitureDef { Id = id, Name = kind.Name, Box = kind.Box, Position = new Vector3(x, 0, z), Yaw = yaw };
    }

    static readonly Vector3 Tv = new Vector3(1.3f, 1.3f, 0.61f);

    [Test]
    public void SomethingBigIsOnlyClearOfAWallWhenAllOfItIs()
    {
        var solids = new Solids(new BreakIn(Room()));
        Assert.That(solids.IsClearOfWalls(Tv, new Vector3(7, 0, 7), 30));
        Assert.That(solids.IsClearOfWalls(Tv, new Vector3(3.3f, 0, 7), 0), Is.False, "its middle's in the room, and its side isn't");
        Assert.That(solids.IsClearOfWalls(Tv, new Vector3(3.5f, 0, 7), 90), "turned flat against the wall, it fits");
    }

    [Test]
    public void ClimbingInLandsBesideTheFurnitureAndNotInIt()
    {
        var usual = new Vector3(10.35f, 0, 8.5f);
        Assert.That((new Solids(new BreakIn(Room())).PastWindow(0, new Vector3(11.8f, 0, 8.5f)) - usual).Length(), Is.LessThan(0.01f), "nothing in the way");

        var person = new Vector3(0.4f, 1.7f, 0.4f);
        foreach (string id in new[] { "couch", "bed", "dresser" })
        {
            var solids = new Solids(new BreakIn(Room(Piece(id, 10.3f, 8.5f, 270))));
            var at = solids.PastWindow(0, new Vector3(11.8f, 0, 8.5f));
            Assert.That(solids.IsClearOfThings(person, -1, usual, 0), Is.False, id);
            Assert.That(solids.IsClearOfThings(person, -1, at, 0), id);
            Assert.That(at.X, Is.InRange(3, 11), "still on the other side");
        }
    }

    [Test]
    public void TheServerBelievesAClimbToWhereverThereWasRoom()
    {
        foreach (string id in new[] { "couch", "bed", "dresser" })
            foreach (float z in new[] { 7.9f, 8.5f, 9.1f })
            {
                var referee = new Referee(Room(Piece(id, 10.3f, 8.5f, 270)), false, 2, "", 600);
                var from = new Vector3(11.8f, 0, z);
                referee.StartAt(from, 0);
                Assert.That(referee.Hear("window 0\n", 100), Does.Not.Contain("back "));
                Assert.That(referee.Hear("climb 0\n", 100), Does.Not.Contain("back "));
                var to = referee.Job.PastWindow(0);
                float now = 100;
                for (int i = 1; i <= 16; i++)
                {
                    // The same way the game moves them.
                    float t = i / 16f;
                    t = t * t * (3 - 2 * t);
                    var at = referee.Job.ClimbingThrough(0, from, to, t);
                    string said = Say(referee, at, now += 0.05f);
                    Assert.That(said, Does.Not.Contain("back "), $"{id} from {z}, {t:0.00} of the way to {to}");
                }
                Assert.That((referee.Job.States[referee.Job.Me.Id].Position - to).Length(), Is.LessThan(0.1f), id);
            }
    }

    static string Say(Referee referee, Vector3 at, float now) =>
        referee.Hear(FormattableString.Invariant($"move 0.05 {at.X} {at.Y} {at.Z} 0 0 {(int)RobberFlags.Airborne}\n"), now);
}
