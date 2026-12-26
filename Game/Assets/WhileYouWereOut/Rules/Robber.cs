using System;
using System.Collections.Generic;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// One burglar in a break-in: what's theirs alone, as opposed to the house's. A break-in has a list of them. For now there's only
    /// ever the one, and BreakIn's own names for these all mean that one. (Issue 34, step 3 of docs/plan-shared-world.md)
    /// </summary>
    public sealed class Robber
    {
        /// <summary>Where they are in the break-in's States.</summary>
        public int Id;

        /// <summary>Whose they are, on the server. Nobody's own game needs to know.</summary>
        public long Account;

        /// <summary>
        /// Only in to buy something, or round to see somebody. Nothing in there hurts them, and nobody's after them, till the first thing
        /// they do that nobody does in a shop. (docs/plan-seamless.md, step 1)
        /// </summary>
        public bool Customer;

        /// <summary>Why they can't rob the place they're in, or null if they could.</summary>
        public string Barred;

        /// <summary>It's theirs, or they've been let in, so none of the doors are locked to them.</summary>
        public bool HasKey;

        /// <summary>They walked here. There's no van of theirs outside.</summary>
        public bool OnFoot;

        /// <summary>They get in their van and drive it off the lot, and don't leave the moment they touch it. The server says who. (DriveAway)</summary>
        public bool DrivesAway;

        /// <summary>Somebody else has the crew's van, so they only ride in it.</summary>
        public bool RidesAlong;

        /// <summary>They drove off with the police after them. Nobody else in there did. (Getaway)</summary>
        public bool Pursued;

        /// <summary>Which seat of the van they're in, with 0 the driver's, or -1.</summary>
        public int Seat = -1;

        /// <summary>When they stopped being a customer, by the house's clock, or -1.</summary>
        public float TurnedAt = -1;

        /// <summary>How long the clerk's been wondering about them.</summary>
        public float Suspicion;

        /// <summary>The last spot they stood that had a floor under it, for a customer who walks into a pit.</summary>
        public System.Numerics.Vector3? Firm;

        /// <summary>Dead burglars' tools they've picked up in here, in case their game goes quiet.</summary>
        public readonly List<ToolPile> PickedUp = new List<ToolPile>();

        /// <summary>What they're wearing, so everybody else in there sees it. (Issue 34 gaps)</summary>
        public string Outfit = "";

        /// <summary>The piece their can of paint's set to, and one more, or 0. (0.8.11)</summary>
        public int Can;

        /// <summary>They've got a phone to their ear. (0.8.11)</summary>
        public bool OnPhone;

        /// <summary>How far along their own game is. The house's clock is the furthest along anybody is. (Step 3.2)</summary>
        public float Time;

        /// <summary>How it went for them, which isn't how it went for anyone else in there.</summary>
        public Outcome Outcome;
        public string CauseOfDeath;

        /// <summary>Gone off the street, or out of the house by some other way. Their slot stays, so nobody else's moves.</summary>
        public bool Left;

        /// <summary>Loot that's been in their hands, pockets or van. Only theirs counts as stolen by them.</summary>
        public readonly HashSet<int> Took = new HashSet<int>();

        /// <summary>They died or got arrested, but the van's their crew's, so what they'd put in it still counts. (Crews)</summary>
        public bool VanKept;

        // How much the dog and the police want them, out of everybody in there, and how fast they were going last. (Step 3.3)
        public float DogThreat, CopThreat, Speed;
        public int TimesBitten;

        // What the police know of them. The arrays have a place for each cop. (docs/plan-cops.md)
        public readonly bool[] CopSees = new bool[BreakIn.MostCops], CopHears = new bool[BreakIn.MostCops];
        public readonly float[] CopSure = new float[BreakIn.MostCops], CopLooksAt = new float[BreakIn.MostCops];
        public System.Numerics.Vector3 LastKnown;
        public float KnownAt, ShovedCopAt = -99;
        public bool CopsKnow;
        public int ShovedCops;

        public readonly Dictionary<string, int> Tools = new Dictionary<string, int>();

        /// <summary>How much fits on their belt. It's more with a rack in their van. (0.9)</summary>
        public int ToolRoom = Toolbelt.Room;

        /// <summary>The loot in their hands, or -1.</summary>
        public int Held = -1;

        /// <summary>Safes and the like they've felt inside, and cardboard they've picked up and so know about.</summary>
        public readonly HashSet<int> Checked = new HashSet<int>(), FoundOut = new HashSet<int>();

        /// <summary>Which crew they're in, the same number for all of them, or 0. Crewmates help each other up. (Crews)</summary>
        public int Crew;
        public int Helping = -1; // who they're helping up, as a place in Robbers
        public float HelpingSince;

        public bool NoticedInside, Spotted;

        /// <summary>They've set foot in the house, and they've done something to it or taken something. Neither, and they left it alone. (0.9)</summary>
        public bool WentIn, Touched;

        public float DownUntil, Breath;
        public bool InGas, InSmoke;
        public float MaskLeft;

        /// <summary>When they got to the van, by their own clock, or -1 if they aren't at it.</summary>
        public float ByVanAt = -1;

        // From a fake safe. (Issue 38)
        public bool Glittered;
        public float MousetrapUntil = -1;

        // What they've eaten. (Issue 26)
        public readonly float[] FedUntil = new float[Enum.GetValues(typeof(Buff)).Length], FedHow = new float[Enum.GetValues(typeof(Buff)).Length];
        public float PoliceLate;

        // Going in as somebody from a company.
        public float Doubt;
        public string WorkOrder, Company;
        public bool Doubting, Undercover;
        public float CrimeAt = -99, WatchedFor;
        public int Pocketed;
    }
}
