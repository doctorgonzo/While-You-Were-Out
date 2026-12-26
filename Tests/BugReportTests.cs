using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using NUnit.Framework;

namespace WhileYouWereOut.Tests;

/// <summary>Bugs that players write in about: what gets made of them, and what's turned away.</summary>
public sealed class BugReportTests
{
    static readonly byte[] Picture = [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[700_000]], Clip = [0, 0, 0, 24, .. "ftypmp42"u8, .. new byte[2_000_000]];

    static (int status, string said) Send(TestServer server, string text, string token = null, byte[][] pictures = null, byte[] clip = null, string log = "", string version = "0.9.5", string caption = "Just before the menu", bool? idea = null)
    {
        using var form = new MultipartFormDataContent { { new StringContent(JsonSerializer.Serialize(new { version, text, from = "The pause screen", doing = "On the street", machine = "A PC", screen = "1920 x 1080", log, captions = new[] { caption }, clipAgo = 200f, idea }, OldGamesLeaveItOut), Encoding.UTF8), "details" } };
        foreach (var picture in pictures ?? []) form.Add(new ByteArrayContent(picture), "picture", "picture.jpg");
        if (clip != null) form.Add(new ByteArrayContent(clip), "clip", "clip.mp4");
        using var ask = new HttpRequestMessage(HttpMethod.Post, server.Address + "/report/bug") { Content = form };
        if (token != null) ask.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var reply = server.Http.Send(ask);
        return ((int)reply.StatusCode, reply.Content.ReadAsStringAsync().Result);
    }

    static readonly JsonSerializerOptions OldGamesLeaveItOut = new() { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };

    static string[] Pages(TestServer server) => Directory.Exists(Path.Combine(server.Folder, "bugs")) ? Directory.GetFiles(Path.Combine(server.Folder, "bugs")) : [];

    [Test]
    public void ABugReportIsOnePageWithEverythingInIt()
    {
        using var server = new TestServer();
        var player = server.Join("Finder");
        // Bigger than anything else the server takes.
        Assert.That(Send(server, "The cop walked through a wall.\nTwice.", player.Token, [Picture, Picture, Picture, Picture, Picture], Clip, "Log: C:\\Users\\Maria\\x"), Is.EqualTo((204, "")));
        string page = File.ReadAllText(Pages(server).Single());
        Assert.That(Path.GetFileName(Pages(server).Single()), Does.Match($@"\Abug-\d{{8}}-\d{{6}}-{player.Id}-[0-9a-f]{{8}}\.html\z"), "cloud.ps1 only fetches ones named like this");
        Assert.That(page, Does.Contain("Twice.").And.Contain("Finder, account #" + player.Id).And.Contain(Convert.ToBase64String(Clip)).And.Contain("3 minutes before").And.Not.Contain("Maria"));
        Assert.That(page.Split("data:image/jpeg;base64,"), Has.Length.EqualTo(6), "every picture it's allowed");

        Assert.That(Send(server, "From the first screen").status, Is.EqualTo(204), "nobody has to be signed in");
        Assert.That(Pages(server).Select(File.ReadAllText), Has.One.Contains("Not signed in"));
    }

    [Test]
    public void ASuggestionSaysSoAndNeverHasTheLog()
    {
        using var server = new TestServer();
        string token = server.Join("Thinker").Token;
        Assert.That(Send(server, "Let us sit down", token, log: "Log: secret", idea: true).status, Is.EqualTo(204));
        string page = File.ReadAllText(Pages(server).Single());
        Assert.That(page, Does.Contain("<h1>Suggestion</h1>").And.Contain("Let us sit down").And.Contain("Thinker").And.Not.Contain("secret"));
        Assert.That(Send(server, "It fell over", token, log: "Log: useful", idea: false).status, Is.EqualTo(204));
        Assert.That(Pages(server).Select(File.ReadAllText), Has.One.Contains("<h1>Bug report</h1>").And.One.Contains("useful"));
    }

    [Test]
    public void NothingInAReportCanDoAnythingInTheBrowser()
    {
        using var server = new TestServer();
        const string bad = "</title><script>alert(1)</script><img src=x onerror=\"alert(1)\">";
        Assert.That(Send(server, bad, server.Join("<b>Me</b>").Token, [Picture], null, bad, caption: "\" onload=\"alert(1)").status, Is.EqualTo(204));
        string page = File.ReadAllText(Pages(server).Single());
        Assert.That(page, Does.Not.Contain("<script").And.Not.Contain("<img src=x").And.Not.Contain("\" onload").And.Not.Contain("<b>Me").And.Contain("default-src 'none'"));
    }

    [Test]
    public void RubbishAndFloodsAreTurnedAway()
    {
        using var server = new TestServer();
        Assert.That(new[] { Send(server, "  "), Send(server, new string('a', 2001)), Send(server, "x", version: "../..") }.Select(r => r.status), Is.All.EqualTo(400));
        Assert.That(Send(server, "x", pictures: ["<html>"u8.ToArray()]), Is.EqualTo((400, "\"That isn't a picture.\"")));
        Assert.That(Send(server, "x", clip: Picture), Is.EqualTo((400, "\"That isn't a video.\"")));
        Assert.That(Send(server, "x").status, Is.EqualTo(204));
        Assert.That(Send(server, "x").said, Does.Contain("Try again in an hour"));
        Assert.That(Pages(server), Has.Length.EqualTo(1), "and nothing's left of the others");
    }

    [Test]
    public void TheAdminWindowReadsTheOnesThatAreWaiting()
    {
        using var server = new TestServer();
        Assert.That(Send(server, "It fell over", server.Join("Finder").Token, [Picture]).status, Is.EqualTo(204));
        (int status, string said) Ask(string path, bool admin = true)
        {
            using var ask = new HttpRequestMessage(HttpMethod.Get, server.Address + path);
            if (admin) ask.Headers.Add("X-WYWO-Admin", "1");
            using var reply = server.Http.Send(ask);
            return ((int)reply.StatusCode, reply.Content.ReadAsStringAsync().Result);
        }
        string name = JsonDocument.Parse(Ask("/admin/bugs").said).RootElement.GetProperty("names").EnumerateArray().Single().GetString();
        Assert.That(name, Is.EqualTo(Path.GetFileName(Pages(server).Single())));
        Assert.That(Ask("/admin/bugs/" + name), Is.EqualTo((200, File.ReadAllText(Pages(server).Single()))));
        Assert.That(Ask($"/admin/bugs/{name}?top=1").said, Has.Length.EqualTo(32 * 1024).And.Contains("It fell over").And.Contains("Finder, account #"));
        Assert.That(new[] { Ask("/admin/bugs", false), Ask("/admin/bugs/" + name, false), Ask("/admin/bugs/..%2Fgame.db"), Ask("/admin/bugs/bug-20260101-000000-1-00000000.html") }.Select(r => r.status), Is.All.EqualTo(404));
    }

    [Test]
    public void DeletingAnAccountTakesItsWaitingBugReports()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (going, staying) = (server.Join("Going"), server.Join("Staying"));
        Assert.That((Send(server, "mine", going.Token).status, Send(server, "theirs", staying.Token).status), Is.EqualTo((204, 204)));
        going.Need("POST", "/me/delete", new { name = "Going" });
        Assert.That(File.ReadAllText(Pages(server).Single()), Does.Contain("theirs"));
    }
}
