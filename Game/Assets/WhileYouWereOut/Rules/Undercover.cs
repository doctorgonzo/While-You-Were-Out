using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    public static class Undercover
    {
        /// <summary>What a server says to a burglar who's pulled up at the wrong time. With a uniform, it's where the idea starts.</summary>
        public const string SomeonesHome = "Someone's home.";

        /// <summary>What they say at the door.</summary>
        public static string Excuse(string company) => company == "cable" ? "look at the line" : "read the meter";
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

        /// <summary>Who they said they were from, or null if they just broke in.</summary>
        public string Company { get; private set; }

        /// <summary>The owner still believes it.</summary>
        public bool Undercover { get; private set; }

        /// <summary>They said they were from somewhere, and the owner knows better by now.</summary>
        public bool WasMade => Company != null && !Undercover;

        float _crimeAt = -99, _watchedFor;
        int _pocketed;

        /// <summary>Before it starts. Nobody leaves the alarm on when they're expecting somebody.</summary>
        public void GoUndercover(string company) => (Company, Undercover, Disarmed) = (company, true, true);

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
            if (PoliceTake == null) return; // the server has the last word on who saw what
            _watchedFor = LooksBad && OwnerIsWatching ? _watchedFor + dt : 0;
            if (_watchedFor >= SureIn) BlowCover();
        }

        /// <summary>Their back isn't turned, and nothing's in the way.</summary>
        bool OwnerIsWatching
        {
            get
            {
                if (!OtherIn || IsOtherDown || !OwnerCanSee) return false;
                var way = States[0].Position + Vector3.UnitY - Other.Position - Vector3.UnitY * OtherEye;
                return Vector3.Dot(Vector3.Normalize(way), Facing(Other)) > 0.5f;
            }
        }

        void BlowCover()
        {
            if (!Undercover) return;
            (Undercover, Spotted) = (false, true);
            Write("The owner saw through the uniform");
        }

        /// <summary>The server says the owner's seen enough.</summary>
        public void HearMade()
        {
            if (Company != null) (Undercover, Spotted) = (false, true);
        }
    }
}
