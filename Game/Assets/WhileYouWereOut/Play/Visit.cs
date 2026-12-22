using System;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// You, at home, with somebody robbing the place. The server runs the break-in. This tells it what you do, and hears what's
    /// changed in the house and whether the burglar can be seen or heard from where you are.
    /// </summary>
    public sealed class Visit : IDisposable
    {
        const float StepTime = 1 / 15f;
        const int SendEvery = 80, GiveUpAfter = 5;

        readonly Online _online;
        readonly StringBuilder _news = new StringBuilder();
        readonly CancellationTokenSource _closing = new CancellationTokenSource();
        float _sinceStep;
        int _flags, _number;

        public BreakIn Job { get; }

        /// <summary>The burglar's gone, one way or another.</summary>
        public bool Over { get; private set; }

        /// <summary>It took a trip to the hospital.</summary>
        public bool Died { get; private set; }
        public int Bill { get; private set; }

        /// <summary>There's more than one of them in there. (Issue 34)</summary>
        public event System.Action<int> Crowded;

        public event Action<Vector3> PutBack;

        /// <summary>It's over and nobody's told you so. The house is yours again.</summary>
        public event Action Ended;

        /// <summary>Since is what you did between asking to be in on it and now, from Footsteps.</summary>
        public Visit(Online online, BreakIn job, string state, string since = null)
        {
            (_online, Job) = (online, job);
            job.Visiting = true;
            Read(state);
            _news.Append(since); // after that, because being put where you started forgets any steps
            job.TheirDoing.Clear(); // that was all before you got here
            job.Moved = Moved;
            job.Did = Did;
            _ = Run();
        }

        public void Dispose()
        {
            Job.Moved = null;
            Job.Did = null;
            if (_closing.IsCancellationRequested) return;
            _closing.Cancel();
            if (!Over && !Died) _ = Leave();
        }

        async Task Leave()
        {
            try
            {
                await _online.Ask(HttpMethod.Delete, "/walkin");
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused)
            {
                // The server works it out for itself after a while.
            }
        }

        void Moved(float dt)
        {
            _sinceStep += dt;
            if (_sinceStep >= StepTime || Job.States[Job.Me.Id].State != _flags) WriteStep();
        }

        void WriteStep()
        {
            var me = Job.States[Job.Me.Id];
            _flags = me.State;
            if (_sinceStep < 0.00001f) return;
            _news.Append(Move(_sinceStep, me));
            _sinceStep = 0;
        }

        static string Move(float took, EntityState me) =>
            FormattableString.Invariant($"move {took:0.######} {me.Position.X:0.####} {me.Position.Y:0.####} {me.Position.Z:0.####} {me.Yaw:0.#} {me.Pitch:0.#} {me.State}\n");

        /// <summary>
        /// Where you go while the house with the burglar in it is still being built. The server has you in there from the moment it was
        /// asked, so it has to hear how you got to where you are, or it'd put you back.
        /// </summary>
        public sealed class Footsteps
        {
            readonly BreakIn _job;
            readonly StringBuilder _steps = new StringBuilder();
            float _since;

            public Footsteps(BreakIn job)
            {
                _job = job;
                job.Moved = Moved;
            }

            void Moved(float dt)
            {
                _since += dt;
                if (_since >= StepTime) Write();
            }

            void Write()
            {
                if (_since >= 0.00001f) _steps.Append(Move(_since, _job.States[_job.Me.Id]));
                _since = 0;
            }

            /// <summary>Stops listening, and says where you've been.</summary>
            public string Stop()
            {
                _job.Moved = null;
                Write();
                return _steps.ToString();
            }
        }

        void Did(string what)
        {
            WriteStep();
            _news.Append(what).Append('\n');
        }

        async Task Run()
        {
            try
            {
                while (!Over && !Died)
                {
                    await Task.Delay(SendEvery, _closing.Token);
                    string news = _news.ToString();
                    _news.Clear();
                    string reply = await Tell(news);
                    if (_closing.IsCancellationRequested) return;
                    Read(reply);
                }
            }
            // Only when it was us that stopped. A request that took too long is cancelled too, and that's the connection.
            catch (OperationCanceledException) when (_closing.IsCancellationRequested)
            {
                return; // you've gone back out
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is FormatException || e is IndexOutOfRangeException)
            {
                if (e is FormatException || e is IndexOutOfRangeException) Debug.LogException(e);
                if (_closing.IsCancellationRequested) return;
                Job.HearOther(null, false);
                Over = true;
            }
            if (Over) Ended?.Invoke();
        }

        async Task<string> Tell(string news)
        {
            string json = JsonUtility.ToJson(new Report { number = ++_number, text = news });
            var since = DateTime.UtcNow;
            while (true)
            {
                try
                {
                    return JsonUtility.FromJson<Answer>(await _online.Ask(HttpMethod.Post, "/walkin/say", json)).reply;
                }
                catch (Exception e) when (Online.Unreachable(e) && (DateTime.UtcNow - since).TotalSeconds < GiveUpAfter)
                {
                    await Task.Delay(300, _closing.Token);
                }
            }
        }

        void Read(string reply)
        {
            foreach (string line in (reply ?? "").Split('\n'))
            {
                var words = line.Split(' ');
                int Whole(int i) => int.Parse(words[i], CultureInfo.InvariantCulture);
                float Number(int i) => float.Parse(words[i], CultureInfo.InvariantCulture);
                switch (words[0])
                {
                    case "time": Job.HearTime(Number(1)); break;
                    case "is": Job.HearChange((EntityKind)Whole(1), Whole(2), StateText.Read(words, 3)); break;
                    case "alarm": Job.HearAlarm(Number(1), Number(2) < 0 ? (float?)null : Number(2), words.Length > 3); break;
                    case "them": Job.HearOther(StateText.Read(words, 2), words[1] == "1"); break;
                    case "nobody": Job.HearOther(null, false); break;
                    case "hold": Job.HearGrab(words[1] == "1"); break;
                    case "down": Job.HearDown(Number(1)); break;
                    case "bill": Bill = Whole(1); break;
                    case "crowd":
                        if (Whole(1) > 1) Crowded?.Invoke(Whole(1));
                        break;
                    case "over": Over = true; break;
                    case "made": Job.HearMade(); break;
                    case "back":
                        var me = StateText.Read(words, 1);
                        Job.CorrectRobber(me, -1);
                        // Everything since then followed from something that didn't happen.
                        _news.Clear();
                        _sinceStep = 0;
                        PutBack?.Invoke(me.Position.ToUnity());
                        break;
                    case "died":
                        Died = true;
                        Job.End(Outcome.Died, line.Substring(5));
                        break;
                }
            }
        }

#pragma warning disable 0649 // filled in by JsonUtility
        [Serializable] sealed class Report { public int number; public string text; }
        [Serializable] sealed class Answer { public string reply; }
#pragma warning restore 0649
    }
}
