using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Leaving a job by driving away from it. The job goes on until the van's off the lot, and everybody out there sees it go. Off unless the settings say
/// driveAway, until the game can do it. (docs/plan-seamless.md, step 4)
/// </summary>
public sealed partial class Robberies
{
    readonly bool _drivesAway;

    /// <summary>Filled in by Program, from Crews: a seat in the crew's van, or the nearest to it that's free, or 0. And giving it up.</summary>
    public Func<long, int, int> TakeSeat = (_, _) => 0;
    public Action<long> LeaveSeat = _ => { };

    static Robber RobberOf(Job job) => job.Referee.Job.Robbers[job.Referee.Robber];

    /// <summary>
    /// Where the van somebody's got on a job is, on the map, and whether they're at the wheel. Null if they've no van there, or it's not one that goes
    /// anywhere. Read without waiting for whoever's in there.
    /// </summary>
    (Vector2 at, float yaw, int seat)? JobVanOf(long account)
    {
        if (!_drivesAway || _jobs.Values.FirstOrDefault(j => j.Robber == account && !j.Ended && !j.Customer && !j.Referee.Job.Proving) is not { } job) return null;
        var robber = RobberOf(job);
        if (robber.OnFoot || !robber.DrivesAway) return null;
        var van = job.Referee.Job.VanOf(robber);
        return (Road.OutOfLot(job.Lot, van.At.X, van.At.Z), (van.Yaw + Road.Lot(job.Lot).yaw) % 360, robber.Seat);
    }

    /// <summary>
    /// The van's been driven off and parked outside again, so it's where it really is for whoever's still in there, and for whoever drove it once
    /// they go back in. If they walked back from wherever they left it, it comes to where it always starts, the same as on the street. (ParkAtJob)
    /// Called with the gate held, and before a new job of theirs counts as one.
    /// </summary>
    void MindVan(Job job, bool goingIn = false)
    {
        if (!_drivesAway || job.IsOurs || job.Customer || job.Crew == null) return;
        long leads = LeaderOf(job.Robber) ?? job.Robber;
        if (_jobs.Values.Any(j => j.Robber == leads && !j.Ended)) return; // then the job says where it is
        bool heard = job.Crew.VanLeft is not { } left || _walkers.QuietFor(leads) < DateTime.UtcNow - left;
        if (heard && !_walkers.IsAtTheWheel(leads) && _walkers.VanOf(leads) is { } van && Road.At(van.x, van.z) is var map && Parking.IsOutside(job.Lot, map))
        {
            var at = Road.InLot(job.Lot, map.X, map.Y);
            job.Referee.Job.BringVanBack(RobberOf(job), new Vector3(at.X, 0, at.Y), (van.yaw - Road.Lot(job.Lot).yaw + 720) % 360);
        }
        else if (goingIn && leads == job.Robber) job.Referee.Job.BringVanBack(RobberOf(job), job.Referee.Job.House.Van, 270);
    }

    /// <summary>Before their report's gone through: who has the crew's van, and which of its seats are taken by somebody who isn't on the job.</summary>
    void MindSeats(Job job)
    {
        if (!_drivesAway) return;
        MindVan(job);
        var robber = RobberOf(job);
        robber.RidesAlong = LeaderOf(job.Robber) is { } leads && leads != job.Robber;
        job.Referee.FindSeat = seat => !robber.RidesAlong || robber.Seat >= 0 ? 0 : TakeSeat(job.Robber, seat);
    }

    /// <summary>And after: whoever isn't in it any more has given theirs up.</summary>
    void TakeSeats(Job job)
    {
        var robber = RobberOf(job);
        if (robber.DrivesAway && robber.RidesAlong && robber.Seat < 0) LeaveSeat(job.Robber);
    }

    /// <summary>Whoever got away in it is still in it. Anybody else isn't.</summary>
    void KeepSeat(Job job)
    {
        var robber = RobberOf(job);
        if (robber.DrivesAway && robber.RidesAlong && robber.Outcome != Outcome.Escaped) LeaveSeat(job.Robber);
    }

    /// <summary>It's over for them, and for everybody who was in the van if they drove it off. The driver's is last, since the police go after all of them. Called with the gate held.</summary>
    void EndAll(Job job)
    {
        job.Referee.Use();
        if (job.Crew != null && RobberOf(job) is { DrivesAway: true, Seat: 0, Outcome: Outcome.Escaped }) job.Crew.VanLeft = DateTime.UtcNow;
        foreach (var with in _jobs.Values.Where(j => j != job && !j.Ended && j.Gate == job.Gate).ToList())
        {
            job.Referee.Use();
            if (!job.Referee.Job.LeftWithMe(with.Referee.Robber)) continue;
            with.LastWord = with.Referee.DrivenOff();
            End(with);
        }
        End(job);
    }
}
