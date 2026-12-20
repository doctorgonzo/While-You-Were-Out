using System.Collections.Generic;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The pink slip with the game's name on it. There are ten, with different boxes ticked, and somebody's filled in the rest by hand.
    /// It's a different one every time. All of it's drawn onto one picture, so the writing sits on the paper at any size.
    /// </summary>
    public sealed class TitleNote
    {
        const int Notes = 10, Wide = 2048, High = 1024;
        const float Slope = 3; // degrees. The slip's been taped up crooked

        static readonly string[] Messages =
        {
            "Thanks for leaving the window open :)", "Your dog says hi", "Back next Tuesday", "Nice TV. Was.", "You're out of milk",
            "I fixed your sink", "We should do this again sometime", "The key under the mat? Really?", "Your alarm code is your birthday",
            "I watered the plants", "You've got a lovely home. Less of it now", "Tell the neighbors I said thanks", "Sorry about the vase",
            "I let the cat out. Was it your cat?", "The piano nearly got me", "Ten out of ten, would burgle again", "Your lasagna was dry",
            "Who puts a pit in a hallway?", "Please buy a better VCR", "I rewound your tapes", "You left the stove on. You're welcome",
            "Saw your vacation photos. Looks nice", "I wiped my feet", "That painting's a fake", "Your fridge is making a funny noise",
            "I'd move the safe if I were you", "Couldn't carry the couch. Next time", "Get well soon (the dog bit me)", "Your mom called. We had a nice chat",
            "Don't get up", "It was open when I got here", "I only came in for the bathroom", "Found your diary. Wow", "Your spare key has a spare key",
            "Check your freezer", "Three locks on an empty closet? Cute", "I was never here", "Good trap. Wrong hallway", "I'd like my crowbar back",
            "You were out. I was in", "The couch was really comfy", "Left you one sock", "Same time next week?", "I fell for it. Twice",
            "Change your locks. Again", "The neighbors waved at me", "Your porch light's out. Thanks", "Not my best work", "It's the thought that counts",
            "Smile, you're not on camera", "Cut the red wire, they said", "I turned off the lights. And everything else", "Your goldfish saw everything",
        };

        static readonly string[] Senders =
        {
            "a friend", "B.", "your neighbor", "nobody", "a big fan", "the night shift", "the plumber", "who's asking?", "not the cops", "a guy in a van",
            "the dog", "Dave & Son", "your new TV's owner", "1428 Elm", "13 Maple", "the cable guy", "the other sock", "a satisfied customer",
        };

        static readonly string[] Anybody = { "whoever lives here", "the homeowner", "you", "the people at 1428 Elm", "occupant", "sleepyhead" };

        readonly Texture2D _slip;
        readonly string _to, _from, _message;
        Texture2D _page;
        string _drawnTo;

        static string Any(IReadOnlyList<string> from) => from[Random.Range(0, from.Count)];

        public TitleNote()
        {
            _slip = Resources.Load<Texture2D>($"Title/Notes/logo_note_{Random.Range(1, Notes + 1):00}");
            (_to, _from, _message) = (Any(Anybody), Any(Senders), Any(Messages));
        }

        /// <summary>The slip, made out to somebody. With no name, it's to nobody in particular. Null if there aren't any slips.</summary>
        public Texture Picture(string to = null)
        {
            if (!_slip) return null;
            if (string.IsNullOrEmpty(to)) to = _to;
            if (_page && _drawnTo == to) return _page;
            // Kept as an ordinary picture, since a render texture can lose what's on it.
            if (!_page) _page = new Texture2D(Wide, High, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
            var before = RenderTexture.active;
            var desk = RenderTexture.GetTemporary(Wide, High, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(_slip, desk);
            RenderTexture.active = desk;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, Wide, High, 0);
            Write(to, 435, 388, 560);
            Write(_from, 1200, 427, 500);
            var (first, second) = Fold(_message);
            float size = second == "" ? 1 : 0.72f; // the lines are close together
            Write(first, 570, 744, 1100, size);
            if (second != "") Write(second, 360, 791, 1300, size);
            GL.PopMatrix();
            _page.ReadPixels(new Rect(0, 0, Wide, High), 0, 0);
            _page.Apply();
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(desk);
            _drawnTo = to;
            return _page;
        }

        public void Throw()
        {
            if (_page) Object.Destroy(_page);
        }

        const int Size = 66;

        static Font _hand;
        static Font Hand => _hand ? _hand : _hand = Font.CreateDynamicFontFromOSFont(new[] { "Segoe Print", "Ink Free", "Comic Sans MS" }, Size);

        static float Length(string text)
        {
            float wide = 0;
            Hand.RequestCharactersInTexture(text, Size);
            foreach (char c in text)
                if (Hand.GetCharacterInfo(c, out var info, Size)) wide += info.advance;
            return wide;
        }

        /// <summary>What doesn't fit on the first line goes on the second.</summary>
        static (string, string) Fold(string text)
        {
            if (Length(text) <= 1500) return (text, ""); // written a bit smaller, it still fits
            int at = text.Length;
            while ((at = text.LastIndexOf(' ', at - 1)) > 0)
                if (Length(text.Substring(0, at)) * 0.72f <= 1100) return (text.Substring(0, at), text.Substring(at + 1));
            return (text, "");
        }

        /// <summary>Blue pen, along a line on the slip. Anything too long is written smaller.</summary>
        static void Write(string text, float left, float baseline, float most, float size = 1)
        {
            float scale = Mathf.Min(size, most / Mathf.Max(1, Length(text)));
            Vector2 along = new Vector2(Mathf.Cos(Slope * Mathf.Deg2Rad), Mathf.Sin(Slope * Mathf.Deg2Rad)) * scale, up = new Vector2(along.y, -along.x);
            var at = new Vector2(left, baseline);
            Hand.material.SetPass(0);
            GL.Begin(GL.QUADS);
            GL.Color(new Color(0.11f, 0.2f, 0.66f).linear);
            foreach (char c in text)
            {
                if (!Hand.GetCharacterInfo(c, out var info, Size)) continue;
                void Corner(Vector2 uv, float x, float y)
                {
                    GL.TexCoord2(uv.x, uv.y);
                    var p = at + along * x + up * y;
                    GL.Vertex3(p.x, p.y, 0);
                }
                Corner(info.uvTopLeft, info.minX, info.maxY);
                Corner(info.uvTopRight, info.maxX, info.maxY);
                Corner(info.uvBottomRight, info.maxX, info.minY);
                Corner(info.uvBottomLeft, info.minX, info.minY);
                at += along * info.advance;
            }
            GL.End();
        }
    }
}
