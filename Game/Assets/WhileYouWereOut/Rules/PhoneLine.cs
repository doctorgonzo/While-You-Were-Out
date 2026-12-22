using System;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The phone line into a house, and what cutting it does. Nothing in there calls out or rings until it's fixed. The alarm has its own
    /// wire, so it doesn't notice. Now and then the phone company does, and sends somebody round. (docs/plan-phones.md, 0.8.11)
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>Seconds on your knees with the cutters, how often somebody reports it, and how much longer than usual the police take over that.</summary>
        public const float LineTakes = 5, LineReported = 1 / 3f, LineSlower = 2;

        /// <summary>From 0 up to 1, and under LineReported it's been reported. For the tests to say how it goes.</summary>
        public Func<float> LineLuck = () => (float)new Random().NextDouble();

        float _quietAt = -1;
        bool _foundItDead;

        /// <summary>Somebody's cut it, tonight or before.</summary>
        public bool LineCut => Has(EntityKind.PhoneLine, 0) && StateOf(EntityKind.PhoneLine, 0) == FloorState.Cut;

        /// <summary>The police are on their way without a siren, and nobody in there knows it. An alarm going off as well puts an end to that. A clerk has no alarm, only a phone.</summary>
        public bool QuietPolice => (AlarmAt < 0 || HasClerk) && PoliceAt < float.MaxValue && PoliceAt == _quietAt;

        /// <summary>Close enough to the box, while it's still in one piece, for anybody to see what they're up to.</summary>
        bool IsAtBox(Vector3 feet) => IsAt(EntityKind.PhoneLine, feet) || IsAt(EntityKind.AlarmWire, feet);

        bool IsAt(EntityKind box, Vector3 feet) => Has(box, 0) && StateOf(box, 0) != FloorState.Cut && Flat(States[Id(box, 0)].Position - feet).Length() < AtWork;

        void LineWasCut()
        {
            Write("The phone line went dead");
            Crime(3);
            // Only whoever's keeping the time knows how it went.
            if (PoliceTake is float take && LineLuck() < LineReported) ComeQuietly(take * LineSlower);
        }

        /// <summary>Somebody's told the police, and nobody in there knows it.</summary>
        void ComeQuietly(float after)
        {
            float at = Time + after;
            _calledFor = Math.Min(_calledFor, at);
            if (at < PoliceAt) (PoliceAt, _quietAt, _radioed) = (at, at, true);
        }
    }
}
