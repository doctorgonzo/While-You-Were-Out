using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using NUnit.Framework;
using WhileYouWereOut.Play;

/// <summary>What the game makes of a server that answers, but not with what it was asked for.</summary>
public class ServerErrorTests
{
    static Exception? Try(int status, RetryConditionHeaderValue? after = null)
    {
        using var reply = new HttpResponseMessage((HttpStatusCode)status);
        reply.Headers.RetryAfter = after;
        try
        {
            ServerError.Check(reply);
            return null;
        }
        catch (HttpRequestException e)
        {
            return e;
        }
    }

    [Test]
    public void AnAnswerIsNotTheSameAsNoAnswer()
    {
        Assert.That(Try(200), Is.Null);
        Assert.That(Try(204), Is.Null);
        foreach (int status in new[] { 404, 429, 500, 503 }) Assert.That(Try(status), Is.InstanceOf<ServerError>(), $"{status} is the server talking");
        foreach (int status in new[] { 502, 504, 521, 530 })
            Assert.That(Try(status), Is.InstanceOf<HttpRequestException>().And.Not.InstanceOf<ServerError>(), $"{status} is the tunnel, with nobody behind it");
    }

    [Test]
    public void AServerThatsDownIsStillAServer()
    {
        foreach (int status in new[] { 429, 500, 502, 503, 504, 521, 530 }) Assert.That(ServerError.IsPassing(status), Is.True, $"{status} is worth another try");
        foreach (int status in new[] { 200, 204, 301, 400, 403, 404, 405 }) Assert.That(ServerError.IsPassing(status), Is.False, $"{status} is somebody answering");
    }

    [Test]
    public void ItSaysWhatWentWrong()
    {
        var said = new[] { 404, 429, 500, 503 }.Select(s => new ServerError(s).Explanation).ToList();
        Assert.That(said, Is.Unique);
        Assert.That(said, Has.None.Contains("reach"));
    }

    [Test]
    public void AStrugglingServerIsLeftAloneForLonger()
    {
        int[] waits = Enumerable.Range(1, 7).Select(n => (int)ServerError.Wait(new ServerError(500), n).TotalSeconds).ToArray();
        Assert.That(waits, Is.EqualTo(new[] { 4, 8, 16, 32, 60, 60, 60 }));
        Assert.That(ServerError.Wait(new ServerError(500), 100000).TotalSeconds, Is.EqualTo(60));
        Assert.That(ServerError.Wait(new HttpRequestException(), 9).TotalSeconds, Is.EqualTo(4), "no answer at all");
    }

    [Test]
    public void ItWaitsAsLongAsItsAskedTo()
    {
        Assert.That(ServerError.Wait(Try(429, new(TimeSpan.FromSeconds(5)))!, 6).TotalSeconds, Is.EqualTo(5));
        Assert.That(ServerError.Wait(Try(429, new(DateTimeOffset.UtcNow.AddSeconds(20)))!, 1).TotalSeconds, Is.EqualTo(20).Within(3));
        Assert.That(ServerError.Wait(Try(429, new(DateTimeOffset.UtcNow.AddHours(-1)))!, 1).TotalSeconds, Is.EqualTo(1), "a time that's gone by");
        Assert.That(ServerError.Wait(Try(429, new(TimeSpan.FromHours(3)))!, 1).TotalSeconds, Is.EqualTo(60), "no longer than a minute");
    }
}
