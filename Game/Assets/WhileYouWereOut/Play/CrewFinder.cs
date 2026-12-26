using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The compass across the top, which is always there, with your own places on it, and finding the rest of your crew: everybody's on the
    /// compass, a name over each of them, the houses they've pointed out, and a map of the street on a key. (docs/plan-crews.md, stage 5)
    /// </summary>
    public sealed class CrewFinder
    {
        const float Across = 400, High = 30, Top = 8, Sees = 90; // degrees either side of straight ahead
        const float ThroughWalls = 30, FarthestTag = 130; // meters. Further than the first, they have to be somewhere you can see
        const float Feet = 3.28f, FarthestPing = 130;

        /// <summary>How far down the compass comes, for whatever goes under it.</summary>
        public const float Under = Top + High + 14;

        public bool MapUp { get; private set; }

        /// <summary>The house he's picked out for somebody new, or null.</summary>
        public Neighborhood.Lot Pick;

        // Where you last died: which lot, the spot on it, and whose street it was. It's a number because the street's made again now and then.
        (int lot, System.Numerics.Vector3 at, OnlineHouse home)? _body;

        /// <summary>You died here, so the compass points back to it until you've been.</summary>
        public void LeaveBody(int lot, System.Numerics.Vector3 at, OnlineHouse home) => _body = (lot, at, home);

        void LookForBody(Neighborhood street, OnlineHouse home, Camera eyes)
        {
            if (!(_body is { } body)) return;
            if (body.home != home) _body = null; // that was on another server
            else if (street && eyes && body.lot < street.Lots.Count
                && BreakIn.IsAtBody(body.at, street.Lots[body.lot].FromStreet(street.transform.InverseTransformPoint(eyes.transform.position)).ToRules())) _body = null;
        }

        static bool InCrew(Passersby street) => street && street.Mates != null && street.Mates.Length > 0;

        /// <summary>Every frame. The street's how the houses are found, and canPoint is false where there's nothing to point at.</summary>
        public void Run(Neighborhood street, Passersby others, OnlineHouse home, Camera eyes, bool canMap, bool canPoint, System.Action<string, bool> tell)
        {
            LookForBody(street, home, eyes);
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

        /// <summary>Van is where yours is, or null if you're in it.</summary>
        public void Draw(float w, Neighborhood street, Passersby others, Camera eyes, Vector3? van = null)
        {
            if (!street || !eyes) return;
            bool inCrew = InCrew(others);
            var color = inCrew ? CrewScreen.ColorOf(others.CrewColor) : Gui.Palette.Pink;
            if (inCrew) DrawTags(w, street, others, eyes, color);
            if (Pick != null) PointAt(w, street, Pick, eyes, Gui.Palette.Gold);
            DrawCompass(w, street, inCrew ? others : null, Pick, eyes, color,
                _body is { } body && body.lot < street.Lots.Count ? street.transform.TransformPoint(street.Lots[body.lot].ToStreet(body.at.ToUnity())) : (Vector3?)null, van);
            if (MapUp) DrawMap(w, street, others, Pick, eyes);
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
                if (ping.lot < street.Lots.Count) PointAt(w, street, street.Lots[ping.lot], eyes, color);
            }
        }

        /// <summary>
        /// A marker over a house, with what it's called and how far off it is. The farther away, the higher up, or it'd be level with the
        /// roof of whichever house is in the way, and look like it meant that one.
        /// </summary>
        static void PointAt(float w, Neighborhood street, Neighborhood.Lot lot, Camera eyes, Color color)
        {
            var over = Over(street, lot);
            float away = Vector3.ProjectOnPlane(over - eyes.transform.position, Vector3.up).magnitude;
            over.y = street.transform.position.y + (lot.House.Rooms.Count == 0 ? 0 : lot.House.Rooms.Max(r => r.Y) + 1) * HouseLayout.StoryHeight + Roofed + away * Rise;
            var spot = eyes.WorldToViewportPoint(over);
            if (spot.z < 0.3f) return;
            Gui.Draw(new Vector2(spot.x * w, (1 - spot.y) * 720), PingSide, "marker_ping", color);
            Tag(w, eyes, over, away > Arrived ? $"{lot.Label}, {Far(away)}" : lot.Label, 14, color, -12);
        }

        const float Roofed = 3.2f, Rise = 0.14f; // meters over the top floor, and more for every meter away

        static void Tag(float w, Camera eyes, Vector3 at, string says, int size, Color color, float up = 0)
        {
            var spot = eyes.WorldToViewportPoint(at);
            if (spot.z > 0.3f) Gui.Text(new Rect(spot.x * w - 200, (1 - spot.y) * 720 - 24 + up, 400, 24), says, size, color, TextAnchor.LowerCenter, true);
        }

        static void DrawCompass(float w, Neighborhood street, Passersby others, Neighborhood.Lot pick, Camera eyes, Color color, Vector3? body, Vector3? van)
        {
            var strip = new Rect(w / 2 - Across / 2, Top, Across, High);
            float facing = eyes.transform.eulerAngles.y;
            // One full turn goes all the way across the picture, from north to north, and half of that shows.
            if (Gui.Picture("compass_strip") is { } dial)
                GUI.DrawTextureWithTexCoords(strip, dial, new Rect(Mathf.Repeat((facing - street.Turn - Sees) / 360, 1), 0, Sees * 2 / 360, 1));
            var from = eyes.transform.position;
            var said = new List<float>(); // where there's a distance already, so they never run into each other
            // The nearest place is in front, and the crew's in front of all of them. Only what's ahead of you is on there, so the ends are for the crew.
            var places = Places(street).Select(p => (p.icon, p.even, at: Bearing(p.at, out float off, out float away), off, away))
                .Where(p => p.away > Arrived && Mathf.Abs(p.off) < Sees - 4).OrderByDescending(p => p.away).ToList();
            foreach (var place in places) Gui.Draw(new Vector2(place.at, strip.center.y), PlaceSide, place.icon, place.even ? Gui.Bad : Color.white);
            if (van is { } parked)
            {
                // You need it to get away, so it stays at the end of the strip when it's behind you.
                float x = Bearing(parked, out float off, out float away);
                if (away > Arrived)
                {
                    Gui.Draw(new Vector2(x, strip.center.y), PlaceSide, "compass_van", new Color(1, 1, 1, Mathf.Abs(off) > Sees ? 0.65f : 1));
                    SayHowFar(x, away);
                }
            }
            if (body is { } dead)
            {
                // It stays at the end of the strip when it's behind you, the same as the crew.
                float x = Bearing(dead, out float off, out float away);
                var ink = Gui.Bad;
                if (Mathf.Abs(off) > Sees) ink.a = 0.65f;
                Gui.Text(new Rect(x - 15, strip.y, 30, strip.height), "X", 24, ink, TextAnchor.MiddleCenter, true);
                SayHowFar(x, away);
            }
            if (pick != null) Mark(Over(street, pick), null, ink: Gui.Palette.Gold);
            if (others)
            {
                foreach (var ping in others.Pings)
                    if (ping.lot < street.Lots.Count) Mark(Over(street, street.Lots[ping.lot]), null);
                foreach (var mate in others.Mates)
                    if (!others.IsWithYou(mate) && others.WhereIs(mate) is { } at) Mark(at, mate.name, others.SaidBy(mate));
            }
            for (int i = places.Count - 1; i >= 0; i--) SayHowFar(places[i].at, places[i].away);

            float Bearing(Vector3 at, out float off, out float away)
            {
                var to = at - from;
                to.y = 0;
                away = to.magnitude;
                off = Mathf.DeltaAngle(facing, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                return strip.center.x + Mathf.Clamp(off / Sees, -1, 1) * (Across / 2 - 11);
            }

            void Mark(Vector3 at, string name, string says = null, Color? ink = null)
            {
                float x = Bearing(at, out float off, out float away);
                bool behind = Mathf.Abs(off) > Sees;
                var middle = new Vector2(x, strip.center.y);
                var tint = ink ?? color;
                if (behind) tint.a = 0.65f; // turn that way
                if (name == null) Gui.Draw(middle, PingSide, "marker_ping", tint);
                else Pin(middle + Vector2.down * 3, 32, name, tint);
                if (says != null)
                {
                    said.Add(x);
                    Gui.Text(new Rect(x - 80, strip.yMax - 1, 160, 18), says, 13, color, TextAnchor.UpperCenter, true);
                    return;
                }
                SayHowFar(x, away);
            }

            void SayHowFar(float x, float away)
            {
                if (said.Any(there => Mathf.Abs(there - x) < 44)) return;
                said.Add(x);
                Gui.Edged(new Rect(x - 40, strip.yMax - 1, 80, 16), Far(away), 11, Gui.Ink, TextAnchor.UpperCenter);
            }
        }

        const float PingSide = 26, PlaceSide = 26, Arrived = 13; // meters from the middle of a place, where there's no more need to point

        /// <summary>What's always on the compass: your house, any shops you own, self storage, and in red, anybody you've got to get even with. (0.8.11)</summary>
        static IEnumerable<(string icon, Vector3 at, bool even)> Places(Neighborhood street)
        {
            if (street.Storage) yield return ("compass_storage", street.transform.TransformPoint(street.Storage.Outside), false);
            foreach (var lot in street.Lots)
                if (lot.IsMine || lot.IsMyShop) yield return (lot.IsMine ? "compass_home" : "compass_shop", Over(street, lot), false);
                else if (lot.Neighbor is { Even: > 0 }) yield return ("compass_home", Over(street, lot), true);
        }

        /// <summary>A crewmate, with the first letter of their name where the face would be, which is what's at this spot.</summary>
        static void Pin(Vector2 face, float side, string name, Color color)
        {
            Gui.Draw(new Rect(face.x - side / 2, face.y - side * 25 / 64, side, side), "marker_crewmate", color);
            Gui.Plain(new Rect(face.x - 12, face.y - 10, 24, 20), name.Substring(0, 1).ToUpperInvariant(), Mathf.RoundToInt(side * 0.36f), Gui.Palette.Bg, TextAnchor.MiddleCenter, true);
        }

        // The map

        const float MapSide = 560, MapMeters = 230;
        const int ShopWords = 11;
        static readonly Color Grass = new Color32(0x1f, 0x2b, 0x27, 255), Tarmac = new Color32(0x4a, 0x50, 0x62, 255), Roof = new Color32(0x36, 0x40, 0x50, 255);

        /// <summary>From above, north at the top, with you in the middle.</summary>
        static void DrawMap(float w, Neighborhood street, Passersby others, Neighborhood.Lot pick, Camera eyes)
        {
            var frame = new Rect(w / 2 - MapSide / 2, 88, MapSide, MapSide);
            Gui.Shadow(frame, 6);
            Gui.Bevel(new Rect(frame.x - 6, frame.y - 6, frame.width + 12, frame.height + 12), Gui.Palette.Panel);
            Gui.Fill(frame, Grass);
            Gui.Draw(frame, "map_paper", Color.white);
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
            foreach (var side in Road.SidesFor(perSide).Prepend(Road.West))
            {
                for (float along = side.Starts; along <= side.Ends; along += 3)
                {
                    var at = Spot(Road.At(along, 0));
                    if (Near(at, 20)) Paint(new Rect(at.x - side.Half * scale, at.y - side.Half * scale, side.Half * 2 * scale, side.Half * 2 * scale), Tarmac);
                }
                if (!side.IsDeadEnd) continue;
                var end = Spot(Road.At(side.Ends, 0));
                if (Near(end, 20)) Paint(new Rect(end.x - Road.Turnaround * scale, end.y - Road.Turnaround * scale, Road.Turnaround * 2 * scale, Road.Turnaround * 2 * scale), Tarmac);
            }
            var jobs = new List<Vector2>();
            var shops = new List<(Vector2 at, string name, Color ink)>();
            for (int i = 0; i < street.Lots.Count; i++)
            {
                var lot = street.Lots[i];
                var at = Spot(Road.OutOfLot(i, HouseLayout.LotSize / 2f, HouseLayout.LotSize / 2f));
                if (lot.House.Rooms.Count == 0 || !Near(at, 20)) continue;
                float side = HouseLayout.LotSize * 0.7f * scale;
                var house = new Rect(at.x - side / 2, at.y - side / 2, side, side);
                if (lot.House.Business != null && Near(at, -10))
                {
                    string name = lot.IsMyShop ? "Your shop" : lot.House.Business.Name;
                    // Under the shop. On a street that runs up and down, it starts at the curb, or it'd be on top of the street's own name.
                    float away = at.x - Spot(Road.OutOfLot(i, HouseLayout.LotSize / 2f, 0)).x;
                    float over = Mathf.Abs(away) < 1 ? 0 : Mathf.Sign(away) * Mathf.Max(0, Gui.Measure(name, ShopWords, true).x / 2 - Mathf.Abs(away));
                    shops.Add((at + new Vector2(over, side / 2 + 7), name, lot.IsMyShop ? Gui.Palette.Pink : Gui.Palette.Ink));
                }
                bool job = inCrew && others.Mates.Any(m => m.job == i + 1);
                Paint(house, lot.IsMine ? Gui.Palette.Pink : lot.House.Business != null ? Gui.Palette.Faint : Roof);
                if (job && Near(at, -20)) jobs.Add(at);
                if (lot.Neighbor is { Even: > 0 } && Near(at, -10)) Gui.Text(new Rect(at.x - 20, at.y - 20, 40, 40), "X", 28, Gui.Bad, TextAnchor.MiddleCenter, true);
            }
            foreach (var at in jobs) Gui.Draw(at, 38, "map_job", color);
            for (int name = 0; name * Road.PerBlock < perSide; name++)
            {
                var at = Spot(Road.At(Road.PlotStart(name * Road.PerBlock) + Road.PerBlock * Road.Plot / 2, 0));
                Words(at, Road.NameOf(name), 12, Gui.Palette.Dim, !Road.RunsEastWest(name));
            }
            foreach (var (at, name, ink) in shops) Words(at, name, ShopWords, ink, false);
            foreach (var side in Road.SidesFor(perSide))
            {
                float along = side.Starts + side.Length / 2;
                Words(Spot(Road.At(along, 0)), side.Name, 11, Gui.Palette.Dim, Mathf.Abs(Mathf.Cos(Road.YawAt(along) * Mathf.Deg2Rad)) > 0.7f);
            }
            foreach (var (name, from, to) in Road.WestStreets)
            {
                if (name == Road.NameOf(0)) continue; // that's on there already
                float along = (from + to) / 2;
                Words(Spot(Road.At(along, 0)), name, 12, Gui.Palette.Dim, Mathf.Abs(Mathf.Cos(Road.YawAt(along) * Mathf.Deg2Rad)) > 0.7f);
            }
            foreach (var (name, lot) in new[] { ("City Hall", Road.CityHall), ("Police and jail", Road.Jail) })
                Words(Spot(new System.Numerics.Vector2((lot.x0 + lot.x1) / 2, (lot.z0 + lot.z1) / 2)), name, 12, Gui.Palette.Gold, false);
            foreach (var yard in street.Yards)
            {
                var lot = yard.transform.localPosition;
                Words(Spot(new System.Numerics.Vector2(lot.x, lot.z + Road.ToLot + 4)), yard.IsMine ? "Your storage" : "Storage", yard.IsMine ? 12 : 11, yard.IsMine ? Gui.Palette.Gold : Gui.Palette.Dim, false);
            }
            if (pick != null) PointTo(street.NumberOf(pick), Gui.Palette.Gold);
            if (inCrew)
            {
                foreach (var ping in others.Pings)
                {
                    if (ping.lot >= street.Lots.Count) continue;
                    PointTo(ping.lot, color);
                }
                foreach (var mate in others.Mates)
                {
                    if (string.IsNullOrEmpty(mate.how)) continue;
                    var van = Spot(Road.At(mate.vanX, mate.vanZ));
                    if (Near(van, 0) && mate.how != Passersby.Driving) Gui.Draw(van, 26, "map_van", color);
                    if (others.WhereIs(mate) is not { } feet) continue;
                    var at = Edge(Spot(Flat(Local(feet))));
                    Pin(at, 34, mate.name, color);
                    Words(at + Vector2.up * 28, mate.name, 13, color, false);
                }
            }
            // You, pointing the way you're looking.
            var middle = frame.center;
            Gui.Turned(middle, eyes.transform.eulerAngles.y - street.Turn, () =>
            {
                Gui.Draw(middle, 32, "map_you", Gui.Palette.Bg);
                Gui.Draw(middle, 26, "map_you", Color.white);
            });
            Gui.Plain(new Rect(frame.xMax - 30, frame.y + 4, 24, 20), "N", 14, Gui.Palette.Ink, TextAnchor.MiddleCenter, true);
            KeyCaps.Line(new Rect(frame.x, frame.yMax + 8, frame.width, 26), KeyCaps.Of(Act.Map) + "close" + (inCrew ? "     " + KeyCaps.Of(Act.Ping) + "point out a house" : ""), 14, Gui.Dim, TextAnchor.MiddleCenter);

            void PointTo(int lot, Color ink)
            {
                var at = Edge(Spot(Road.OutOfLot(lot, HouseLayout.LotSize / 2f, HouseLayout.LotSize / 2f)));
                Gui.Draw(at, PingSide, "marker_ping", ink);
                Words(at + Vector2.down * 17, street.Lots[lot].Address, 12, ink, false);
            }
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
                if (sideways) Gui.Turned(at, -90, () => Gui.Text(new Rect(at.x - 150, at.y - 10, 300, 20), says, size, ink, TextAnchor.MiddleCenter, true));
                else Gui.Text(new Rect(at.x - 150, at.y - 10, 300, 20), says, size, ink, TextAnchor.MiddleCenter, true);
            }
        }
    }
}
