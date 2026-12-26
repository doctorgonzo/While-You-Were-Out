using System;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Your own can of spray paint. Point it at a wall to see where the piece would go, and hold it there until it's done. It works the same
    /// on the street and on a job, and the server has the last word on all of it. (0.8.10)
    /// </summary>
    public sealed class SprayCan : IDisposable
    {
        const float Shakes = 0.35f, StrayBy = 0.7f, ShoutsAt = 0.12f;

        enum Stage { Idle, Asking, Painting, Finishing }

        readonly Neighborhood _street;
        readonly IPaintServer _home;
        readonly Murals _murals;
        Stage _stage;
        Mural _preview, _mine;
        SprayMist _mist;
        AudioSource _hiss;
        Tag _want;
        float _so, _takes, _shoutAt, _saidUntil;
        int _piece, _ran = -9, _attempt;
        bool _otherHeld, _swung, _cleaning;
        string _said;

        public SprayCan(Neighborhood street, IPaintServer home, Murals murals)
        {
            (_street, _home, _murals) = (street, home, murals);
            _piece = Mathf.Clamp(PlayerPrefs.GetInt("graffiti.piece", 0), 0, Graffiti.Pieces.Length - 1);
        }

        public string Prompt { get; private set; }
        public string OtherPrompt { get; private set; }
        public float Progress { get; private set; }

        /// <summary>Which piece it's set to, by where it is in the list.</summary>
        public int Piece { get => _piece; set => _piece = value; }

        /// <summary>The can's going, or about to be.</summary>
        public bool Painting => _stage != Stage.Idle;

        /// <summary>The color of can the piece they've picked needs.</summary>
        public string Color => Graffiti.Pieces[(_mine?.Tag ?? _want)?.Piece ?? _piece].Can;

        /// <summary>That piece as other games are told about it, so they see the same can.</summary>
        public int Number => ((_mine?.Tag ?? _want)?.Piece ?? _piece) + 1;

        public void Dispose()
        {
            Stop(tell: false);
            _mist?.Remove();
            _mist = null;
        }

        /// <summary>Every frame. Nobody's holding it any more if it hasn't been run since the last one.</summary>
        public void Tick(float dt)
        {
            if (Time.frameCount - _ran <= 2) return;
            Prompt = OtherPrompt = null;
            Hide();
            if (Painting && _stage != Stage.Finishing) Stop();
            else _mist?.Run(null, Vector3.up, default, _murals.Eyes);
        }

        void Hide()
        {
            _preview?.Remove();
            _preview = null;
        }

        /// <summary>
        /// The can's in hand. Only is the lot they're on a job at, or null on the street. True if there's something here for it to do, so
        /// whatever else the keys are for has to wait.
        /// </summary>
        public bool Run(RobberInput input, Camera eyes, Neighborhood.Lot only, float dt)
        {
            _ran = Time.frameCount;
            Prompt = OtherPrompt = null;
            Progress = 0;
            bool started = input.SwingHeld && !_swung, pressed = input.CrackHeld && !_otherHeld;
            (_swung, _otherHeld) = (input.SwingHeld, input.CrackHeld);
            if (Painting) return Paint(input, eyes, dt);
            _mist?.Run(null, Vector3.up, default, eyes);

            var tag = Aim(eyes, only, out bool wall);
            if (!wall)
            {
                Hide();
                return false;
            }
            OtherPrompt = Graffiti.Pieces[_piece].Name;
            int turn = pressed ? 1 : input.CrackHeld ? input.Next : 0; // hold it down to go through them with the wheel
            if (turn != 0)
            {
                _piece = (_piece + turn + Graffiti.Pieces.Length) % Graffiti.Pieces.Length;
                PlayerPrefs.SetInt("graffiti.piece", _piece);
                Sounds.PlayVaried("spray_shake", eyes.transform.position, 0.5f);
                return true;
            }
            if (Time.time < _saidUntil) Prompt = _said;
            if (tag == null)
            {
                Hide();
                Prompt ??= "Not enough wall";
                return true;
            }
            bool full = IsFull(tag);
            Preview(tag, full);
            Prompt ??= full ? "No room left here. Go over something" : "Hold to spray it";
            if (started && !full) Start(tag);
            return true;
        }

        /// <summary>Where the piece would go. Wall is whether they're pointing at one at all.</summary>
        Tag Aim(Camera eyes, Neighborhood.Lot only, out bool wall)
        {
            wall = false;
            if (!Physics.Raycast(eyes.transform.position, eyes.transform.forward, out var hit, Graffiti.Reach, Layers.UseMask, QueryTriggerInteraction.Ignore)) return null;
            if (Mathf.Abs(hit.normal.y) > 0.3f || hit.collider.gameObject.layer != Layers.Solid) return null;
            var p = _street.transform.InverseTransformPoint(hit.point);
            var way = _street.transform.InverseTransformDirection(hit.normal);
            if (only == null && _street.YardAt(p) is { } yard && yard)
            {
                var there = p - yard.transform.localPosition;
                var tag = Graffiti.Place(null, Graffiti.StorageIn(StorageLot.SquareAt(p.x, p.z)), there.ToRules(), Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, _piece);
                wall = tag != null;
                return tag;
            }
            var lot = only ?? _street.LotBeside(p);
            if (lot == null) return null;
            var house = only != null ? lot.Job.House : lot.House;
            var at = lot.FromStreet(p).ToRules();
            way = Quaternion.Euler(0, -lot.Yaw, 0) * way;
            float yaw = Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
            wall = Graffiti.IsWall(house, at, yaw);
            return wall ? Graffiti.Place(house, _street.NumberOf(lot), at, yaw, _piece) : null;
        }

        /// <summary>For letting them know they could get it out.</summary>
        public bool IsByWall(Camera eyes) => Aim(eyes, null, out bool wall) != null && wall;

        bool IsFull(Tag tag)
        {
            var here = _murals.Tags.Where(t => t.Lot == tag.Lot).ToList();
            return here.Count - Graffiti.Covers(tag, here).Count >= Graffiti.MostOnPlace;
        }

        void Preview(Tag tag, bool full)
        {
            if (_preview == null || _preview.Tag.Piece != tag.Piece || _preview.Tag.Lot != tag.Lot || _preview.Tag.Yaw != tag.Yaw || _preview.Tag.Scale != tag.Scale || (_preview.Tag.At - tag.At).Length() > 0.004f)
            {
                Hide();
                _preview = _murals.Make(tag);
            }
            _preview.Color = full ? new Color(1, 0.35f, 0.3f, 0.25f) : new Color(1, 1, 1, 0.38f + 0.07f * Mathf.Sin(Time.time * 4));
        }

        async void Start(Tag want)
        {
            (_stage, _want, _so) = (Stage.Asking, want, 0);
            int attempt = ++_attempt;
            Hide();
            Sounds.Play("spray_cap_pop", Hand);
            Sounds.PlayVaried("spray_shake", Hand);
            try
            {
                var (tag, takes) = await _home.StartGraffiti(want);
                if (attempt != _attempt || _stage != Stage.Asking)
                {
                    if (_stage == Stage.Idle) TellStopped(); // they let go before it had even answered
                    return;
                }
                (_stage, _takes) = (Stage.Painting, takes);
                _mine = _murals.Make(tag);
                _mine.Done = 0;
                _mist ??= _murals.MakeMist();
                _hiss = Sounds.Loop("spray_loop", _mine.Root.transform, Vector3.zero);
                (_hiss.minDistance, _hiss.maxDistance) = (2, 30);
                // Somebody across the road's had enough of it, now and then.
                _shoutAt = !tag.Inside && tag.Lot >= 0 && UnityEngine.Random.value < ShoutsAt ? takes * UnityEngine.Random.Range(0.3f, 0.8f) : float.MaxValue;
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (attempt != _attempt) return;
                _stage = Stage.Idle;
                Say(Online.Explain(e));
            }
        }

        Vector3 Hand => _murals.Eyes ? _murals.Eyes.transform.position + _murals.Eyes.transform.forward * 0.4f : Vector3.zero;

        void Say(string what)
        {
            (_said, _saidUntil) = (what, Time.time + 3);
            Sounds.PlayFlat("ui_denied");
        }

        bool Paint(RobberInput input, Camera eyes, float dt)
        {
            if (_stage == Stage.Finishing)
            {
                Progress = 1;
                _mist.Run(null, Vector3.up, default, eyes);
                return true;
            }
            if (!input.SwingHeld)
            {
                Stop();
                return true;
            }
            if (_stage == Stage.Asking || _mine == null) return true;
            var face = _mine.Root.transform;
            var landing = LandingOn(face, eyes);
            if (landing == null)
            {
                Stop();
                return true;
            }
            bool was = _so >= Shakes, shouted = _so >= _shoutAt;
            _so += dt;
            if (_so >= Shakes && !was)
            {
                Sounds.Play("spray_start_hiss", landing.Value);
                _hiss.Play();
            }
            if (_so >= _shoutAt && !shouted) Sounds.Play("neighbor_shout", face.position + Quaternion.Euler(0, UnityEngine.Random.Range(-60, 60), 0) * face.forward * 18 + Vector3.up * 3);
            Progress = Mathf.Clamp01(_so / _takes);
            _mine.Done = Mathf.Clamp01((_so - Shakes) / (_takes - Shakes));
            _mist.Run(_so >= Shakes ? landing : null, face.forward, Murals.ColorOf(Color), eyes);
            if (_so >= _takes) Finish();
            return true;
        }

        /// <summary>Where on the piece they're pointing, or null if they've looked away or walked off.</summary>
        static Vector3? LandingOn(Transform face, Camera eyes)
        {
            var from = eyes.transform.position;
            if (!new Plane(face.forward, face.position).Raycast(new Ray(from, eyes.transform.forward), out float far)) return null;
            var at = from + eyes.transform.forward * far;
            var on = Vector3.Scale(face.InverseTransformPoint(at), face.localScale);
            float half = face.localScale.x / 2, tall = face.localScale.y / 2;
            var body = face.InverseTransformPoint(from);
            if (Mathf.Abs(on.x) > half + StrayBy || Mathf.Abs(on.y) > tall + StrayBy || body.z > Graffiti.Reach + 0.4f || Mathf.Abs(body.x * face.localScale.x) > half + Graffiti.Reach) return null;
            // The paint only lands on what's being painted.
            return face.TransformPoint(new Vector3(Mathf.Clamp(on.x, -half, half) / face.localScale.x, Mathf.Clamp(on.y, -tall, tall) / face.localScale.y, 0));
        }

        async void Finish()
        {
            _stage = Stage.Finishing;
            Quiet();
            try
            {
                var (tag, covered) = await _home.FinishGraffiti();
                Clear();
                _murals.Put(tag, covered);
                Sounds.Play("spray_tag", Hand);
                await _home.RefreshPurse();
            }
            catch (Exception e) // anything at all, or the can would never paint again
            {
                if (!(Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)) Debug.LogException(e);
                if (_stage == Stage.Finishing)
                {
                    Clear();
                    Say(Online.Explain(e));
                }
            }
        }

        void Quiet()
        {
            if (_hiss && _hiss.isPlaying)
            {
                _hiss.Stop();
                Sounds.Play("spray_stop", _hiss.transform.position);
            }
        }

        void Clear()
        {
            _mine?.Remove();
            (_mine, _want, _hiss, _stage) = (null, null, null, Stage.Idle);
        }

        /// <summary>They let go of it, or somebody's stopped them. What's there so far comes to nothing, and the can's still good.</summary>
        public void Stop(bool tell = true)
        {
            Hide();
            if (tell && (_stage == Stage.Idle || _stage == Stage.Finishing)) return; // once it's finished, that's that
            bool asked = _stage == Stage.Painting;
            Quiet();
            Clear();
            _attempt++;
            if (asked && tell) TellStopped();
        }

        async void TellStopped()
        {
            try
            {
                await _home.StopGraffiti();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                // It'll notice by itself soon enough.
            }
        }

        // Scrubbing it off

        /// <summary>A piece on your own place that you're looking at up close, or null.</summary>
        public Tag ToScrub(Camera eyes)
        {
            if (_cleaning || Painting) return null;
            if (!Physics.Raycast(eyes.transform.position, eyes.transform.forward, out var hit, Graffiti.Reach, Layers.UseMask, QueryTriggerInteraction.Ignore)) return null;
            foreach (var tag in _murals.Tags)
            {
                var lot = _murals.LotOf(tag);
                if (lot == null || !lot.IsMine && !lot.IsMyShop) continue;
                var p = lot.FromStreet(_street.transform.InverseTransformPoint(hit.point)) - tag.At.ToUnity();
                p = Quaternion.Euler(0, -tag.Yaw, 0) * p;
                if (Mathf.Abs(p.z) < 0.3f && Mathf.Abs(p.x) < tag.Width / 2 && Mathf.Abs(p.y) < tag.Height / 2) return tag;
            }
            return null;
        }

        public async void Scrub(Tag tag)
        {
            if (_cleaning) return;
            _cleaning = true;
            try
            {
                await _home.CleanGraffiti(tag.Id);
                _murals.Take(tag.Id);
                Sounds.PlayFlat("repair_done");
                await _home.RefreshPurse();
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                Say(Online.Explain(e));
            }
            finally
            {
                _cleaning = false;
            }
        }
    }
}
