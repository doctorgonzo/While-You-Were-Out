using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    public static class Undercover
    {
        /// <summary>What a server says to a burglar who's pulled up at the wrong time. With a uniform, it's where the idea starts.</summary>
        public const string SomeonesHome = "Someone's home.";

        /// <summary>What they say at the door.</summary>
        public static string Excuse(string company) => company == "cable" ? "look at the line" : "read the meter";

        /// <summary>What each company would come to look at. Being near one of these, or the front door, is being where the job is.</summary>
        static readonly Dictionary<string, string[]> Jobs = new Dictionary<string, string[]>
        {
            ["gas"] = new[] { "stove", "washing_machine", "bathtub" },
            ["electric"] = new[] { "fridge", "washing_machine", "stove", "microwave", "computer_pc" },
            ["cable"] = new[] { "big_screen_tv", "tv_crt", "vcr", "game_console", "computer_pc" },
        };

        /// <summary>Where nobody from the gas company has any reason to be.</summary>
        static readonly string[] Private = { "bed", "dresser", "nightstand", "jewelry_box", "safe" };

        static string[] WorkOn(string company) => Jobs.TryGetValue(company ?? "", out var on) ? on : Array.Empty<string>();

        /// <summary>The thing the work order's for: the first one the house has of what that company looks at, or null for the meter by the front door.</summary>
        public static FurnitureDef JobIn(HouseLayout house, string company)
        {
            foreach (string id in WorkOn(company))
                if (house.Furniture.Find(f => f.Id == id) is FurnitureDef found) return found;
            return null;
        }

        /// <summary>What the work order says, for both of them: "the stove".</summary>
        public static string WorkOrder(HouseLayout house, string company)
        {
            var job = JobIn(house, company);
            if (job == null) return "the meter by the front door";
            string name = string.IsNullOrEmpty(job.Name) ? job.Id.Replace('_', ' ') : job.Name;
            bool shouts = name.Length > 1 && char.IsUpper(name[1]); // TV
            return "the " + (shouts ? name : char.ToLowerInvariant(name[0]) + name.Substring(1));
        }

        /// <summary>Everywhere a worker from that company could be getting on with it.</summary>
        public static List<Vector3> JobSpots(HouseLayout house, string company)
        {
            var on = WorkOn(company);
            var spots = house.Furniture.Where(f => on.Contains(f.Id)).Select(f => f.Position).ToList();
            if (house.TryGetFrontDoor(out var door, out _)) spots.Add(door.Center);
            return spots;
        }

        public static List<Vector3> PrivateSpots(HouseLayout house) => house.Furniture.Where(f => Private.Contains(f.Id)).Select(f => f.Position).ToList();
    }

    /// <summary>
    /// Getting let in by whoever's home, dressed as the gas company. The owner can't lay a hand on them until they've seen them
    /// steal something, or do anything else that has nothing to do with gas. After that it's the same as walking in on a burglar.
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>The hours anybody would believe it, on the town's clock.</summary>
        public const float CallsFrom = 8, CallsUntil = 18;

        const float LooksBadFor = 1.5f, SureIn = 0.2f;

        /// <summary>
        /// Seconds of the owner watching them wander where the job isn't, before they stop believing it. Quicker in a bedroom. Placeholders.
        /// Out of sight, or back at the job, they forget about it again over ForgetIn.
        /// </summary>
        public const float DoubtIn = 15, PrivateDoubtIn = 6, ForgetIn = 30, JobReach = 2.5f;

        /// <summary>How close the owner is to not believing it, from 0 to 1.</summary>
        public float Doubt { get => Me.Doubt; private set => Me.Doubt = value; }

        /// <summary>What the work order says they're here for.</summary>
        public string WorkOrder { get => Me.WorkOrder; private set => Me.WorkOrder = value; }

        /// <summary>Holding up the clipboard, looking busy.</summary>
        public bool Checking => Undercover && Held < 0 && (MyFlags & RobberFlags.Checking) != 0;

        /// <summary>Somewhere a worker would be.</summary>
        public bool AtTheJob => IsNear(_jobSpots);

        /// <summary>The owner's watching them somewhere they've no business being, and it's adding up.</summary>
        public bool Doubting { get => Me.Doubting; private set => Me.Doubting = value; }

        List<Vector3> _jobSpots = new List<Vector3>(), _privateSpots = new List<Vector3>();

        bool IsNear(List<Vector3> spots)
        {
            var at = States[Me.Id].Position;
            foreach (var spot in spots)
                if (Flat(spot - at).Length() < JobReach && Math.Abs(spot.Y - at.Y) < HouseLayout.StoryHeight * 0.6f) return true;
            return false;
        }

        /// <summary>Who they said they were from, or null if they just broke in.</summary>
        public string Company { get => Me.Company; private set => Me.Company = value; }

        /// <summary>The owner still believes it.</summary>
        public bool Undercover { get => Me.Undercover; private set => Me.Undercover = value; }

        /// <summary>They said they were from somewhere, and the owner knows better by now.</summary>
        public bool WasMade => Company != null && !Undercover;

        float _crimeAt { get => Me.CrimeAt; set => Me.CrimeAt = value; }
        float _watchedFor { get => Me.WatchedFor; set => Me.WatchedFor = value; }
        int _pocketed { get => Me.Pocketed; set => Me.Pocketed = value; }

        /// <summary>Before it starts. Nobody leaves the alarm on when they're expecting somebody.</summary>
        public void GoUndercover(string company)
        {
            (Company, Undercover, Disarmed) = (company, true, true);
            (WorkOrder, _jobSpots, _privateSpots) = (Rules.Undercover.WorkOrder(House, company), Rules.Undercover.JobSpots(House, company), Rules.Undercover.PrivateSpots(House));
        }

        /// <summary>Nobody who reads meters does this.</summary>
        public bool LooksBad => Held >= 0 || Time < _crimeAt + LooksBadFor || (MyFlags & RobberFlags.Swinging) != 0 ||
            (MyFlags & (RobberFlags.Airborne | RobberFlags.Crouched)) == (RobberFlags.Airborne | RobberFlags.Crouched);

        void RunCover(float dt)
        {
            if (!Undercover || Visiting || Over) return;
            int pocketed = 0;
            for (int i = 0; i < House.Loot.Count; i++)
                if (StateOf(EntityKind.Loot, i) == LootState.Pocketed) pocketed++;
            if (pocketed > _pocketed) _crimeAt = Time;
            _pocketed = pocketed;
            bool watched = OwnerIsWatching, atJob = AtTheJob;
            Doubting = watched && !LooksBad && !Checking && !atJob;
            if (Doubting) Doubt = Math.Min(1, Doubt + dt / (IsNear(_privateSpots) ? PrivateDoubtIn : DoubtIn));
            else if (!watched || atJob) Doubt = Math.Max(0, Doubt - dt / ForgetIn);
            if (PoliceTake == null) return; // the server has the last word on who saw what
            _watchedFor = LooksBad && watched ? _watchedFor + dt : 0;
            if (_watchedFor >= SureIn) BlowCover();
            else if (Doubt >= 1) BlowCover("The owner stopped believing the uniform");
        }

        /// <summary>Their back isn't turned, and nothing's in the way.</summary>
        bool OwnerIsWatching
        {
            get
            {
                if (!OtherIn || IsOtherDown || !OwnerCanSee) return false;
                var way = States[Me.Id].Position + Vector3.UnitY - Other.Position - Vector3.UnitY * OtherEye;
                return Vector3.Dot(Vector3.Normalize(way), Facing(Other)) > 0.5f;
            }
        }

        void BlowCover(string why = "The owner saw through the uniform")
        {
            if (!Undercover) return;
            (Undercover, Spotted) = (false, true);
            Write(why);
        }

        /// <summary>The server says the owner's seen enough.</summary>
        public void HearMade()
        {
            if (Company != null) (Undercover, Spotted) = (false, true);
        }
    }
}
