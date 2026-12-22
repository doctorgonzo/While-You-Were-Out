using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>The bells of whatever phones are ringing near you, heard from where they are. Every phone in a house goes at once. (docs/plan-phones.md, 0.8.11)</summary>
    public sealed class PhoneBells : MonoBehaviour
    {
        const float RingEvery = 4, LetGoFor = 6;

        readonly Dictionary<int, float> _next = new Dictionary<int, float>();
        Passersby _people;
        Neighborhood _street;
        OnlineHouse _home;
        float _nobodyOnIt;

        public static void Open(Passersby people, Neighborhood street, OnlineHouse home)
        {
            var bells = people.gameObject.AddComponent<PhoneBells>();
            (bells._people, bells._street, bells._home) = (people, street, home);
        }

        void Update()
        {
            foreach (int place in _next.Keys.ToList())
                if (!_people.Rings(place)) _next.Remove(place);
            foreach (int place in _people.Ringing)
            {
                if (_next.TryGetValue(place, out float next) && Time.unscaledTime < next) continue;
                _next[place] = Time.unscaledTime + RingEvery;
                foreach (var at in PhonesAt(_street, place)) Sounds.Play(place == Phones.Booth ? "payphone_bell" : "phone_bell", at);
            }
            // You dropped it and got away. The other end's heard enough.
            _nobodyOnIt = _people.Call is { state: "talking" or "ringing" } && !PhoneBook.IsUp ? _nobodyOnIt + Time.unscaledDeltaTime : 0;
            if (_nobodyOnIt < LetGoFor) return;
            _nobodyOnIt = 0;
            HangUp();
        }

        async void HangUp()
        {
            try
            {
                await _home.HangUpPhone();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                // It'll be tried again if it's still going.
            }
        }

        /// <summary>Where the sound comes from: every phone there, or the middle of a house nobody's shown you the inside of.</summary>
        public static List<Vector3> PhonesAt(Neighborhood street, int place)
        {
            var spots = new List<Vector3>();
            if (place == Phones.Booth) spots.Add(street.Payphone.position + Vector3.up * 1.4f);
            if (place < 0 || place >= street.Lots.Count) return spots;
            var lot = street.Lots[place];
            Vector3 Out(Vector3 p) => street.transform.TransformPoint(lot.ToStreet(p));
            if (lot.House != null)
                foreach (var thing in lot.House.Loot)
                    if (Catalog.IsPhone(thing.Id)) spots.Add(Out(thing.Position.ToUnity()));
            if (spots.Count == 0) spots.Add(Out(new Vector3(HouseLayout.LotSize / 2f, 1.4f, HouseLayout.LotSize / 2f)));
            return spots;
        }
    }
}
