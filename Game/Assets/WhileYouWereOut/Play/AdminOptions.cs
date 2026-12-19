using UnityEngine;
using UnityEngine.InputSystem;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// For whoever runs the server, from the pause screen: names over people's heads, whose house you're looking at, and
    /// flying. The names only come if the server agrees that's who you are.
    /// </summary>
    public sealed class AdminOptions
    {
        const string NamesKey = "admin_names";
        const float FarthestHouse = 70;

        readonly Prototype _game;

        public bool Open { get; set; }
        public bool ShowsNames { get; private set; } = PlayerPrefs.GetInt(NamesKey, 0) == 1;

        /// <summary>It's off again the next time you play.</summary>
        public bool Flies { get; private set; }

        public AdminOptions(Prototype game) => _game = game;

        static Rect Switch(int row, float w) => new Rect(w / 2 - 190, 290 + row * 52, 380, 42);

        /// <summary>One of the switches was clicked. False if it was anywhere else.</summary>
        public bool Click(float w)
        {
            if (Switch(0, w).Contains(Gui.Pointer))
            {
                ShowsNames = !ShowsNames;
                PlayerPrefs.SetInt(NamesKey, ShowsNames ? 1 : 0);
            }
            else if (Switch(1, w).Contains(Gui.Pointer)) Flies = !Flies;
            else return false;
            Sounds.PlayFlat("switch_flip");
            return true;
        }

        public void Draw(float w)
        {
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0, 0, 0, 0.7f));
            Gui.Text(new Rect(0, 215, w, 50), "Admin options", 32, Gui.Ink, TextAnchor.MiddleCenter, true);
            void Row(int row, string name, bool on)
            {
                var area = Switch(row, w);
                Gui.Fill(area, new Color(1, 1, 1, area.Contains(Gui.Pointer) ? 0.16f : 0.08f));
                Gui.Text(new Rect(area.x + 16, area.y, 300, area.height), name, 19, Gui.Ink, TextAnchor.MiddleLeft);
                Gui.Text(new Rect(area.x, area.y, area.width - 16, area.height), on ? "On" : "Off", 19, on ? Gui.Accent : Gui.Dim, TextAnchor.MiddleRight, true);
            }
            Row(0, "Names over people's heads", ShowsNames);
            Row(1, "Flying", Flies);
            Gui.Text(new Rect(0, 400, w, 28), Flies ? "Space up     Ctrl down     Shift faster     Only out on the street" : "Look at any house to see whose it is", 16, Gui.Dim, TextAnchor.MiddleCenter);
            Gui.Text(new Rect(0, 440, w, 28), "Click anywhere else to go back", 16, Gui.Dim, TextAnchor.MiddleCenter);
        }

        /// <summary>The names, over whatever can be seen of the street from here.</summary>
        public void DrawNames(float w, Camera eyes)
        {
            if (!eyes) return;
            if (ShowsNames && _game.Passersby)
                foreach (var (name, at) in _game.Passersby.Names())
                {
                    var spot = eyes.WorldToViewportPoint(at);
                    if (spot.z > 0.3f) Gui.Text(new Rect(spot.x * w - 200, (1 - spot.y) * 720 - 24, 400, 24), name, spot.z < 25 ? 18 : 14, Gui.Accent, TextAnchor.LowerCenter, true);
                }
            if (LookedAt(eyes) is { Neighbor: { Name: { Length: > 0 } owner } } lot)
                Gui.Text(new Rect(w / 2 - 300, 236, 600, 26), $"{owner}'s house, number {lot.Number}", 18, Gui.Accent, TextAnchor.MiddleCenter, true);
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
