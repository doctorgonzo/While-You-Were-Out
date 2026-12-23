using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// For whoever runs the server, from the pause screen or its own key: names on people and houses, and
    /// flying. On a server that's set to let them watch, also seeing into every house, and the wall of screens. The
    /// server decides what any of them get: these are only the switches.
    /// </summary>
    public sealed partial class AdminOptions
    {
        const string NamesKey = "admin_names";
        const float FarthestHouse = 70;

        readonly Prototype _game;
        readonly bool _canWatch;

        public bool Open { get; set; }
        public bool ShowsNames { get; private set; } = PlayerPrefs.GetInt(NamesKey, 0) == 1;

        /// <summary>It's off again the next time you play.</summary>
        public bool Flies { get; private set; }

        /// <summary>Houses come whole, with whoever's in them, and flying goes through walls. Off again the next time you play.</summary>
        public bool SeesIn { get; private set; }

        /// <summary>The wall of screens was asked for. Whoever opens it sets this back.</summary>
        public bool WantsWall { get; set; }

        public AdminOptions(Prototype game, OnlineHouse home) => (_game, _home, _canWatch) = (game, home, home.CanWatch);

        readonly OnlineHouse _home;

        int Rows => _canWatch ? 5 : 3;
        int PeopleRow => Rows - 1;
        static Rect Switch(int row, float w) => new Rect(LeftEdge(w), Top + row * 48, LeftWide, 40);

        /// <summary>One of the switches was clicked. False if it was anywhere else.</summary>
        public bool Click(float w)
        {
            if (_people != null) return ClickPeople(w);
            if (Switch(PeopleRow, w).Contains(Gui.Pointer)) LookAtPeople();
            else if (Switch(0, w).Contains(Gui.Pointer))
            {
                ShowsNames = !ShowsNames;
                PlayerPrefs.SetInt(NamesKey, ShowsNames ? 1 : 0);
            }
            else if (Switch(1, w).Contains(Gui.Pointer)) Flies = !Flies;
            else if (_canWatch && Switch(2, w).Contains(Gui.Pointer)) SeesIn = !SeesIn;
            else if (_canWatch && Switch(3, w).Contains(Gui.Pointer) && _game.Walker)
            {
                // There's nothing on the screens without it.
                SeesIn = true;
                WantsWall = true;
            }
            else return ClickTools(w);
            Sounds.PlayFlat("switch_flip");
            return true;
        }

        public void Draw(float w)
        {
            if (_people != null)
            {
                Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, 0.7f));
                DrawPeople(w);
                return;
            }
            // The rest of the screen's left alone, to see what comes of it.
            Gui.Fill(Whole(w), new Color(0.04f, 0.05f, 0.09f, 0.86f));
            Gui.Text(new Rect(LeftEdge(w), Top - 48, 400, 40), "Admin options", 26, Gui.Ink, TextAnchor.MiddleLeft, true);
            void Row(int row, string name, string state, bool on)
            {
                var area = Switch(row, w);
                Gui.Fill(area, new Color(1, 1, 1, area.Contains(Gui.Pointer) ? 0.16f : 0.08f));
                Gui.Text(new Rect(area.x + 16, area.y, 300, area.height), name, 17, Gui.Ink, TextAnchor.MiddleLeft);
                Gui.Text(new Rect(area.x, area.y, area.width - 16, area.height), state, 17, on ? Gui.Accent : Gui.Dim, TextAnchor.MiddleRight, true);
            }
            Row(0, "Names on people and houses", ShowsNames ? "On" : "Off", ShowsNames);
            Row(1, "Flying", Flies ? "On" : "Off", Flies);
            if (_canWatch)
            {
                Row(2, "See into every house", SeesIn ? "On" : "Off", SeesIn);
                Row(3, "Wall of screens", _game.Walker ? "Open" : "Out on the street", _game.Walker);
            }
            Row(PeopleRow, "Players", "Open", true);
            float y = Top + Rows * 48 + 10;
            var hints = new List<string>();
            if (Flies) hints.Add($"{KeyCaps.Of(Act.Jump)}up  {KeyCaps.Of(Act.Crouch)}down  {KeyCaps.Of(Act.Run)}faster, on the street");
            else hints.Add(ShowsNames ? "Look at any house to see whose it is" : "Nobody's name shows while that's off");
            hints.Add("The time's the same for everybody here");
            if (_canWatch) hints.Add("Players were told you can watch");
            foreach (string hint in hints)
            {
                KeyCaps.Line(new Rect(LeftEdge(w), y, LeftWide, 26), hint, 15, Gui.Dim, TextAnchor.MiddleLeft);
                y += 26;
            }
            KeyCaps.Line(new Rect(LeftEdge(w), Top + Tall - 26, LeftWide, 26), KeyCaps.Of(Act.Admin) + "or a click outside to go back", 15, Gui.Dim, TextAnchor.MiddleLeft);
            DrawTools(w);
        }

        /// <summary>The names, over whatever can be seen of the street from here.</summary>
        public void DrawNames(float w, Camera eyes)
        {
            if (!eyes) return;
            if (ShowsNames && _game.Passersby)
                foreach (var (name, at) in _game.Passersby.Names()) // crewmates have their own
                {
                    var spot = eyes.WorldToViewportPoint(at);
                    if (spot.z > 0.3f) Gui.Text(new Rect(spot.x * w - 200, (1 - spot.y) * 720 - 24, 400, 24), name, spot.z < 25 ? 18 : 14, Gui.Accent, TextAnchor.LowerCenter, true);
                }
            if ((ShowsNames || SeesIn) && LookedAt(eyes) is { Neighbor: { Name: { Length: > 0 } owner } } lot && (ShowsNames || lot.Watched != null))
                Gui.Text(new Rect(w / 2 - 300, 236, 600, 26), $"{(ShowsNames ? owner + "'s house, " : "")}{lot.Address}{(lot.Watched != null ? ". Somebody's in there" : "")}", 18, lot.Watched != null ? Gui.Bad : Gui.Accent, TextAnchor.MiddleCenter, true);
        }

        /// <summary>The nearest house in the middle of the view.</summary>
        Neighborhood.Lot LookedAt(Camera eyes)
        {
            if (!_game.Street || !_game.Walker) return null;
            Neighborhood.Lot found = null;
            float nearest = FarthestHouse;
            foreach (var lot in _game.Street.Lots)
            {
                if (lot.House.Rooms.Count == 0) continue;
                var from = lot.FromStreet(_game.Street.transform.InverseTransformPoint(eyes.transform.position));
                var way = Quaternion.Euler(0, -lot.Yaw, 0) * _game.Street.transform.InverseTransformDirection(eyes.transform.forward);
                var house = new Bounds(new Vector3(HouseLayout.LotSize / 2f, 3, HouseLayout.LotSize / 2f), new Vector3(HouseLayout.LotSize, 6, HouseLayout.LotSize));
                if (!house.IntersectRay(new Ray(from, way), out float away) || away >= nearest) continue;
                (found, nearest) = (lot, away);
            }
            return found;
        }
    }
}
