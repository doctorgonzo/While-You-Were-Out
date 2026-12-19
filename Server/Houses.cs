using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Everyone's houses, and the street they're on. An owner gets their whole house. Everyone else gets
/// only what they could see from outside, until they rob it.
/// </summary>
public sealed class Houses(Database database, Accounts accounts, ILogger<Houses> log)
{
    sealed record Row(long Account, int Lot, string? House, string? Live, string Name);
    readonly ConcurrentDictionary<long, (string live, string outside)> _outsides = new();
    readonly Lock _claiming = new();

    public sealed record Text(string? House);

    public void Map(WebApplication app)
    {
        app.MapGet("/house", (HttpRequest r) => accounts.WhoIs(r) is { } who ? Results.Ok(new Text(Claim(who).House)) : Results.Unauthorized());
        app.MapPut("/house", Save);
        app.MapGet("/street", Street);
        app.MapPost("/street/{lot:int}/rob", Rob);
    }

    IResult Save(HttpRequest request, Text given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        HouseLayout house;
        try
        {
            house = HouseFile.Read(given.House ?? "");
        }
        catch (Exception e) when (e is FormatException or OverflowException)
        {
            return Results.BadRequest("The server can't read this house.");
        }
        if (HouseRules.Refusal(house) is { } why) return Results.BadRequest(why);

        // The game tidies as it goes, so this only changes a house that came from somewhere else.
        string before = HouseFile.Write(house);
        HouseRules.Tidy(house);
        if (HouseFile.Write(house) != before) house.Proved = false;

        // Until the server runs break-ins itself, it has to take the game's word that a house was proved.
        string text = HouseFile.Write(house);
        bool live = house.Proved && HouseRules.Problems(house).Count == 0;
        Claim(who);
        database.Run("UPDATE houses SET house = $house, live = CASE WHEN $goes THEN $house ELSE live END WHERE account = $account", c => c.ExecuteNonQuery(),
            ("$house", text), ("$goes", live), ("$account", who.Id));
        return Results.NoContent();
    }

    /// <summary>Every lot that's taken. A neighbor's house is the last one they proved, or nothing if they haven't yet.</summary>
    IResult Street(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        Claim(who);
        var lots = Rows("").Select(row => new
        {
            row.Lot, row.Name, mine = row.Account == who.Id, house = row.Account == who.Id || row.Live == null ? null : OutsideOf(row.Account, row.Live),
        });
        return Results.Ok(new { time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), lots });
    }

    /// <summary>Hands over the whole house. This goes away once break-ins run on the server.</summary>
    IResult Rob(HttpRequest request, int lot)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (Rows("WHERE h.lot = $lot", ("$lot", lot)).FirstOrDefault() is not { Live: not null } row) return Results.BadRequest("There's nothing there to rob.");
        if (row.Account == who.Id) return Results.BadRequest("That's your own house.");
        log.LogInformation("Account {Robber} is robbing lot {Lot}", who.Id, lot);
        return Results.Ok(new Text(row.Live));
    }

    string OutsideOf(long account, string live)
    {
        if (_outsides.TryGetValue(account, out var known) && known.live == live) return known.outside;
        string outside = HouseFile.Write(Outside.Of(HouseFile.Read(live)));
        _outsides[account] = (live, outside);
        return outside;
    }

    /// <summary>The account's lot. On their first visit, they get the first one free.</summary>
    Row Claim(Account who)
    {
        Row? Mine() => Rows("WHERE h.account = $account", ("$account", who.Id)).FirstOrDefault();
        if (Mine() is { } mine) return mine;
        lock (_claiming)
        {
            var taken = Rows("").Select(r => r.Lot).ToHashSet();
            int lot = 0;
            while (taken.Contains(lot)) lot++;
            database.Run("INSERT OR IGNORE INTO houses (account, lot) VALUES ($account, $lot)", c => c.ExecuteNonQuery(), ("$account", who.Id), ("$lot", lot));
        }
        return Mine()!;
    }

    List<Row> Rows(string where, params (string, object)[] values) => database.Run(
        $"SELECT h.account, h.lot, h.house, h.live, a.name FROM houses h JOIN accounts a ON a.id = h.account {where} ORDER BY h.lot", command =>
        {
            using var row = command.ExecuteReader();
            var rows = new List<Row>();
            while (row.Read())
                rows.Add(new Row(row.GetInt64(0), row.GetInt32(1), row.IsDBNull(2) ? null : row.GetString(2), row.IsDBNull(3) ? null : row.GetString(3), row.GetString(4)));
            return rows;
        }, values);
}
