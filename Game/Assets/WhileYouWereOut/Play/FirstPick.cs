using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Once the first night's over, he picks somebody out for them: one of our own houses, with as little in it to be scared of as
    /// there is. It's on the compass and the map until they've got away with something, from there or from anywhere.
    /// </summary>
    public sealed class FirstPick
    {
        const float LookEvery = 2; // seconds, while there's nowhere to point at

        readonly string _key;
        Neighborhood _street; // it's made again now and then, and somebody might have moved in
        int _lot = -1;
        float _next;

        FirstPick(string key) => _key = key;

        static string KeyOf(OnlineHouse home) => "FirstPick." + (home?.Id ?? "offline");

        /// <summary>From now on they're after their first real house.</summary>
        public static void Begin(OnlineHouse home) => PlayerPrefs.SetInt(KeyOf(home), 1);

        /// <summary>Null for anybody who isn't after one.</summary>
        public static FirstPick For(OnlineHouse home) => PlayerPrefs.GetInt(KeyOf(home), 0) == 1 ? new FirstPick(KeyOf(home)) : null;

        /// <summary>They've got away with something, so they can find their own.</summary>
        public void End()
        {
            PlayerPrefs.DeleteKey(_key);
            PlayerPrefs.Save();
        }

        /// <summary>The house he means on this street, or null.</summary>
        public Neighborhood.Lot On(Neighborhood street) => street && street == _street && _lot >= 0 && _lot < street.Lots.Count && IsOpen(street.Lots[_lot]) ? street.Lots[_lot] : null;

        static bool IsOpen(Neighborhood.Lot lot) => lot.Neighbor == null && lot.CanRob && lot.House.Business == null && lot.Closed == null;

        /// <summary>Every frame out on the street. He finds them another one if that one's no good any more.</summary>
        public void Run(Neighborhood street, Vector3 at, int today, float hour, Tips tips)
        {
            if (!street || On(street) != null || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + LookEvery;
            var open = street.Lots.Where(IsOpen).Select(l => (street.NumberOf(l), Vector3.Distance(at, l.Doorstep)));
            (_street, _lot) = (street, StandIns.Easiest(open, today, hour) ?? -1);
            if (!(On(street) is { } lot)) return;
            tips.Once("pick." + lot.Address, $"Ready for a real one? Try {lot.Address}. It's on your compass, and on your map. That's {Keys.Name(Act.Map)}.");
            tips.Once("pick.how", StandIns.Nasty(lot.House) == 0 ? "No traps in there that I've heard of. There's a camera, though, and an alarm. Park right outside."
                : "Watch your step in there. Somebody's put a trap or two down. Park right outside.");
            tips.Once("pick.new", "And skip anybody who's just moved in. They're insured, so you'd come away with next to nothing.");
        }
    }
}
