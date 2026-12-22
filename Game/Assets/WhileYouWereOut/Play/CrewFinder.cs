using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The compass across the top, which is always there, and finding the rest of your crew: everybody's on the compass, a name over each of them, the houses they've
    /// pointed out, and a map of the street on a key. (docs/plan-crews.md, stage 5)
    /// </summary>
    public sealed class CrewFinder
    {
        const float Across = 400, High = 30, Top = 8, Sees = 90; // degrees either side of straight ahead
        const float ThroughWalls = 30, FarthestTag = 130; // meters. Further than the first, they have to be somewhere you can see
        const float Feet = 3.28f, FarthestPing = 130;

        /// <summary>How far down the compass comes, for whatever goes under it.</summary>
        public const float Under = Top + High + 14;

        public bool MapUp { get; private set; }

        static bool InCrew(Passersby street) => street && street.Mates != null && street.Mates.Length > 0;

        /// <summary>Every frame. The street's how the houses are found, and canPoint is false where there's nothing to point at.</summary>
        public void Run(Neighborhood street, Passersby others, OnlineHouse home, Camera eyes, bool canMap, bool canPoint, System.Action<string, bool> tell)
        {
            if (!canMap || !street) MapUp = false;
            else if (Keys.Down(Act.Map))
            {
                MapUp = !MapUp;
                Sounds.PlayFlat(MapUp ? "map_open" : "map_close");
            }
            if (canPoint && street && eyes && home != null && InCrew(others) && Keys.Down(Act.Ping) && PointedAt(street, eyes) is { } lot) PointOut(others, home, street.NumberOf(lot), tell);
        }

        public bool Back()
        {
            if (!MapUp) return false;
            MapUp = false;
            Sounds.PlayFlat("map_close");
            return true;
        }

        static async void PointOut(Passersby others, OnlineHouse home, int lot, System.Action<string, bool> tell)
        {
            // Pointing at the same house again takes it back.
            Sounds.PlayFlat(System.Array.Exists(others.Pings, p => p.mine && p.lot == lot) ? "ping_off" : "ping");
            try
            {
                await home.PointOut(lot);
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                tell(Online.Explain(e), true);
            }
        }

        /// <summary>The nearest house in the middle of the view.</summary>
        static Neighborhood.Lot PointedAt(Neighborhood street, Camera eyes)
        {
            Neighborhood.Lot found = null;
            float nearest = FarthestPing;
            var at = street.transform.InverseTransformPoint(eyes.transform.position);
            var way = street.transform.InverseTransformDirection(eyes.transform.forward);
            const float lot = HouseLayout.LotSize;
            var house = new Bounds(new Vector3(lot / 2, 4, lot / 2), new Vector3(lot, 8, lot));
            foreach (var each in street.Lots)
            {
                var from = each.FromStreet(at);
                if (each.House.Rooms.Count == 0 || house.Contains(from)) continue; // whoever's right up against one is pointing at another
                if (!house.IntersectRay(new Ray(from, Quaternion.Euler(0, -each.Yaw, 0) * way), out float away) || away >= nearest) continue;
                (found, nearest) = (each, away);
            }
            return found;
        }

        /// <summary>Just over the roof of a house.</summary>
        static Vector3 Over(Neighborhood street, Neighborhood.Lot lot) =>
            street.transform.TransformPoint(lot.ToStreet(new Vector3(HouseLayout.LotSize / 2f, 5.5f, HouseLayout.LotSize / 2f)));

        public static string Far(float meters) => $"{Mathf.RoundToInt(meters * Feet / 5) * 5} ft";

        public void Draw(float w, Neighborhood street, Passersby others, Camera eyes)
        {
            if (!street || !eyes) return;
            bool inCrew = InCrew(others);
            var color = inCrew ? CrewScreen.ColorOf(others.CrewColor) : Gui.Palette.Pink;
            if (inCrew) DrawTags(w, street, others, eyes, color);
            DrawCompass(w, street, inCrew ? others : null, eyes, color);
            if (MapUp) DrawMap(w, street, others, eyes);
        }

        static void DrawTags(float w, Neighborhood street, Passersby others, Camera eyes, Color color)
        {
            var from = eyes.transform.position;
            foreach (var mate in others.Mates)
            {
                if (others.IsWithYou(mate) || others.WhereIs(mate) is not { } feet) continue;
                bool drives = mate.how == Passersby.Driving || mate.how == Passersby.Riding;
                var over = feet + Vector3.up * (drives ? 2.7f : 2.05f);
                float away = Vector3.Distance(from, over);
                if (away > FarthestTag || away > ThroughWalls && Physics.Linecast(from, over, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                Tag(w, eyes, over, mate.name, away < 25 ? 17 : 14, color);
            }
            foreach (var ping in others.Pings)
            {
                if (ping.lot >= street.Lots.Count) continue;
                var over = Over(street, street.Lots[ping.lot]);
                var spot = eyes.WorldToViewportPoint(over);
                if (spot.z < 0.3f) continue;
                Diamond(new Vector2(spot.x * w, (1 - spot.y) * 720), 9, color);
                Tag(w, eyes, over, street.Lots[ping.lot].Label, 14, color, -12);
            }
        }

        static void Tag(float w, Camera eyes, Vector3 at, string says, int size, Color color, float up = 0)
        {
            var spot = eyes.WorldToViewportPoint(at);
            if (spot.z > 0.3f) Gui.Text(new Rect(spot.x * w - 200, (1 - spot.y) * 720 - 24 + up, 400, 24), says, size, color, TextAnchor.LowerCenter, true);
        }

        static void DrawCompass(float w, Neighborhood street, Passersby others, Camera eyes, Color color)
        {
            var strip = new Rect(w / 2 - Across / 2, Top, Across, High);
            var back = Gui.Palette.Bg;
            back.a = 0.72f;
            Gui.Fill(strip, back);
            float facing = eyes.transform.eulerAngles.y;
            for (int each = 0; each < 360; each += 15)
            {
                float off = Mathf.DeltaAngle(facing, each + street.Turn);
                if (Mathf.Abs(off) > Sees - 3) continue;
                float x = strip.center.x + off / Sees * Across / 2;
                if (each % 90 == 0) Gui.Plain(new Rect(x - 20, strip.y, 40, High), "NESW".Substring(each / 90, 1), 15, Gui.Palette.Ink, TextAnchor.MiddleCenter, true);
                else Gui.Fill(new Rect(x - 1, strip.center.y - (each % 45 == 0 ? 5 : 3), 2, each % 45 == 0 ? 10 : 6), Gui.Palette.Faint);
            }
            if (!others) return; // nobody to find
            var from = eyes.transform.position;
            var said = new List<float>(); // where there's a distance already, so they never run into each other
            foreach (var ping in others.Pings)
                if (ping.lot < street.Lots.Count) Mark(Over(street, street.Lots[ping.lot]), null);
            foreach (var mate in others.Mates)
                if (!others.IsWithYou(mate) && others.WhereIs(mate) is { } at) Mark(at, mate.name, others.SaidBy(mate));

            void Mark(Vector3 at, string name, string says = null)
            {
                var to = at - from;
                to.y = 0;
                float off = Mathf.DeltaAngle(facing, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                bool behind = Mathf.Abs(off) > Sees;
                float x = strip.center.x + Mathf.Clamp(off / Sees, -1, 1) * (Across / 2 - 11);
                var middle = new Vector2(x, strip.center.y);
                var ink = color;
                if (behind) ink.a = 0.65f; // turn that way
                if (name == null) Diamond(middle, 9, ink);
                else
                {
                    Gui.Fill(new Rect(x - 9, middle.y - 9, 18, 18), ink);
                    Gui.Plain(new Rect(x - 12, middle.y - 10, 24, 20), name.Substring(0, 1).ToUpperInvariant(), 13, Gui.Palette.Bg, TextAnchor.MiddleCenter, true);
                }
                if (says != null)
                {
                    said.Add(x);
                    Gui.Text(new Rect(x - 80, strip.yMax - 1, 160, 18), says, 13, color, TextAnchor.UpperCenter, true);
                    return;
                }
                if (said.Any(there => Mathf.Abs(there - x) < 44)) return;
                said.Add(x);
                Gui.Text(new Rect(x - 40, strip.yMax - 1, 80, 16), Far(to.magnitude), 11, Gui.Dim, TextAnchor.UpperCenter);
            }
        }

        static void Diamond(Vector2 at, float half, Color color)
        {
            for (float y = -half; y < half; y += 2)
            {
                float wide = half - Mathf.Abs(y + 1);
                Gui.Fill(new Rect(at.x - wide, at.y + y, wide * 2, 2), color);
            }
        }

        // The map

        const float MapSide = 560, MapMeters = 230;
        static readonly Color Grass = new Color32(0x1f, 0x2b, 0x27, 255), Tarmac = new Color32(0x4a, 0x50, 0x62, 255), Roof = new Color32(0x36, 0x40, 0x50, 255);

        /// <summary>From above, north at the top, with you in the middle.</summary>
        static void DrawMap(float w, Neighborhood street, Passersby others, Camera eyes)
        {
            var frame = new Rect(w / 2 - MapSide / 2, 88, MapSide, MapSide);
            Gui.Shadow(frame, 6);
            Gui.Bevel(new Rect(frame.x - 6, frame.y - 6, frame.width + 12, frame.height + 12), Gui.Palette.Panel);
            Gui.Fill(frame, Grass);
            var you = Local(eyes.transform.position);
            const float scale = MapSide / MapMeters;
            int perSide = (street.Lots.Count + 1) / 2;
            foreach (var (from, to) in Road.Straights(perSide, 40))
            {
                // A little past both ends, so the bends join up.
                Vector2 a = Spot(Road.At(from, 0)), b = Spot(Road.At(to, 0));
                float half = Road.Half * scale, more = (Road.Bend + Road.Half) * scale;
                bool across = Mathf.Abs(a.x - b.x) > Mathf.Abs(a.y - b.y);
                Paint(across ? new Rect(Mathf.Min(a.x, b.x) - more, a.y - half, Mathf.Abs(a.x - b.x) + more * 2, half * 2)
                    : new Rect(a.x - half, Mathf.Min(a.y, b.y) - more, half * 2, Mathf.Abs(a.y - b.y) + more * 2), Tarmac);
            }
            bool inCrew = InCrew(others);
            var color = inCrew ? CrewScreen.ColorOf(others.CrewColor) : Gui.Palette.Pink;
            for (int i = 0; i < street.Lots.Count; i++)
            {
                var lot = street.Lots[i];
                var at = Spot(Road.OutOfLot(i, HouseLayout.LotSize / 2f, HouseLayout.LotSize / 2f));
                if (lot.House.Rooms.Count == 0 || !Near(at, 20)) continue;
                float side = HouseLayout.LotSize * 0.7f * scale;
                var house = new Rect(at.x - side / 2, at.y - side / 2, side, side);
                bool job = inCrew && others.Mates.Any(m => m.job == i + 1);
                Paint(house, lot.IsMine ? Gui.Palette.Pink : job ? color : lot.House.Business != null ? Gui.Palette.Faint : Roof);
                if (job && Near(at, -20)) Gui.Outline(new Rect(house.x - 4, house.y - 4, side + 8, side + 8), color, 2);
            }
            for (int name = 0; name * Road.PerBlock < perSide; name++)
            {
                var at = Spot(Road.At(Road.PlotStart(name * Road.PerBlock) + Road.PerBlock * Road.Plot / 2, 0));
                Words(at, Road.NameOf(name), 12, Gui.Palette.Dim, !Road.RunsEastWest(name));
            }
            if (street.Storage) Words(Spot(Road.At(-StorageLot.Length / 2, Road.ToLot + 4)), "Storage", 12, Gui.Palette.Gold, false);
            if (inCrew)
            {
                foreach (var ping in others.Pings)
                {
                    if (ping.lot >= street.Lots.Count) continue;
                    var at = Edge(Spot(Road.OutOfLot(ping.lot, HouseLayout.LotSize / 2f, HouseLayout.LotSize / 2f)));
                    Diamond(at, 9, color);
                    Words(at + Vector2.down * 17, street.Lots[ping.lot].Address, 12, color, false);
                }
                foreach (var mate in others.Mates)
                {
                    if (string.IsNullOrEmpty(mate.how)) continue;
                    var van = Spot(Road.At(mate.vanX, mate.vanZ));
                    if (Near(van, 0) && mate.how != Passersby.Driving) Paint(new Rect(van.x - 5, van.y - 3, 10, 6), color);
                    if (others.WhereIs(mate) is not { } feet) continue;
                    var at = Edge(Spot(Flat(Local(feet))));
                    Gui.Fill(new Rect(at.x - 6, at.y - 6, 12, 12), Gui.Palette.Bg);
                    Gui.Fill(new Rect(at.x - 5, at.y - 5, 10, 10), color);
                    Words(at + Vector2.up * 15, mate.name, 13, color, false);
                }
            }
            // You, pointing the way you're looking.
            var middle = frame.center;
            Turned(middle, eyes.transform.eulerAngles.y - street.Turn, () =>
            {
                Gui.Arrow(new Rect(middle.x - 11, middle.y - 11, 22, 22), 1, Gui.Palette.Bg);
                Gui.Arrow(new Rect(middle.x - 8, middle.y - 8, 16, 17), 1, Color.white);
            });
            Gui.Plain(new Rect(frame.xMax - 30, frame.y + 4, 24, 20), "N", 14, Gui.Palette.Ink, TextAnchor.MiddleCenter, true);
            KeyCaps.Line(new Rect(frame.x, frame.yMax + 8, frame.width, 26), KeyCaps.Of(Act.Map) + "close" + (inCrew ? "     " + KeyCaps.Of(Act.Ping) + "point out a house" : ""), 14, Gui.Dim, TextAnchor.MiddleCenter);

            Vector3 Local(Vector3 world) => street.transform.InverseTransformPoint(world);
            System.Numerics.Vector2 Flat(Vector3 p) => new System.Numerics.Vector2(p.x, p.z);
            Vector2 Spot(System.Numerics.Vector2 p) => frame.center + new Vector2(p.X - you.x, you.z - p.Y) * scale;
            bool Near(Vector2 p, float over) => p.x > frame.x - over && p.y > frame.y - over && p.x < frame.xMax + over && p.y < frame.yMax + over;
            Vector2 Edge(Vector2 p) => new Vector2(Mathf.Clamp(p.x, frame.x + 12, frame.xMax - 12), Mathf.Clamp(p.y, frame.y + 12, frame.yMax - 26));
            void Paint(Rect r, Color ink) // only as much of it as is on the map
            {
                var on = Rect.MinMaxRect(Mathf.Max(r.x, frame.x), Mathf.Max(r.y, frame.y), Mathf.Min(r.xMax, frame.xMax), Mathf.Min(r.yMax, frame.yMax));
                if (on.width > 0 && on.height > 0) Gui.Fill(on, ink);
            }
            void Words(Vector2 at, string says, int size, Color ink, bool sideways)
            {
                float half = Gui.Measure(says, size, true).x / 2;
                if (!Near(at, -10)) return;
                if (sideways && (at.y - half < frame.y || at.y + half > frame.yMax)) return;
                if (!sideways) at.x = Mathf.Clamp(at.x, frame.x + half + 4, frame.xMax - half - 4);
                if (sideways) Turned(at, -90, () => Gui.Text(new Rect(at.x - 150, at.y - 10, 300, 20), says, size, ink, TextAnchor.MiddleCenter, true));
                else Gui.Text(new Rect(at.x - 150, at.y - 10, 300, 20), says, size, ink, TextAnchor.MiddleCenter, true);
            }
        }

        /// <summary>Draws something turned around a spot. GUIUtility's own way of doing it gets lost when the screen's been scaled.</summary>
        static void Turned(Vector2 about, float degrees, System.Action draw)
        {
            var was = GUI.matrix;
            GUI.matrix = was * Matrix4x4.Translate(about) * Matrix4x4.Rotate(Quaternion.Euler(0, 0, degrees)) * Matrix4x4.Translate(-about);
            draw();
            GUI.matrix = was;
        }
    }
}
