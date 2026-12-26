using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>The police on their way: a siren that gets louder, then lights, then a car pulling up behind the van.</summary>
    public sealed class PoliceCar : MonoBehaviour
    {
        const float StaysFor = 90; // parked out front, once the burglar's gone

        BreakIn _job;
        Neighborhood _street;
        float _left, _parked; // after the job's over, it keeps its own time
        float _drives; // how long it's in sight for, once the job's over
        bool _onStreet;
        Renderer[] _parts;
        float _loud;
        AudioSource _siren;
        FlashingLights _lights;
        Headlights _headlights;
        Wheels _wheels;
        readonly RobberBody[] _cops = new RobberBody[BreakIn.MostCalled];
        readonly BreakIn.CopMind[] _was = new BreakIn.CopMind[BreakIn.MostCalled];
        readonly CopMode[] _mode = new CopMode[BreakIn.MostCalled];
        readonly float[] _stride = new float[BreakIn.MostCalled];
        Transform _second; // when more than two of them come
        float _secondLeft = BreakIn.SecondCarBehind;
        Vector3 _spots; // where each of them stops, which the server can change its mind about on the way (BreakIn.SpotOf)

        /// <summary>Meters a second further up or back the street, when somebody's parked where they were going to stop.</summary>
        public const float MovesUp = 9;

        bool _cuffed, _quiet;
        Transform _wagon; // comes for whoever got cuffed (docs/plan-unused-models.md)
        float _wagonLeft = WagonTakes;
        const float WagonTakes = 8;

        /// <summary>
        /// The same car, still on its way once you've driven off: parent is the robbed house as the street has it now. It comes into
        /// sight as it would have, and leaves after a while.
        /// </summary>
        public static PoliceCar Follow(BreakIn job, Transform parent)
        {
            var car = Send(job, parent);
            (car._onStreet, car._left, car._drives) = (true, Mathf.Max(0, job.PoliceAt - job.Time), job.CarDrives);
            car.Update();
            return car;
        }

        /// <summary>Which of these two have gone to the jail with somebody in them, as everybody else's game has it. The wagon's never needed then.</summary>
        int Taken => _street && _job.OnLot >= 0 ? SharedPolice.For(_street).Taken(_job.OnLot) : 0;

        /// <summary>One that's pulled up after its burglar left. From then on, whoever the server says is there is there.</summary>
        public bool HasPulledUp => _onStreet && _left <= 0;

        public static PoliceCar Send(BreakIn job, Transform parent)
        {
            var car = new GameObject("Police car").AddComponent<PoliceCar>();
            car._job = job;
            car.transform.SetParent(parent, false);
            var model = HouseView.Model("police_car");
            var body = model ? model : HouseView.Model("car_parked"); // anybody's car, until there's a real one
            if (body) HouseView.AddModel(body, car.transform, Vector3.zero, Color.white);
            else Look.Box("Body", car.transform, Vector3.up * 0.7f, new Vector3(1.8f, 1.3f, 4.4f), Color.white, collides: false);
            car._wheels = Wheels.Add(car.transform);
            car._lights = FlashingLights.Add(car.transform, "police_car");
            car._headlights = Headlights.WhenDark(car.transform, "police_car");
            car._siren = Sounds.Loop("siren", car.transform, Vector3.up * 1.5f);
            car._loud = car._siren.volume;
            car._quiet = job.QuietPolice;
            car._spots = new Vector3(job.SpotOf(0), job.SpotOf(1), job.SpotOf(2));
            (car._siren.minDistance, car._siren.maxDistance, car._siren.dopplerLevel) = (12, Police.SirensFor * Police.Speed + 30, 0.4f);
            car.Update();
            car._siren.Play();
            return car;
        }

        void Update()
        {
            if (!_street) _street = GetComponentInParent<Neighborhood>();
            int taken = Taken;
            if (_job.CarsTaken != taken) _job.HearCarsTaken(taken);
            bool gone = (taken & 1) != 0;
            if (taken != 0 && _wagon) Destroy(_wagon.gameObject);
            _quiet &= _onStreet || _job.QuietPolice; // until something in there goes off after all
            if (!_onStreet) _left = Mathf.Max(0, _job.PoliceAt - _job.Time);
            else _left = Mathf.Max(0, _left - Time.deltaTime);
            float left = _left;
            if (_onStreet)
            {
                // Out of sight until it would have been heard, and gone again after a while out front.
                bool coming = left < _drives && !gone;
                foreach (var part in _parts ??= GetComponentsInChildren<Renderer>()) part.enabled = coming;
                _headlights.Hidden = !coming;
                _wheels.enabled = coming; // nobody runs into one they can't see
                if (!coming) _siren.volume = 0;
                else if (left > 0) _siren.volume = _loud;
                else _siren.volume = Mathf.MoveTowards(_siren.volume, 0, Time.deltaTime / 3); // pulled up: the siren goes off, the lights stay on
                if (left <= 0 && (_parked += Time.deltaTime) > StaysFor)
                {
                    var lot = _street.Lots[_job.OnLot];
                    PoliceLeaving.Go(gone ? null : transform, _second, _street, lot, _job.House.Van, _job.Answering?.OtherWay == true, _spots.x, _spots.y);
                    _second = null; // it isn't this one's any more
                    enabled = false;
                    Destroy(_siren.gameObject);
                    if (gone) Destroy(gameObject);
                    else Destroy(this);
                    return;
                }
            }
            else if (gone != _hidden) Hide(gone);
            _spots = Vector3.MoveTowards(_spots, new Vector3(_job.SpotOf(0), _job.SpotOf(1), _job.SpotOf(2)), MovesUp * Time.deltaTime);
            Drive(transform, _street, _job.OnLot, _job.House.Van, left, _spots.x, _job.Answering?.OtherWay == true);
            if (!_onStreet) ShowOfficers();
            if ((taken & 2) != 0)
            {
                if (_second) Destroy(_second.gameObject);
                _second = null;
            }
            else if (_second || _job.CopsSent > BreakIn.Responders)
            {
                _secondLeft = Mathf.Max(0, _secondLeft - Time.deltaTime);
                SecondCar(ref _second, transform.parent, _street, _job.OnLot, _job.House.Van, _secondLeft, _quiet, _spots.y);
            }
            bool seen = (!_onStreet || left < _drives) && !(_quiet && left > 0); // no siren, and no lights until it's pulled up
            if (_quiet) _siren.volume = 0;
            _lights.On = seen && !gone;
            if (gone) _siren.volume = 0;
            if (!_quiet && !_onStreet && !_job.Over && left > 0) _siren.volume = _loud;
            if (_job.Over && !_onStreet) _siren.volume = Mathf.MoveTowards(_siren.volume, 0, Time.deltaTime);
            if (!_onStreet && _job.Outcome == Outcome.Busted && taken == 0 && !RidesInstead()) SendWagon();
        }

        bool _hidden;

        /// <summary>Gone from the curb, with the officers it brought still around.</summary>
        void Hide(bool gone)
        {
            _hidden = gone;
            foreach (var part in _parts ??= GetComponentsInChildren<Renderer>()) part.enabled = !gone;
            _headlights.Hidden = gone;
            _wheels.enabled = !gone;
        }

        /// <summary>They're being taken in one of the cars that's here already, whichever way that's shown.</summary>
        bool RidesInstead() => _street && _street.Passersby && _street.Passersby.Cell != null;

        /// <summary>One of their cars, this many seconds from pulling up, along the road from whichever end it's coming. behind is how far back it stops from the first.</summary>
        public static void Drive(Transform car, Neighborhood street, int lot, System.Numerics.Vector3 van, float left, float behind = 0, bool otherWay = false)
        {
            var to = Police.Coming(lot, van, left * Police.Speed, otherWay, out float yaw, behind).ToUnity();
            if (left > 0 && street && lot >= 0 && lot < street.Lots.Count) Swerve(street, street.Lots[lot], car, left, ref to, ref yaw);
            car.SetLocalPositionAndRotation(to, Quaternion.Euler(0, yaw, 0));
        }

        /// <summary>Over to one side of whatever's in the road, seen from the lot it's on its way to. The last few meters are its own.</summary>
        public static void Swerve(Neighborhood street, Neighborhood.Lot lot, Transform car, float left, ref Vector3 at, ref float yaw)
        {
            var turn = Quaternion.Euler(0, lot.Yaw, 0);
            var over = lot.FromStreet(street.Traffic.Swerved(lot.At + turn * at, yaw + lot.Yaw, car.GetComponent<Wheels>(), out float steers));
            float k = Mathf.Clamp01(left * Police.Speed / 9);
            at = Vector3.Lerp(at, new Vector3(over.x, at.y, over.z), k);
            yaw += steers * k;
        }

        /// <summary>The other two's car, pulling up behind the first. On a quiet call its lights only come on once it's there, like the first one's.</summary>
        public static void SecondCar(ref Transform car, Transform parent, Neighborhood street, int lot, System.Numerics.Vector3 van, float left, bool quiet, float spot)
        {
            if (!car)
            {
                car = new GameObject("Second police car").transform;
                car.SetParent(parent, false);
                var model = HouseView.Model("police_car");
                if (!model) model = HouseView.Model("car_parked");
                if (model) HouseView.AddModel(model, car, Vector3.zero, Color.white);
                Wheels.Add(car);
                FlashingLights.Add(car, "police_car");
                Headlights.WhenDark(car, "police_car");
            }
            car.GetComponentInChildren<FlashingLights>().On = !quiet || left <= 0;
            Drive(car, street, lot, van, left, spot);
        }

        /// <summary>Once somebody's in cuffs, the wagon pulls up behind the car to take them away.</summary>
        void SendWagon()
        {
            if (!_wagon)
            {
                if (HouseView.Model("police_wagon") is not { } model) return;
                _wagon = new GameObject("Police wagon").transform;
                _wagon.SetParent(transform.parent, false);
                HouseView.AddModel(model, _wagon, Vector3.zero, Color.white);
                Wheels.Add(_wagon, 1, 2.8f);
                FlashingLights.Add(_wagon, "police_wagon").On = true;
                Headlights.WhenDark(_wagon, "police_wagon");
            }
            _wagonLeft = Mathf.Max(0, _wagonLeft - Time.deltaTime);
            Drive(_wagon, _street, _job.OnLot, _job.House.Van, _wagonLeft, _spots.z);
        }


        public static string Doing(CopMode mode) => mode switch
        {
            CopMode.Radio => "radio_talk",
            CopMode.Looking => "flashlight_aim",
            CopMode.Cuffing => "freeze_point",
            CopMode.Forcing => "shove",
            _ => null,
        };

        /// <summary>The ones who got out: where the break-in has them, doing what it says they're doing.</summary>
        void ShowOfficers()
        {
            if (!_job.PoliceHere) return;
            float hour = (_job.StartHour ?? 2) + _job.Time * 24 / TownClock.DaySeconds;
            for (int i = 0; i < _job.CopsSent; i++)
            {
                var state = _job.Cops[i];
                var mode = (CopMode)state.State;
                if (!_cops[i])
                {
                    // One of each, more or less, picked by the house so it's the same ones every time.
                    int luck = Mathf.Abs(_job.House.Start.GetHashCode() + i * 7);
                    string skin = (i + luck) % 2 == 0 ? $"male_police_officer_{1 + luck % 3}" : $"female_police_officer_{1 + luck % 3}";
                    _cops[i] = new GameObject("Officer " + (i + 1)).AddComponent<RobberBody>();
                    _cops[i].transform.SetParent(transform.parent, false);
                    _cops[i].Build(skin);
                    (_cops[i].EmptyHanded, _cops[i].InHouse) = (true, true);
                }
                var body = _cops[i];
                bool out_ = mode != CopMode.InCar;
                if (body.gameObject.activeSelf != out_) body.gameObject.SetActive(out_);
                if (!out_) continue;
                body.Doing = Doing(mode);
                bool dark = Patrols.IsDark(hour) || _job.House.IsInside(state.Position);
                body.InLeftHand = mode == CopMode.Looking && !dark ? "police_notepad" : null; // taking notes, in daylight
                var flags = mode == CopMode.Down ? RobberFlags.Down : dark ? RobberFlags.Light : RobberFlags.None;
                if (mode == CopMode.Down && _mode[i] != CopMode.Down) Sounds.Play("body_fall", body.transform.position);
                _mode[i] = mode;
                var was = body.transform.localPosition;
                body.Show(new EntityState { Position = state.Position + System.Numerics.Vector3.UnitY * _job.JumpOf(i), Yaw = state.Yaw, Pitch = 12, State = (int)flags }, Time.deltaTime);
                var mind = _job.CopThinks[i];
                if (mind != _was[i] && (mind == BreakIn.CopMind.Chase || mind == BreakIn.CopMind.Lost || mind == BreakIn.CopMind.Leave && _job.CalledAway)) Sounds.Play("police_radio", body.transform.position + Vector3.up * 1.5f);
                _was[i] = mind;
                if (mode == CopMode.Cuffing && _job.Over && !_cuffed)
                {
                    _cuffed = true;
                    Sounds.PlayFlat("handcuffs", 1.4f);
                }
                // Boots on the floor.
                float moved = Vector3.Distance(was, body.transform.localPosition);
                if (moved > 1) continue;
                if ((_stride[i] -= moved) > 0) continue;
                _stride[i] = 0.75f;
                Sounds.Play(RobberPlayer.Underfoot(body.transform.position), body.transform.position, mode == CopMode.Running ? 1 : 0.7f);
            }
        }

        /// <summary>The job's over, and they're still standing there. They're left as they are, for the street to take over from.</summary>
        public void LeaveOfficers()
        {
            for (int i = 0; i < _cops.Length; i++)
            {
                if (_cops[i] && _cops[i].gameObject.activeSelf) _cops[i].name = HouseView.LeftOfficer;
                else if (_cops[i]) continue;
                _cops[i] = null;
            }
        }

        void OnDestroy()
        {
            foreach (var cop in _cops)
                if (cop) Destroy(cop.gameObject);
            if (_wagon) Destroy(_wagon.gameObject);
            if (_second) Destroy(_second.gameObject);
        }
    }
}
