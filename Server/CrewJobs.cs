using System.Collections.Concurrent;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>One crew's part in a break-in. Somebody else can be robbing the same house at the same time. Its house's gate is held to change it.</summary>
sealed class CrewJob
{
    /// <summary>How long somebody who died waits before they're back at the van, and how long an empty house waits for any of them.</summary>
    public const int BackAfter = 20;
    static readonly TimeSpan WaitsFor = TimeSpan.FromMinutes(5);

    public required int Number;

    /// <summary>Whoever was in the crew when it started, who split what it gets.</summary>
    public required List<long> Shares;

    /// <summary>The one tape they're all on.</summary>
    public Footage Film = new();
    public int Cased; // seconds of police time from the crew's photos
    public readonly ConcurrentDictionary<long, DateTime> Died = [];
    public readonly ConcurrentDictionary<long, bool> Arrested = [];

    /// <summary>The leader ended it, or the last one in there got away with nobody left to come back.</summary>
    public bool Over;

    /// <summary>The leader's been arrested on it, so from then on anybody in the crew can drive the van. (The user's rule)</summary>
    public bool AnybodyDrives;

    /// <summary>Since when there's been none of them in there, if there isn't.</summary>
    public DateTime? EmptySince;

    /// <summary>Still going, even if they're all dead and it's waiting for one of them to walk back in.</summary>
    public bool IsOpen => !Over && !(EmptySince is { } since && DateTime.UtcNow - since > WaitsFor);
    public bool Waits => EmptySince != null && IsOpen;

    public int SecondsLeft(long account) => Died.TryGetValue(account, out var at) ? Math.Max(0, (int)Math.Ceiling(BackAfter - (DateTime.UtcNow - at).TotalSeconds)) : 0;
}

/// <summary>
/// A crew's job goes on until its leader ends it, or everybody's got away and nobody who died can still go back. Dying only costs you what it always does, and then
/// you're back at the van and can walk back in. Getting arrested puts you out of it. (docs/plan-crews.md, crew rules)
/// </summary>
public sealed partial class Robberies
{
    /// <summary>This account's crew's job in the same house as this one, if it's still going.</summary>
    CrewJob? CrewsIn(Job lead, long account) => CrewNumber(account) is int n and not 0 && lead.Together.Crews.TryGetValue(n, out var crew) && crew.IsOpen ? crew : null;

    /// <summary>Every house a crew's job is going on in, and one break-in from each.</summary>
    IEnumerable<(Job job, CrewJob crew)> JobsOf(int number) => _jobs.Values.Where(j => !j.Ended).Concat(_live.Values.Select(l => l.job)).DistinctBy(j => j.Gate)
        .Select(j => (j, crew: j.Together.Crews.GetValueOrDefault(number)!)).Where(j => j.crew is { IsOpen: true });

    public bool HasJob(int number) => number != 0 && JobsOf(number).Any();

    /// <summary>Whether they died in there and can go back, on their crew's job or for their tools, so their game shouldn't be told it's closed to them.</summary>
    bool CanGoBack(long account, int lot) => HasTripBack(account, lot) || CrewNumber(account) is int n and not 0 && JobsOf(n).Any(j => j.job.Lot == lot && !j.crew.Arrested.ContainsKey(account));

    /// <summary>They're looking at the dark until they're back at the van, so they aren't gone.</summary>
    bool IsWaitingToGoBack(long account) => CrewNumber(account) is int n and not 0 && JobsOf(n).Any(j => j.crew.SecondsLeft(account) > 0);

    /// <summary>Why they can't go in after whoever's in there, or null.</summary>
    string? KeptOut(long account, Job lead)
    {
        if (lead.Together.Crews.Values.Any(c => c.IsOpen && c.Arrested.ContainsKey(account))) return "You got arrested. You're out of this one.";
        if (CrewsIn(lead, account) is not { } crew) return ShutTo(account, lead.Lot);
        return crew.SecondsLeft(account) is > 1 and var left ? $"Give it {left} more seconds." : null;
    }

    /// <summary>They died in there, and what they dropped is still on the floor. They get one trip back for it, however it goes.</summary>
    bool HasTripBack(long account, int lot) => _money.TripBack(account, lot) is { } dropped
        && ToolPile.Read(_scenes.ToolsAt(lot)).Any(p => p.Only == account || p.Only == 0 && p.Tools.Keys.Any(dropped.ContainsKey));

    string? ShutTo(long account, int lot)
    {
        if (HasTripBack(account, lot)) return null;
        if (_money.ClosedTo(account).Find(c => c.Lot == lot) is not { } shut) return null;
        string until = shut.Left == 0 ? "until tomorrow" : $"{(shut.Left + 59) / 60} min";
        return shut.Died ? $"You died in there. They'll be watching for you{(shut.Left == 0 ? "" : " for another")} {until}." : $"You cleaned this place out. Give them {until}.";
    }

    /// <summary>Arrested on the road, which puts them out of whatever job their crew's still on, the same as in the house. Nobody waits for them to come back.</summary>
    public void ArrestedOnRoad(long account)
    {
        if (CrewNumber(account) is not (int n and not 0)) return;
        foreach (var (_, crew) in JobsOf(n).Where(j => j.crew.Shares.Contains(account)).ToList()) crew.Arrested[account] = true;
    }

    /// <summary>
    /// One of a crew is out of the house, and this is what that means for the job. Called before they're taken out of it. Returns whether
    /// they died and can come back.
    /// </summary>
    bool OutOfCrewJob(Job job, bool theirDoing)
    {
        if (job.Crew is not { } crew) return false;
        var result = job.Referee.Job;
        // Nobody can follow them in while they've got a disguise on, so there's no crew in there to come back to.
        bool back = !crew.Over && theirDoing && result.Outcome == Outcome.Died && !result.Undercover;
        if (back)
        {
            result.DropForCrew();
            crew.Died[job.Robber] = DateTime.UtcNow;
            job.Reply += $"van {CrewJob.BackAfter}\n";
        }
        if (result.Outcome == Outcome.Busted) crew.Arrested[job.Robber] = result.Me.VanKept = true; // what they'd loaded is the crew's
        if (result.Outcome == Outcome.Busted && LeaderOf(job.Robber) == job.Robber) crew.AnybodyDrives = true;
        if (result.Outcome == Outcome.Escaped) crew.Died.TryRemove(job.Robber, out _); // they went back, and that's them done
        if (_jobs.Values.Any(j => j != job && !j.Ended && j.Crew == crew)) return back;
        // None of them are in there now. If they've all got away, that's the job done. If not, it waits for whoever can go back.
        bool waiting = crew.Died.Keys.Any(m => !crew.Arrested.ContainsKey(m) && CrewNumber(m) == crew.Number);
        bool somebody = back || crew.Died.Keys.Any(m => !crew.Arrested.ContainsKey(m)) || CrewOf(job.Robber).Any(m => !crew.Arrested.ContainsKey(m));
        if (result.Outcome == Outcome.Escaped && !waiting || !somebody || !back && crew.Died.Count == 0 && result.Outcome != Outcome.Busted) crew.Over = true;
        else crew.EmptySince = DateTime.UtcNow;
        return back;
    }

    /// <summary>
    /// The leader ends the job from the crew screen. What's in the van is the crew's, and what's in anybody's hands goes back in the house.
    /// Not while the police are there, or it'd be a way out of being caught.
    /// </summary>
    IResult EndCrewJob(HttpRequest request)
    {
        if (_accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        int number = CrewNumber(who.Id);
        if (number == 0 || LeaderOf(who.Id) != who.Id) return Results.BadRequest("Only the leader can end the job.");
        bool police = false, ended = false;
        foreach (var (lead, crew) in JobsOf(number).ToList())
        {
            StillGoingOn(lead.Lot); // an empty one is brought up to now first
            lock (lead.Gate)
            {
                if (!crew.IsOpen) continue;
                var house = lead.Referee.Job;
                if (house.CopsAbout)
                {
                    police = true;
                    continue;
                }
                (crew.Over, ended) = (true, true);
                Terminal.Say("CREW", $"lot {lead.Lot}  {Terminal.Name(who)} ended the crew's job", Shade.Loud);
                foreach (var job in _jobs.Values.Where(j => !j.Ended && j.Crew == crew).ToList())
                {
                    job.LastWord = job.Referee.CallItOff();
                    End(job);
                }
            }
        }
        return police && !ended ? Results.BadRequest("Not while the police are there.") : ended ? Results.NoContent() : Results.BadRequest("There's no job going.");
    }
}
