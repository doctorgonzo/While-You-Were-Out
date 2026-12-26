using System.Net.Http;
using System.Text.Json;
using NUnit.Framework;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Tests;

/// <summary>Deleting an account, and telling whoever runs the server about somebody. (0.9)</summary>
public sealed class LeavingTests
{
    static (int status, string text) Admin(TestServer server, string path, object body = null, bool header = true)
    {
        using var ask = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, server.Address + path);
        if (header) ask.Headers.Add("X-WYWO-Admin", "1");
        if (body != null) ask.Content = new StringContent(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
        using var reply = server.Http.Send(ask);
        return ((int)reply.StatusCode, reply.Content.ReadAsStringAsync().Result);
    }

    static JsonElement[] Reports(TestServer server) => [.. JsonDocument.Parse(Admin(server, "/admin/reports").text).RootElement.GetProperty("reports").EnumerateArray()];
    static long Count(TestServer server, string words, params object[] values) => Convert.ToInt64(server.Sql(words, values)[0][0]);

    /// <summary>Every table that could say something about an account, by every column that points at one. A new table gets checked without anybody remembering to.</summary>
    static List<string> StillAbout(TestServer server, long account)
    {
        var left = new List<string>();
        foreach (var table in server.Sql("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'"))
            foreach (var column in server.Sql($"SELECT name FROM pragma_table_info('{table[0]}')"))
                if ((string)column[0] is "account" or "owner" or "victim" or "holder" or "sender" or "about" or "leader" && Count(server, $"SELECT COUNT(*) FROM {table[0]} WHERE {column[0]} = $0", account) > 0)
                    left.Add($"{table[0]}.{column[0]}");
        return left;
    }

    [Test]
    public void DeletingAnAccountTakesEverythingOfTheirsAndFreesTheLot()
    {
        using var server = new TestServer();
        var boss = server.Join("Runs it");
        var going = server.Join("Going");
        var neighbor = server.Join("Neighbor");
        going.IsAt("foot");
        neighbor.IsAt("foot");
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        // Something of theirs, or about their place, in as many tables as there are.
        server.Sql("INSERT INTO graffiti (lot, piece, x, y, z, yaw, scale, inside, account, owner, at) VALUES ($0, 1, 1, 1, 1, 0, 1, 0, $1, $2, $3)", neighbor.Lot, going.Id, neighbor.Id, now);
        server.Sql("INSERT INTO faces (lot, account, saw, until) VALUES (9, $0, 1, $1)", going.Id, now + 5000);
        server.Sql("INSERT INTO marks (item, victim, holder) VALUES ('tv', $0, $1)", neighbor.Id, going.Id);
        server.Sql("INSERT INTO cards (owner, number, robber) VALUES ($0, 1, $1)", going.Id, neighbor.Id);
        server.Sql("INSERT INTO cased (account, lot, thing) VALUES ($0, $1, 'x')", neighbor.Id, going.Lot);
        server.Sql("INSERT INTO lot_scenes (lot, gone, alarm, police, taped) VALUES ($0, '', 0, 0, $1)", going.Lot, now);
        string photos = Path.Combine(server.Folder, "data", "frames");
        Directory.CreateDirectory(photos);
        File.WriteAllBytes(Path.Combine(photos, $"123-{going.Id}.jpg"), [1]);
        File.WriteAllBytes(Path.Combine(photos, $"124-{neighbor.Id}.jpg"), [1]);
        File.WriteAllText(Path.Combine(photos, $"125-{going.Id}.shot"), "{}");

        Assert.That(going.Ask("POST", "/me/delete", new { name = "Somebody else" }).status, Is.EqualTo(400), "they have to say it");
        Assert.That(going.Ask("POST", "/me/delete", new { }).status, Is.EqualTo(400));
        Assert.That(going.Ask("GET", "/me").status, Is.EqualTo(200), "and nothing's happened yet");
        Assert.That(boss.Ask("POST", "/me/delete", new { name = "Runs it" }).status, Is.EqualTo(400), "not whoever runs it");

        Assert.That(going.Ask("POST", "/me/delete", new { name = " going " }), Is.EqualTo((204, "")));
        Assert.That(going.Ask("GET", "/me").status, Is.EqualTo(401), "signed out for good");
        Assert.That(StillAbout(server, going.Id), Is.Empty);
        Assert.That(Count(server, "SELECT COUNT(*) FROM accounts WHERE id = $0", going.Id), Is.Zero);
        Assert.That(Count(server, "SELECT COUNT(*) FROM cased WHERE lot = $0", going.Lot), Is.Zero);
        Assert.That(Count(server, "SELECT COUNT(*) FROM lot_scenes WHERE lot = $0", going.Lot), Is.Zero);
        Assert.That(Directory.GetFiles(photos).Select(Path.GetFileName), Is.EqualTo(new[] { $"124-{neighbor.Id}.jpg" }), "their photos, and nobody else's");
        Assert.That(neighbor.Need("GET", "/street").GetProperty("lots").EnumerateArray().Select(l => l.GetProperty("lot").GetInt32()), Has.No.Member(going.Lot));

        var next = server.Join("Next");
        Assert.That(next.Lot, Is.EqualTo(going.Lot), "somebody else can move in");
        var again = new Player(server, "Going", going.Key);
        Assert.That(again.Id, Is.Not.EqualTo(going.Id), "the same key starts from nothing");
    }

    [Test]
    public void NobodyLeavesInTheMiddleOfAJobOrABreakIn()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var victim = server.Join("Victim");
        var burglar = server.Join("Burglar");
        var house = new HouseLayout { Proved = true };
        for (int x = 3; x < 11; x++)
            for (int z = 3; z < 11; z++) house.Floors.Add(new Tile(x, z));
        for (int i = 3; i < 11; i++)
        {
            house.Edges.Add(new Edge(i, 3, true, i == 7 ? EdgeKind.Doorway : EdgeKind.Wall));
            house.Edges.Add(new Edge(i, 11, true, EdgeKind.Wall));
            house.Edges.Add(new Edge(3, i, false, EdgeKind.Wall));
            house.Edges.Add(new Edge(11, i, false, EdgeKind.Wall));
        }
        Catalog.Find("watch").Place(house, new System.Numerics.Vector3(7, 0, 8), 0);
        victim.MoveIn(HouseFile.Write(house));
        victim.Need("POST", "/home", new { home = false });
        burglar.Rob(victim);
        Assert.That(burglar.Ask("POST", "/me/delete", new { name = "Burglar" }).text, Does.Contain("middle of a job"));
        Assert.That(victim.Ask("POST", "/me/delete", new { name = "Victim" }).text, Does.Contain("break-in"));
        Assert.That(victim.Ask("GET", "/me").status, Is.EqualTo(200), "and they're still here");
        Assert.That(burglar.Ask("GET", "/me").status, Is.EqualTo(200));
    }

    [Test]
    public void ACrewCarriesOnWithoutThemAndStillGetsPaid()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        Player[] three = [server.Join("Lead"), server.Join("Second"), server.Join("Third")];
        foreach (var p in three) p.IsAt("foot");
        string code = three[0].Need("GET", "/crew").GetProperty("code").GetString();
        three[1].Need("POST", "/crew/join", new { code });
        three[2].Need("POST", "/crew/join", new { code = three[0].Need("GET", "/crew").GetProperty("code").GetString() });
        three[1].Need("GET", "/money");
        server.Sql("CREATE TABLE IF NOT EXISTS crew_haul (id INTEGER PRIMARY KEY, leader INTEGER NOT NULL, what TEXT NOT NULL, worth INTEGER NOT NULL, shares TEXT NOT NULL)");
        server.Sql("INSERT INTO crew_haul (leader, what, worth, shares) VALUES ($0, 'TV', 900, $1)", three[0].Id, string.Join(",", three.Select(p => p.Id)));

        three[0].Need("POST", "/me/delete", new { name = "Lead" });
        var crew = three[1].Need("GET", "/crew").GetProperty("crew");
        Assert.That(crew.GetProperty("members").EnumerateArray().Select(m => m.GetProperty("name").GetString()), Is.EquivalentTo(new[] { "Second", "Third" }));
        Assert.That(Count(server, "SELECT leader FROM crew_haul"), Is.EqualTo(three[1].Id), "the van's the next one's, and so is what's in it");
        Assert.That(StillAbout(server, three[0].Id), Is.Empty);

        // What was the three of theirs is the two of theirs now, and nothing's lost to somebody who isn't there.
        three[1].Need("POST", "/street/here", new { how = "foot", time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0, x = 0, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0, vanX = -10, vanZ = 0, vanYaw = 0 });
        three[1].Need("POST", "/money", new { what = "unload", amount = 1 });
        foreach (var p in three[1..]) Assert.That(p.Need("GET", "/money").GetProperty("news").GetString(), Does.Contain("Your cut: $450"));
    }

    [Test]
    public void AReportSaysWhoByWhereTheyAreAndOnlyTheAdminWindowSeesIt()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var them = server.Join("Rotten");
        var who = server.Join("Fed up");
        them.IsAt("foot");
        who.IsAt("foot");
        int key = who.Need("POST", "/street/here", new { how = "foot", time = 1.0, x = 0, y = 0, z = 0, yaw = 0, pitch = 0, flags = 0, vanX = 0, vanZ = 0, vanYaw = 0 }).GetProperty("others")[0].GetProperty("key").GetInt32();

        Assert.That(who.Ask("POST", "/complain", new { why = "harassing", key }).status, Is.EqualTo(204));
        Assert.That(who.Ask("POST", "/complain", new { why = "harassing", key }).status, Is.EqualTo(204), "twice is fine");
        Assert.That(who.Ask("POST", "/complain", new { why = "house", lot = them.Lot }).status, Is.EqualTo(204));
        Assert.That(who.Ask("POST", "/complain", new { why = "house", lot = who.Lot }).status, Is.EqualTo(400), "not themselves");
        Assert.That(who.Ask("POST", "/complain", new { why = "house", lot = 9000 }).status, Is.EqualTo(400), "not an empty lot");
        Assert.That(who.Ask("POST", "/complain", new { why = "being annoying", key }).status, Is.EqualTo(400));
        Assert.That(who.Ask("POST", "/complain", new { why = "cheating" }).status, Is.EqualTo(400), "about nobody");

        server.Sql("INSERT INTO robberies (owner, robber, at, hour, outcome, house, log, stolen, tapes, reports) VALUES ($0, $1, 1, 1, 'Escaped', '', '', '', x'', x''), ($0, -3, 1, 1, 'Escaped', '', '', '', x'', x''), ($1, $0, 1, 1, 'Escaped', '', '', '', x'', x'')", who.Id, them.Id);
        Assert.That(who.Ask("POST", "/complain", new { why = "cheating", tape = 1 }).status, Is.EqualTo(204));
        Assert.That(who.Ask("POST", "/complain", new { why = "cheating", tape = 2 }).status, Is.EqualTo(204), "one of ours looks the same from here");
        Assert.That(who.Ask("POST", "/complain", new { why = "cheating", tape = 3 }).status, Is.EqualTo(400), "somebody else's tape");

        them.Need("POST", "/crew/board", new { up = true });
        int card = who.Need("GET", "/crew/board").GetProperty("cards")[0].GetProperty("card").GetInt32();
        Assert.That(who.Ask("POST", "/complain", new { why = "name", card }).status, Is.EqualTo(204));

        Assert.That(Admin(server, "/admin/reports", header: false).status, Is.EqualTo(404));
        var all = Reports(server);
        Assert.That(all.Select(r => (r.GetProperty("why").GetString(), r.GetProperty("name").GetString())), Is.EqualTo(new[]
        {
            ("Rude name", "Rotten"), ("Cheating", null), ("Cheating", "Rotten"), ("Rude house", "Rotten"), ("Harassing", "Rotten"),
        }));
        Assert.That(all[0].GetProperty("by").GetString(), Is.EqualTo("Fed up"));
        Assert.That(Admin(server, "/admin/reports/done", new { id = all[0].GetProperty("id").GetInt64() }).status, Is.EqualTo(204));
        Assert.That(Reports(server), Has.Length.EqualTo(4));

        // Whoever sent them can go, and what they said stays. Whoever they're about can go, and it's gone.
        who.Need("POST", "/me/delete", new { name = "Fed up" });
        Assert.That(Reports(server).All(r => r.GetProperty("by").ValueKind == JsonValueKind.Null), Is.True);
        Assert.That(Admin(server, "/admin/ban", new { id = them.Id, on = true }).status, Is.EqualTo(204));
        Assert.That(Admin(server, "/admin/delete", new { id = them.Id }, header: false).status, Is.EqualTo(404));
        Assert.That(Admin(server, "/admin/delete", new { id = them.Id }).status, Is.EqualTo(204), "for somebody who can't sign in to do it");
        Assert.That(Reports(server), Has.Length.EqualTo(1), "only the one about nobody");
    }

    [Test]
    public void OnlySoManyReportsADay()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var who = server.Join("Fed up");
        var them = Enumerable.Range(0, 11).Select(i => server.Join("Player " + i)).ToList();
        for (int i = 0; i < 10; i++) Assert.That(who.Ask("POST", "/complain", new { why = "house", lot = them[i].Lot }).status, Is.EqualTo(204));
        Assert.That(who.Ask("POST", "/complain", new { why = "house", lot = them[10].Lot }).status, Is.EqualTo(400));
        Assert.That(who.Ask("POST", "/complain", new { why = "illegal", lot = them[10].Lot }).status, Is.EqualTo(204), "but something serious still gets through");
    }

    [Test]
    public void TheReportsThatCantWaitAreOnTop()
    {
        using var server = new TestServer();
        server.Join("Runs it");
        var (them, who) = (server.Join("Rotten"), server.Join("Fed up"));
        foreach (string why in new[] { "illegal", "house", "kids", "name" }) Assert.That(who.Ask("POST", "/complain", new { why, lot = them.Lot }).status, Is.EqualTo(204));
        Assert.That(Reports(server).Select(r => (r.GetProperty("why").GetString(), r.GetProperty("urgent").GetBoolean())), Is.EqualTo(new[]
        {
            ("Not OK for kids", true), ("Illegal", true), ("Rude name", false), ("Rude house", false),
        }));
    }

    [Test]
    public void RudeNamesDontGetIn()
    {
        using var server = new TestServer();
        using var reply = server.Http.PostAsync(server.Address + "/session/key", new StringContent(JsonSerializer.Serialize(new { key = new string('k', 43), name = "Sh1thead" }), System.Text.Encoding.UTF8, "application/json")).Result;
        Assert.That((int)reply.StatusCode, Is.EqualTo(400));
        Assert.That(Count(server, "SELECT COUNT(*) FROM accounts"), Is.Zero);
    }
}
