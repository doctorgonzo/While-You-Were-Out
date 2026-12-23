using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// What an operator can do from the panel in the game, to try things out: move the town's clock, call or bring the police, put people
/// and dogs on the street, and fill their belt. Nobody else is even told it's here.
/// </summary>
public sealed class Testing(Accounts accounts, Money money, Robberies robberies, Walkers walkers, Walls walls, Pursuits pursuits, Lockup lockup)
{
    const int Handout = 10_000, BadRecord = 5;
    const float CopAt = 6, HostileAt = 12, PersonAt = 3;

    /// <summary>What's wanted, which kind, how much of it, and whether it's on: hostile, for a cop, and walking, for anybody else.</summary>
    public sealed record Order(string? What, string? Kind = null, float N = 0, bool On = false);

    public void Map(WebApplication app) => app.MapPost("/operator/test", Do);

    IResult Do(HttpRequest request, Order given)
    {
        if (accounts.WhoIs(request) is not { Operator: true } who) return Results.NotFound();
        string said = given.What switch
        {
            "look" => "",
            "hour" => SetHour(given.N),
            "real" => SetHour(null),
            "911" => robberies.CallCopsOn(who.Id, walkers.FeetOnStreet(who.Id)),
            "cop" => Cop(who.Id, given),
            Extra.Person => Put(who.Id, new Extra { What = Extra.Person, Skin = Outfits.Home.Contains(given.Kind) ? given.Kind! : Outfits.Home[0], Walks = given.On }),
            Extra.Dog => Put(who.Id, new Extra { What = Extra.Dog, Skin = Dogs.IsCoat(given.Kind ?? "") ? given.Kind! : Dogs.Coats[0].id, Walks = given.On }),
            "home" => robberies.ComeHome(who.Id),
            "nexthome" => Next(who.Id, home: given.On),
            "nextdog" => Next(who.Id, dog: given.On),
            "tool" => Tool(who.Id, given.Kind, given.N < 0 ? -1 : 1),
            "money" => "Vault and bank: " + money.GiveToBank(who.Id, Handout),
            "record" => SetRecord(who.Id, given.On ? BadRecord : 0),
            "station" => lockup.Try(who.Id, given.On),
            "clear" => Clear(who.Id),
            _ => "There's nothing like that.",
        };
        if (given.What != "look") Terminal.Say("ADMIN", $"{Terminal.Name(who)} tried \"{given.What}\"{(said == "" ? "" : ": " + said)}", Shade.Loud);
        var (home, dog) = robberies.NextJob.GetValueOrDefault(who.Id);
        return Results.Ok(new { said, shift = Town.ShiftMs, belt = robberies.BeltOn(who.Id) ?? money.BeltOf(who.Id), job = robberies.BeltOn(who.Id) != null, extras = walls.ExtrasOut, home, dog });
    }

    static string SetHour(float? hour)
    {
        if (hour is { } h && !float.IsFinite(h)) return "That's no time.";
        Town.SetHour(hour);
        return $"It's {TownClock.Show(Town.Hour)} for everybody";
    }

    string Cop(long who, Order given)
    {
        bool hostile = given.On, onJob = robberies.Inside(who) != null;
        var spot = walkers.SpotOf(who);
        if (hostile && !onJob)
        {
            if (spot is { how: Walkers.Driving }) return pursuits.Chase(who) ? "They're after your van" : "They're after you already.";
            if (spot is not { how: Walkers.OnFoot }) return "They can't come after you in there. Go outside, or on a job.";
        }
        bool female = Random.Shared.Next(2) == 0;
        var cop = new Extra
        {
            What = Extra.Cop, Kind = given.Kind == "car" ? PatrolKind.Car : PatrolKind.OnFoot, HasDog = given.Kind == "dog", Skin = $"{(female ? "female" : "male")}_police_officer_{Random.Shared.Next(1, 4)}",
        };
        if (walls.Put(who, cop, hostile ? HostileAt : CopAt) is not { } here) return Full;
        if (!hostile) return onJob ? "There's one out front" : "There's one in front of you";
        if (!onJob) walls.SendAfter(here, who);
        else if (!robberies.SendAfter(who, here.AsOfficer)) return "One's after you already, so this one's only out front.";
        return "One's after you";
    }

    const string Full = "There's no room for any more. Clear the street first.";

    string Put(long who, Extra extra) => walls.Put(who, extra, PersonAt) is { } ? "Out on the street" : Full;

    string Next(long who, bool? home = null, bool? dog = null)
    {
        robberies.NextJob.AddOrUpdate(who, _ => (home == true, dog == true), (_, was) => (home ?? was.home, dog ?? was.dog));
        return "Only in a house nobody owns";
    }

    string Tool(long who, string? id, int by)
    {
        if (id == null || Toolbelt.Find(id) is not { } tool) return "There's no tool like that.";
        if (robberies.BeltOn(who) != null) return by < 0 ? "Not in the middle of a job." : robberies.AddTool(who, tool) ? "" : "There's no room for that.";
        if (money.IsOnJob(who)) return "Not while you're testing your house.";
        return money.AddTool(who, tool, by) ? "" : by < 0 ? "" : "There's no room for that.";
    }

    string SetRecord(long who, int busts)
    {
        money.SetRecord(who, busts);
        walls.ForgetRecord(who);
        return busts == 0 ? "Your record's clean" : $"{busts} busts on your record";
    }

    string Clear(long who)
    {
        walls.SendAway(who);
        pursuits.CallOff(who);
        return "The street's clear";
    }
}
