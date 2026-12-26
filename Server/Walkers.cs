using System.Collections.Concurrent;
using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>
/// Who's out on the street, and where they've left their vans. Each game says where its player is several times
/// a second, and is told about everyone near them. Only operators are told who they are.
/// </summary>
public sealed partial class Walkers(Accounts accounts)
{
    public const string OnFoot = "foot", Driving = "van", Indoors = "in", AtHome = "home", Riding = "ride"; // riding is in the crew van, with somebody else driving. The others: indoors is robbing a house, when only the van can be seen. At home they can be seen through the windows
    static readonly TimeSpan GoneAfter = TimeSpan.FromSeconds(5);
    const int MostSeen = 40; // the nearest. A crowd would take more sending than it's worth
    const float FarthestSeen = 130, FarthestPhoto = 12; // meters, and the last is from the edge of their plot
    // Nobody on foot or in a drone goes faster than this, and no drone gets farther from its pilot. A little over, for lag.
    const float FastestOnFoot = 12, FastestVan = 25, DroneReach = 55, LagRoom = 4, PhotoRoom = 6;
    static readonly TimeSpan JumpedFor = TimeSpan.FromSeconds(10);

    /// <summary>
    /// X is how far along the street, and Z is how far to the left of the middle. Yaw is by the compass. Time is the sender's own clock.
    /// Games from before there were drones don't send the last few.
    /// </summary>
    public sealed record Spot(string? How, double Time, float X, float Y, float Z, float Yaw, float Pitch, int Flags, float VanX, float VanZ, float VanYaw,
        bool Drone = false, float DroneX = 0, float DroneY = 0, float DroneZ = 0, float DroneYaw = 0, int Moves = 0, int Can = 0, bool Phone = false, int Hit = 0, int HitId = 0, string? Dog = null, string? Near = null, int Radio = 0, string? Arms = null, bool Doors = false, bool UnitUp = false, int Yard = 0)
    {
        // Which way something's facing is a number of degrees. One that's merely finite can still be too big to do sums with: turning it
        // into a direction overflows, and then a cop chasing that van is nowhere, which nobody near them could be told.
        const float AnyTurn = 1e6f;

        /// <summary>The station their van's radio is on, and one more, or 0 if it's off. It stays on when they get out.</summary>
        public int RadioFor => How is Driving or OnFoot or Indoors && Radio > 0 && Radio <= Appliance.Stations ? Radio : 0;

        public bool IsSensible => How is OnFoot or Driving or Indoors or AtHome or Riding && double.IsFinite(Time) && Math.Abs(X) < 1e6f && Math.Abs(Y) < 100 && Math.Abs(Z) < 100 &&
            Math.Abs(Yaw) < AnyTurn && Math.Abs(Pitch) < AnyTurn && Math.Abs(VanX) < 1e6f && Math.Abs(VanZ) < 100 && Math.Abs(VanYaw) < AnyTurn &&
            // The drone's numbers go out to everybody near them whether it's up or not, so they're looked at whether it's up or not.
            Math.Abs(DroneX) < 1e6f && Math.Abs(DroneZ) < 100 && Math.Abs(DroneY) < 40 && Math.Abs(DroneYaw) < AnyTurn && (!Drone || Vector2.Distance(DroneAt, At) < DroneReach);

        // On the map. The road bends, so this is the only way to say how far apart two things are.
        public Vector2 At => Road.At(X, Z);
        public Vector2 VanAt => Road.At(VanX, VanZ);
        public Vector2 DroneAt => Road.At(DroneX, DroneZ);

        /// <summary>They've left the back of their van open.</summary>
        public bool DoorsFor => Doors && How is OnFoot or AtHome;

        /// <summary>What they're carrying in from their van, for everybody to see, or null.</summary>
        public string? ArmsFor => Arms != null && How is OnFoot or AtHome && Catalog.Find(Arms) is { IsLoot: true } ? Arms : null;

        /// <summary>The piece their can of paint's set to, and one more, or 0 if their game hasn't said. (0.8.11)</summary>
        public int CanFor => Can > 0 && Can <= Graffiti.Pieces.Length ? Can : 0;
    }

    sealed class Person
    {
        public readonly int Key = Random.Shared.Next(1, int.MaxValue); // tells two people apart without saying who they are
        public required string Name;
        public Spot? At;
        public DateTime Heard, NextLine;
        public string? Paint; // what's on their van, if it was somebody else's a moment ago and anybody could still see it change
        public string VanLook => Paint ?? WhileYouWereOut.Rules.Outfits.Van(Outfits.Van);
        public Quitting? Quit; // their game's gone quiet, and somebody's looking
        public DateTime Excused; // the last time a job had them, or they were at home, with their game quiet
        public bool Out;
        public float Pace; // meters a second on foot, for anybody taking a photo of them
        public int Worn; // what they've got on their belt
        public bool HasDrone;
        public int? Shop; // the lot of the one they're walking around in
        public int Lives; // the lot their house is on, and one more, so 0 is none
        public (string Home, string Job, string Van) Outfits;
        public string Voice = "";
        public DateTime NextLook, WetUntil;
        public string Said = ""; // off the wheel
        public DateTime SaidAt;
        public int SaidIs;
        public bool Drove; // it's been moved since, by them
        public (DateTime when, Spot spot)? Left; // how they got away from a job, until their game says where they've gone since
        public Vector2? Cuffed; // where the police car comes for them, if it's a job they were arrested on
        public int? JobAt; // the lot their van's been parked outside, for as long as they're robbing it
        public DateTime LockedAt; // when they were last in a cell. Being let go puts them by the door
        public int Dumped; // how many trash cans they've had emptied on them
        public DateTime DumpedAt;
        public DateTime JumpedAt; // when they last turned up somewhere they couldn't have got to
        public DateTime Believed; // when they were last somewhere they could have
    }

    readonly ConcurrentDictionary<long, Person> _people = new();

    /// <summary>Somebody in a cell: where they were put, how long they've got, what it costs to leave now, and what it costs if they wait.</summary>
    public sealed record Locked(int Cell, Vector2 At, int Spot, int Seconds, int Fine, int Less, bool First, int N)
    {
        /// <summary>They've picked the lock, and the police haven't got them back yet. Held is false once they're really out of the cell.</summary>
        public bool Open, Held = true;

        /// <summary>How much of the lock's picked, up to 1, and how many more times they can be caught at it.</summary>
        public float Picked;
        public int Tries;

        /// <summary>The friend who opened it, if one did.</summary>
        public string? By;

        /// <summary>How much of the hole behind the poster's dug, up to 1, whether they're in it right now, and whether that's the way they went.</summary>
        public float Dug;
        public bool InVent, Vent;

        /// <summary>How far under the floor they are, for the tunnel.</summary>
        public float Under;

        /// <summary>How far along they are with getting changed and with tying the sheets, up to 1, whether they've got the rope with them, and whether anybody's seen through the uniform.</summary>
        public float Changed, Tied;
        public bool Rope, Known;

        /// <summary>The car they're in the back of, on the way there. Null once they've arrived.</summary>
        public InCar? Ride;

        /// <summary>The car that's been sent for them, while they stand there in cuffs till it comes.</summary>
        public InCar? Sent;

        /// <summary>A cop's walking them in or out, and this is which way they're headed. Null otherwise.</summary>
        public float? Walk;
    }

    /// <summary>In the back of a police car: which one, how it's going, how many seconds are left, and how many there were.</summary>
    public sealed record InCar(int Id, float Yaw, float Speed, float Left, float Takes)
    {
        /// <summary>Seconds till it's there, or 0, and where they're waiting for it.</summary>
        public float Comes { get; init; }
        public float X { get; init; }
        public float Y { get; init; }
        public float Z { get; init; }
    }

    /// <summary>The police cars taking people to the jail, and going away again. On is while there's somebody in the back. Filled in by Lockup.</summary>
    public sealed record PoliceCar(int Id, long Who, Vector2 At, float Yaw, float Speed, bool On)
    {
        /// <summary>Where it set off from, and how many seconds ago, which is all a game needs to have it in the same place.</summary>
        public Vector2 From;
        public float So;

        /// <summary>How much of a second on its way goes by in a real one, how far to the right of it that is, and how far it's turned for that.</summary>
        public float Rate = 1, Side, Leans;

        /// <summary>The lot it was parked at, having come for them, and which way it was facing. -1 if there wasn't one, and it's only there for the ride.</summary>
        public int ParkedAt = -1;
        public float Facing;
        public bool IsSecond;

        /// <summary>It was right there already, after them on the road if it's got a number from that.</summary>
        public bool IsParked;
        public int Was;

        /// <summary>It had to be sent for, and drives up to them first.</summary>
        public bool Comes;
    }

    /// <summary>The lot somebody's being arrested on, or -1, and the police car there that'll take them. That one's spoken for once it's been asked for. Filled in by Robberies.</summary>
    public Func<long, int> ArrestedOn = _ => -1;
    public Func<long, (Vector2 at, float yaw, bool isSecond)?> TakePoliceCar = _ => null;

    /// <summary>The police car that chased them down, which leaves with them in it. Null if there's none right there. Filled in by Pursuits.</summary>
    public Func<long, (int id, Vector2 at, float yaw)?> TakeChaseCar = _ => null;

    public Func<List<PoliceCar>> Rides = () => [];

    /// <summary>Moves those along, around whatever's on wheels and whoever's on foot.</summary>
    public Action<IReadOnlyList<InTheRoad>, IReadOnlyList<Vector2>> DriveRides = (_, _) => { };

    /// <summary>Whether somebody's in cuffs with no car there for them yet, so nobody leaves them. It needs no locks.</summary>
    public Func<long, bool> IsKept = _ => false;

    /// <summary>The cops walking somebody in or out of the jail, near a spot. Filled in by Lockup.</summary>
    public Func<long, Vector2, bool, List<object>> WalksNear = (_, _, _) => [];

    /// <summary>The number of the one they're in the back of, or 0. Filled in by Lockup.</summary>
    public Func<long, int> TakenIn = _ => 0;

    /// <summary>Whether they're standing there in cuffs till a police car comes. Filled in by Lockup.</summary>
    public Func<long, bool> IsWaiting = _ => false;

    /// <summary>Somebody who's quit and is still in the back of a police car, for whoever's watching: which one, and where it is. Null once it's got there. Filled in by Lockup.</summary>
    public Func<long, (int id, Vector2 at, float yaw)?> SeenRiding = _ => null;

    /// <summary>Somebody whose game's gone quiet, and who can still be seen standing there.</summary>
    public Func<long, bool> IsLeftStanding = _ => false;

    /// <summary>In a laundry cart at the jail, or the back of the truck. Seen is a cop knowing it, which is as good as standing there.</summary>
    public sealed record Hiding(int Cart, Vector2 At, float Yaw, bool Truck, bool Seen);
    public Func<long, Hiding?> HidingIn = _ => null;

    /// <summary>What somebody's really wearing, given their own clothes: the jail has some of its own. Filled in by Lockup.</summary>
    public Func<long, string, string> Dressed = (_, own) => own;

    /// <summary>Their own clothes around the neighborhood. The job outfit's only for a job. (Issue 11)</summary>
    string ClothesOf(long id, Person person) => Dressed(id, Outfits.AtHome(person.Outfits.Home, HomeLot(id) ?? -1));

    // Filled in by Lockup. The first is asked once each time their game's heard from, and that's what runs their time down.
    public Func<long, Spot, Locked?> CellOf = (_, _) => null;
    public Func<long, bool> IsLockedUp = _ => false;

    /// <summary>Behind a shut gate at the jail, which their crew's told.</summary>
    public Func<long, bool> IsInCell = _ => false;

    /// <summary>How the station's back rooms are, for somebody near enough to see. Filled in by Evidence.</summary>
    public Func<long, Vector2, object?> StationFor = (_, _) => null;

    // Filled in by Robberies, which knows.
    public Func<long, bool> IsBusy = _ => false;

    /// <summary>In somewhere, and only as a customer, so it's no job. And in somewhere without a van outside.</summary>
    public Func<long, bool> IsShopping = _ => false, CameOnFoot = _ => false;
    public Func<long, (int Lot, float X, float Y, float Z, float Yaw, int Flags, string Outfit)?> Inside = _ => null;

    /// <summary>The van somebody has on a job, which goes where they drive it before the job's over, and the seat they're in, or -1. (DrivingAway)</summary>
    public Func<long, (Vector2 at, float yaw, int seat)?> JobVan = _ => null;

    /// <summary>Somebody robbing a place, as somebody in it: seen through its windows, where they really are, in their job clothes.</summary>
    (Spot at, string outfit)? InThere(long id, Spot last)
    {
        if (Inside(id) is not { } inside) return null;
        // In the van out in front, and maybe on the way.
        if (JobVan(id) is { seat: >= 0 } van)
        {
            var (vanAlong, vanLeft) = Road.From(van.at.X, van.at.Y);
            return (last with { How = van.seat == 0 ? Driving : Riding, X = vanAlong, Y = 0, Z = vanLeft, Yaw = van.yaw, Pitch = 0, Flags = 0, Drone = false }, inside.Outfit);
        }
        var map = Road.OutOfLot(inside.Lot, inside.X, inside.Z);
        var (along, left) = Road.From(map.X, map.Y);
        float yaw = (inside.Yaw + Road.Lot(inside.Lot).yaw) % 360;
        return (last with { How = AtHome, X = along, Y = inside.Y, Z = left, Yaw = yaw, Pitch = 0, Flags = inside.Flags, Drone = false }, inside.Outfit);
    }
    public Func<long, string> BeltOf = _ => "";
    public Func<long, bool> HasDrone = _ => false;
    public Func<long, int?> HomeLot = _ => null; // if they're in
    public Func<long, int?> OwnLot = _ => null; // whether they're in or not

    // Their storage unit, giving them one if they're due it, what's on the shelves as a number, and how tall each square's lot is. Filled in by Units.
    public Func<long, int?> OwnUnit = _ => null;
    public Action<long> Settle = _ => { };
    public Func<long, int> StockOf = _ => 0;
    public Func<int[]> Floors = () => [];
    public Func<long, bool, int?> GuestLot = (_, _) => null; // the crewmate's house they're in. True when they've just said they're inside
    public Func<long, string?, string?, object?> VisitFor = (_, _, _) => null;

    // Filled in by Crews: everybody else in their crew, and an invite waiting for them.
    public Func<long, IReadOnlyList<long>> MatesOf = _ => [];
    public Func<long, int> ColorOf = _ => 0;
    public Func<long, (string from, string? crew, int seconds, bool joining)?> InviteFor = _ => null;
    public Func<long, (string? yes, string? soon)> PromisesOf = _ => default;
    public Func<long, bool> IsLoner = _ => false;
    public Func<long, IReadOnlyList<(string name, int lot, bool mine)>> PingsFor = _ => [];
    public Func<long, int> PaidOf = _ => 0;
    public Func<long, string?> NameOf = _ => null;

    /// <summary>Filled in by Phones: what's ringing near these ears, and the call they're on.</summary>
    public Func<long, Vector2, object?> PhoneFor = (_, _) => null;
    public string VoiceOf(long account) => _people.TryGetValue(account, out var p) ? p.Voice : "";

    // The crew van. Seats and the leash are Crews' business too.
    public Func<long, long?> LeaderOf = _ => null;
    public Func<long, int> SeatOf = _ => 0, LeashOf = _ => 0;
    public Action<IReadOnlyList<long>> CallOff = _ => { }; // filled in by Robberies: ends the job these are on, and nobody gets anything

    static readonly TimeSpan DroppedAfter = TimeSpan.FromSeconds(10);

    // Vans the server's put somewhere: home, or to whoever leads now. Their game says the number back once it's moved it, and until then
    // what it says about its van is old news.
    readonly ConcurrentDictionary<long, (int n, float x, float z, float yaw, bool crews)> _moved = new();
    int _moves = (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1_700_000_000); // never one from before a restart

    readonly object _parking = new(); // held while a van's found a spot, and always before anybody's own lock

    /// <summary>Everybody else's van that isn't being driven, on the map.</summary>
    List<(long id, Vector2 at, float yaw)> ParkedVans(long but)
    {
        var parked = new List<(long, Vector2, float)>();
        foreach (var (id, person) in _people)
            if (id != but && person.At is { } at && at.How != Driving) parked.Add((id, at.VanAt, at.VanYaw));
        return parked;
    }

    (float along, float left, float yaw) FreeSpot(long account, float x, float z, float yaw) => Parking.Near(x, z, yaw, ParkedVans(account).ConvertAll(v => (v.at, v.yaw)));

    /// <summary>
    /// They're robbing this place, so their van's outside it, in the spot every house has, or beside whatever's parked there already. Called
    /// with the parking lock held. Gives back where their van is now.
    /// </summary>
    Spot ParkAtJob(long account, Spot spot, int lot)
    {
        _moved.TryRemove(account, out _); // wherever it was going, it's here now
        _waiting.TryRemove(account, out _);
        var (along, left, yaw) = SpotOutside(account, lot);
        return spot with { VanX = along, VanZ = left, VanYaw = yaw };
    }

    (float along, float left, float yaw) SpotOutside(long account, int lot)
    {
        var (at, yaw) = Parking.Outside(lot);
        var (along, left) = Road.From(at.X, at.Y);
        return FreeSpot(account, along, left, yaw);
    }

    /// <summary>Where their van goes if they rob this place without having parked it anywhere it could stay, on the map.</summary>
    public (Vector2 at, float yaw) SpotAtJob(long account, int lot)
    {
        lock (_parking)
        {
            var (along, left, yaw) = SpotOutside(account, lot);
            return (Road.At(along, left), yaw);
        }
    }

    // Vans that ought to be somewhere else, and go there once nobody can see it happen. Until then they're where they were left, and that's
    // the only place anything can be had out of them. Still is whether there's still any reason to.
    readonly ConcurrentDictionary<long, (float x, float z, float yaw, Func<bool> still)> _waiting = new();

    /// <summary>
    /// Moves somebody's van without anybody seeing it go or turn up, now or whenever that can be done. It might never be, so nothing can count on it.
    /// It's off as soon as they've driven it or parked it somewhere themselves.
    /// </summary>
    public void MoveVanUnseen(long account, float x, float z, float yaw, Func<bool> still)
    {
        _waiting[account] = (x, z, yaw, still);
        MoveIfUnseen(account);
    }

    void MoveIfUnseen(long account)
    {
        if (!_waiting.TryGetValue(account, out var to)) return;
        // Asked before the parking lock's held, since they have locks of their own.
        if (!to.still())
        {
            _waiting.TryRemove(KeyValuePair.Create(account, to));
            return;
        }
        if (JobOf(account) != null && (LeaderOf(account) ?? account) == account) return; // the job has it
        var eyes = Eyes();
        lock (_parking)
        {
            var van = VanOf(account);
            if (van != null && IsAtTheWheel(account)) return; // once they've parked it
            var (x, z, yaw) = FreeSpot(account, to.x, to.z, to.yaw);
            bool Seen(float along, float left) => eyes.Exists(e => Vector2.Distance(e.at, Road.At(along, left)) < SeesVan);
            if (van is { } was && (Seen(was.x, was.z) || Seen(x, z))) return;
            if (_waiting.TryRemove(KeyValuePair.Create(account, to))) PutVan(account, x, z, yaw, false);
        }
    }

    const float SeesVan = FarthestSeen + 20; // nobody's told about one farther away than that, and this is a little over
    readonly ConcurrentDictionary<long, (DateTime when, int lot)> _atMenu = new(); // whose street's behind the menu
    static readonly TimeSpan MenuLasts = TimeSpan.FromSeconds(10);

    /// <summary>Everywhere on the map that a player could be looking from, whoever's van it is.</summary>
    List<(long id, Vector2 at)> Eyes()
    {
        var now = DateTime.UtcNow;
        var eyes = new List<(long, Vector2)>();
        foreach (var (id, person) in _people)
        {
            if (person.At is not { } at || IsInCell(id)) continue; // there's nothing to see from a cell
            int? home = HomeLot(id), job = Inside(id)?.Lot;
            if (home is { } lives) eyes.Add((id, Road.Lot(lives).at));
            if (job is { } robbing) eyes.Add((id, Road.Lot(robbing).at));
            if (now - person.Heard > GoneAfter) continue;
            if (at.How is OnFoot or AtHome or Riding) eyes.Add((id, at.At));
            else if (at.How == Driving || home == null && job == null) eyes.Add((id, at.VanAt));
            if (at.Drone) eyes.Add((id, at.DroneAt));
        }
        foreach (var (id, (when, lot)) in _atMenu)
            if (now - when < MenuLasts) eyes.Add((id, Road.Lot(lot).at));
            else _atMenu.TryRemove(id, out _);
        return eyes;
    }

    /// <summary>
    /// Somebody else leads the crew now, so the van that's theirs is the one that's standing there, and the old leader's is where the new one's was.
    /// Both spots still have a van in them, whoever's looking.
    /// </summary>
    public void SwapVans(long from, long to)
    {
        lock (_parking)
        {
            if (VanOf(from) is not { } crews) return;
            var was = VanOf(to);
            _waiting.TryRemove(from, out _);
            _waiting.TryRemove(to, out _);
            if (was is { } spare && _people.TryGetValue(from, out var old) && _people.TryGetValue(to, out var next))
            {
                // It's the same van standing there, so it looks the same.
                (string olds, string nexts) = (old.VanLook, next.VanLook);
                (old.Paint, next.Paint) = (nexts, olds);
                PutVan(from, spare.x, spare.z, spare.yaw, false);
            }
            PutVan(to, crews.x, crews.z, crews.yaw, true);
        }
    }

    /// <summary>The last is whether it's the crew's, which is theirs now: if they were riding in it, they have the wheel. Anybody else's goes to the nearest free spot.</summary>
    public void MoveVan(long account, float x, float z, float yaw, bool crews = false)
    {
        lock (_parking)
        {
            if (!crews) (x, z, yaw) = FreeSpot(account, x, z, yaw);
            PutVan(account, x, z, yaw, crews);
        }
    }

    static readonly TimeSpan JustLeft = TimeSpan.FromSeconds(5);

    /// <summary>
    /// A job's over for them, and this is where they are, on foot or at the wheel. Their game goes on saying they're indoors for a moment, and
    /// nobody who's looking at them should lose them for it. Not for anybody who's died. (docs/plan-seamless.md, step 4)
    /// </summary>
    public void LeftJob(long account, string how, Vector2 at, float y, float yaw, bool arrested)
    {
        if (!_people.TryGetValue(account, out var person)) return;
        lock (person)
        {
            if (person.At is not { } last) return;
            var (along, left) = Road.From(at.X, at.Y);
            var spot = how == Driving ? last with { How = how, VanX = along, VanZ = left, VanYaw = yaw } : last with { How = how, X = along, Y = y, Z = left, Yaw = yaw, Pitch = 0, Flags = 0, Drone = false };
            if (arrested) person.Cuffed = last.How == Driving ? last.VanAt : last.At;
            else person.Left = (DateTime.UtcNow, spot);
            if (how == OnFoot) person.LockedAt = DateTime.UtcNow; // their game might not have them come out right there
            person.At = spot;
        }
    }

    /// <summary>Where the car that takes them to the jail starts from.</summary>
    public Vector2? CuffedAt(long account) => _people.TryGetValue(account, out var p) ? p.Cuffed ?? SpotOf(account)?.at ?? StoodAt(p) : null;

    /// <summary>Where they'd stand till one gets there. Anybody caught in a van's out of it, on the side by the curb.</summary>
    public (Vector2 at, float y)? WaitsAt(long account)
    {
        if (!_people.TryGetValue(account, out var p) || p.At is not { } at) return null;
        if (at.How is not (Driving or Riding)) return (at.At, at.Y);
        float yaw = at.VanYaw * MathF.PI / 180;
        return (at.VanAt + new Vector2(MathF.Cos(yaw), -MathF.Sin(yaw)) * 2.2f, 0);
    }

    /// <summary>They're in the back of a police car from now on, and not only once their game's been heard from again.</summary>
    public void PutInCar(long account, Vector2 at, float yaw)
    {
        if (!_people.TryGetValue(account, out var person)) return;
        var (along, left) = Road.From(at.X, at.Y);
        lock (person)
            if (person.At is { } last) (person.At, person.Left, person.Cuffed) = (last with { How = Riding, X = along, Y = 0, Z = left, Yaw = yaw, Pitch = 0, Flags = 0, Drone = false }, null, null);
    }

    void PutVan(long account, float x, float z, float yaw, bool crews)
    {
        _moved[account] = (Interlocked.Increment(ref _moves), x, z, yaw, crews);
        if (_people.TryGetValue(account, out var person))
            lock (person)
                if (person.At is { } at)
                {
                    // Whoever was at the wheel gets out right there.
                    if (at.How == Driving) at = Beside(at with { How = OnFoot }, at.VanAt, at.VanYaw);
                    person.At = at with { VanX = x, VanZ = z, VanYaw = yaw };
                }
    }

    public (float x, float z, float yaw)? VanOf(long account) => _people.TryGetValue(account, out var p) && p.At is { } at ? (at.VanX, at.VanZ, at.VanYaw) : null;

    /// <summary>The graffiti, filled in by Walls: how often it's changed, who's painting near here, which police it's keeping, and how often somebody's been fined. (0.8.10)</summary>
    public sealed record Painting(Func<int> Version, Func<long, Vector2, object> Near, Func<object> Police, Func<long, int> Fined, Func<long, int> Heat, Func<int[]> Parked, Func<int[]> LookingOut, Func<int[]> Called, Func<string[]> Trouble, Func<object> Extras);
    public Painting? Paint;

    /// <summary>The police after somebody's van, filled in by Pursuits: the cars near here, how it stands for this one, and whether it's them.</summary>
    public sealed record Chasing(Func<Vector2, object> Cars, Func<long, object?> Told, Func<long, bool> IsWanted);
    public Chasing? Pursuit;

    /// <summary>The neighbors and everybody else who drives through, filled in by Traffic: what there is near here, and what to do when somebody's van runs into one. (Issue 22)</summary>
    public sealed record OnTheRoad(Func<Vector2, object> Near, Action<long, int, int> Hit, Func<int, Vector2, Vector2?> Dump);
    public OnTheRoad? Traffic;

    /// <summary>Everybody's van, and whether it's being driven.</summary>
    public IEnumerable<(long account, Vector2 at, float yaw, bool drives)> VansNow()
    {
        foreach (var (id, p) in _people)
            if (p.At is { } at && (p.Out || IsLingering(p)) && (LeaderOf(id) is not { } leads || leads == id || at.How == Driving || !(p.Lives > 0 && Parking.IsOutside(p.Lives - 1, at.VanAt)))) yield return (id, at.VanAt, at.VanYaw, at.How == Driving);
    }

    /// <summary>What the log calls them.</summary>
    public string LoggedName(long account) => _people.TryGetValue(account, out var p) ? p.Name : "somebody";

    /// <summary>Where somebody and their van are, for the police. Null if they've never been heard from.</summary>
    public Pursuits.Quarry? QuarryOf(long account) => _people.TryGetValue(account, out var p) && p.At is { } at
        ? new(at.How == Driving, !IsHeard(account), at.VanAt, at.VanYaw, at.How == OnFoot ? at.At : null, HeightOf(account)) : null;

    /// <summary>How high up somebody is at a storage lot, which is the only place the police go upstairs after anybody. 0 anywhere else.</summary>
    public float HeightOf(long account) => _people.TryGetValue(account, out var p) && p.At is { How: OnFoot } at && StorageLot.Contains(at.At.X, at.At.Y) ? at.Y : 0;

    /// <summary>Everybody else who's in their van.</summary>
    public List<long> RidingWith(long account) => [.. _people.Keys.Where(id => id != account && SeatOf(id) > 0 && LeaderOf(id) == account)];

    public bool IsAnybodyNear(Vector2 at, float meters) => _people.Values.Any(p => p is { Out: true, At: { } spot } && Vector2.Distance(spot.How == Driving ? spot.VanAt : spot.At, at) < meters);

    /// <summary>Where everybody's van was a moment ago. The police look at it with a house of theirs held, so it's only ever swapped whole.</summary>
    public IReadOnlyList<InTheRoad> VansStand => _vansStand;
    volatile InTheRoad[] _vansStand = [];
    long _stood;

    void SeeVans()
    {
        long now = Environment.TickCount64, was = Interlocked.Read(ref _stood);
        if (now - was < 150 || Interlocked.CompareExchange(ref _stood, now, was) != was) return;
        _vansStand = [.. VansNow().Select(v => new InTheRoad { At = v.at, Yaw = v.yaw, HalfWide = Parking.HalfWide, HalfLong = Parking.HalfLong })];
    }

    /// <summary>Told every time anybody says where they are.</summary>
    public Action Moved = () => { };

    /// <summary>On the map and how high up, if they're on foot out there or walking around at home.</summary>
    public (Vector2 at, float y)? BodyOf(long account) => _people.TryGetValue(account, out var p) && p.At is { How: OnFoot or AtHome } at && DateTime.UtcNow - p.Heard < GoneAfter ? (at.At, at.Y) : null;

    /// <summary>Whether they're walking around inside the house on this lot, theirs or a crewmate's.</summary>
    public bool IsHomeOn(long account, int lot) => _people.TryGetValue(account, out var p) && p is { At.How: AtHome } && (p.Shop == null || p.Shop == HomeLot(account)) && (GuestLot(account, true) ?? HomeLot(account)) == lot;

    /// <summary>Where they are and which way they're facing, by their van if they're driving it.</summary>
    public (Vector2 at, float yaw, string how)? SpotOf(long account) => _people.TryGetValue(account, out var p) && p.At is { How: { } how } at && DateTime.UtcNow - p.Heard < GoneAfter
        ? how == Driving ? (at.VanAt, at.VanYaw, how) : (at.At, at.Yaw, how) : null;

    /// <summary>Somebody who was out on foot when their game stopped saying anything: where, and whether it's been long enough to call them gone.</summary>
    public (Vector2 at, bool gone)? WentQuiet(long account) => _people.TryGetValue(account, out var p) && p.At is { How: OnFoot } at && DateTime.UtcNow - p.Heard is var quiet && quiet >= GoneAfter ? (at.At, quiet >= DroppedAfter) : null;

    /// <summary>The same, but only out on the street.</summary>
    public Vector2? FeetOnStreet(long account) => _people.TryGetValue(account, out var p) && p.At is { How: OnFoot } at && DateTime.UtcNow - p.Heard < GoneAfter && !IsLockedUp(account) && HidingIn(account) is not { Seen: false } ? at.At : null;

    /// <summary>Everybody on foot out there, and how they're going about it.</summary>
    public IEnumerable<(long account, Vector2 at, float along, float left, RobberFlags flags, bool phone)> OnFootNow()
    {
        var now = DateTime.UtcNow;
        foreach (var (id, p) in _people)
            if (p.At is { How: OnFoot } at && now - p.Heard < GoneAfter && !IsLockedUp(id) && HidingIn(id) is not { Seen: false }) yield return (id, at.At, at.X, at.Z, (RobberFlags)at.Flags, at.Phone);
    }

    public IEnumerable<long> Playing() => _people.Where(p => DateTime.UtcNow - p.Value.Heard < GoneAfter).Select(p => p.Key);

    /// <summary>What color of can they've got out, as the piece it's for and one more. (0.8.11)</summary>
    public int CanOf(long account) => _people.TryGetValue(account, out var p) ? p.At?.CanFor ?? 0 : 0;

    /// <summary>They've got a phone to their ear, as far as their game says. It's only for show. (0.8.11)</summary>
    public bool IsOnPhone(long account) => _people.TryGetValue(account, out var p) && p.At is { Phone: true };

    /// <summary>On the map, if they're on foot.</summary>
    public Vector2? FeetOf(long account) => _people.TryGetValue(account, out var p) && p.At is { How: OnFoot or Riding } at ? at.At : null;

    public bool IsAtTheWheel(long account) => _people.TryGetValue(account, out var p) && p.At is { How: Driving };
    public TimeSpan QuietFor(long account) => _people.TryGetValue(account, out var p) ? DateTime.UtcNow - p.Heard : TimeSpan.MaxValue;
    public bool IsHeard(long account) => _people.TryGetValue(account, out var p) && DateTime.UtcNow - p.Heard < DroppedAfter;
    public bool LeftTheWheel(long account) => IsAtTheWheel(account) && !IsHeard(account);

    /// <summary>A crew's van stays out there whatever its leader's game is up to.</summary>
    bool Stays(long account) => IsBusy(account) || LeaderOf(account) == account;

    // Filled in by Fronts: how often a house has changed to look at, and how many more seconds of sprinkler there are.
    public Func<IEnumerable<(int lot, int look, float sprinklers, bool taped, int marks)>> Fronts = () => [];

    /// <summary>Whoever lives somewhere of ours and is out on the lot because of a break-in, with the job still on or not. Never anybody who's indoors.</summary>
    public Func<IEnumerable<(int lot, float time, EntityState at, string skin)>> ResidentsOut = () => [];

    /// <summary>The police at every lot that's called them, where they are on it, so everybody out there sees the same ones. (Issue 34, step 4)</summary>
    public Func<IEnumerable<(int lot, float time, EntityState[] cops, (EntityState at, string outfit, int can, long who)[] burglars, bool beeping, float sirens, int round, bool quiet, bool otherWay, int taken, int[] who, float[] spots)>> Police = () => [];

    /// <summary>Whether somebody's out on the street and close enough to a house to see it. Their van will do, unless they have to be there themselves.</summary>
    public bool IsNear(long account, int lot, float meters, bool orVan = true) => _people.TryGetValue(account, out var person) && person is { Out: true, At: { } at } &&
        (Vector2.Distance(at.At, Road.Lot(lot).at) < meters || orVan && Vector2.Distance(at.VanAt, Road.Lot(lot).at) < meters);

    /// <summary>Whoever's out on the street nearest this one, for testing on this PC. (Crews, stage 2)</summary>
    public long? NearestTo(long account)
    {
        if (!_people.TryGetValue(account, out var me) || me.At is not { } mine) return null;
        return _people.Where(p => p.Key != account && p.Value is { Out: true, At: not null })
            .OrderBy(p => Vector2.Distance(p.Value.At!.At, mine.At)).Select(p => (long?)p.Key).FirstOrDefault();
    }

    public int CountOut => _people.Values.Count(p => p.Out);

    /// <summary>The number other games know them by, or 0 if they aren't out there.</summary>
    public int KeyOf(long account) => _people.TryGetValue(account, out var p) ? p.Key : 0;

    /// <summary>Who a game means by a number /street/here gave it.</summary>
    public long? WhoHasKey(int key) => key == 0 ? null : _people.FirstOrDefault(p => p.Value.Key == key) is { Value: not null } found ? found.Key : null;

    public void Map(WebApplication app)
    {
        app.MapPost("/street/here", Here);
        IsLeftStanding = account => _people.TryGetValue(account, out var p) && StoodAt(p) != null;
        app.MapGet("/street/passing", Passing);
        MapWheel(app);
        MapBalls(app);
        MapCans(app);
    }

    IResult Here(HttpRequest request, Spot given)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        if (!given.IsSensible) return Results.BadRequest("That's nowhere.");
        Terminal.NoRequestLine(request.HttpContext); // there are many of these every second

        MindBody(who.Id, given.How);
        MindQuiet();
        var now = DateTime.UtcNow;
        var me = _people.GetOrAdd(who.Id, _ => new Person { Name = Terminal.Name(who) });
        if (now > me.NextLook)
        {
            // Asked here, and not of their game, so nobody can hide what they're carrying.
            me.NextLook = now.AddSeconds(1);
            var belt = new Dictionary<string, int>();
            Toolbelt.Read(BeltOf(who.Id), belt);
            me.Worn = Toolbelt.Worn(belt);
            me.HasDrone = HasDrone(who.Id);
            me.Lives = OwnLot(who.Id) + 1 ?? 0;
            Settle(who.Id);
            string had = me.Outfits.Van;
            me.Outfits = accounts.OutfitsOf(who.Id);
            if (had != null && had != me.Outfits.Van) me.Paint = null; // they've just had it painted
            me.Voice = Outfits.Voice(accounts.VoiceOf(who.Id), Outfits.AtHome(me.Outfits.Home, HomeLot(who.Id) ?? -1));
        }
        if (given.Drone && !me.HasDrone) given = given with { Drone = false };
        int? visiting = GuestLot(who.Id, given.How == AtHome);
        // Anybody can walk around a shop, and everybody sees them in there. There's only the one neighborhood.
        int? shop = given.How == AtHome ? ShopAt(given) : null;
        if (given.How == AtHome && shop == null && (visiting is { } theirs ? !IsOnLot(theirs, given.At) : HomeLot(who.Id) == null)) given = given with { How = Indoors };
        // In somebody's van, they're wherever it is. And only the leader drives while there's a crew.
        int seat = SeatOf(who.Id);
        long? leader = LeaderOf(who.Id);
        if (seat > 0 && leader is { } driver && VanOf(driver) is { } ride) given = given with { How = Riding, X = ride.x, Y = 0, Z = ride.z, Yaw = ride.yaw, Drone = false };
        // Whoever was at the wheel of their own when they joined keeps going until they get out.
        else if (given.How == Riding || given.How == Driving && leader is { } && leader != who.Id && me.At?.How != Driving) given = given with { How = OnFoot };
        var hiding = HidingIn(who.Id);
        if (hiding is { } hid)
        {
            // They go where it goes.
            var (along, left) = Road.From(hid.At.X, hid.At.Y);
            given = given with { How = OnFoot, X = along, Y = 0, Z = left, Yaw = hid.Yaw, Drone = false, Flags = 0 };
            me.LockedAt = now;
        }
        var locked = CellOf(who.Id, given);
        if (locked is { Held: true })
        {
            // In a cell, that's where they are, whatever their game says. One that's still busy with something else hasn't said where the van is.
            var at = locked.InVent || locked.Ride != null || locked.Sent != null || locked.Walk != null ? locked.At : Jail.IsInCell(locked.Cell, given.At) && given.How == OnFoot ? Jail.KeepIn(locked.Cell, given.At) : locked.At;
            (float along, float left) = Road.From(at.X, at.Y);
            var van = given.How is Indoors or Riding && me.At is { } before ? (before.VanX, before.VanZ, before.VanYaw) : (given.VanX, given.VanZ, given.VanYaw);
            given = given with { How = OnFoot, X = along, Y = locked.Under, Z = left, Drone = false, VanX = van.VanX, VanZ = van.VanZ, VanYaw = van.VanYaw };
            if (locked.Ride is { } inCar) given = given with { How = Riding, Yaw = inCar.Yaw, Flags = 0 };
            if (locked.Sent != null) given = given with { Flags = 0 };
            if (locked.Walk is { } heading) given = given with { Yaw = heading, Flags = 0 };
            me.LockedAt = now;
        }
        int? unit = OwnUnit(who.Id);
        // Nobody's in a unit that isn't theirs, whatever their game says: they're outside the door of it.
        if (given.How == OnFoot && StorageLot.UnitAt(given.At, given.Y) is >= 0 and var isIn && isIn != unit)
        {
            var step = StorageLot.Doorstep(isIn);
            var (along, left) = Road.From(step.X, step.Z);
            given = given with { X = along, Y = Math.Max(given.Y, step.Y), Z = left };
        }
        if (given.UnitUp && !(given.How == OnFoot && unit is { } theirDoor && StorageLot.IsBy(theirDoor, given.At, given.Y))) given = given with { UnitUp = false };
        if (_moved.TryGetValue(who.Id, out var put) && put.n == given.Moves) _moved.TryRemove(KeyValuePair.Create(who.Id, put));
        var fronts = Fronts().ToList();
        int? within = Inside(who.Id)?.Lot, job = within is { } lotIn && !IsShopping(who.Id) && !CameOnFoot(who.Id) ? lotIn : null; // a customer's van stays put
        bool wanted = Pursuit?.IsWanted(who.Id) == true;
        bool ownVan = leader is null || leader == who.Id; // the rest of a crew's are at home
        var driven = job != null && ownVan ? JobVan(who.Id) : null;
        lock (_parking)
        lock (me)
        {
            // Someone robbing a house left their van where it was. Their game hasn't got anything newer to say.
            var spot = given.How == Indoors && me.At is { } last ? last with { How = Indoors, Time = given.Time, Can = given.Can, Radio = given.Radio } : given;
            if (_moved.TryGetValue(who.Id, out var moved)) spot = spot with { VanX = moved.x, VanZ = moved.z, VanYaw = moved.yaw, How = spot.How == Driving ? OnFoot : spot.How };
            if (job == null) me.JobAt = null;
            if (spot.How == Driving && me.At?.How != Driving) _waiting.TryRemove(who.Id, out _); // they've come for it themselves
            // Or it's right outside already, and that's where it stays. (MindVan)
            var usual = job is { } robbing ? Parking.Outside(robbing) : default;
            bool stays = driven is { } there && (Vector2.Distance(there.at, usual.at) > 0.1f || MathF.Abs((there.yaw - usual.yaw + 900) % 360 - 180) > 1);
            if (stays) me.JobAt = job;
            bool parked = job != null && ownVan && spot.How != Driving && me.JobAt != job;
            if (parked) (spot, me.JobAt) = (ParkAtJob(who.Id, spot, job!.Value), job);
            // The job says where it's got to, and whether anybody's driving it. Their game doesn't.
            if (driven is { } on && (on.seat == 0 || me.Drove || stays))
            {
                var (along, left) = Road.From(on.at.X, on.at.Y);
                spot = spot with { How = on.seat == 0 ? Driving : spot.How == Driving ? Indoors : spot.How, VanX = along, VanZ = left, VanYaw = on.yaw };
                me.Drove = true;
            }
            else if (driven == null) me.Drove = false;
            // They've just got away, and their game hasn't got as far as saying so. A van they're driving isn't parked, so it isn't in anybody's way.
            if (job == null && given.How == Indoors && me.Left is { } gone && now - gone.when < JustLeft)
                spot = spot with { How = gone.spot.How, X = gone.spot.X, Y = gone.spot.Y, Z = gone.spot.Z, Yaw = gone.spot.Yaw, VanX = gone.spot.VanX, VanZ = gone.spot.VanZ, VanYaw = gone.spot.VanYaw };
            else me.Left = null;
            me.Cuffed = null;
            // Only when it's just been parked, so nobody's moves because of somebody who came later.
            if (!me.Drove && !parked && spot.How != Driving && (!me.Out || now - me.Heard > GoneAfter || me.At is not { } then || then.How == Driving || Vector2.Distance(then.VanAt, spot.VanAt) > 0.1f))
            {
                var free = FreeSpot(who.Id, spot.VanX, spot.VanZ, spot.VanYaw);
                if (free != (spot.VanX, spot.VanZ, spot.VanYaw))
                {
                    PutVan(who.Id, free.along, free.left, free.yaw, false);
                    spot = spot with { VanX = free.along, VanZ = free.left, VanYaw = free.yaw };
                }
            }
            bool isNew = !me.Out || me.At?.How != spot.How;
            if (now - me.LockedAt > JumpedFor && me.Out && me.At is { } was && Jumped(was, spot, (float)(now - me.Believed).TotalSeconds))
            {
                me.JumpedAt = now;
                Terminal.Say("WALK", $"{me.Name} jumped from by lot {NearestLot(was)} to by lot {NearestLot(spot)}", Shade.Warn);
                // The police go on seeing them where they last could have been, until there's been time to get there.
                if (wanted) spot = was with { Time = given.Time, Moves = given.Moves };
                else me.Believed = now;
            }
            else me.Believed = now;
            if (me.At is { } stood && stood.How == spot.How && spot.How is OnFoot or AtHome && spot.Time > stood.Time)
                me.Pace = spot.Time - stood.Time < 1 ? Math.Min(FastestOnFoot, Vector2.Distance(stood.At, spot.At) / (float)(spot.Time - stood.Time)) : 0;
            (me.At, me.Heard, me.Out, me.Shop, me.Quit) = (spot, now, true, spot.How == AtHome ? shop : null, null);
            _people.TryAdd(who.Id, me); // Tidy can have forgotten them since this began: until now, they'd not been heard from
            if (spot.How == OnFoot && fronts.Any(f => f.sprinklers > 0 && Front.Sprays(f.lot, spot.X, spot.Y, spot.Z))) me.WetUntil = now.AddSeconds(Front.WetFor);
            string place = $"by lot {NearestLot(spot)}";
            if (isNew)
                Terminal.Say("WALK", $"{me.Name} {(spot.How == OnFoot ? "is out on foot" : spot.How == Driving ? "is at the wheel" : spot.How == Riding ? (locked?.Ride != null ? "is on the way to the jail" : "is riding in the crew van") : me.Shop != null ? "is in a shop" : spot.How == AtHome ? "is walking around at home" : "has left the van outside")} {place}");
            else if (now > me.NextLine && spot.How is OnFoot or Driving)
                Terminal.Say("WALK", FormattableString.Invariant($"{me.Name} {spot.How,-4} x {(spot.How == Driving ? spot.VanX : spot.X),6:0.0}  z {(spot.How == Driving ? spot.VanZ : spot.Z),6:0.0}  {place}"), Shade.Chatter);
            if (isNew || now > me.NextLine) me.NextLine = now.AddSeconds(5);
        }

        if (locked == null) KeepDog(who.Id, given, shop == null ? visiting ?? HomeLot(who.Id) : null, visiting != null);
        var mates = MatesOf(who.Id);
        var here = locked == null && (me.Shop ?? visiting ?? HomeLot(who.Id)) is { } home ? Road.Lot(home).at : me.At!.How is OnFoot or Riding ? me.At.At : me.At.VanAt;
        int? myJob = within;
        var near = new List<(float away, long id, Person person, Spot at, bool quiet)>();
        foreach (var (id, person) in _people)
        {
            if (id == who.Id || person.At is not { } at) continue;
            bool quiet = now - person.Heard > GoneAfter;
            // Whoever's quit is still there for anybody who can see them. (Quitters.cs)
            bool left = quiet && IsLeft(person);
            if (left) quiet = false;
            else if (quiet && !Stays(id) && !IsLingering(person)) continue;
            if (Inside(id) is { } there && there.Lot == myJob) continue; // in there with us: the robbery draws them already
            if (InThere(id, at) is { } robbing) (at, quiet) = (robbing.at, false);
            // Planning their place out, their game's got nothing to say, but they're still standing in it.
            if (quiet && at.How == AtHome && HomeLot(id) is { } lives && IsOnLot(lives, at.At)) quiet = false;
            float away = Math.Min(Vector2.Distance(at.How is OnFoot or AtHome or Riding ? at.At : at.VanAt, here), Vector2.Distance(at.VanAt, here));
            if (away <= FarthestSeen) near.Add((away, id, person, at, quiet));
        }
        if (near.Count > MostSeen) near.Sort((a, b) => a.away.CompareTo(b.away));
        var others = new List<object>();
        foreach (var (_, id, person, at, quiet) in near.Take(MostSeen))
            others.Add(Shown(id, person, at, quiet, mates.Contains(id) ? NameOf(id) : who.Operator ? person.Name : null, mates.Contains(id)));
        // Only lots near enough to see. Positions are the lot's own; their game knows where each lot is.
        var police = Police().Where(p => Vector2.Distance(Road.Lot(p.lot).at, here) <= FarthestSeen + HouseLayout.LotSize)
            .Select(p => new { p.lot, time = MathF.Round(p.time, 2), p.beeping, sirens = MathF.Round(p.sirens, 1), p.round, p.quiet, p.otherWay, p.taken, p.who, p.spots, cops = p.cops.Select(c => new { x = Cm(c.Position.X), y = Cm(c.Position.Y), z = Cm(c.Position.Z), yaw = Turn(c.Yaw), state = c.State }).ToArray(),
                burglars = p.burglars.Select(b => new { x = Cm(b.at.Position.X), y = Cm(b.at.Position.Y), z = Cm(b.at.Position.Z), yaw = Turn(b.at.Yaw), state = b.at.State, b.outfit, b.can, key = KeyOf(b.who) }).ToArray() }).ToList();
        var residents = ResidentsOut().Where(r => Vector2.Distance(Road.OutOfLot(r.lot, r.at.Position.X, r.at.Position.Z), here) <= FarthestSeen)
            .Select(r => new { r.lot, time = MathF.Round(r.time, 2), r.skin, x = Cm(r.at.Position.X), y = Cm(r.at.Position.Y), z = Cm(r.at.Position.Z), yaw = Turn(r.at.Yaw), state = r.at.State }).ToList();
        // Crewmates wherever they are, near or not, for the compass and the map.
        // Somebody on a job is where they are in the house, and job is the lot it's at, and one more, so 0 is none.
        var crew = mates.Select(id => _people.TryGetValue(id, out var p) && p.At is { } last && (now - p.Heard <= GoneAfter || Stays(id) || IsLingering(p)) && (InThere(id, last)?.at ?? last) is var at
            ? new { key = p.Key, leads = id == leader, van = p.VanLook, name = NameOf(id), how = now - p.Heard > GoneAfter && at.How != AtHome && !IsLeft(p) ? Indoors : at.How, x = Cm(at.X), y = Cm(at.Y), z = Cm(at.Z), job = JobOf(id) + 1 ?? 0, vanX = Cm(at.VanX), vanZ = Cm(at.VanZ), home = HomeLot(id), robbing = JobOf(id), locked = IsInCell(id), taken = TakenIn(id), lives = p.Lives }
            : new { key = 0, leads = id == leader, van = "", name = NameOf(id), how = (string?)null, x = 0f, y = 0f, z = 0f, job = 0, vanX = 0f, vanZ = 0f, home = HomeLot(id), robbing = (int?)null, locked = IsInCell(id), taken = 0, lives = 0 }).ToList();
        SeeVans();
        Moved();
        if (given.Hit != 0) Traffic?.Hit(who.Id, given.Hit, given.HitId);
        var (yes, soon) = PromisesOf(who.Id);
        object? invite = InviteFor(who.Id) is { } i ? new { i.from, i.crew, i.seconds, i.joining } : null;
        return Results.Ok(new { clock = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), others, fronts = fronts.Select(f => new { f.lot, f.look, f.sprinklers, f.taped, f.marks }), police, residents, dogs = DogsNear(who.Id, here), crew, crewColor = ColorOf(who.Id), visit = VisitFor(who.Id, given.Dog, given.Near), invite, yes, soon, loner = IsLoner(who.Id), pings = PingsFor(who.Id).Select(p => new { p.name, p.lot, p.mine }),
            ride = locked?.Ride ?? locked?.Sent, walks = WalksNear(who.Id, here, locked?.Walk != null), bodies = BodiesNear(who.Id, here, within), balls = BallsNear(here), cans = CansNear(here), dumped = me.Dumped, said = SaidNear(who.Id, me.At!, here, mates), seat = SeatOf(who.Id), myVan = me.VanLook, leash = LeashOf(who.Id), paid = PaidOf(who.Id), put = _moved.TryGetValue(who.Id, out var sent) ? new { moves = sent.n, sent.x, sent.z, sent.yaw, sent.crews } : null,
            unit = unit + 1 ?? 0, floors = Floors(), paint = Paint?.Version() ?? 0, sprays = Paint?.Near(who.Id, here), cops = Paint?.Police(), fined = Paint?.Fined(who.Id) ?? 0, heat = Pursuit?.IsWanted(who.Id) == true ? 3 : Paint?.Heat(who.Id) ?? 0, cars = Pursuit?.Cars(here), traffic = Traffic?.Near(here), chase = Pursuit?.Told(who.Id), cell = locked is { } l ? new { on = true, l.Cell, l.Spot, l.Seconds, l.Fine, l.Less, l.First, l.N, l.Open, l.Picked, l.Tries, l.By, l.Dug, l.Vent, l.Under, l.Changed, l.Tied, l.Rope, l.Known } : null, hiding = hiding == null ? null : new { on = true, hiding.Cart, hiding.Truck }, station = StationFor(who.Id, here), parked = Paint?.Parked(), looking = Paint?.LookingOut(), called = Paint?.Called(), trouble = Paint?.Trouble(), extras = Paint?.Extras(), shift = Town.ShiftMs, phone = PhoneFor(who.Id, InThere(who.Id, me.At!)?.at.At ?? here) });
    }

    /// <summary>The lot they're robbing, or null if they're only shopping there.</summary>
    int? JobOf(long id) => IsShopping(id) ? null : Inside(id)?.Lot;

    // A centimeter and a tenth of a degree are plenty, and a lot shorter to send.
    static float Cm(float meters) => MathF.Round(meters, 2);
    static float Turn(float degrees) => MathF.Round(degrees, 1);

    /// <summary>Somebody on the street, as everybody else's game is told about them.</summary>
    object Shown(long id, Person person, Spot at, bool quiet, string? name, bool mate) => new
    {
        key = person.Key, away = person.Quit != null, name, mate, job = Inside(id)?.Lot + 1 ?? 0, how = quiet || HidingIn(id) != null ? Indoors : at.How, seat = !quiet && at.How == Riding ? SeatOf(id) : 0, driver = at.How == Riding && SeatOf(id) > 0 && LeaderOf(id) is { } drives ? KeyOf(drives) : 0, taken = quiet ? 0 : TakenIn(id), cuffed = !quiet && IsWaiting(id), time = at.Time, x = Cm(at.X), y = Cm(at.Y), z = Cm(at.Z), yaw = Turn(at.Yaw), pitch = Turn(at.Pitch), flags = at.Flags & ~Toolbelt.WornMask | person.Worn,
        outfit = InThere(id, at) is { } robbing ? robbing.outfit : ClothesOf(id, person),
        van = person.VanLook, vanX = Cm(at.VanX), vanZ = Cm(at.VanZ), vanYaw = Turn(at.VanYaw), doors = !quiet && at.DoorsFor,
        drone = at.Drone && at.How == OnFoot && !quiet, droneX = Cm(at.DroneX), droneY = Cm(at.DroneY), droneZ = Cm(at.DroneZ), droneYaw = Turn(at.DroneYaw),
        radio = quiet ? 0 : at.RadioFor, can = at.CanFor, arms = quiet ? null : at.ArmsFor, phone = at.Phone && !quiet && at.How is OnFoot or AtHome, dumped = person.Dumped, dirty = IsDirty(person),
        // Their storage unit while the door's up, and one more, and what's on the shelves in there.
        unit = !quiet && at.UnitUp ? OwnUnit(id) + 1 ?? 0 : 0, stock = !quiet && at.UnitUp ? StockOf(id) : 0,
    };

    /// <summary>
    /// Who's going by their house, for the street behind the menu, without putting them on it. Nobody's told who anybody is, or about
    /// anyone who's on a job, or on their lot: the menu isn't a way to watch your place without being there. (0.8.11)
    /// </summary>
    IResult Passing(HttpRequest request)
    {
        if (accounts.WhoIs(request) is not { } who) return Results.Unauthorized();
        Terminal.NoRequestLine(request.HttpContext);
        if (OwnLot(who.Id) is not { } lot) return Results.Ok(new { others = Array.Empty<object>() });
        var (here, now) = (Road.Lot(lot).at, DateTime.UtcNow);
        _atMenu[who.Id] = (now, lot);
        MindQuiet();
        var near = new List<(float away, object shown)>();
        foreach (var (id, person) in _people)
        {
            if (id == who.Id || person.At is not { How: OnFoot or Driving } at || now - person.Heard > GoneAfter && !IsLeft(person) || Inside(id) != null) continue;
            var body = at.How == Driving ? at.VanAt : at.At;
            if (at.How == OnFoot && IsOnLot(lot, body) || at.Drone && IsOnLot(lot, at.DroneAt)) continue;
            float away = Vector2.Distance(body, here);
            if (away <= FarthestSeen) near.Add((away, Shown(id, person, at, false, null, false)));
        }
        return Results.Ok(new { others = near.OrderBy(n => n.away).Take(MostSeen).Select(n => n.shown) });
    }

    /// <summary>The shop they're in, or null if there isn't one where they say they are.</summary>
    static int? ShopAt(Spot at)
    {
        int nearest = Road.NearestHouse(at.X);
        for (int lot = Math.Max(0, nearest - 1) * 2; lot <= nearest * 2 + 3; lot++)
            if (Business.On(lot) != null && Road.InLot(lot, at.At.X, at.At.Y) is { X: > 0 and < HouseLayout.LotSize, Y: > 0 and < HouseLayout.LotSize }) return lot;
        return null;
    }

    static bool IsOnLot(int lot, Vector2 at)
    {
        var p = Road.InLot(lot, at.X, at.Y);
        const float from = -HouseLayout.Yard, to = HouseLayout.LotSize + HouseLayout.Yard;
        return p.X > from && p.X < to && p.Y > from && p.Y < to;
    }

    /// <summary>
    /// Further than anyone gets in the time. Only on foot or in the van, and from one to the other, since coming out of a house
    /// puts them somewhere else and that's fine.
    /// </summary>
    static bool Jumped(Spot was, Spot now, float seconds)
    {
        Vector2? Body(Spot s) => s.How is OnFoot or Riding ? s.At : s.How == Driving ? s.VanAt : null;
        if (Body(was) is not { } from || Body(now) is not { } to) return false;
        float fastest = was.How is Driving or Riding || now.How is Driving or Riding ? FastestVan : FastestOnFoot;
        if (Vector2.Distance(from, to) > fastest * seconds + LagRoom) return true;
        return was.Drone && now.Drone && Vector2.Distance(was.DroneAt, now.DroneAt) > FastestOnFoot * seconds + LagRoom;
    }

    /// <summary>Their camera was about where they are, measured from the lot's corner, and they haven't just turned up out of nowhere.</summary>
    public bool CouldShoot(long account, int lot, float x, float z) =>
        _people.TryGetValue(account, out var p) && p.At is { How: OnFoot } at && DateTime.UtcNow - p.JumpedAt > JumpedFor &&
        Vector2.Distance(Road.InLot(lot, (at.Drone ? at.DroneAt : at.At).X, (at.Drone ? at.DroneAt : at.At).Y), new Vector2(x, z)) < PhotoRoom;

    /// <summary>They've gone into their own house. The van stays outside.</summary>
    public void WentIn(long account)
    {
        if (_people.TryGetValue(account, out var person))
            lock (person)
                if (person.At is { How: not AtHome } at) person.At = at with { How = Indoors };
    }

    /// <summary>Walking around in their own house, and not building or asleep in front of the TV.</summary>
    public bool IsUpAndAbout(long account) => _people.TryGetValue(account, out var p) && p is { At.How: AtHome } && (p.Shop == null || p.Shop == HomeLot(account)) && DateTime.UtcNow - p.Heard < GoneAfter;

    /// <summary>At the storage lot, or inside a unit there.</summary>
    public bool IsAtStorage(long account) => _people.TryGetValue(account, out var p) && p.At is { } at && at.How is not (Driving or Riding) && IsOwnStorage(account, at.At);

    public bool IsVanAtStorage(long account) => _people.TryGetValue(account, out var p) && p.At is { } at && IsOwnStorage(account, at.VanAt);

    /// <summary>The lot their unit's on, or any of them while they're waiting for one.</summary>
    bool IsOwnStorage(long account, Vector2 at) => StorageLot.SquareAt(at.X, at.Y) is >= 0 and var square && (OwnUnit(account) is not { } unit || StorageLot.SquareOf(unit) == square);

    public bool IsUnitOpen(long account) => _people.TryGetValue(account, out var p) && p.At is { UnitUp: true } && DateTime.UtcNow - p.Heard < GoneAfter;

    public bool IsNearUnit(long account, int unit, float meters) => _people.TryGetValue(account, out var p) && p.At is { } at && DateTime.UtcNow - p.Heard < GoneAfter &&
        Vector2.Distance(at.How is Driving ? at.VanAt : at.At, new Vector2(StorageLot.Doorstep(unit).X, StorageLot.Doorstep(unit).Z)) < meters;

    /// <summary>Anybody at a square's storage lot, or near enough to see a floor turn up on it.</summary>
    public bool IsAnybodyAtStorage(int square) => _people.Values.Any(p => p is { Out: true, At: { } at } && DateTime.UtcNow - p.Heard < GoneAfter && Vector2.Distance(at.How == Driving ? at.VanAt : at.At, StorageLot.Middle(square)) < BuildsWithin);
    const float BuildsWithin = 40;

    /// <summary>Parked where they could carry things in from it.</summary>
    public bool IsVanHome(long account) => _people.TryGetValue(account, out var p) && p.At is { How: not Driving } at && OwnLot(account) is { } lot && Parking.IsOutside(lot, at.VanAt);

    /// <summary>Out of the van, with them or their drone somewhere a photo of this lot could be taken from.</summary>
    public bool IsOnFootBy(long account, int lot)
    {
        bool By(Vector2 at)
        {
            var p = Road.InLot(lot, at.X, at.Y);
            const float near = -HouseLayout.Yard - FarthestPhoto, far = HouseLayout.LotSize + HouseLayout.Yard + FarthestPhoto, acrossTheRoad = -Road.ToLot - Road.Back;
            return p.X > near && p.X < far && p.Y > acrossTheRoad && p.Y < far;
        }
        return _people.TryGetValue(account, out var p) && p.At is { How: OnFoot } at && DateTime.UtcNow - p.Heard < GoneAfter && By(at.Drone ? at.DroneAt : at.At);
    }

    /// <summary>Their camera's no use until it dries out. A little early, because their game heard about the water late.</summary>
    public bool IsWet(long account) => _people.TryGetValue(account, out var p) && p.WetUntil > DateTime.UtcNow.AddSeconds(2);

    public bool IsFlying(long account) => _people.TryGetValue(account, out var p) && p.At is { Drone: true };

    /// <summary>How many people are hanging around outside this lot, counting drones whose pilot's standing somewhere else.</summary>
    public int CountOutside(int lot, long but) => _people.Count(p => p.Key != but && p.Value.At is { How: OnFoot } at && DateTime.UtcNow - p.Value.Heard < GoneAfter &&
        (Front.IsOutside(lot, at.X, at.Z) || at.Drone && Front.IsOutside(lot, at.DroneX, at.DroneZ)));

    /// <summary>Forgets people whose games have stopped saying anything.</summary>
    public void Tidy()
    {
        MindQuiet();
        foreach (var (id, person) in _people)
        {
            var quiet = DateTime.UtcNow - person.Heard;
            if (quiet < GoneAfter) continue;
            if (person.Out) Terminal.Say("WALK", $"{person.Name} isn't on the street any more");
            person.Out = false;
            // The police don't forget somebody that fast. A bit longer than it takes to count as gone, so whoever's after them hears of it.
            if (quiet < DroppedAfter + GoneAfter && (Pursuit?.IsWanted(id) == true || Paint?.Heat(id) >= 3)) continue;
            if (!Stays(id) && !IsLingering(person)) _people.TryRemove(id, out _);
        }
        foreach (long id in _waiting.Keys) MoveIfUnseen(id);
        // And each van's back in its own paint once nobody's looking.
        List<(long id, Vector2 at)>? eyes = null;
        foreach (var (_, person) in _people)
            if (person is { Paint: not null, At: { } at } && !(eyes ??= Eyes()).Exists(e => Vector2.Distance(e.at, at.VanAt) < SeesVan)) person.Paint = null;
    }

    /// <summary>Their account's gone, so they were never here.</summary>
    public void Forget(long account)
    {
        _people.TryRemove(account, out _);
        _moved.TryRemove(account, out _);
        _waiting.TryRemove(account, out _);
        _atMenu.TryRemove(account, out _);
        _fallen.TryRemove(account, out _);
    }

    /// <summary>For somebody on a side road, where it meets the main one nearest to them. Nobody lives on those.</summary>
    static float OnMain(float along) => Road.SideAt(along) is { } side
        ? Road.Junctions.Where(j => Road.SideAt(j.B) == side && Road.IsMain(j.A)).OrderBy(j => Math.Abs(j.B - along)).First().A : along;

    static int NearestLot(Spot at)
    {
        var (x, z) = at.How is OnFoot or Riding ? (at.X, at.Z) : (at.VanX, at.VanZ);
        return Road.NearestHouse(OnMain(x)) * 2 + (z > 0 ? 0 : 1);
    }
}
