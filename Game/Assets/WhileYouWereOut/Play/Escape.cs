using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    // The way out behind the poster, and out to the street with the laundry. (docs/plan-jailbreak.md, step 1)
    public sealed partial class StreetPlayer
    {
        const float GrateTakes = 1.2f, PsstAfter = 7, PeeksFor = 1.12f, ClimbsOut = 5;

        bool _digging, _crawling, _grateOff, _hiding, _wasInTruck, _hidBusy;
        float _dug, _far, _nextScrape, _crawlLeft, _psst, _grateHeld;
        Vector3 _hidFrom;

        /// <summary>What the server says about hiding in the laundry, or null if you aren't.</summary>
        OnlineHouse.HidingText HidIn => _street.Passersby ? _street.Passersby.Hiding : null;

        /// <summary>Whatever they were up to, they're in the cell now. Anybody pulled out of the laundry isn't going back to it when they're let out.</summary>
        void NewToCell() => (_digging, _crawling, _grateOff, _hiding, _wasInTruck, _dug, _far, _psst) = (false, false, false, false, false, 0, 0, PsstAfter);

        /// <summary>Behind the poster, with a spoon. True if that's what the keys are for.</summary>
        bool Dig(OnlineHouse.CellText cell, RobberInput input, float dt)
        {
            _digging = false;
            if (!Vents.Has(cell.cell)) return false;
            bool solitary = cell.cell == Jail.Solitary;
            var here = _motor.transform.position;
            if (!solitary && _psst > 0 && (_psst -= dt) <= 0) Sounds.Play("inmate_psst", here + Quaternion.Euler(0, Jail.LooksOut(cell.cell), 0) * new Vector3(2, 1.4f, 3));
            bool open = cell.dug >= 1;
            if (!open && cell.tries <= 0 && !solitary || !IsBy(here, Vents.Hole(cell.cell), Vents.Reach, solitary ? 0 : open ? 0.6f : 1)) return false;
            (Prompt, OtherPrompt) = (open ? "Crawl through" : cell.dug > 0 ? "Hold to keep digging" : solitary ? "Hold to dig" : "Hold to dig behind the poster", $"Hold to pay ${cell.fine:n0} and leave");
            _payHeld = input.CrackHeld ? _payHeld + dt : 0;
            if (_payHeld >= PayTakes)
            {
                PayUp();
                return true;
            }
            if (open)
            {
                HoldProgress = Mathf.Clamp01(_payHeld / PayTakes);
                if (!input.Use) return true;
                (_crawling, _far, _crawlLeft, _grateOff) = (true, 0.05f, 0, solitary);
                _yaw = Vents.LooksAt(cell.cell);
                Sounds.PlayFlat(solitary ? "climb_out" : "poster_up");
                return true;
            }
            _digging = input.UseHeld && _payHeld <= 0;
            _dug = _digging ? Mathf.Clamp(_dug + dt / Vents.Takes(cell.cell), cell.dug, cell.dug + 0.03f) : cell.dug;
            HoldProgress = Mathf.Clamp01(_payHeld > 0 ? _payHeld / PayTakes : _dug);
            if (!_digging) _nextScrape = 0;
            else if ((_nextScrape -= dt) <= 0)
            {
                _nextScrape = 1.1f;
                Sounds.PlayVaried(solitary && Random.value < 0.4f ? "dirt_toss" : "spoon_scrape", Up(Vents.Hole(cell.cell), solitary ? 0.1f : 0.5f), 0.8f);
            }
            return true;
        }

        static Vector3 Up(System.Numerics.Vector2 at, float up) => new Vector3(at.X, up, at.Y);

        /// <summary>On your stomach along the back of the cells. There's only on and back.</summary>
        void Crawl(OnlineHouse.CellText cell, RobberInput input, float dt)
        {
            float end = Vents.Long(cell.cell), grate = Vents.ToGrate(cell.cell);
            var (at, way) = Vents.At(cell.cell, _far);
            float turned = (_yaw - way) * Mathf.Deg2Rad;
            float goes = Mathf.Clamp(input.Move.Direction.y * Mathf.Cos(turned) - input.Move.Direction.x * Mathf.Sin(turned), -1, 1);
            float to = Mathf.Min(_far + goes * Vents.Crawls * dt, _grateOff ? end : grate);
            _crawlLeft -= Mathf.Abs(to - _far);
            if (_crawlLeft <= 0 && Mathf.Abs(goes) > 0.1f && to != _far)
            {
                _crawlLeft = 0.7f;
                Sounds.PlayVaried(cell.cell == Jail.Solitary ? "crawl_dirt" : "crawl_move", Up(at, 0.2f), 0.6f);
            }
            _far = to;
            if (_far <= 0)
            {
                _crawling = false;
                _motor.Teleport(Up(Vents.StartsAt(cell.cell), 0.03f));
                if (cell.cell != Jail.Solitary) Sounds.PlayFlat("poster_flap");
                return;
            }
            (at, _) = Vents.At(cell.cell, _far);
            float floor = Vents.Floor(cell.cell, _far);
            _motor.Teleport(Up(at, floor + 0.03f));
            // Down onto the floor, and up again at the other end.
            float stands = Mathf.Max(1 - _far / 0.6f, (_far - end + 0.5f) / 0.5f);
            _pitch = Mathf.Clamp(_pitch, -50, 50);
            Eyes.transform.SetPositionAndRotation(Up(at, floor + Mathf.Lerp(Vents.Eyes, 0.95f, stands)), Quaternion.Euler(_pitch, _yaw, 0));
            if (_grateOff || _far < grate - 0.35f)
            {
                _grateHeld = 0;
                return;
            }
            Prompt = "Hold to push the grate off";
            _grateHeld = input.UseHeld ? _grateHeld + dt : 0;
            HoldProgress = Mathf.Clamp01(_grateHeld / GrateTakes);
            if (_grateHeld < GrateTakes) return;
            _grateOff = true;
            Sounds.Play("vent_grate_off", Up(at, 0.4f) + Vector3.forward);
        }

        /// <summary>Under the laundry, or in the back of the truck. True if there's nothing else you can do this frame.</summary>
        bool RunHiding()
        {
            var hid = HidIn;
            var laundry = _street.Laundry;
            if (hid == null || !laundry)
            {
                if (_hiding) LeaveLaundry();
                return false;
            }
            if (!_hiding)
            {
                (_hiding, _hidFrom) = (true, _motor.transform.position);
                (_canOut, Aiming, _flashlight.On) = (false, false, false);
                Sounds.PlayFlat("laundry_hide");
                EaseOver();
            }
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            var input = Controls != null ? Controls() : _controls.Read();
            Prompt = OtherPrompt = ToolPrompt = Looking = LookingDetail = null;
            HoldProgress = 0;
            var (at, yaw, truck) = laundry.Hidden(hid.cart, hid.truck);
            if (truck && !_wasInTruck)
            {
                Tell("Stay down. It's leaving.");
                EaseOver();
            }
            _wasInTruck = truck;
            You.Turn(input.Turn, -30, 40);
            _motor.Teleport(at + Vector3.up * 0.03f);
            var eyes = truck ? at + Quaternion.Euler(0, yaw, 0) * new Vector3(0, 1.75f, -1.4f) : at + Vector3.up * PeeksFor; // peeking out over the edge. The laundry's piled as high as that
            Eyes.transform.SetPositionAndRotation(eyes, Quaternion.Euler(_pitch, _yaw, 0));
            Outdoors.Hear(this, truck, Dark, dt);
            if (truck || (laundry.Home & 1 << hid.cart) == 0) return true;
            Prompt = "Climb out";
            if (input.Use && !_hidBusy) Hide(-1);
            return true;
        }

        void LeaveLaundry()
        {
            _hiding = false;
            var was = Eyes.transform.position;
            EaseOver();
            if (_wasInTruck && !Jail.IsInside(new System.Numerics.Vector2(Feet.x, Feet.z)))
            {
                var (at, yaw) = LaundryRun.LetOut;
                _motor.Teleport(Up(at, 0.05f));
                (_yaw, _pitch) = (yaw, 0);
                Tell("This is your stop.");
                Sounds.PlayFlat("van_back_door");
            }
            else if (Told == null || Told.open) _motor.Teleport(_hidFrom);
            _wasInTruck = false;
            if (Vector3.Distance(was, _motor.transform.position) < ClimbsOut) return;
            // They've been wheeled off somewhere since.
            You.Cab.GetIn(false);
            Jolt.Flash(Color.black, 0.3f);
        }

        /// <summary>By a cart of laundry that isn't going anywhere just now. True if that's what the key's for.</summary>
        bool ByLaundry(RobberInput input, Vector3 here)
        {
            var laundry = _street.Laundry;
            if (!laundry) return false;
            for (int cart = 0; cart < LaundryRun.Carts.Length; cart++)
            {
                if ((laundry.Home & 1 << cart) == 0 || !IsBy(here, LaundryRun.Carts[cart].at, LaundryRun.Reach, 0.8f)) continue;
                Release();
                Prompt = "Hide in the laundry";
                if (input.Use && !_hidBusy) Hide(cart);
                return true;
            }
            return false;
        }

        async void Hide(int cart)
        {
            _hidBusy = true;
            try
            {
                await Home.HideInLaundry(cart);
            }
            catch (System.Exception e) when (Online.Unreachable(e) || e is Online.Refused || e is Online.OutOfDate)
            {
                if (this) Tell(Online.Explain(e));
            }
            finally
            {
                _hidBusy = false;
            }
        }
    }
}
