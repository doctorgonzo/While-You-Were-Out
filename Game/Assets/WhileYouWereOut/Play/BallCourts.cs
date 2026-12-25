using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The balls on the courts. The server only says who has one, or how it was thrown and how long ago, and every game works out the same
    /// bounces from that. Offline, they're all yours. (Issue 80)
    /// </summary>
    public sealed class BallCourts : MonoBehaviour
    {
        sealed class One
        {
            public int Court, N = -1, Holder, Hits;
            public Vector3 Middle; // on the street
            public BallFlight Flight = new BallFlight(Rules.Court.Waits, System.Numerics.Vector3.Zero);
            public float Thrown; // when, on the game's clock
            public Transform Ball;
            public RobberBody In; // whose hands it's in, if they aren't yours
            public bool Yours, Asking; // yours is who threw it. Asking is while the server's making up its mind
        }

        const float Seen = 110, Heard = 45, JustNow = 0.3f;

        Neighborhood _street;
        OnlineHouse _home;
        readonly List<One> _all = new List<One>();
        One _mine; // the one you've got
        int _kept;

        /// <summary>You've got one of them.</summary>
        public bool IsMine => _mine != null;

        /// <summary>How many of yours have gone in since you last missed.</summary>
        public int Streak { get; private set; }

        public static BallCourts Open(Neighborhood street, OnlineHouse home)
        {
            var courts = new GameObject("Basketballs").AddComponent<BallCourts>();
            courts.transform.SetParent(street.transform, false);
            (courts._street, courts._home) = (street, home);
            if (!HouseView.Model("basketball")) return courts;
            for (int square = 0; square < Road.SquaresFor(street.Lots.Count / 2); square++)
            {
                if (!Court.Has(square)) continue;
                var middle = Court.Middle(square);
                var one = new One { Court = square, Middle = new Vector3(middle.X, 0, middle.Y), Ball = new GameObject("Basketball").transform };
                one.Ball.SetParent(courts.transform, false);
                one.Ball.localPosition = one.Middle + one.Flight.At.ToUnity(); // or it's in the road until somebody looks (Issue 106)
                HouseView.AddModel(HouseView.Model("basketball"), one.Ball, Vector3.zero, new Color(0.9f, 0.45f, 0.1f));
                courts._all.Add(one);
            }
            return courts;
        }

        /// <summary>What the server says about the ones near here.</summary>
        public void Hear(OnlineHouse.BallText[] balls)
        {
            foreach (var said in balls ?? Array.Empty<OnlineHouse.BallText>())
            {
                var one = _all.Find(o => o.Court == said.court);
                if (one == null || one.Asking || said.n <= one.N) continue;
                bool shot = one.Holder != 0 && one.Holder == said.by && said.holder == 0 && (said.wayX != 0 || said.wayZ != 0);
                if (shot && one.In) one.In.ShootBall();
                Miss(one);
                if (_mine == one) _mine = null; // they've lost track of you
                (one.N, one.Holder, one.Yours) = (said.n, said.holder, false);
                Start(one, new System.Numerics.Vector3(said.x, said.y, said.z), new System.Numerics.Vector3(said.wayX, said.wayY, said.wayZ), said.age);
            }
        }

        static void Start(One one, System.Numerics.Vector3 from, System.Numerics.Vector3 way, float age)
        {
            (one.Flight, one.Thrown, one.Hits) = (new BallFlight(from, way), Time.time - age, 0);
        }

        /// <summary>One of yours didn't go in.</summary>
        void Miss(One one)
        {
            if (one.Yours && !one.Flight.WentIn) Streak = 0;
        }

        Vector3 InWorld(One one, Vector3 fromMiddle) => transform.TransformPoint(one.Middle + fromMiddle);
        Vector3 FromMiddle(One one, Vector3 world) => transform.InverseTransformPoint(world) - one.Middle;

        One Near(Vector3 feet)
        {
            foreach (var one in _all)
            {
                if (one.Holder != 0 || one.Asking || one == _mine) continue;
                var to = InWorld(one, one.Flight.At.ToUnity()) - feet;
                if (to.y < 2.2f && new Vector2(to.x, to.z).sqrMagnitude < 1.5f * 1.5f) return one;
            }
            return null;
        }

        public bool InReach(Vector3 feet) => _mine == null && Near(feet) != null;

        public async void Take(Vector3 feet)
        {
            if (!(Near(feet) is { } one)) return;
            Miss(one);
            (_mine, _kept, one.Yours) = (one, Time.frameCount, false);
            Sounds.PlayVaried("ball_catch", one.Ball.position);
            if (_home != null && !await Ask(one, () => _home.TakeBall(one.Court)) && this && _mine == one) _mine = null;
        }

        /// <summary>Where it's drawn, for as long as you've got it. It's put down by itself once nobody says. False if you've gone too far with it.</summary>
        public bool Keep(Vector3 at, Vector3 feet)
        {
            if (_mine == null) return false;
            var off = FromMiddle(_mine, feet);
            if (!Court.Reaches(new System.Numerics.Vector2(off.x, off.z))) return false;
            _mine.Ball.position = at;
            _kept = Time.frameCount;
            return true;
        }

        /// <summary>A shot from your eyes, in the world, after holding it back this long, from 0 to 1.</summary>
        public void Shoot(Vector3 eyes, float yaw, float pitch, float held)
        {
            if (_mine == null) return;
            var (from, way) = Court.Shot(FromMiddle(_mine, eyes).ToRules(), yaw - _street.Turn, pitch, held);
            Throw(from, way, true);
        }

        public void PutDown()
        {
            if (_mine == null) return;
            var at = FromMiddle(_mine, _mine.Ball.position);
            at = new Vector3(Mathf.Clamp(at.x, -Court.Wide, Court.Wide), Mathf.Clamp(at.y, Court.Radius, 1.5f), Mathf.Clamp(at.z, -Court.Far, Court.Far));
            Throw(Court.Rounded(at.ToRules()), System.Numerics.Vector3.Zero, false);
        }

        async void Throw(System.Numerics.Vector3 from, System.Numerics.Vector3 way, bool shot)
        {
            var one = _mine;
            _mine = null;
            one.Yours = shot;
            Start(one, from, way, 0);
            if (_home == null) return;
            while (one.Asking) // they haven't said yet whether you've got it
            {
                await Task.Yield();
                if (!this) return;
            }
            await Ask(one, () => _home.ThrowBall(one.Court, from, way));
        }

        async Task<bool> Ask(One one, Func<Task<int>> what)
        {
            one.Asking = true;
            try
            {
                one.N = await what();
                return true;
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                one.N = -1; // whatever they say next is how it is
                return false;
            }
            finally
            {
                one.Asking = false;
            }
        }

        void LateUpdate()
        {
            if (_mine != null && Time.frameCount - _kept > 3) PutDown(); // they've got in a van, or gone in somewhere, or got a camera out
            var eyes = Camera.main;
            if (!eyes) return;
            foreach (var one in _all)
            {
                float far = Vector3.Distance(InWorld(one, Vector3.zero), eyes.transform.position);
                var hands = one != _mine && one.Holder != 0 && _street.Passersby ? _street.Passersby.BodyOf(one.Holder) : null;
                if (one.In && one.In != hands) one.In.Ball = null;
                one.In = hands;
                if (hands) hands.Ball = one.Ball; // and it's put there once they've been posed
                bool seen = far < Seen && (one == _mine || one.Holder == 0 || hands);
                if (one.Ball.gameObject.activeSelf != seen) one.Ball.gameObject.SetActive(seen);
                if (one == _mine || one.Holder != 0 || !seen) continue;

                var was = one.Ball.position;
                float age = Time.time - one.Thrown;
                one.Flight.RunTo(age);
                var at = InWorld(one, one.Flight.At.ToUnity());
                one.Ball.position = at;
                var moved = at - was;
                moved.y = 0;
                if (moved.sqrMagnitude is > 1e-8f and < 1) one.Ball.rotation = Quaternion.AngleAxis(moved.magnitude / Court.Radius * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, moved)) * one.Ball.rotation;
                for (; one.Hits < one.Flight.Hits.Count; one.Hits++)
                {
                    var (what, hard, when) = one.Flight.Hits[one.Hits];
                    if (what == BallHits.Basket && one.Yours) Streak++;
                    if (age - when < JustNow && far < Heard) Sounds.PlayVaried(SoundOf(what), at, what == BallHits.Basket ? 1 : Mathf.Clamp(hard / 6, 0.1f, 1));
                }
                if (!one.Yours || !one.Flight.IsStill) continue;
                Miss(one);
                one.Yours = false;
            }
        }

        static string OnGrass => Winter.IsHere ? "ball_bounce_snow" : "ball_bounce_grass";

        static string SoundOf(BallHits what) => what switch
        {
            BallHits.Pavement => "ball_bounce", BallHits.Grass => OnGrass, BallHits.Board => "ball_backboard", BallHits.Basket => "ball_swish", _ => "ball_rim",
        };

        /// <summary>What it sounds like on the ground here.</summary>
        public string Bounce(Vector3 world)
        {
            foreach (var one in _all)
            {
                var off = FromMiddle(one, world);
                if (Court.IsOnPavement(off.x, off.z)) return "ball_bounce";
            }
            return OnGrass;
        }
    }

    /// <summary>With a ball: dribbling it, picking it up, and letting go. (Issue 80)</summary>
    public sealed partial class RobberBody
    {
        const float PicksUpFor = 1, Follows = 0.8f; // seconds. The last is what's left of a shot once the ball's gone
        Transform _ball;
        float _ballWas, _pickingUp, _following;

        /// <summary>The one they've got, or null. It goes wherever their hands put it.</summary>
        public Transform Ball
        {
            get => _ball;
            set
            {
                if (value && !_ball) (_pickingUp, _following) = (PicksUpFor, 0);
                _ball = value;
            }
        }

        bool HoldsBall => _ball || _following > 0;

        /// <summary>They've just let go of it.</summary>
        public void ShootBall() => (_ball, _following) = (null, Follows);

        string PoseWithBall(string pose)
        {
            bool stands = pose == "idle";
            if (!stands && pose != "walk" && pose != "run") return null;
            string plays = _following > 0 ? BallPath.Shoot : stands ? _pickingUp > 0 ? BallPath.PickUp : BallPath.Dribble : BallPath.DribbleWalk;
            return _poses.ContainsKey(plays) ? plays : null;
        }

        void HoldBall()
        {
            _pickingUp -= Time.deltaTime;
            _following -= Time.deltaTime;
            if (!_ball) return;
            string pose = null;
            foreach (string each in new[] { BallPath.Dribble, BallPath.DribbleWalk, BallPath.PickUp })
                if (_poses.TryGetValue(each, out var it) && it == _pose) pose = each;
            float time = _pose.Time;
            _ball.position = transform.TransformPoint(BallPath.At(pose, time) * Size);
            if (BallPath.Bounced(pose, _ballWas, time)) Sounds.PlayVaried("ball_bounce", _ball.position, 0.5f);
            _ballWas = time;
        }
    }

    /// <summary>You, with a ball. (Issue 80)</summary>
    public sealed partial class StreetPlayer
    {
        float _windUp = -1, _dribble, _inHands; // the first is how far back the shot is, or less than nothing, and the last is 1 with both hands on it
        int _toldStreak;

        /// <summary>True if the keys are for the ball just now, and nothing else.</summary>
        bool PlayBall(RobberInput input, Vector3 here, bool pressed, float dt)
        {
            var balls = _street.Balls;
            if (!balls) return false;
            if (balls.Streak != _toldStreak)
            {
                _toldStreak = balls.Streak;
                if (_toldStreak > 1) Tell($"{_toldStreak} in a row");
            }
            if (_canOut || _motor.Flies || SelfView.IsUp) return false; // which puts it down
            if (!balls.IsMine)
            {
                (_windUp, _inHands, _dribble) = (-1, 1, 0.5f);
                if (!balls.InReach(here)) return false;
                Prompt = "Pick up the ball";
                if (input.Use) balls.Take(here);
                return true;
            }
            var eyes = Eyes.transform;
            if (input.SwingHeld) HoldProgress = _windUp = Mathf.Clamp(_windUp + dt / Court.Charges, 0.01f, 1);
            else if (_windUp > 0)
            {
                balls.Shoot(eyes.position, _yaw, _pitch, _windUp);
                _windUp = -1;
                return true;
            }
            ToolPrompt = "Hold to shoot";
            OtherPrompt = "Put it down";

            bool both = _windUp > 0 || _motor.Crouched || !_motor.Grounded;
            _inHands = Mathf.MoveTowards(_inHands, both ? 1 : 0, 7 * dt);
            float was = _dribble;
            if (_inHands < 1) _dribble += dt / Mathf.Lerp(0.66f, 0.5f, _motor.Speed / 6);
            var turned = Quaternion.Euler(0, _yaw, 0);
            var down = here + turned * new Vector3(0.32f, 0, 1.05f);
            if (_dribble >= 1)
            {
                _dribble -= 1;
                if (_inHands < 0.5f) Sounds.PlayVaried(balls.Bounce(down), down, 0.5f);
            }
            // Up to the hand and down again, just inside the bottom of what you can see.
            var bouncing = down + Vector3.up * (Court.Radius + 0.98f * 4 * _dribble * (1 - _dribble));
            var held = eyes.TransformPoint(0, -0.32f + 0.14f * Mathf.Max(0, _windUp), 0.62f);
            if (!balls.Keep(Vector3.Lerp(bouncing, held, Mathf.SmoothStep(0, 1, _inHands)), here) || pressed) balls.PutDown();
            return true;
        }
    }
}
