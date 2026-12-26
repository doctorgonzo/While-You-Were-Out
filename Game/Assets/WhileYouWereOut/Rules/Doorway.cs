using System;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// One go at a door, from a hand on the handle to it opening, or not. The server has to be asked, and the house has to be built, and
    /// this covers for the wait: most of the time it's over before the handle's done turning. After that the door sticks. Nobody's held
    /// still while it does, so they can walk off, and that calls it off. (docs/plan-one-body.md, step 3d)
    /// </summary>
    public sealed class Doorway
    {
        public enum Is
        {
            Asking, Sticking,
            Open, Refused, CalledOff, // it's over
        }

        public const float TurnTakes = 0.35f, SticksAfter = 0.5f, SpringsBack = 0.2f;

        /// <summary>This far from the door, they've let go of it. It's further than they can reach one from, or it'd be let go of at once.</summary>
        public const float LetsGo = 3.4f;

        const float RattleEvery = 0.55f, RattleLasts = 0.3f, RattlesBy = 0.18f, Shakes = 38;
        const int ShoulderEvery = 3; // rattles

        bool? _yes;
        float _over; // how long it's been over

        public Is Now { get; private set; } = Is.Asking;

        /// <summary>Why it wouldn't open, or null.</summary>
        public string Why { get; private set; }

        /// <summary>How long they've been at it.</summary>
        public float Since { get; private set; }

        public bool IsOver => Now is Is.Open or Is.Refused or Is.CalledOff;

        /// <summary>How many times it's been rattled, for the sound of it.</summary>
        public int Rattles { get; private set; }

        /// <summary>Every so often it's a shoulder instead.</summary>
        public bool IsShoulder => Rattles > 0 && Rattles % ShoulderEvery == 0;

        /// <summary>Which rattle this is, leaving the shoulders out. They get harder as they go. (Sound brief 29)</summary>
        public int Harder => Rattles - Rattles / ShoulderEvery;

        /// <summary>How far the handle's turned, from 0 to 1.</summary>
        public float Handle
        {
            get
            {
                float t = Math.Clamp(Since / TurnTakes, 0, 1), turned = t * t * (3 - 2 * t);
                if (Now is Is.Refused or Is.CalledOff) return _from * Math.Max(0, 1 - _over / SpringsBack);
                if (Now != Is.Sticking) return turned;
                float into = (Since - SticksAfter) % RattleEvery;
                return into > RattleLasts ? 1 : 1 - RattlesBy * (1 - into / RattleLasts) * MathF.Abs(MathF.Sin(into * Shakes));
            }
        }
        float _from; // where the handle was when they let go of it

        /// <summary>
        /// It's settled: the house is ready to walk into, or it isn't going to happen, and why. False if nobody's at the door any more,
        /// and then whatever was started has to be called off.
        /// </summary>
        public bool Answer(bool yes, string why = null)
        {
            if (IsOver || _yes != null) return false;
            (_yes, Why) = (yes, yes ? null : why);
            return true;
        }

        /// <summary>A bit later, with them this far from the door.</summary>
        public Is Run(float dt, float away)
        {
            if (IsOver)
            {
                _over += dt;
                return Now;
            }
            Since += dt;
            if (away > LetsGo) return End(Is.CalledOff);
            // However quick the answer is, the handle's turned first.
            if (_yes is { } yes && Since >= TurnTakes) return End(yes ? Is.Open : Is.Refused);
            if (Since < SticksAfter) return Now;
            Now = Is.Sticking;
            Rattles = 1 + (int)((Since - SticksAfter) / RattleEvery);
            return Now;
        }

        Is End(Is how)
        {
            _from = Handle;
            return Now = how;
        }
    }
}
