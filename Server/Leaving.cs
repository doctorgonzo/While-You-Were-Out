namespace WhileYouWereOut.Server;

/// <summary>
/// Deleting an account, by whoever's it is or by whoever runs the server. Everything that's theirs goes at once: the house, the shop, the
/// money, the tapes, the photos, and the paint, and their lot's free for somebody else. What's left is on other people's tapes and
/// boards, under a number that isn't anybody's any more. Backups keep it until they're thrown out. (0.9)
/// </summary>
public sealed class Leaving(Database database, Accounts accounts, Doors doors, Crews crews, Money money, Houses houses, Scenes scenes, Walkers walkers, Robberies robberies, Walls walls, Lockup lockup, Frames frames, BugReports bugs, Faces faces)
{
    readonly Lock _one = new();

    public void Map(WebApplication app) => app.MapPost("/me/delete", Delete);

    public sealed record NameIn(string? Name);

    /// <summary>They have to say their own name, so nobody does this with a slip of the mouse.</summary>
    IResult Delete(HttpRequest request, NameIn given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!string.Equals(given.Name?.Trim(), who.Name.Trim(), StringComparison.OrdinalIgnoreCase)) return Results.BadRequest("That isn't your name here.");
        return Erase(who.Id) is { } why ? Results.BadRequest(why) : Results.NoContent();
    }

    /// <summary>Gets rid of an account and everything that's theirs. Returns why not, if it can't.</summary>
    public string? Erase(long account)
    {
        lock (_one)
        {
            if (accounts.NameOf(account) == null) return "There's nobody like that here.";
            if (accounts.IsOperator(account)) return "They run this server.";
            var lots = database.Run("SELECT lot FROM houses WHERE account = $account UNION SELECT lot FROM shops WHERE account = $account", c =>
            {
                using var row = c.ExecuteReader();
                var all = new List<int>();
                while (row.Read()) all.Add(row.GetInt32(0));
                return all;
            }, ("$account", account));
            if (robberies.IsOnJob(account)) return "Not in the middle of a job.";
            if (lots.Any(robberies.IsJobOn)) return "There's a break-in going on there. Try again in a few minutes.";

            // Out the door first, so nothing they send while this goes on puts any of it back.
            accounts.SignOutEverywhere(account);
            doors.GetUp(account);
            crews.Forget(account); // whoever leads next gets the van, and what's in it
            money.Forget(account);
            lock (database.Changing)
            {
                foreach (int lot in lots)
                    database.Run("DELETE FROM cased WHERE lot = $lot; DELETE FROM cleaned_out WHERE lot = $lot; DELETE FROM locked_out WHERE lot = $lot", c => c.ExecuteNonQuery(), ("$lot", lot));
                database.Run("DELETE FROM accounts WHERE id = $account", c => c.ExecuteNonQuery(), ("$account", account)); // and every table that's about them goes with it
            }
            walkers.Forget(account);
            robberies.Forget(account, lots);
            lockup.Forget(account);
            walls.Forget(account);
            faces.Forget(account);
            frames.Forget(account);
            bugs.Forget(account);
            foreach (int lot in lots)
            {
                scenes.Forget(lot);
                houses.LooksDifferent(lot);
            }
            Terminal.Say("AUTH", $"account #{account} was deleted, and everything that was theirs", Shade.Loud);
            return null;
        }
    }
}
