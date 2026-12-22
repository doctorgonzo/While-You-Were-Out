using System;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>The paper on your doorstep, up close: the week's break-ins, and a picture of whatever's been sprayed on somebody's wall. (0.8.10)</summary>
    public sealed class NewspaperScreen : DeskScreen
    {
        const float Wide = 760, Tall = 600, Top = 40, Margin = 34;
        static readonly Color Paper = new Color(0.91f, 0.88f, 0.8f), Ink = new Color(0.13f, 0.12f, 0.12f), Faded = new Color(0.4f, 0.38f, 0.35f), Brick = new Color(0.6f, 0.57f, 0.52f);

        string[] _lines;
        int[] _pieces = Array.Empty<int>();
        string _date;

        public static NewspaperScreen Open(OnlineHouse home)
        {
            var screen = new GameObject("Newspaper").AddComponent<NewspaperScreen>();
            screen.Home = home;
            screen._date = DateTime.Now.ToString("dddd, MMMM d");
            Sounds.PlayFlat("photo_flip");
            screen.Read();
            return screen;
        }

        void Read() => Ask(async () =>
        {
            var (lines, pieces) = await Home.ReadPaper();
            if (this) (_lines, _pieces) = (lines, pieces);
        });

        protected override void Scroll(int by) { }

        protected override void LayOut() => AddStyled(new Rect(Gui.Width / 2 - Wide / 2, 660, 130, 40), "Back", "go_out", () =>
        {
            Sounds.PlayFlat("photo_flip");
            Done = true;
        });

        protected override void Draw(float w)
        {
            Gui.Fill(new Rect(0, 0, w, 720), new Color(0.02f, 0.02f, 0.04f, 0.8f));
            var sheet = new Rect(w / 2 - Wide / 2, Top, Wide, Tall);
            Gui.Shadow(sheet);
            Gui.Fill(sheet, Paper);
            float x = sheet.x + Margin, across = Wide - Margin * 2, y = sheet.y + 16;
            Gui.Plain(new Rect(x, y, across, 48), "THE LARCENY LANE LOOKOUT", 36, Ink, TextAnchor.MiddleCenter, true);
            y += 52;
            Gui.Fill(new Rect(x, y, across, 3), Ink);
            Gui.Plain(new Rect(x, y + 5, across, 22), _date, 14, Faded, TextAnchor.MiddleLeft);
            Gui.Plain(new Rect(x, y + 5, across, 22), "25 cents", 14, Faded, TextAnchor.MiddleRight);
            y += 29;
            Gui.Fill(new Rect(x, y, across, 1), Ink);
            y += 16;
            if (_lines == null) return;
            var lines = _lines.Length == 0 ? new[] { "QUIET WEEK ON LARCENY LANE" } : _lines;
            var said = lines.Select(Split).ToArray();

            // The first one's the big story, right across the top.
            float tall = Gui.TallnessOf(said[0].what, across, 27, true);
            Gui.Plain(new Rect(x, y, across, tall), said[0].what, 27, Ink, TextAnchor.UpperCenter, true, true);
            y += tall + 14;
            float bottom = sheet.yMax - 24, column = across;
            if (_pieces.Length > 0)
            {
                const float wide = 370;
                column = across - wide - 24;
                var photo = new Rect(x, y, wide, Mathf.Min(290, bottom - y - 28));
                DrawPiece(photo, _pieces[0]);
                Gui.Plain(new Rect(x, photo.yMax + 4, wide, 22), $"\"{Graffiti.Pieces[_pieces[0]].Name}\". Know who did it? Keep it to yourself", 13, Faded, TextAnchor.UpperLeft);
                x += wide + 24;
            }
            foreach (var (when, what) in said.Skip(1))
            {
                tall = Gui.TallnessOf(what, column, 16, true);
                if (y + tall + 20 > bottom) break;
                Gui.Plain(new Rect(x, y, column, 18), when, 12, Faded);
                Gui.Plain(new Rect(x, y + 17, column, tall), what, 16, Ink, TextAnchor.UpperLeft, true, true);
                y += tall + 27;
                Gui.Fill(new Rect(x, y - 7, column, 1), new Color(Ink.r, Ink.g, Ink.b, 0.35f));
            }
        }

        /// <summary>"TODAY: SOMETHING HAPPENED" in its two parts.</summary>
        static (string when, string what) Split(string line)
        {
            int at = line.IndexOf(": ", StringComparison.Ordinal);
            return at < 0 ? ("", line) : (line.Substring(0, at), line.Substring(at + 2));
        }

        static void DrawPiece(Rect photo, int piece)
        {
            Gui.Fill(photo, Brick);
            // A bit of a wall behind it.
            for (float y = photo.y + 14; y < photo.yMax; y += 14) Gui.Fill(new Rect(photo.x, y, photo.width, 1), new Color(0, 0, 0, 0.12f));
            if (ModelSet.Current.Paint(Graffiti.Pieces[piece].Model) is { } picture && picture)
                GUI.DrawTexture(new Rect(photo.x + 14, photo.y + 14, photo.width - 28, photo.height - 28), picture, ScaleMode.ScaleToFit, true);
            Gui.Outline(photo, Ink, 1);
        }

        // The one on the step

        /// <summary>Leaves one beside your front door, wherever that is by now. Null if there isn't a door or a model.</summary>
        public static Transform Deliver(Neighborhood street, Transform was)
        {
            var lot = street.Mine;
            if (lot == null || HouseView.Model("newspaper") is not { } model || !model || !lot.House.TryGetFrontDoor(out var door, out var outward)) return was;
            var way = outward.ToUnity();
            var at = lot.ToStreet(door.Center.ToUnity() + way * 0.75f + Vector3.Cross(Vector3.up, way) * 0.85f);
            if (was)
            {
                if ((was.localPosition - at).sqrMagnitude < 0.01f) return was;
                UnityEngine.Object.Destroy(was.gameObject);
            }
            var paper = new GameObject("Newspaper").transform;
            paper.SetParent(street.transform, false);
            paper.SetLocalPositionAndRotation(at, Quaternion.Euler(0, lot.Yaw + 28, 0));
            HouseView.AddModel(model, paper, Vector3.zero, Color.white);
            foreach (var solid in paper.GetComponentsInChildren<Collider>()) UnityEngine.Object.Destroy(solid);
            return paper;
        }
    }
}
