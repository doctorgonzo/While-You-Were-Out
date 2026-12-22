using System;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// The alarm's own wire, in a box on the outside of any house with an alarm panel. Cutting it is a gamble, and never the safe way in:
    /// the alarm can't call anybody after that, but half the time it's the wire going dead that does. The traps, cameras, dogs, and lights
    /// don't go through it. If the owner's paid to have it watched, it always calls. (docs/plan-phones.md, 0.8.11)
    /// </summary>
    public sealed partial class BreakIn
    {
        /// <summary>Seconds on your knees with the cutters, and how often the police hear about it.</summary>
        public const float WireTakes = 15, WireReported = 0.5f;

        /// <summary>From 0 up to 1, and under WireReported they're on their way. For the tests to say how it goes.</summary>
        public Func<float> WireLuck = () => (float)new Random().NextDouble();

        /// <summary>Somebody's cut it, tonight or before.</summary>
        public bool WireCut => Has(EntityKind.AlarmWire, 0) && StateOf(EntityKind.AlarmWire, 0) == FloorState.Cut;

        /// <summary>How long it takes to cut one of these, for the ones you have to kneel at. 0 for anything else.</summary>
        public static float CuttingTakes(EntityKind kind) => kind == EntityKind.PhoneLine ? LineTakes : kind == EntityKind.AlarmWire ? WireTakes : 0;

        void WireWasCut()
        {
            Write("The alarm went dead");
            Crime(3);
            // In time, if it hadn't got as far as calling. The same as the breaker box.
            if (AlarmAt >= 0 && !HasCalled) CallOffAlarm();
            // Only whoever's keeping the time knows how it went.
            if (PoliceTake is float take && (House.IsMonitored || WireLuck() < WireReported)) ComeQuietly(take);
        }
    }
}
