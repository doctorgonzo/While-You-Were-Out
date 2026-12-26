using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;
using NUnit.Framework;

namespace WhileYouWereOut.Tests;

/// <summary>How many people play from each country, counted without keeping who's where.</summary>
public sealed class CountryTests
{
    static string Month => DateTime.UtcNow.ToString("yyyy-MM");

    static void Visit(TestServer server, Player who, string country, bool tunnel = true)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, server.Address + "/me");
        ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", who.Token);
        if (tunnel) ask.Headers.Add("CF-Connecting-IP", "203.0.113.9");
        if (country != null) ask.Headers.Add("CF-IPCountry", country);
        Assert.That((int)server.Http.Send(ask).StatusCode, Is.EqualTo(200));
    }

    static JsonElement Counts(TestServer server)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, server.Address + "/admin/countries");
        ask.Headers.Add("X-WYWO-Admin", "1");
        return JsonDocument.Parse(server.Http.Send(ask).Content.ReadAsStringAsync().Result).RootElement;
    }

    static Dictionary<string, int> Newest(JsonElement counts, string spans) => counts.GetProperty(spans).EnumerateArray().Take(1).SelectMany(s => s.GetProperty("totals").EnumerateArray())
        .ToDictionary(t => t.GetProperty("country").GetString()!, t => t.GetProperty("people").GetInt32());

    /// <summary>Counting comes after the answer's gone out, so it can be a moment behind.</summary>
    static void Until(TestServer server, int people)
    {
        for (var began = Stopwatch.StartNew(); began.Elapsed.TotalSeconds < 5; Thread.Sleep(20))
            if (Newest(Counts(server), "days").Values.Sum() >= people) return;
        Assert.Fail($"It never got to {people}.");
    }

    [Test]
    public void EverybodyCountsOnceWhereverTheyWereFirst()
    {
        using var server = new TestServer();
        var (amy, ben, cal) = (server.Join("Amy"), server.Join("Ben"), server.Join("Cal"));
        Visit(server, amy, "GB");
        Visit(server, amy, "GB");
        Visit(server, amy, "FR"); // on a trip, or a VPN
        Visit(server, ben, "gb");
        Visit(server, cal, "XX"); // Cloudflare doesn't know
        Until(server, 3);
        foreach (string spans in new[] { "days", "months" })
            Assert.That(Newest(Counts(server), spans), Is.EquivalentTo(new Dictionary<string, int> { ["GB"] = 2, ["??"] = 1 }), spans);
    }

    [Test]
    public void OnThisNetworkNobodyIsCounted()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        Visit(server, amy, null, tunnel: false);
        Visit(server, ben, "US");
        Until(server, 1);
        Assert.That(Newest(Counts(server), "months"), Is.EquivalentTo(new Dictionary<string, int> { ["US"] = 1 }));
    }

    [Test]
    public void ARestartDoesntCountThemTwiceInAMonth()
    {
        using var server = new TestServer();
        var amy = server.Join("Amy");
        Visit(server, amy, "DE");
        Until(server, 1);
        server.Stop();
        server.Start();
        Visit(server, amy, "DE");
        Until(server, 2); // the day's count is only roughly right, and says so
        Assert.That(Newest(Counts(server), "months"), Is.EquivalentTo(new Dictionary<string, int> { ["DE"] = 1 }));
    }

    [Test]
    public void NothingSaysWhoWasWhereAndLastMonthsListIsGone()
    {
        using var server = new TestServer();
        var (amy, ben) = (server.Join("Amy"), server.Join("Ben"));
        server.Sql("INSERT INTO counted (account, month) VALUES ($0, '2020-01')", amy.Id);
        Visit(server, ben, "GB");
        Until(server, 1);
        var kept = server.Sql("SELECT account, month FROM counted");
        Assert.That(kept.Count, Is.EqualTo(1), "last month's list is thrown out");
        Assert.That(kept[0], Is.EqualTo(new object[] { ben.Id, Month }));
        Assert.That(server.Sql("SELECT name FROM pragma_table_info('counted')").Select(r => (string)r[0]), Is.EquivalentTo(new[] { "account", "month" }));
        Assert.That(server.Sql("SELECT name FROM pragma_table_info('countries')").Select(r => (string)r[0]), Is.EquivalentTo(new[] { "span", "country", "people" }));

        ben.Need("POST", "/me/delete", new { name = "Ben" });
        Assert.That(server.Sql("SELECT account FROM counted"), Is.Empty, "and they're off it when their account goes");
        Assert.That(Newest(Counts(server), "months")["GB"], Is.EqualTo(1), "but the total stays");
    }

    [Test]
    public void OnlyThisPCSeesTheTotals()
    {
        using var server = new TestServer();
        Assert.That((int)server.Http.GetAsync(server.Address + "/admin/countries").Result.StatusCode, Is.EqualTo(404));
        using var far = new HttpRequestMessage(HttpMethod.Get, server.Address + "/admin/countries");
        far.Headers.Add("X-WYWO-Admin", "1");
        far.Headers.Add("CF-Connecting-IP", "203.0.113.9");
        Assert.That((int)server.Http.Send(far).StatusCode, Is.EqualTo(404));
    }
}
