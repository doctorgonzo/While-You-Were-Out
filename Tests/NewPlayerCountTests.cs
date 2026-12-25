using System.Text.Json;
using NUnit.Framework;

namespace WhileYouWereOut.Tests;

/// <summary>How far new players get, counted without saying who any of them were.</summary>
public sealed class NewPlayerCountTests
{
    [Test]
    public void ItCountsHowManyGotThatFarAndNeverWho()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        foreach (string step in new[] { "start", "job", "job" }) amy.Need("POST", "/step", new { step }); // the second time's the same person
        ben.Need("POST", "/step", new { step = "start" });
        Assert.That(ben.Ask("POST", "/step", new { step = "won" }).status, Is.EqualTo(400), "there's no such step");

        using var ask = new HttpRequestMessage(HttpMethod.Get, server.Address + "/admin/metrics?days=1");
        ask.Headers.Add("X-WYWO-Admin", "1");
        var counts = JsonDocument.Parse(server.Http.Send(ask).Content.ReadAsStringAsync().Result).RootElement.GetProperty("newPlayers")
            .EnumerateArray().ToDictionary(s => s.GetProperty("step").GetString()!, s => s.GetProperty("count").GetInt32());
        Assert.That(counts["start"], Is.EqualTo(2));
        Assert.That(counts["job"], Is.EqualTo(1));
        Assert.That(counts["robbed"], Is.Zero);
    }

    [Test]
    public void SomebodyWhoIsntSignedInIsntCounted()
    {
        using var server = new TestServer();
        using var ask = new HttpRequestMessage(HttpMethod.Post, server.Address + "/step") { Content = new StringContent("{\"step\":\"start\"}", System.Text.Encoding.UTF8, "application/json") };
        Assert.That((int)server.Http.Send(ask).StatusCode, Is.EqualTo(401));
    }
}
