using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// What a crew can do to the jail, and what somebody on their way out can: the charge on the back wall, the fence, the lever, the breaker,
/// the gates that take picks, the button by the loading dock, and the rope over the wall. (docs/plan-jailbreak.md, steps 2 and 4)
/// </summary>
public sealed partial class Evidence
{
    readonly DateTime[] _shuts = new DateTime[10]; // by which bit of Gates it is
    DateTime _ropeGone, _powerBack, _breakerAgain, _leverAgain, _cellsShut, _blastAt;
    long _planted; // whoever lit the fuse, until it's gone off

    /// <summary>Takes the sheets somebody's tied together off them. Filled in by Lockup.</summary>
    public Func<long, bool> TakeRope = _ => false;

    /// <summary>Lets everybody out of their cell, as the friend of whoever pulled the lever. Filled in by Lockup.</summary>
    public Func<long, int> EverybodyOut = _ => 0;

    /// <summary>Something they can hear all over the building, and whoever did it. Filled in by Walls.</summary>
    public Action<long> Loud = _ => { };

    /// <summary>The power's out.</summary>
    public bool IsDark
    {
        get { lock (_gate) return DateTime.UtcNow < _powerBack; }
    }

    /// <summary>Somebody's pulled the lever, and none of the cells are shut.</summary>
    public bool AllOpen
    {
        get { lock (_gate) return DateTime.UtcNow < _cellsShut; }
    }

    public bool HasRope
    {
        get { lock (_gate) return DateTime.UtcNow < _ropeGone; }
    }

    /// <summary>There's a fuse burning, or it's gone off and nobody's been told.</summary>
    public bool IsLit
    {
        get { lock (_gate) return _planted != 0; }
    }

    /// <summary>True once, as soon as the charge has gone off.</summary>
    public bool JustBlew()
    {
        lock (_gate)
        {
            if (_planted == 0 || DateTime.UtcNow < _blastAt) return false;
            _planted = 0;
        }
        Terminal.Say("HEIST", "the back wall of the jail blew up", Shade.Loud);
        return true;
    }

    /// <summary>The ones that stay open for a while. Called with the gate held.</summary>
    int Opened(DateTime now)
    {
        int open = 0;
        for (int bit = 0; bit < _shuts.Length; bit++) if (now < _shuts[bit]) open |= 1 << bit;
        return now < _blastAt ? open & ~Jail.WeakWall : open;
    }

    void Unlock(int which, DateTime until)
    {
        lock (_gate)
            for (int bit = 0; bit < _shuts.Length; bit++) if ((which & 1 << bit) != 0) _shuts[bit] = until;
    }

    /// <summary>One of those, for somebody standing at it, or null if that isn't one.</summary>
    IResult? Work(Account who, Vector2 feet, string? what)
    {
        var now = DateTime.UtcNow;
        if (what == "rope")
        {
            if (Vector2.Distance(feet, Breakout.RopeAt) > Breakout.RopeReach + 0.7f) return Results.BadRequest("You're too far away.");
            if (HasRope) return Results.NoContent();
            if (!TakeRope(who.Id)) return Results.BadRequest("You need a rope.");
            lock (_gate) _ropeGone = now.AddSeconds(Breakout.RopeStays);
            Terminal.Say("HEIST", $"{Terminal.Name(who)} hung a rope on the wall at the jail", Shade.Loud);
            return Results.NoContent();
        }
        int which = Array.FindIndex(Breakout.Works, w => w.what == what);
        if (which < 0) return null;
        if (Breakout.WorkAt(feet, Breakout.Reach + 0.7f) != which) return Results.BadRequest("You're too far away.");
        var work = Breakout.Works[which];
        if (work.gate != 0 && (Gates & work.gate) != 0) return Results.NoContent(); // it's open already
        lock (_gate)
        {
            if (what == Breakout.Charge && now < _blastAt) return Results.BadRequest("There's one on it already. Run.");
            if (what == Breakout.Lever && now < _leverAgain) return Results.BadRequest("It's locked. They won't fall for that again so soon.");
            if (what == Breakout.Breaker && now < _breakerAgain) return Results.BadRequest("They've taped it over.");
        }
        if (work.tool != null && !_money.UseTool(who.Id, work.tool)) return Results.BadRequest($"You need {Toolbelt.Find(work.tool).One}.");
        switch (what)
        {
            case Breakout.Charge:
                Unlock(work.gate, now.AddSeconds(Breakout.Fuse + Breakout.StaysOpen));
                lock (_gate) (_blastAt, _planted) = (now.AddSeconds(Breakout.Fuse), who.Id);
                Terminal.Say("HEIST", $"{Terminal.Name(who)} lit a fuse behind the jail", Shade.Loud);
                break;
            case Breakout.Lever:
                lock (_gate) (_leverAgain, _cellsShut) = (now.AddSeconds(Breakout.LeverAgain), now.AddSeconds(Breakout.CellsStayOpen));
                int freed = EverybodyOut(who.Id);
                Loud(who.Id);
                Terminal.Say("HEIST", $"{Terminal.Name(who)} opened every cell at the jail, with {freed} in them", Shade.Loud);
                break;
            case Breakout.Breaker:
                lock (_gate) (_powerBack, _breakerAgain) = (now.AddSeconds(Breakout.DarkFor), now.AddSeconds(Breakout.BreakerAgain));
                Terminal.Say("HEIST", $"{Terminal.Name(who)} cut the power at the jail", Shade.Loud);
                break;
            default:
                Unlock(work.gate, now + (what == Breakout.Snip ? TimeSpan.FromSeconds(Breakout.StaysOpen) : DoorStaysOpen));
                if (what == Breakout.DockButton) Loud(who.Id);
                Terminal.Say("HEIST", $"{Terminal.Name(who)} got through at the jail: {Jail.Building.Doors.First(d => Vector2.Distance(Jail.Building.Middle + d.At, work.at) < 4).Name}", Shade.Loud);
                break;
        }
        return Results.NoContent();
    }

    /// <summary>What somebody near it is told about all that. The times are in seconds, or 0.</summary>
    (bool rope, bool all, bool lever, float dark, float fuse) Goings()
    {
        var now = DateTime.UtcNow;
        float Left(DateTime until) => MathF.Round((float)Math.Max(0, (until - now).TotalSeconds), 1);
        lock (_gate) return (now < _ropeGone, now < _cellsShut, now >= _leverAgain, Left(_powerBack), Left(_blastAt));
    }
}
