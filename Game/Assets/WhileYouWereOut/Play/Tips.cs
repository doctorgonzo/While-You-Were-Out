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
        public void OnStreet() =>
            Once("street", "Everybody out here does what you do. Lights on, car out front: somebody's home. Not that it stops anyone.");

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

        public bool IsTalking => _line != null || _toSay.Count > 0;
    }
}
