using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>Everybody with an account on the server, with a button each for premium and for a ban.</summary>
    public sealed partial class AdminOptions
    {
        const int PeopleShown = 12;
        const float PersonHeight = 40, PeopleWide = 900;

        OnlineHouse.Crowd _people; // null unless the list's up
        int _from;
        long _sure;
        bool _asking;
        string _trouble = "";

        static Rect Person(int row, float w) => new Rect(w / 2 - PeopleWide / 2, 120 + row * PersonHeight, PeopleWide, PersonHeight - 5);
        static Rect GiftAt(Rect row) => new Rect(row.xMax - 290, row.y + 4, 150, row.height - 8);
        static Rect BanAt(Rect row) => new Rect(row.xMax - 130, row.y + 4, 120, row.height - 8);
        static Rect Earlier(float w) => new Rect(w / 2 - PeopleWide / 2, 620, 120, 30);
        static Rect Later(float w) => new Rect(w / 2 + PeopleWide / 2 - 120, 620, 120, 30);

        /// <summary>Whoever's on comes first, then the newest.</summary>
        IEnumerable<OnlineHouse.Somebody> Everybody => _people.people.OrderByDescending(p => p.on).ThenByDescending(p => p.id);

        /// <summary>Esc goes back to the switches first.</summary>
        public void Leave()
        {
            if (_people == null) Open = false;
            _people = null;
        }

        void LookAtPeople()
        {
            (_people, _from, _sure, _trouble) = (new OnlineHouse.Crowd(), 0, 0, "Looking...");
            Ask(null);
        }

        /// <summary>Does something, if there's anything to do, and looks again.</summary>
        async void Ask(Func<System.Threading.Tasks.Task> what)
        {
            if (_asking) return;
            _asking = true;
            try
            {
                if (what != null) await what();
                var found = await _home.People();
                if (_people != null) (_people, _trouble) = (found, "");
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                _trouble = e is Online.Refused ? e.Message : "Can't reach the server.";
            }
            finally
            {
                _asking = false;
            }
        }

        bool ClickPeople(float w)
        {
            var shown = Everybody.Skip(_from).Take(PeopleShown).ToList();
            for (int i = 0; i < shown.Count; i++)
            {
                var (person, row) = (shown[i], Person(i, w));
                if (GiftAt(row).Contains(Gui.Pointer)) Ask(() => _home.Gift(person.id, !person.gifted));
                else if (BanAt(row).Contains(Gui.Pointer))
                {
                    // Letting somebody back in does no harm. Throwing them out takes two clicks.
                    if (person.banned || _sure == person.id)
                    {
                        _sure = 0;
                        Ask(() => _home.Ban(person.id, !person.banned));
                    }
                    else _sure = person.id;
                }
                else continue;
                Sounds.PlayFlat("switch_flip");
                return true;
            }
            _sure = 0;
            if (_from > 0 && Earlier(w).Contains(Gui.Pointer)) _from -= PeopleShown;
            else if (_from + PeopleShown < _people.people.Length && Later(w).Contains(Gui.Pointer)) _from += PeopleShown;
            else if (!new Rect(w / 2 - PeopleWide / 2, 60, PeopleWide, 600).Contains(Gui.Pointer)) _people = null;
            return true;
        }

        void DrawPeople(float w)
        {
            Gui.Text(new Rect(0, 60, w, 40), _people.most > 0 ? $"Players: {_people.count} on now, room for {_people.most}" : "Players", 26, Gui.Ink, TextAnchor.MiddleCenter, true);
            int i = 0;
            foreach (var person in Everybody.Skip(_from).Take(PeopleShown))
            {
                var row = Person(i++, w);
                Gui.Fill(row, new Color(1, 1, 1, 0.08f));
                if (person.on) Gui.Fill(new Rect(row.x, row.y, 4, row.height), Gui.Accent);
                Gui.Text(new Rect(row.x + 16, row.y, 320, row.height), person.name, 18, person.banned ? Gui.Dim : Gui.Ink, TextAnchor.MiddleLeft);
                string since = DateTimeOffset.FromUnixTimeSeconds(person.joined).LocalDateTime.ToString("MMM d, yyyy");
                Gui.Text(new Rect(row.x + 350, row.y, 240, row.height), person.banned ? "Banned" : person.on ? "On now" : "Joined " + since, 16, person.banned ? Gui.Bad : Gui.Dim, TextAnchor.MiddleLeft);
                Gui.Button(GiftAt(row), person.gifted ? "Take premium back" : "Give premium", 14);
                Gui.Button(BanAt(row), person.banned ? "Let back in" : _sure == person.id ? "Really?" : "Ban", 14);
            }
            if (_from > 0) Gui.Button(Earlier(w), "Earlier", 15);
            if (_from + PeopleShown < _people.people.Length) Gui.Button(Later(w), "More", 15);
            string note = _trouble != "" ? _trouble : "A ban signs them out for good. Their house stays, and can still be robbed";
            Gui.Text(new Rect(0, 660, w, 26), note, 16, _trouble != "" && !_asking ? Gui.Bad : Gui.Dim, TextAnchor.MiddleCenter);
        }
    }
}
