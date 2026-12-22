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
        const float LetGoFor = 6;

        readonly Dictionary<int, float> _next = new Dictionary<int, float>(), _bark = new Dictionary<int, float>();
        Passersby _people;
        Neighborhood _street;
        OnlineHouse _home;
        float _nobodyOnIt;

        public static void Open(Passersby people, Neighborhood street, OnlineHouse home)
        {
            var bells = people.gameObject.AddComponent<PhoneBells>();
            (bells._people, bells._street, bells._home) = (people, street, home);
            street.Bells = bells;
        }

        void Update()
        {
            foreach (int place in _next.Keys.ToList())
                if (!_people.Rings(place)) _next.Remove(place);
            foreach (int place in _people.Ringing)
            {
                if (_next.TryGetValue(place, out float next) && Time.unscaledTime < next) continue;
                _next[place] = Time.unscaledTime + Phones.RingEvery;
                foreach (var at in PhonesAt(_street, place)) Sounds.Play(place == Phones.Booth ? "payphone_bell" : "phone_bell", at);
            }
            foreach (int place in _next.Keys) BarkInside(place);
            // You dropped it and got away. The other end's heard enough.
            _nobodyOnIt = _people.Call is { state: "talking" or "ringing" } && !PhoneBook.IsUp ? _nobodyOnIt + Time.unscaledDeltaTime : 0;
            if (_nobodyOnIt < LetGoFor) return;
            _nobodyOnIt = 0;
            HangUp();
        }

        /// <summary>How long since it started ringing there, if there's a dog barking at it, or null.</summary>
        public float? DogHears(int place) => _next.TryGetValue(place, out float next) && _people.DogAt(place) != null ? Phones.RingEvery - (next - Time.unscaledTime) : (float?)null;

        public bool Rings(int place) => _people.Rings(place);
        public bool IsClerkOnPhone(int place) => _people.IsClerkOnPhone(place);

        /// <summary>A dog you can't see is only a noise from somewhere in the house.</summary>
        void BarkInside(int place)
        {
            if (DogHears(place) is not { } since || Dogs.AtBell(since) != DogMode.Barking || place < 0 || place >= _street.Lots.Count) return;
            var lot = _street.Lots[place];
            if (lot.View && lot.View.DogIsOut || _bark.TryGetValue(place, out float next) && Time.unscaledTime < next) return;
            _bark[place] = Time.unscaledTime + UnityEngine.Random.Range(0.6f, 1.1f);
            Sounds.Play(DogBody.BarkOf(_people.DogAt(place)), _street.transform.TransformPoint(lot.ToStreet(new Vector3(HouseLayout.LotSize / 2f, 0.4f, HouseLayout.LotSize / 2f))));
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
