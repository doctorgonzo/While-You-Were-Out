using System;
using System.Collections.Generic;

namespace WhileYouWereOut.Rules
{
    /// <summary>What eating or drinking something does for a while. (Issue 26)</summary>
    public enum Buff { Fast, Handy, NightEyes, Lungs, Quiet, Loaded, BreathBack, Unseen, QuickUp }

    /// <summary>What each snack does: a buff for a while, the police held up, or a dog kept busy when it's thrown.</summary>
    public static class Food
    {
        public readonly struct Effect
        {
            public readonly (Buff buff, float seconds, float strength)[] Buffs;
            public readonly float PoliceLate, DogBusy; // seconds

            public Effect(float policeLate = 0, float dogBusy = 0, params (Buff, float, float)[] buffs) => (Buffs, PoliceLate, DogBusy) = (buffs, policeLate, dogBusy);

            public bool IsThrown => DogBusy > 0;
        }

        public static readonly Dictionary<string, Effect> Effects = new Dictionary<string, Effect>
        {
            ["drink_coffee_cup"] = new Effect(0, 0, (Buff.Fast, 30, 1.3f)),
            ["drink_soda_can"] = new Effect(0, 0, (Buff.Fast, 20, 1.15f)),
            ["drink_soda_cup"] = new Effect(0, 0, (Buff.Fast, 25, 1.15f)),
            ["drink_water_bottle"] = new Effect(0, 0, (Buff.Lungs, 60, 5)),
            ["drink_milkshake"] = new Effect(0, 0, (Buff.Quiet, 40, 1)),
            ["food_apple"] = new Effect(0, 0, (Buff.NightEyes, 60, 1)),
            ["food_candy_bar"] = new Effect(0, 0, (Buff.Handy, 45, 0.65f)),
            ["food_chips_bag"] = new Effect(0, 6),
            ["food_hotdog"] = new Effect(0, 15),
            ["food_donut"] = new Effect(10, 0),
            ["food_burger"] = new Effect(0, 0, (Buff.Loaded, 45, 1.3f)),
            ["food_burger_wrapped"] = new Effect(0, 0, (Buff.Loaded, 45, 1.3f)),
            ["food_fries"] = new Effect(0, 0, (Buff.BreathBack, 60, 3)),
            ["food_pizza_slice"] = new Effect(0, 0, (Buff.Unseen, 60, 0.7f)),
            ["food_pie_slice"] = new Effect(0, 0, (Buff.QuickUp, 60, 0.5f)),
            ["food_tray_meal"] = new Effect(0, 0, (Buff.Fast, 20, 1.15f), (Buff.Handy, 20, 0.8f)),
        };

        public static int IndexOf(string id) => Array.FindIndex(Toolbelt.Snacks, s => s.Id == id);
    }

    public sealed partial class BreakIn
    {
        float[] _fedUntil => Me.FedUntil;
        float[] _fedHow => Me.FedHow;
        float _policeLate { get => Me.PoliceLate; set => Me.PoliceLate = value; }

        public bool Fed(Buff buff) => Time < _fedUntil[(int)buff];

        /// <summary>Seconds left of it, or 0.</summary>
        public float FedFor(Buff buff) => Math.Max(0, _fedUntil[(int)buff] - Time);

        float Strength(Buff buff, float otherwise) => Fed(buff) ? _fedHow[(int)buff] : otherwise;

        /// <summary>How much faster they run.</summary>
        public float RunBoost => Strength(Buff.Fast, 1);

        /// <summary>How much faster they go with their hands full.</summary>
        public float CarryBoost => Strength(Buff.Loaded, 1);

        /// <summary>How long a saw or the picks take, as part of what they'd take otherwise.</summary>
        public float ToolTime => Strength(Buff.Handy, 1);

        public float SawTakes => SawTime * ToolTime;
        public float TorchTakes => SawTime * 2.5f * ToolTime;
        public float SmashTakes => 2.5f * ToolTime;
        public float PickTakes => PickTime * ToolTime;

        /// <summary>How long they can breathe gas before it gets them.</summary>
        public float BreathLimit => BreathSeconds + Strength(Buff.Lungs, 0);

        float DownFor => DownSeconds * Strength(Buff.QuickUp, 1);

        public bool CanEat(string id) => !Over && !HasBothHandsFull && !Proving && !IsStuck && !IsSnapped && Toolbelt.Find(id) is { IsSnack: true } && Toolbelt.Count(Tools, id) > 0 && Food.Effects.TryGetValue(id, out var e) && !e.IsThrown;

        /// <summary>Eats it or drinks it, there and then.</summary>
        public bool TryEat(string id)
        {
            if (!CanEat(id)) return false;
            Toolbelt.Add(Tools, id, -1);
            var effect = Food.Effects[id];
            foreach (var (buff, seconds, strength) in effect.Buffs)
            {
                int b = (int)buff;
                // Another of the same tops it up, and the stronger one wins. For these three, less is more.
                bool less = buff is Buff.Handy or Buff.Unseen or Buff.QuickUp;
                _fedHow[b] = !Fed(buff) ? strength : less ? Math.Min(_fedHow[b], strength) : Math.Max(_fedHow[b], strength);
                _fedUntil[b] = Math.Max(_fedUntil[b], Time + seconds);
            }
            if (effect.PoliceLate > 0)
            {
                if (AlarmAt >= 0 && PoliceAt < float.MaxValue) ComeAt(PoliceAt + effect.PoliceLate);
                else _policeLate += effect.PoliceLate;
            }
            Did?.Invoke($"eat {Food.IndexOf(id)}");
            return true;
        }
    }
}
