using System;
using System.Globalization;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// For an operator who's looking in: every break-in on the street, shown in its house as it happens. The server
    /// says where everything is several times a second. It only answers somebody who runs it, on a server that's set
    /// to allow this.
    /// </summary>
    public sealed class Watcher : MonoBehaviour
    {
        const float Every = 0.12f;

        Neighborhood _street;
        OnlineHouse _home;
        float _wait;
        bool _asking;

        public static Watcher Open(Neighborhood street, OnlineHouse home)
        {
            var watcher = new GameObject("Watcher").AddComponent<Watcher>();
            watcher.transform.SetParent(street.transform, false);
            (watcher._street, watcher._home) = (street, home);
            return watcher;
        }

        void Update()
        {
            _wait -= Time.unscaledDeltaTime;
            if (_wait <= 0 && !_asking) Ask();
        }

        async void Ask()
        {
            _asking = true;
            _wait = Every;
            try
            {
                var jobs = await _home.WatchAll(_street.Lots.Where(l => l.Watched != null).Select(l => l.Watched));
                if (!this) return;
                foreach (var job in jobs) Show(job);
                foreach (var lot in _street.Lots)
                    if (lot.Watched != null && !jobs.Any(j => j.key == lot.Watched)) _street.StopShowing(lot);
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate || e is ArgumentException || e is FormatException || e is IndexOutOfRangeException)
            {
                _wait = 2;
            }
            finally
            {
                _asking = false;
            }
        }

        void Show(OnlineHouse.LiveJob job)
        {
            if (job.lot < 0 || job.lot >= _street.Lots.Count) return;
            var lot = _street.Lots[job.lot];
            if (_street.IsCentered(lot)) return; // you're in there yourself
            if (lot.Watched != job.key)
            {
                if (string.IsNullOrEmpty(job.house)) return; // it comes the next time, now that we've stopped saying we have it
                _street.Rebuild(lot, showing: new BreakIn(HouseFile.Read(job.house), job.proving) { StartHour = job.hour }, burglar: job.outfit);
                lot.Watched = job.key;
            }
            var view = lot.View.transform;
            foreach (string line in (job.states ?? "").Split('\n'))
            {
                var words = line.Split(' ');
                if (words.Length < 8) continue;
                var kind = (EntityKind)int.Parse(words[0], CultureInfo.InvariantCulture);
                int index = int.Parse(words[1], CultureInfo.InvariantCulture);
                if (!lot.Job.Has(kind, index)) continue;
                var state = StateText.Read(words, 2);
                if (kind == EntityKind.Robber || kind == EntityKind.Other)
                {
                    // People are put where they are in the world, and the house is somewhere down the street.
                    state.Position = view.TransformPoint(state.Position.ToUnity()).ToRules();
                    state.Yaw += view.eulerAngles.y;
                    if (kind == EntityKind.Robber && !lot.View.Robber.gameObject.activeSelf) lot.View.Robber.gameObject.SetActive(true);
                }
                lot.View.Show(lot.Job.Id(kind, index), state);
            }
        }

        void OnDestroy()
        {
            if (!_street) return;
            foreach (var lot in _street.Lots)
                if (lot.Watched != null) _street.StopShowing(lot);
        }
    }
}
