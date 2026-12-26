using System;
using System.Collections.Generic;
using System.Linq;

namespace WhileYouWereOut.Rules
{
    /// <summary>What one of the neighbors has on a player: nothing, what somebody else told them, or they saw it themselves.</summary>
    public enum Knowing { Nothing, Told, Saw }

    /// <summary>
    /// Whose face the people who live here would know, and until when. Each house remembers for itself, by lot, and it only ever comes from
    /// somebody who got a good look at a burglar with no ski mask on. (docs/plan-people.md, step 4)
    /// </summary>
    public sealed class Memories
    {
        /// <summary>One real day, and three for the house that was robbed. In seconds.</summary>
        public const long Lasts = 24 * 60 * 60;
        public const int RobbedLasts = 3;

        /// <summary>How close somebody has to be to know a face again. Any further, and all they saw was a burglar.</summary>
        public const float KnowsFace = 14;

        const long WorthIt = 60 * 60; // it isn't written down again for less than another hour of it

        /// <summary>How long they remember for, next to usual. It's the one place to turn it down, or off, with 0.</summary>
        public float Scale = 1;

        readonly Dictionary<(int lot, long player), (bool saw, long until)> _kept = new Dictionary<(int, long), (bool, long)>();

        /// <summary>The house somebody on the sidewalk lives in, or -1 if they aren't from here. Those are gone by tomorrow, and don't remember anybody.</summary>
        public static int LotOf(int id) => id < 0 && id > -100000 ? -1 - id : -1;

        public Knowing Of(int lot, long player, long now) =>
            Scale > 0 && _kept.TryGetValue((lot, player), out var had) && had.until > now ? had.saw ? Knowing.Saw : Knowing.Told : Knowing.Nothing;

        /// <summary>Whether anybody at all would know them.</summary>
        public bool IsKnown(long player, long now) => Scale > 0 && _kept.Any(k => k.Key.player == player && k.Value.until > now);

        /// <summary>Somebody who lives there got a good look at them. True if that's news, and worth writing down.</summary>
        public bool See(int lot, long player, bool robbed, long now) =>
            lot >= 0 && player > 0 && Keep(lot, player, true, now + (long)(Lasts * (robbed ? RobbedLasts : 1) * Scale), now);

        /// <summary>
        /// Two of them stopped to talk, so each hears about whoever the other's seen. It's only passed on by somebody who was there, and it
        /// doesn't last any longer than it does for them. Everybody that's news about, and who to.
        /// </summary>
        public List<(int lot, long player)> Talk(int one, int other, long now)
        {
            var news = new List<(int, long)>();
            foreach (var ((lot, player), (saw, until)) in _kept.ToList())
            {
                int to = lot == one ? other : lot == other ? one : -1;
                if (to >= 0 && saw && until > now && Of(to, player, now) != Knowing.Saw && Keep(to, player, false, until, now)) news.Add((to, player));
            }
            return news;
        }

        bool Keep(int lot, long player, bool saw, long until, long now)
        {
            if (until <= now) return false;
            if (_kept.TryGetValue((lot, player), out var had) && had.until > now)
            {
                if (had.saw && !saw || had.saw == saw && until < had.until + WorthIt) return false;
                until = Math.Max(until, had.until);
            }
            _kept[(lot, player)] = (saw, until);
            return true;
        }

        /// <summary>It's all forgotten in time. True if anything was.</summary>
        public bool Fade(long now)
        {
            var over = _kept.Where(k => k.Value.until <= now).Select(k => k.Key).ToList();
            foreach (var key in over) _kept.Remove(key);
            return over.Count > 0;
        }

        /// <summary>Their account's gone.</summary>
        public void Forget(long player)
        {
            foreach (var key in _kept.Keys.Where(k => k.player == player).ToList()) _kept.Remove(key);
        }

        // To write down, and to read back

        public (bool saw, long until) this[int lot, long player] => _kept[(lot, player)];
        public void Put(int lot, long player, bool saw, long until) => _kept[(lot, player)] = (saw, until);
    }
}
