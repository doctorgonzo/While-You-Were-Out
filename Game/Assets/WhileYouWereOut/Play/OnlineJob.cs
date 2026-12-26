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
    /// Tells the server everything that happens during a break-in, a few times a second. The game carries on
    /// without waiting for an answer, and puts things right if the server says it went differently.
    /// </summary>
    public sealed class OnlineJob : IDisposable
    {
        const float StepTime = 1 / 15f;
        const int SendEvery = 80, StillHereEvery = 5000, GiveUpAfter = 35;

        readonly Online _online;
        readonly string _path;
        readonly StringBuilder _news = new StringBuilder();
        readonly CancellationTokenSource _closing = new CancellationTokenSource();
        float _sinceStep;
        int _flags, _logged, _number;

        public BreakIn Job { get; }

        /// <summary>True once the server has had the last word on how it ended.</summary>
        public bool Settled { get; private set; }

        /// <summary>The server says the burglar is really here.</summary>
        public event Action<Vector3> PutBack;

        /// <summary>It turns out what this piece of loot is.</summary>
        public event Action<int> Revealed;

        public OnlineJob(Online online, string id, BreakIn job)
        {
            _online = online;
            _path = "/robbery/" + id;
            Job = job;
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
            if (!Settled) _ = Leave();
        }

        /// <summary>Out of it, and not till the server's heard.</summary>
        public Task LeaveNow()
        {
            Job.Moved = null;
            Job.Did = null;
            _closing.Cancel();
            return Settled ? Task.CompletedTask : Leave();
        }

        async Task Leave()
        {
            try
            {
                string said = await _online.Ask(HttpMethod.Delete, _path);
                if (!string.IsNullOrEmpty(said)) Read(JsonUtility.FromJson<Answer>(said).reply);
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused)
            {
                // The server works it out for itself after a while.
            }
        }

        void Moved(float dt)
        {
            _sinceStep += dt;
            _last = Job.States[Job.Me.Id];
            int flags = Job.States[Job.Me.Id].State;
            if (_sinceStep < StepTime && flags == _flags && Job.Log.Count == _logged && !Job.Over) return;
            WriteStep();
        }

        EntityState _last; // where they were when they last moved
        int _seat = -1; // the one the server's been told about
        readonly VanSteps _van = new VanSteps();

        void WriteStep()
        {
            var me = Job.Me.Seat == _seat ? Job.States[Job.Me.Id] : _last; // getting in or out has moved them, and this is from before that
            _flags = me.State;
            _logged = Job.Log.Count;
            if (_seat == 0)
            {
                if (_sinceStep > 0 || Job.Over) _news.Append(_van.Step(Job.VanOf(Job.Me), ref _sinceStep));
                return;
            }
            if (_sinceStep < 0.00001f) return;
            if (_seat > 0)
            {
                _news.Append(FormattableString.Invariant($"sit {_sinceStep:0.######}\n"));
                _sinceStep = 0;
                return;
            }
            _news.Append(FormattableString.Invariant($"move {_sinceStep:0.######} {me.Position.X:0.####} {me.Position.Y:0.####} {me.Position.Z:0.####} {me.Yaw:0.#} {me.Pitch:0.#} {me.State}\n"));
            _sinceStep = 0;
        }

        void Did(string what)
        {
            Job.Me.Touched |= BreakIn.Touches(what);
            WriteStep();
            _news.Append(what).Append('\n');
            HearSeat();
        }

        /// <summary>The server's been told about the seat they're in, or told them.</summary>
        void HearSeat()
        {
            _seat = Job.Me.Seat;
            if (_seat != 0) _sinceStep = Mathf.Max(0, _sinceStep);
            else _van.Start(Job.VanOf(Job.Me));
        }

        async Task Run()
        {
            int quiet = 0;
            try
            {
                while (!Settled)
                {
                    await Task.Delay(SendEvery, _closing.Token);
                    quiet += SendEvery;
                    if (_news.Length == 0 && quiet < StillHereEvery && !Job.Over) continue;
                    quiet = 0;
                    // The bit that took the van off the lot, or the server wouldn't know they're away.
                    if (Job.Over && _seat == 0 && _sinceStep > 0) WriteStep();
                    string news = _news.ToString();
                    _news.Clear();
                    bool last = Job.Over;
                    string reply = await Tell(news);
                    if (_closing.IsCancellationRequested) return;
                    bool corrected = Read(reply);
                    if (!last || Settled || corrected) continue;
                    // The server doesn't think it's over. Being dead isn't something to argue about, but anything else is.
                    if (Job.Outcome == Outcome.Died)
                    {
                        await Leave(); // it says whether they're coming back
                        Settled = true;
                    }
                    else Job.CorrectRobber(Job.States[Job.Me.Id], Job.Held);
                }
            }
            // Only when it was us that stopped. A request that took too long is cancelled too, and that's the connection, below.
            catch (OperationCanceledException) when (_closing.IsCancellationRequested)
            {
                // The game is closing, or the player left.
            }
            catch (Online.Refused e)
            {
                Cut(e.Message.TrimEnd('.'));
            }
            catch (Exception e) when (Online.Unreachable(e))
            {
                Cut("Lost the connection");
            }
            // Anything else at all, or nobody's listening any more and the end screen waits forever.
            catch (Exception e)
            {
                Debug.LogException(e);
                Cut("Lost the connection");
            }
        }

        void Cut(string why)
        {
            if (_closing.IsCancellationRequested) return;
            WasCut = true;
            WasLeft = why.StartsWith("The van left");
            Settled = true;
            Job.End(Outcome.Died, why);
        }

        /// <summary>You came in to shop, and the server's heard you're robbing the place. (docs/plan-seamless.md, step 1)</summary>
        public bool NowRobbing { get; private set; }

        /// <summary>You've got photos of the place, so you know how long the police take.</summary>
        public bool Cased { get; private set; }

        bool _calmed;

        /// <summary>True once each time whoever robbed it is long gone, and it's an ordinary day in there again.</summary>
        public bool JustCalmed()
        {
            bool now = _calmed;
            _calmed = false;
            return now;
        }

        /// <summary>It ended because the server went away, so nothing was taken.</summary>
        public bool WasCut { get; private set; }

        /// <summary>The crew's leader drove off with the van, so it's over and nobody gets anything.</summary>
        public bool WasLeft { get; private set; }

        /// <summary>The crew's leader ended the job, so what's in the van is the crew's.</summary>
        public bool WasEnded { get; private set; }

        /// <summary>Whether the driver's seat is yours to take, once the server's said. The crew's leader has it, and anybody does once they're arrested.</summary>
        public bool? MayDrive { get; private set; }

        float _backAt = -1;

        /// <summary>They died on their crew's job, so they'll be back at the van and can walk in again.</summary>
        public bool ComesBack => _backAt >= 0;

        /// <summary>How many seconds until then.</summary>
        public float BackIn => ComesBack ? Mathf.Max(0, _backAt - Time.realtimeSinceStartup) : 0;

        /// <summary>Keeps trying for a while. The number lets the server spot something it has already heard.</summary>
        async Task<string> Tell(string news)
        {
            string json = JsonUtility.ToJson(new Report { number = ++_number, text = news });
            var since = DateTime.UtcNow;
            while (true)
            {
                try
                {
                    return JsonUtility.FromJson<Answer>(await _online.Ask(HttpMethod.Post, _path, json)).reply;
                }
                catch (Exception e) when (Online.Unreachable(e) && (DateTime.UtcNow - since).TotalSeconds < GiveUpAfter)
                {
                    await Task.Delay(500, _closing.Token);
                }
            }
        }

        /// <summary>Returns true if something the game thought happened didn't.</summary>
        bool Read(string reply)
        {
            bool corrected = false;
            foreach (string line in (reply ?? "").Split('\n'))
            {
                var words = line.Split(' ');
                int Number(int i) => int.Parse(words[i], CultureInfo.InvariantCulture);
                switch (words[0])
                {
                    case "is":
                        Job.Correct((EntityKind)Number(1), Number(2), StateText.Read(words, 3));
                        break;
                    case "checked":
                        Job.CorrectChecked(Array.ConvertAll(line.Substring(8).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), int.Parse));
                        break;
                    case "sawn":
                        Job.CorrectSawn(Array.ConvertAll(line.Substring(5).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), int.Parse));
                        break;
                    case "tools":
                        Toolbelt.Read(line.Substring(6), Job.Tools);
                        break;
                    case "customer":
                        Job.HearCustomer(Number(1) == 1);
                        NowRobbing = Number(1) == 0;
                        break;
                    case "full":
                        Job.ToldFull = Number(1) == 1;
                        break;
                    case "cased":
                        Cased = true;
                        break;
                    case "keeper":
                        Job.HearClerk(words);
                        break;
                    case "calm":
                        Job.Calm();
                        _calmed = true;
                        break;
                    case "piles":
                        Job.HearPiles(line.Substring(6));
                        break;
                    case "held":
                        Job.CorrectRobber(Job.States[Job.Me.Id], Number(1));
                        break;
                    case "back":
                        var me = StateText.Read(words, 1);
                        Job.CorrectRobber(me, Job.Held);
                        // Everything since then followed from something that didn't happen.
                        _news.Clear();
                        _sinceStep = 0;
                        corrected = true;
                        PutBack?.Invoke(me.Position.ToUnity());
                        break;
                    case "rival":
                        // Another burglar in here, as the server last saw them. (Issue 34)
                        if (Job.Has(EntityKind.Robber, Number(1)) && Number(1) > 0) Job.States[Job.Id(EntityKind.Robber, Number(1))] = StateText.Read(words, 2);
                        break;
                    case "wears":
                        if (words.Length > 2 && Number(1) > 0) Job.Wearing[Number(1)] = words[2]; // a rival's outfit (Issue 34 gaps)
                        break;
                    case "can":
                        if (words.Length > 2 && Number(1) > 0) Job.Cans[Number(1)] = Number(2); // and the color of their paint (0.8.11)
                        break;
                    case "phone":
                        if (words.Length > 2 && Number(2) == 1) Job.OnPhones.Add(Number(1)); // one of them's on the phone in there (0.8.11)
                        else Job.OnPhones.Remove(Number(1));
                        break;
                    case "mate":
                        Job.Mates.Add(Number(1)); // one of the rivals isn't one (Crews)
                        break;
                    case "foe":
                        Job.Mates.Remove(Number(1)); // whoever that was has gone, and this is somebody else
                        Job.Wearing.Remove(Number(1));
                        Job.Cans.Remove(Number(1));
                        break;
                    case "van" when words.Length > 2:
                        float Van(int i) => float.Parse(words[i], CultureInfo.InvariantCulture);
                        Job.HearVanAt(new JobVan(new System.Numerics.Vector3(Van(1), 0, Van(2)), Van(3), Van(4)));
                        if (corrected) HearSeat();
                        break;
                    case "wheel":
                        MayDrive = Number(1) != 0;
                        break;
                    case "seat":
                        Job.HearSeat(Number(1), Number(2));
                        if (Number(1) == 0) HearSeat();
                        break;
                    case "van":
                        _backAt = Time.realtimeSinceStartup + Number(1);
                        break;
                    case "called":
                        WasEnded = true;
                        break;
                    case "up":
                        Job.HearDown(0); // a crewmate got you up
                        RobberPlayer.WasHelped = true;
                        break;
                    case "their":
                        Job.HearChange((EntityKind)Number(1), Number(2), StateText.Read(words, 3));
                        break;
                    case "dog":
                        float Part(int i) => float.Parse(words[i], CultureInfo.InvariantCulture);
                        Job.HearDog((BreakIn.DogMind)Number(1), StateText.Read(words, 5), new System.Numerics.Vector3(Part(2), Part(3), Part(4)));
                        break;
                    case "cop":
                        float At(int i) => float.Parse(words[i], CultureInfo.InvariantCulture);
                        Job.HearCop(Number(1), (BreakIn.CopMind)Number(2), StateText.Read(words, 6), new System.Numerics.Vector3(At(3), At(4), At(5)));
                        break;
                    case "csay":
                        Job.HearSaid(Number(1), (CopLine)Number(2));
                        break;
                    case "beat":
                        float Beat(int i) => float.Parse(words[i], CultureInfo.InvariantCulture);
                        Job.HearBeat(Number(1), (BreakIn.CopMind)Number(2), StateText.Read(words, 6), new System.Numerics.Vector3(Beat(3), Beat(4), Beat(5)));
                        break;
                    case "made":
                        Job.HearMade();
                        break;
                    case "bit":
                        Job.HearBite();
                        break;
                    case "answer":
                        Job.HearAnswer(Number(1), float.Parse(words[2], CultureInfo.InvariantCulture), Number(3) == 1);
                        break;
                    case "spots":
                        float Spot(int i) => float.Parse(words[i], CultureInfo.InvariantCulture);
                        Job.HearSpots(Spot(1), Spot(2), Spot(3));
                        break;
                    case "loose":
                        Job.HearLooseDog(Number(1), StateText.Read(words, 2));
                        break;
                    case "owner":
                        Job.HearOther(words.Length > 2 ? StateText.Read(words, 2) : (EntityState?)null, words[1] == "seen");
                        break;
                    case "grabbed":
                        Job.HearGrab(Number(1) == 1);
                        break;
                    case "onphone":
                        Job.HearResidentPhone(Number(1) == 1);
                        break;
                    case "clerk":
                        Job.HearClerkPhone(Number(1) == 1);
                        break;
                    case "spotted":
                        Job.Spotted = true;
                        break;
                    case "panel":
                        Job.Disarmed = Number(1) == 1;
                        break;
                    case "reveal":
                        Job.Reveal(Number(1), words[2]);
                        Job.House.Loot[Number(1)].Yours = words.Length > 3;
                        Revealed?.Invoke(Number(1));
                        break;
                    case "alarm":
                        float at = float.Parse(words[1], CultureInfo.InvariantCulture), police = float.Parse(words[2], CultureInfo.InvariantCulture);
                        Job.HearAlarm(at, police < 0 ? (float?)null : police, words.Length > 3 && words[3] == "quiet");
                        break;
                    case "worth":
                        Job.House.Loot[Number(1)].Value = Number(2);
                        break;
                    case "over":
                        Enum.TryParse(words[1], out Outcome outcome);
                        Job.End(outcome, words.Length > 2 && words[2] != "" ? line.Substring(words[0].Length + words[1].Length + 2) : null);
                        Settled = true;
                        break;
                }
            }
            return corrected;
        }

#pragma warning disable 0649 // filled in by JsonUtility
        [Serializable] sealed class Report { public int number; public string text; }
        [Serializable] sealed class Answer { public string reply; }
#pragma warning restore 0649
    }
}
