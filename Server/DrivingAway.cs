using System.Collections.Concurrent;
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

    /// <summary>The same: they've taken the wheel, so they lead now, and the van's theirs.</summary>
    public Action<long> TakeWheel = _ => { };

    /// <summary>How long a driver's game can say nothing before the van's taken to have stopped.</summary>
    static readonly TimeSpan DriverQuiet = TimeSpan.FromSeconds(3);

    /// <summary>How long a leader's game can say nothing before anybody in the crew can drive the van away from a job, the same as if they'd been arrested.</summary>
    static readonly TimeSpan LeaderQuiet = TimeSpan.FromSeconds(60);

    /// <summary>Whether they've quit, on the job or outside it. One word from their game, and the van's theirs again, unless somebody's already taken the wheel.</summary>
    bool HasQuit(long leads) => _walkers.QuietFor(leads) > LeaderQuiet && !_jobs.Values.Any(j => j.Robber == leads && !j.Ended && DateTime.UtcNow - j.Heard <= LeaderQuiet);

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
    /// When somebody last drove off a job. Until their game's said something since, the street still has the van where it stood before that.
    /// </summary>
    readonly ConcurrentDictionary<long, DateTime> _droveOffAt = new();

    /// <summary>
    /// Where whoever has the van has parked it, as the lot sees it, or null if it's not outside, somebody's in the middle of driving it, or it's
    /// stopped somewhere that it couldn't be driven away from.
    /// </summary>
    JobVan? ParkedAt(long leads, int lot)
    {
        if (_droveOffAt.TryGetValue(leads, out var left) && _walkers.QuietFor(leads) >= DateTime.UtcNow - left) return null;
        if (_walkers.IsAtTheWheel(leads) || _walkers.VanOf(leads) is not { } van) return null;
        var map = Road.At(van.x, van.z);
        var at = Road.InLot(lot, map.X, map.Y);
        return BreakIn.CanStay(new Vector3(at.X, 0, at.Y), (van.yaw - Road.Lot(lot).yaw + 720) % 360);
    }

    /// <summary>
    /// The job's van is the one on the street, and it stays right where they parked it, whether that was to rob this place or the one next door.
    /// It's also how it comes back after being driven off, for whoever's still in there. If it isn't outside when its driver goes in, it comes to
    /// where it always starts, or beside it, the same as on the street. (ParkAtJob) Called with the gate held, and before a new job of theirs counts as one, or as
    /// somebody who was only shopping starts robbing the place.
    /// </summary>
    void MindVan(Job job, bool goingIn = false)
    {
        if (!_drivesAway || job.IsOurs || job.Customer || job.Referee.Job.Proving || RobberOf(job).OnFoot) return;
        long leads = LeaderOf(job.Robber) ?? job.Robber;
        if (_jobs.Values.Any(j => j.Robber == leads && !j.Ended && !(goingIn && j == job))) return; // then the job says where it is
        var inside = job.Referee.Job;
        if (ParkedAt(leads, job.Lot) is { } parked) inside.BringVan(RobberOf(job), JobVan.IsUsual(parked, inside.House.Van) ? new JobVan(inside.House.Van, 270, 0) : parked);
        else if (goingIn && leads == job.Robber)
        {
            // Beside whatever's in the usual spot, if there's anything there.
            var (map, yaw) = _walkers.SpotAtJob(leads, job.Lot);
            var at = Road.InLot(job.Lot, map.X, map.Y);
            var usual = new JobVan(inside.House.Van, 270, 0);
            var beside = BreakIn.CanStay(new Vector3(at.X, 0, at.Y), (yaw - Road.Lot(job.Lot).yaw + 720) % 360);
            if (beside is { } free && !JobVan.IsUsual(free, usual.At)) inside.BringVan(RobberOf(job), free);
            else if (inside.IsVanGone(RobberOf(job))) inside.BringVan(RobberOf(job), usual);
        }
    }

    /// <summary>What their game's told as the job starts: where the van is, in the house's own space, or null if it's where every house has it.</summary>
    object? VanAt(Job job)
    {
        if (!_drivesAway || job.Customer || job.Referee.Job.Proving) return null;
        var van = job.Referee.Job.VanOf(RobberOf(job));
        return JobVan.IsUsual(van, job.Referee.Job.House.Van) ? null : new { x = van.At.X, z = van.At.Z, yaw = van.Yaw };
    }

    /// <summary>Before their report's gone through: who has the crew's van, and which of its seats are taken by somebody who isn't on the job.</summary>
    void MindSeats(Job job)
    {
        if (!_drivesAway) return;
        MindVan(job);
        var robber = RobberOf(job);
        var inside = job.Referee.Job;
        Job? driver = _jobs.Values.FirstOrDefault(j => j != job && !j.Ended && j.Gate == job.Gate && robber.Crew != 0 && RobberOf(j) is { Seat: 0 } at && at.Crew == robber.Crew);
        if (driver != null && DateTime.UtcNow - driver.Heard > DriverQuiet) inside.StopVan(robber);
        long leads = LeaderOf(job.Robber) ?? job.Robber;
        bool quit = leads != job.Robber && HasQuit(leads);
        if (quit && driver?.Robber == leads)
        {
            // They quit in the driver's seat, and that's no good to anybody.
            driver.Referee.Use();
            if (inside.TryGetOut()) driver = null;
            job.Referee.Use();
        }
        bool anybody = quit || job.Crew is { AnybodyDrives: true };
        robber.RidesAlong = anybody ? driver != null : leads != job.Robber;
        job.MayTakeWheel = anybody && leads != job.Robber;
        job.Referee.FindSeat = seat =>
        {
            int found = !robber.RidesAlong || robber.Seat >= 0 ? 0 : TakeSeat(job.Robber, seat);
            job.HasSeat |= found > 0;
            return found;
        };
    }

    /// <summary>And after: whoever isn't in it any more has given theirs up.</summary>
    void TakeSeats(Job job)
    {
        var robber = RobberOf(job);
        // Whoever's allowed to drive isn't riding along once there's nobody at the wheel, but they've still got the seat they were in.
        if (robber.DrivesAway && (robber.RidesAlong && robber.Seat < 0 || job.HasSeat && robber.Seat <= 0))
        {
            LeaveSeat(job.Robber);
            job.HasSeat = false;
        }
        if (robber.DrivesAway && robber.Seat == 0 && job.MayTakeWheel) TakeWheel(job.Robber);
        SeeWhoseVan(job);
    }

    /// <summary>
    /// Whether the van they're sitting in is really there. There's one outside every house for whoever's robbing it, but only the crew's own can
    /// take them anywhere.
    /// </summary>
    void SeeWhoseVan(Job job)
    {
        var robber = RobberOf(job);
        if (robber.Seat <= 0) job.InRealVan = false;
        else if (LeaderOf(job.Robber) is { } leads && leads != job.Robber && ParkedAt(leads, job.Lot) != null) job.InRealVan = true;
    }

    /// <summary>
    /// A leader who's done with the job and came back for them has driven off the lot with them in the van, so they're away too. The job doesn't
    /// see it go, because nobody who's on it is driving. Called with the gate held. True if that's them out of there.
    /// </summary>
    bool RodeOff(Job job)
    {
        if (!_drivesAway || job.Ended || !job.InRealVan || LeaderOf(job.Robber) is not { } leads || leads == job.Robber) return false;
        if (_jobs.Values.Any(j => j.Robber == leads && !j.Ended) || _walkers.VanOf(leads) is not { } van) return false;
        var map = Road.At(van.x, van.z);
        var at = Road.InLot(job.Lot, map.X, map.Y);
        if (!BreakIn.IsAway(new JobVan(new Vector3(at.X, 0, at.Y), (van.yaw - Road.Lot(job.Lot).yaw + 720) % 360, 0))) return false;
        job.Referee.Use();
        if (!job.Referee.Job.TryRideOff()) return false;
        job.LastWord = job.Referee.DrivenOff();
        End(job);
        return true;
    }

    /// <summary>They've got away or been arrested, and nobody who was looking at them should lose them over it. Whoever rode along is wherever the van is.</summary>
    void StillThere(Job job)
    {
        var robber = RobberOf(job);
        if (!robber.DrivesAway || job.Customer || robber.Outcome is not (Outcome.Escaped or Outcome.Busted)) return;
        if (robber.Seat > 0)
        {
            // Their game might have gone quiet in there, and never say that they're riding.
            if (robber.Outcome == Outcome.Escaped && job.Referee.Job.VanOf(robber) is var rides)
                _walkers.PutInCar(job.Robber, Road.OutOfLot(job.Lot, rides.At.X, rides.At.Z), (rides.Yaw + Road.Lot(job.Lot).yaw) % 360);
            return;
        }
        bool drives = robber is { Outcome: Outcome.Escaped, Seat: 0 };
        var (at, yaw) = drives && job.Referee.Job.VanOf(robber) is var van ? (van.At, van.Yaw) : (job.Referee.Job.States[robber.Id].Position, job.Referee.Job.States[robber.Id].Yaw);
        _walkers.LeftJob(job.Robber, drives ? Walkers.Driving : Walkers.OnFoot, Road.OutOfLot(job.Lot, at.X, at.Z), at.Y, (yaw + Road.Lot(job.Lot).yaw) % 360, robber.Outcome == Outcome.Busted);
    }

    /// <summary>Whoever got away in it is still in it. Anybody else isn't.</summary>
    void KeepSeat(Job job, bool sat)
    {
        var robber = RobberOf(job);
        if (robber.DrivesAway && (robber.RidesAlong && robber.Outcome != Outcome.Escaped || job.HasSeat && !(sat && robber.Outcome == Outcome.Escaped))) LeaveSeat(job.Robber);
        job.HasSeat = false;
    }

    /// <summary>It's over for them, and for everybody who was in the van if they drove it off. The driver's is last, since the police go after all of them. Called with the gate held.</summary>
    void EndAll(Job job)
    {
        job.Referee.Use();
        if (RobberOf(job) is { DrivesAway: true, Seat: 0, Outcome: Outcome.Escaped }) _droveOffAt[job.Robber] = DateTime.UtcNow;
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
