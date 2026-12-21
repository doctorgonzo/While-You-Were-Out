using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// After the first night, the man on the phone keeps teaching: one line, the first time something new happens, and never
    /// again. Nothing stops for it. It looks and sounds the way the first night does. (The tutorial, for 0.8)
    /// </summary>
    public sealed class Tips
    {
        readonly string _id;
        readonly Queue<string> _toSay = new Queue<string>();
        string _line;
        float _lineLeft, _gap;

        public Tips(OnlineHouse home) => _id = home?.Id ?? "offline";

        /// <summary>Says this the first time it comes up for this player, ever.</summary>
        public void Once(string key, string line)
        {
            string saved = $"Tip.{_id}.{key}";
            if (PlayerPrefs.GetInt(saved, 0) == 1) return;
            PlayerPrefs.SetInt(saved, 1);
            PlayerPrefs.Save();
            _toSay.Enqueue(line);
        }

        public void Talk(float dt)
        {
            if (_line != null)
            {
                if ((_lineLeft -= dt) <= 0) (_line, _gap) = (null, 0);
                return;
            }
            if (_toSay.Count == 0 || (_gap += dt) < Gap) return;
            _line = _toSay.Dequeue();
            _lineLeft = 2.2f + _line.Length * 0.052f;
            Sounds.PlayFlat("fence_mumble_0" + Random.Range(1, 4));
        }

        const float Gap = 0.3f;

        public void Draw(float w)
        {
            if (_line == null) return;
            float wide = Mathf.Min(w - 80, 860), shown = Mathf.Clamp01(_lineLeft * 3);
            Gui.Fill(new Rect((w - wide) / 2, 536, wide, 62), new Color(0.03f, 0.03f, 0.05f, 0.72f * shown));
            var (name, ink) = (Gui.Accent, Gui.Ink);
            (name.a, ink.a) = (shown, shown);
            Gui.Text(new Rect((w - wide) / 2 + 18, 541, 300, 20), "On the phone", 13, name, bold: true);
            Gui.Text(new Rect((w - wide) / 2 + 18, 560, wide - 36, 30), _line, 18, ink);
        }

        // What there is to say, and when

        /// <summary>Out on the street, after the first night.</summary>
        public void OnStreet(bool marked, bool loner)
        {
            Once("street", "Everybody out here does what you do. Lights on, car out front: somebody's home. Not that it stops anyone.");
            if (marked) Once("even", "See the red X? Somebody robbed you without a mask, and that's where they live. Rob them back, and you get half again.");
            if (loner) Once("crew", "Still working alone? There's a board at the storage place, for finding a crew.");
        }

        /// <summary>Every frame of somebody else's house, or your own with somebody in it.</summary>
        public void OnJob(BreakIn job)
        {
            if (job.Proving || job.Over) return;
            if (job.Living) return;
            Once("job", "Locked doors want picks or a crowbar. Windows want a brick. The hardware store's got all of it.");
            if (job.Spotted) Once("seen", "Somebody saw you. Cameras, neighbors, whoever. A mask helps, next time.");
            if (job.AlarmAt >= 0 && !job.HasCalled) Once("alarm", "That beeping's the alarm panel. When it stops, they've called the police.");
            if (job.PoliceHere) Once("police", "Police. Get far enough away and they lose you. Off the property and you're clear.");
            if (job.Chasing) Once("chase", "They're on you. Run, round the back if you can. They don't do backyards.");
            if (job.Robbers.Count(r => !r.Left) > 1) Once("rival", "You're not alone in there. Whoever grabs it first keeps it.");
            if (job.OtherIn) Once("owner", "Somebody's home. Keep your head down, or go.");
        }

        // Nudges: at home, he points out what you've got and aren't using. One at a time, each once. (0.8)

        float _home;

        public void AtHome(OnlineHouse home, float dt)
        {
            if (home == null || (_home += dt) < 4 || IsTalking) return;
            var (purse, house) = (home.Purse, home.House);
            int nice = NiceThings.Value(house);
            if (purse.Belt.Count + purse.Bench.Count == 0 && purse.Cash >= 100)
                Once("nudge.tools", "You're robbing houses with your bare hands. The hardware store's got picks and crowbars.");
            else if (purse.Cash >= 3000 && nice < purse.Cash / 2)
                Once("nudge.spend", "Cash just sits there. Nice things in the house pay you every day nobody robs you.");
            else if (!house.Cameras.Any(c => c.Smashable))
                Once("nudge.camera", "No camera? Then you'll never know who it was.");
            else if (house.Pits.Count + house.ElectricFloors.Count + house.Trapdoors.Count + house.Hangings.Count == 0)
                Once("nudge.traps", "Nothing in there to stop anybody. Put a trap between the door and the good stuff.");
            else if (Toolbelt.Count(purse.Belt, Toolbelt.SkiMask) + Toolbelt.Count(purse.Bench, Toolbelt.SkiMask) == 0 && purse.Cash >= 100)
                Once("nudge.mask", "Get a ski mask. Without one, whoever you rob sees your face, and they can come for you.");
            else if (PlayerPrefs.GetInt("Tips.HadBestBits", 0) == 1 && PlayerPrefs.GetInt("Tips.SavedVideo", 0) == 0)
                Once("nudge.video", "You never saved that tape. Best bits does it for you. People love watching somebody fall in a hole.");
            else if (purse.Cash < 200 && home.ShiftsLeft > 0)
                Once("nudge.work", "Broke? There's a day job. It's honest, and it's boring, and it pays.");
        }

        public void LeftHome() => _home = 0;

        /// <summary>Watching a tape with something good on it.</summary>
        public void OnTape(bool bestBits)
        {
            if (!bestBits || PlayerPrefs.GetInt("Tips.SavedVideo", 0) == 1) return;
            PlayerPrefs.SetInt("Tips.HadBestBits", 1);
            Once("bestbits", "That's a keeper. Hit Best bits and save it. Show your friends.");
        }

        public bool IsTalking => _line != null || _toSay.Count > 0;
    }
}
