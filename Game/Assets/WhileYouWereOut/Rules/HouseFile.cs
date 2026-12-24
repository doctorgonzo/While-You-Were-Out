using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace WhileYouWereOut.Rules
{
    /// <summary>Saves a house as text, one piece to a line, and reads it back.</summary>
    public static class HouseFile
    {
        const string Coal = "coal", Card = "card", RoofLights = "lights", Header = "house 1", Look = "look", PaintLine = "paint", PaperLine = "paper", FlooringLine = "flooring", Left = "left", Ajar = "ajar", Shop = "business", Own = "own", Dog = "dog", Called = "called", OpenDoors = "opendoors", DriveThru = "drivethru", WatchedAlarm = "alarmwatched", AlarmBox = "alarmbox";

        public static string Write(HouseLayout house)
        {
            var text = new StringBuilder(Header).Append('\n');
            void Line(string kind, params object[] values) =>
                text.Append(kind).Append(' ').Append(string.Join(" ", values.Select(Show))).Append('\n');

            foreach (var t in house.Floors) Line("floor", t);
            foreach (var t in house.Pits) Line("pit", t);
            foreach (var t in house.Plates) Line("plate", t);
            foreach (var t in house.ElectricFloors) Line("electric", t);
            foreach (var t in house.Trapdoors) Line("trapdoor", t);
            foreach (var t in house.Tripwires) Line("tripwire", t.Tile, t.AlongX ? "x" : "z");
            foreach (var t in house.Snares) Line("snare", t);
            foreach (var g in house.Gears) Line("gear", g.Kind.ToString(), g.Tile, g.Turn, g.Seconds);
            foreach (var h in house.Hangings) Line("hang", h.Kind.ToString(), h.Tile, h.Turn);
            foreach (var w in house.Wires)
            {
                if (w.From.Part == 0 && w.To.Part == 0) Line("wire", w.From.Tile, w.To.Tile); // as it was when there was only floor to wire
                else Line("link", w.From.Tile, w.From.Part, w.To.Tile, w.To.Part);
            }
            foreach (var e in house.Edges) Line("edge", e.Kind.ToString(), e.Front, e.AlongX ? "x" : "z");
            foreach (var f in house.Fences)
            {
                string way = f.Line.AlongX ? "x" : "z";
                if (f.Style == FenceStyle.Wood) Line("fence", f.Line.Front, way); // as it was when there was only one kind
                else Line("fence", f.Line.Front, way, f.Style.ToString());
            }
            foreach (var s in house.Stairs) Line(s.Spiral ? "spiral" : "stairs", s.Foot, s.Turn);
            foreach (var item in house.Furniture.Cast<Placed>().Concat(house.Loot.Where(l => !l.InVault && l.Inside == null)))
            {
                Line("item", item.Id, item.Position, item.Yaw);
                if (item.Left is int left && Appliance.Of(item.Id) is { } kind && left != kind.AtFirst) Line(Left, left);
                else if (item.Left is int photo && item.Id == Catalog.Frame && PhotoFrame.IsPhoto(photo)) Line(Left, photo); // which photo is in it
                if (item.Called != null) Line(Called, item.Coat, item.Called);
                foreach (var thing in house.StoredIn(item)) Line("stored", thing.Id); // in whatever's just above
            }
            foreach (var c in house.Cameras.Where(c => c.Smashable)) Line("camera", c.Mount, c.MountYaw, c.LookAt, c.FieldOfView, c.Name);
            foreach (var l in house.Lights) Line("light", l);
            if (house.HasAlarmPanel) Line("panel", house.AlarmPanel, house.AlarmPanelYaw);
            if (house.IsMonitored) Line(WatchedAlarm);
            if (house.AlarmBoxSeen) Line(AlarmBox);
            if (house.RoofLights) Line(Look, house.Walls.ToString(), house.FlatRoof ? "flat" : "pitched", RoofLights);
            else if (house.Walls != default || house.FlatRoof) Line(Look, house.Walls.ToString(), house.FlatRoof ? "flat" : "pitched");
            if (house.Paint.Any(p => p >= 0)) Line(PaintLine, house.Paint.Cast<object>().ToArray());
            foreach (var (paper, room) in house.Papers) Line(PaperLine, paper, room);
            foreach (var (floor, room) in house.Floorings) Line(FlooringLine, floor, room);
            if (house.Business is { Opened: true } own) Line(Shop, own.Id, Own);
            else if (house.Business != null) Line(Shop, house.Business.Id);
            if (house.Dog != null && (house.DogHome != null || house.DogSeen != null)) Line(Dog, house.Dog.Coat, house.Dog.Name);
            if (house.DogSeen != null)
            {
                Line("round", house.DogSeen.Around);
                foreach (var l in house.DogSeen.Legs) Line("leg", l.Start, l.Hidden ? -1 : (int)l.Mode, l.Yaw, l.From, l.To);
            }
            if (house.DoorsSeenOpen) text.Append(OpenDoors).Append('\n');
            foreach (var d in house.DriveThrus) Line(DriveThru, new Tile(d.x, d.z, d.y), d.alongX ? "x" : "z");
            foreach (var c in house.Coal) Line(Coal, c);
            if (house.Card is { } card) Line(Card, card.at, card.yaw);
            if (house.FrontOpen) text.Append(Ajar).Append('\n');
            if (house.Proved) Line("proved");
            return text.ToString();
        }

        /// <summary>The same text without what's only for looks or left on, so repainting doesn't mean proving the house again.</summary>
        public static string WithoutLook(string text) => string.Join("\n", text.Split('\n').Where(l => !l.StartsWith(Coal + " ") && !l.StartsWith(Card + " ") && !l.StartsWith(Look + " ") && !l.StartsWith(PaintLine + " ") && !l.StartsWith(PaperLine + " ") && !l.StartsWith(FlooringLine + " ") && !l.StartsWith(Left + " ") && !l.StartsWith(Dog + " ") && !l.StartsWith(Called + " ") && l != Ajar));

        static string Show(object value) => value switch
        {
            Tile t => FormattableString.Invariant($"{t.X} {t.Y} {t.Z}"),
            Vector3 v => FormattableString.Invariant($"{v.X:0.###} {v.Y:0.###} {v.Z:0.###}"),
            float f => f.ToString("0.###", CultureInfo.InvariantCulture),
            _ => System.Convert.ToString(value, CultureInfo.InvariantCulture),
        };

        static bool Named<T>(string word, out T value) where T : struct, Enum => Enum.TryParse(word, out value) && Enum.IsDefined(typeof(T), value);

        /// <summary>Throws FormatException if the text isn't a house.</summary>
        public static HouseLayout Read(string text)
        {
            var lines = text.Replace("\r", "").Split('\n');
            if (lines[0] != Header) throw new FormatException("Not a house file");
            var house = new HouseLayout();
            Placed last = null;
            foreach (var line in lines.Skip(1).Where(l => l.Length > 0))
            {
                var words = line.TrimEnd().Split(' ');
                int at = 1;
                string Word() => at < words.Length ? words[at++] : throw new FormatException("Cut short: " + line);
                float Number() => float.Parse(Word(), CultureInfo.InvariantCulture);
                Vector3 Point() => new Vector3(Number(), Number(), Number());
                Tile Spot()
                {
                    int x = (int)Number(), y = (int)Number(), z = (int)Number();
                    return new Tile(x, z, y);
                }

                switch (words[0])
                {
                    case "floor": house.Floors.Add(Spot()); break;
                    case "pit": house.Pits.Add(Spot()); break;
                    case "plate": house.Plates.Add(Spot()); break;
                    case "electric": house.ElectricFloors.Add(Spot()); break;
                    case "wire": house.Wires.Add(new Wire(Spot(), Spot())); break;
                    case "link": house.Wires.Add(new Wire(new Node(Spot(), (int)Number()), new Node(Spot(), (int)Number()))); break;
                    case "trapdoor": house.Trapdoors.Add(Spot()); break;
                    case "tripwire": house.Tripwires.Add(new Tripwire(Spot(), Word() == "x")); break;
                    case "snare": house.Snares.Add(Spot()); break;
                    case "gear":
                        if (!Named(Word(), out GearKind gear)) throw new FormatException("Unknown gear: " + line);
                        house.Gears.Add(new Gear(gear, Spot(), (int)Number(), (int)Number()));
                        break;
                    case "hang":
                        if (!Named(Word(), out HangingKind hanging)) throw new FormatException("Unknown thing to hang: " + line);
                        house.Hangings.Add(new Hanging(hanging, Spot(), (int)Number()));
                        break;
                    case "edge":
                        if (!Enum.TryParse(Word(), out EdgeKind kind)) throw new FormatException("Unknown piece: " + line);
                        var tile = Spot();
                        house.Edges.Add(new Edge(tile.X, tile.Z, Word() == "x", kind, tile.Y));
                        break;
                    case "fence":
                        var post = Spot();
                        var panel = new Edge(post.X, post.Z, Word() == "x", EdgeKind.Wall, post.Y);
                        if (!HouseLayout.InYard(panel)) throw new FormatException("Fence outside the yard: " + line);
                        var style = FenceStyle.Wood; // the only kind there was at first
                        if (at < words.Length && !Named(Word(), out style)) throw new FormatException("Unknown fence: " + line);
                        house.Fences.Add(new Fence(panel, style));
                        break;
                    case "stairs": house.Stairs.Add(new Stairs(Spot(), (int)Number())); break;
                    case "spiral": house.Stairs.Add(new Stairs(Spot(), (int)Number(), spiral: true)); break;
                    case "item":
                        var item = Catalog.Find(Word()) ?? throw new FormatException("Unknown item: " + line);
                        item.Place(house, Point(), Number());
                        last = item.IsLoot ? house.Loot[house.Loot.Count - 1] : (Placed)house.Furniture[house.Furniture.Count - 1];
                        break;
                    case Left:
                        int left = (int)Number();
                        if (last?.Id == Catalog.Frame && PhotoFrame.IsPhoto(left)) last.Left = left;
                        else if (last == null || Appliance.Of(last.Id)?.CanBe(left) != true) throw new FormatException("Can't be left like that: " + line);
                        else last.Left = left;
                        break;
                    case Called:
                        string cat = Word();
                        if (!Pets.HasCat(last) || !Pets.IsCat(cat)) throw new FormatException("No such cat: " + line);
                        last.Coat = cat;
                        Pets.Name(last, string.Join(" ", words.Skip(at)));
                        break;
                    case Dog:
                        string coat = Word();
                        if (!Dogs.IsCoat(coat)) throw new FormatException("No such dog: " + line);
                        house.Dog = new DogDef(coat, Dogs.Clean(string.Join(" ", words.Skip(at))));
                        break;
                    case "round": house.DogSeen = new DogRound { Around = Number() }; break;
                    case "leg":
                        if (house.DogSeen == null) throw new FormatException("Not a dog's day: " + line);
                        var leg = new DogRound.Leg { Start = Number() };
                        int mode = (int)Number();
                        (leg.Hidden, leg.Mode, leg.Yaw, leg.From, leg.To) = (mode < 0, (DogMode)Math.Max(0, mode), Number(), Point(), Point());
                        house.DogSeen.Legs.Add(leg);
                        break;
                    case OpenDoors: house.DoorsSeenOpen = true; break;
                    case WatchedAlarm: house.AlarmWatched = true; break;
                    case AlarmBox: house.AlarmBoxSeen = true; break;
                    case DriveThru:
                        var window = Spot();
                        house.DriveThrus.Add((window.X, window.Z, window.Y, Word() == "x"));
                        break;
                    case Ajar: house.FrontOpen = true; break;
                    case "stored":
                        var stored = Catalog.Find(Word()) ?? throw new FormatException("Unknown item: " + line);
                        if (!house.Store(last, stored)) throw new FormatException("Doesn't fit in there: " + line);
                        break;
                    case "camera":
                        var mount = Point();
                        float yaw = Number();
                        var lookAt = Point();
                        float view = Number();
                        house.Cameras.Add(CameraDef.Indoor(string.Join(" ", words.Skip(at)), view, mount, yaw, lookAt));
                        break;
                    case "light": house.Lights.Add(Point()); break;
                    case "panel":
                        house.HasAlarmPanel = true;
                        house.AlarmPanel = Point();
                        house.AlarmPanelYaw = Number();
                        break;
                    case PaintLine:
                        for (int i = 0; i < house.Paint.Length && at < words.Length; i++)
                        {
                            int cell = (int)Number();
                            if (cell < -1 || cell >= HouseLayout.PaletteCells) throw new FormatException("No such paint: " + line);
                            house.Paint[i] = cell;
                        }
                        break;
                    case PaperLine:
                    case FlooringLine:
                        string look = Word();
                        if (look.Length > 64 || !look.All(c => c == '_' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9')) throw new FormatException("No such look: " + line);
                        var looks = words[0] == PaperLine ? house.Papers : house.Floorings;
                        if (looks.Count >= HouseLayout.MostPapers) throw new FormatException("Too many rooms: " + line);
                        looks.Add((look, Spot()));
                        break;
                    case Coal:
                        if (house.Coal.Count >= HouseLayout.MostCoal) throw new FormatException("Too much coal: " + line);
                        house.Coal.Add(Point());
                        break;
                    case Card: house.Card = (Point(), Number()); break;
                    case Look:
                        if (!Named(Word(), out house.Walls)) throw new FormatException("Unknown walls: " + line);
                        house.FlatRoof = Word() == "flat";
                        house.RoofLights = at < words.Length && Word() == RoofLights;
                        break;
                    case Shop: house.Business = Business.Find(Word(), at < words.Length && words[at] == Own) ?? throw new FormatException("Unknown business: " + line); break;
                    case "proved": house.Proved = true; break;
                    case "hiding": break; // only on recordings
                    default: throw new FormatException("Unknown piece: " + line);
                }
            }
            house.Settle();
            house.Business = house.Business?.After(house); // where everything is in it depends on what was built
            return house;
        }
    }
}
