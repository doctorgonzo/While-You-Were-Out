using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Every piece the screens are made of, in every state, on one screen. For checking the look, not for players: nothing in the
    /// game puts it up.
    /// </summary>
    public sealed class StyleBoard : MonoBehaviour
    {
        void OnGUI()
        {
            Gui.Begin();
            float w = Gui.Width;
            Gui.Fill(new Rect(0, 0, w, 720), Gui.Palette.Bg);
            for (float line = 0; line < 720; line += 24) Gui.Fill(new Rect(0, line, w, 1), new Color(1, 1, 1, 0.025f));

            float left = (w - 1220) / 2;
            var page = Gui.Panel(new Rect(left, 20, 1220, 680), "STYLE BOARD");

            // Buttons, in every state they can be in
            float x = page.x, y = page.y + 6;
            Gui.Plain(new Rect(x, y, 300, 20), "BUTTONS", 13, Gui.Palette.Dim, TextAnchor.MiddleLeft, true);
            y += 26;
            var looks = new[] { (Gui.Look.Normal, "Normal"), (Gui.Look.Hover, "Hover"), (Gui.Look.Pressed, "Pressed"), (Gui.Look.Picked, "Picked"), (Gui.Look.Disabled, "Disabled") };
            foreach (var (look, name) in looks)
            {
                Gui.Face(new Rect(x, y, 150, 40), name, look, 17);
                x += 164;
            }
            Gui.Face(new Rect(x + 6, y - 4, 180, 48), "PROVE IT", Gui.Look.Main, 20);
            Gui.Face(new Rect(x + 200, y - 4, 180, 48), "PROVE IT", Gui.Look.MainHover, 20);
            Gui.Plain(new Rect(x + 6, y + 48, 380, 18), "The main button, and pointed at", 12, Gui.Palette.Faint, TextAnchor.MiddleLeft);
            y += 78;
            x = page.x;
            Gui.Face(new Rect(x, y, 150, 40), "Turn", Gui.Look.Normal, 17, null, "R");
            Gui.Face(new Rect(x + 164, y, 150, 40), "Undo", Gui.Look.Hover, 17, null, "Ctrl+Z");
            Gui.Face(new Rect(x + 328, y, 150, 40), "Wire", Gui.Look.Picked, 17, null, "3");
            Gui.Face(new Rect(x + 492, y, 150, 40), "Prove it", Gui.Look.Disabled, 17, null, "P");
            Gui.DrawTip("Put a front door in first", new Rect(x + 492, y, 150, 40));
            Gui.Plain(new Rect(x + 660, y, 300, 40), "Keys on the buttons. A faded one says why.", 13, Gui.Palette.Faint, TextAnchor.MiddleLeft);

            // Tabs over a panel, and the pieces you can build in it, with their prices
            y += 74;
            x = page.x;
            Gui.Plain(new Rect(x, y, 300, 20), "TABS, TILES AND PRICES", 13, Gui.Palette.Dim, TextAnchor.MiddleLeft, true);
            y += 26;
            var tabs = new[] { "Walls", "Doors", "Traps", "Loot" };
            for (int i = 0; i < tabs.Length; i++) Gui.Tab(new Rect(x + 8 + i * 112, y, 108, 34), tabs[i], i == 2);
            var shelf = new Rect(x, y + 34, 600, 196);
            Gui.Bevel(shelf, Gui.Palette.Panel);
            Gui.Fill(new Rect(shelf.x + Gui.Edge, shelf.y, 8 + 2 * 112 - Gui.Edge, Gui.Edge), Gui.Palette.Panel); // under the tab that's on
            Gui.Fill(new Rect(shelf.x + 8 + 2 * 112, shelf.y, 108, Gui.Edge), Gui.Palette.Panel);
            var pieces = new[] { ("Pit", 400, false), ("Shock floor", 650, false), ("Plate", 120, false), ("Tripwire", 90, false), ("Gas", 9000, true) };
            for (int i = 0; i < pieces.Length; i++)
            {
                var (name, cost, broke) = pieces[i];
                var tile = new Rect(shelf.x + 14 + i * 116, shelf.y + 16, 104, 132);
                var look = i == 1 ? Gui.Look.Picked : i == 3 ? Gui.Look.Hover : Gui.Look.Normal;
                if (look == Gui.Look.Picked) Gui.Bevel(tile, Gui.Palette.Pink, true);
                else
                {
                    Gui.Shadow(tile, 3);
                    Gui.Bevel(tile, look == Gui.Look.Hover ? Gui.Palette.Line : Gui.Palette.Panel2);
                }
                var picture = new Rect(tile.x + 12, tile.y + 10, tile.width - 24, 62);
                Gui.Fill(picture, Gui.Palette.Bg);
                Gui.Outline(picture, Gui.Palette.Line, 1);
                Gui.Plain(picture, "picture", 11, Gui.Palette.Faint, TextAnchor.MiddleCenter);
                Gui.Plain(new Rect(tile.x, tile.y + 76, tile.width, 22), name, 14, look == Gui.Look.Picked ? Gui.Palette.Bg : look == Gui.Look.Hover ? Gui.Palette.Pink : Gui.Palette.Ink, TextAnchor.MiddleCenter, true);
                float tag = Gui.Measure("$" + cost.ToString("n0"), 13, true).x + 22;
                Gui.Price(new Vector2(tile.center.x - tag / 2, tile.y + 102), cost, broke, 13);
            }
            Gui.Plain(new Rect(shelf.x + 14, shelf.yMax - 38, 560, 24), "Gold is what it costs. Red is more than you've got.", 13, Gui.Palette.Faint, TextAnchor.MiddleLeft);

            // Problems and good news
            float right = page.x + 640;
            float ry = y - 26;
            Gui.Plain(new Rect(right, ry, 300, 20), "PROBLEMS AND NEWS", 13, Gui.Palette.Dim, TextAnchor.MiddleLeft, true);
            ry += 26;
            ry += Gui.Warning(new Rect(right, ry, 540, 34), "There's no way in. Put in a front door.") + 8;
            ry += Gui.Warning(new Rect(right, ry, 540, 34), "The plate in the hall isn't wired to anything.") + 8;
            ry += Gui.Note(new Rect(right, ry, 540, 34), "Proved. The house is open for business.", Gui.Palette.Green, "+") + 18;

            // The clock and the address, as they'd be on the street
            Gui.Plain(new Rect(right, ry, 300, 20), "ON THE STREET", 13, Gui.Palette.Dim, TextAnchor.MiddleLeft, true);
            ry += 26;
            var plate = new Rect(right, ry, 250, 44);
            Gui.Shadow(plate, 3);
            Gui.Bevel(plate, Gui.Palette.Panel2);
            Gui.Plain(new Rect(plate.x + 14, plate.y, 60, plate.height), "1438", 22, Gui.Palette.Gold, TextAnchor.MiddleLeft, true);
            Gui.Plain(new Rect(plate.x + 82, plate.y, 170, plate.height), "LARCENY LANE", 15, Gui.Palette.Ink, TextAnchor.MiddleLeft, true);
            var clock = new Rect(right + 266, ry, 150, 44);
            Gui.Shadow(clock, 3);
            Gui.Bevel(clock, Gui.Palette.Bg, true);
            Gui.Plain(new Rect(clock.x, clock.y, 104, clock.height), "11:42", 24, Gui.Palette.Green, TextAnchor.MiddleRight, true);
            Gui.Plain(new Rect(clock.x + 108, clock.y + 4, 40, clock.height), "PM", 13, Gui.Palette.Green, TextAnchor.MiddleLeft, true);
            var cash = new Rect(right + 432, ry, 108, 44);
            Gui.Shadow(cash, 3);
            Gui.Bevel(cash, Gui.Palette.Panel2);
            Gui.Plain(cash, "$12,480", 17, Gui.Palette.Gold, TextAnchor.MiddleCenter, true);

            // Controls shown where they're used, a word and a key
            ry += 62;
            float kx = right;
            foreach (var (key, what) in new[] { ("E", "Pick up"), ("F", "Torch"), ("Tab", "Bag"), ("Esc", "Pause") })
            {
                float cap = Mathf.Max(26, Gui.Measure(key, 13, true).x + 12);
                var k = new Rect(kx, ry, cap, 26);
                Gui.Bevel(k, Gui.Palette.Panel2);
                Gui.Plain(k, key, 13, Gui.Palette.Ink, TextAnchor.MiddleCenter, true);
                float said = Gui.Measure(what, 14).x;
                Gui.Plain(new Rect(kx + cap + 6, ry, said + 4, 26), what, 14, Gui.Palette.Dim, TextAnchor.MiddleLeft);
                kx += cap + said + 28;
            }

            // The colors, and nothing else
            float sy = page.yMax - 64, sx = page.x;
            Gui.Plain(new Rect(sx, sy - 24, 300, 20), "COLORS", 13, Gui.Palette.Dim, TextAnchor.MiddleLeft, true);
            var colors = new[] { ("bg", Gui.Palette.Bg), ("panel", Gui.Palette.Panel), ("panel2", Gui.Palette.Panel2), ("line", Gui.Palette.Line), ("ink", Gui.Palette.Ink), ("dim", Gui.Palette.Dim), ("faint", Gui.Palette.Faint), ("pink", Gui.Palette.Pink), ("green", Gui.Palette.Green), ("red", Gui.Palette.Red), ("gold", Gui.Palette.Gold) };
            foreach (var (name, color) in colors)
            {
                var chip = new Rect(sx, sy, 96, 34);
                Gui.Fill(chip, color);
                Gui.Outline(chip, Gui.Palette.Line, 1);
                Gui.Plain(new Rect(sx, sy + 36, 96, 18), name, 12, Gui.Palette.Dim, TextAnchor.MiddleCenter);
                sx += 108;
            }
        }
    }
}
