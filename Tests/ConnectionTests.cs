using System.Net;
using System.Net.Http;
using NUnit.Framework;
using WhileYouWereOut.Play;
using static WhileYouWereOut.Play.Connection.Grade;

/// <summary>What the connection readout makes of how long the server takes to answer.</summary>
public class ConnectionTests
{
    double _now;
    Connection _link = null!;

    [SetUp]
    public void Fresh()
    {
        (_now, _link) = (100, new Connection(() => _now));
        Answer(700); // the first one's shaking hands, and never counts as a ping
        _now += 11;
    }

    void Answer(double ping, double? server = 5, bool timed = true)
    {
        var asked = _link.Ask();
        _now += (ping + (server ?? 0)) / 1000;
        _link.Hear(asked, server, timed);
    }

    [Test]
    public void NothingToGoByIsNotGreen()
    {
        var read = _link.Read();
        Assert.That((read.Ping, read.Server, read.PingGrade, read.Strength, read.ServerGrade), Is.EqualTo(((double?)null, (double?)null, Unknown, Unknown, Unknown)));
        Assert.That(_link.Quiet, Is.GreaterThan(1000));
    }

    [TestCase(40, Good)]
    [TestCase(180, Fair)]
    [TestCase(400, Poor)]
    public void ThePingLeavesOutTheServer(double ping, Connection.Grade grade)
    {
        for (int i = 0; i < 6; i++) Answer(ping, 300);
        var read = _link.Read();
        Assert.That(read.Ping, Is.EqualTo(ping).Within(0.01));
        Assert.That((read.PingGrade, read.Strength, read.ServerGrade), Is.EqualTo((grade, grade, Poor)));
    }

    [TestCase(8, Good)]
    [TestCase(120, Fair)]
    [TestCase(900, Poor)]
    public void ASlowServerIsNotABadConnection(double server, Connection.Grade grade)
    {
        for (int i = 0; i < 6; i++) Answer(30, server);
        var read = _link.Read();
        Assert.That((read.ServerGrade, read.Strength), Is.EqualTo((grade, Good)));
    }

    [Test]
    public void OneSlowAnswerIsShruggedOff()
    {
        for (int i = 0; i < 20; i++) Answer(i == 7 ? 900 : 30, i == 7 ? 900 : 5);
        var read = _link.Read();
        Assert.That((read.PingGrade, read.Strength, read.ServerGrade), Is.EqualTo((Good, Good, Good)));
    }

    [Test]
    public void JumpingAboutIsWeaker()
    {
        for (int i = 0; i < 20; i++) Answer(i % 2 == 0 ? 20 : 95 + 60);
        Assert.That(_link.Read().Strength, Is.EqualTo(Fair));
    }

    [Test]
    public void LosingThemIsWeaker()
    {
        for (int i = 0; i < 20; i++) Answer(30);
        _link.Lose(_link.Ask());
        Assert.That(_link.Read().Strength, Is.EqualTo(Fair), "1 of 21");
        for (int i = 0; i < 5; i++) _link.Lose(_link.Ask());
        Assert.That(_link.Read().Strength, Is.EqualTo(Poor), "6 of 26");
        Assert.That(_link.Read().PingGrade, Is.EqualTo(Good), "the ones that got there were quick");
    }

    [Test]
    public void HangingShowsBeforeItGivesUp()
    {
        for (int i = 0; i < 5; i++) Answer(30);
        var asked = _link.Ask();
        _now += 2;
        Assert.That(_link.Read().Strength, Is.EqualTo(Good));
        _now += 2;
        Assert.That(_link.Read().Strength, Is.EqualTo(Poor));
        _link.Hear(asked, 1);
        Assert.That(_link.Read().Strength, Is.EqualTo(Good).Or.EqualTo(Fair).Or.EqualTo(Poor));
        Assert.That(_link.Quiet, Is.Zero);
    }

    [Test]
    public void ItForgetsAfterTenSeconds()
    {
        for (int i = 0; i < 5; i++) Answer(900, 900);
        _now += 11;
        Assert.That(_link.Read().Strength, Is.EqualTo(Unknown));
        for (int i = 0; i < 5; i++) Answer(30);
        Assert.That((_link.Read().Strength, _link.Read().ServerGrade), Is.EqualTo((Good, Good)));
    }

    [Test]
    public void ItReadsWhatTheServerSays()
    {
        HttpResponseMessage Reply(int status, string? took)
        {
            var reply = new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent("{}") };
            if (took != null) reply.Headers.Add("X-WYWO-Took", took);
            return reply;
        }

        foreach (string? odd in new[] { null, "", "soon", "-4" }) _link.Heard(_link.Ask(), Reply(200, odd));
        Assert.That(_link.Read().Server, Is.Null, "an older server doesn't say");
        Assert.That(_link.Read().Strength, Is.EqualTo(Good));
        _link.Heard(_link.Ask(), Reply(200, "12.5"));
        Assert.That(_link.Read().Server, Is.EqualTo(12.5));
        for (int i = 0; i < 5; i++) _link.Heard(_link.Ask(), Reply(530, null));
        Assert.That(_link.Read().Strength, Is.EqualTo(Poor), "the tunnel answering isn't the server answering");
    }

    [Test]
    public void StartingUpDoesntWorryAnybody()
    {
        _link = new Connection(() => _now);
        Answer(900);
        Assert.That((_link.Read().Ping, _link.Read().Strength, _link.Read().Sure), Is.EqualTo(((double?)null, Good, false)));
        Answer(900);
        Assert.That((_link.Read().Strength, _link.Read().Sure), Is.EqualTo((Poor, false)), "one slow one isn't enough to go by");
        for (int i = 0; i < 4; i++) Answer(900);
        Assert.That((_link.Read().Strength, _link.Read().Sure), Is.EqualTo((Poor, true)));
        _now += 11;
        _link.Ask();
        _now += 4;
        Assert.That((_link.Read().Strength, _link.Read().Sure), Is.EqualTo((Poor, true)), "no answer at all is");
    }

    [Test]
    public void ABigDownloadIsntAPing()
    {
        Answer(4000, 5, timed: false);
        Assert.That(_link.Read().Ping, Is.Null);
        Assert.That(_link.Read().Server, Is.EqualTo(5));
    }

    [Test]
    public void AServerThatNeverAnswersIsGoneFromTheFirstMiss()
    {
        Answer(30);
        for (int i = 0; i < 5; i++)
        {
            var asked = _link.Ask();
            _now += 2.5;
            _link.Lose(asked);
        }
        Assert.That(_link.Gone, Is.EqualTo(12.5).Within(0.01));
        _now += 60; // well past what it remembers
        Assert.That(_link.Gone, Is.EqualTo(72.5).Within(0.01));
        Answer(30);
        Assert.That(_link.Gone, Is.Zero, "one answer, and it's back");
    }

    [Test]
    public void OneThatHangsIsGoneToo()
    {
        Answer(30);
        _link.Ask();
        _now += 2;
        Assert.That(_link.Gone, Is.Zero, "only slow, so far");
        _now += 9;
        Assert.That(_link.Gone, Is.EqualTo(11).Within(0.01));
    }

    [Test]
    public void OneSlowThingAmongTheRestIsNotGone()
    {
        var slow = _link.Ask();
        for (int i = 0; i < 20; i++)
        {
            _now += 0.5;
            Answer(30);
        }
        Assert.That(_link.Gone, Is.Zero);
        _link.Lose(slow);
        Assert.That(_link.Gone, Is.LessThan(0.1), "and losing it only counts from the last answer");
    }

    [Test]
    public void AGameThatAskedNothingIsNotGone()
    {
        Answer(30);
        _now += 500;
        Assert.That(_link.Gone, Is.Zero);
    }
}
