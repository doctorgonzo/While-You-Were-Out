using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Crewmates in a house together, yours or theirs. It passes along the doors, lamps, TVs, and radios that anybody in there touches, so
    /// everybody's in the same house. If it's their house, it also says where you are, and hears when you can't stay. (docs/plan-crews.md)
    /// </summary>
    public sealed class Company : MonoBehaviour
    {
        const float TryAgain = 2;

        Neighborhood _street;
        OnlineHouse _home;
        BreakIn _job;
        RobberPlayer _player;
        StreetPlayer.Pose _van;
        bool _guest;
        float _began, _wait;

        /// <summary>Each thing that's passed along: which entity it is, and how everybody else has it.</summary>
        sealed class Thing
        {
            public int Entity, State, Heard, Start; // Start is how anybody who comes in finds it
            public bool IsDoor, Saying;
        }

        readonly Dictionary<string, Thing> _things = new Dictionary<string, Thing>();
        bool _together;

        readonly Dictionary<int, int> _pets = new Dictionary<int, int>(); // everybody else who's in there, and how often they've petted the dog
        float _heardDog, _dogTime = -1, _dogMoved;
        int _greeting;

        /// <summary>Why you've been put out, or null while you can stay.</summary>
        public string PutOut { get; private set; }

        /// <param name="built">How the house was before anybody touched it, which is where everybody starts from.</param>
        public static Company Open(Neighborhood street, OnlineHouse home, BreakIn job, RobberPlayer player, EntityState[] built, Transform under, StreetPlayer.Pose? guestsVan = null)
        {
            var company = new GameObject("Company").AddComponent<Company>();
            company.transform.SetParent(under, false);
            (company._street, company._home, company._job, company._player) = (street, home, job, player);
            (company._guest, company._van, company._began) = (guestsVan != null, guestsVan ?? default, Time.unscaledTime);
            for (int i = 0; i < job.Doors.Count; i++)
                if (job.Doors[i].Kind is not (EdgeKind.FrontDoor or EdgeKind.SlamDoor)) company.Add(Leftovers.KeyOf(EntityKind.Door, built[job.Id(EntityKind.Door, i)]), job.Id(EntityKind.Door, i), built, true);
            for (int i = 0; i < job.Appliances.Count; i++)
                if (job.KindOf(i).Stays) company.Add(Appliance.NameOf(job.Appliances[i]), job.Id(EntityKind.Appliance, i), built, false);
            if (street.Passersby) street.Passersby.Together = company;
            return company;
        }

        void Add(string key, int entity, EntityState[] built, bool door) => _things[key] = new Thing { Entity = entity, State = Shared(built[entity].State, door), Start = Shared(built[entity].State, door), IsDoor = door };

        /// <summary>Whether something's hanging open is only for whoever opened it.</summary>
        static int Shared(int state, bool door) => door ? state : state & ~Appliance.Open;

        /// <summary>The server's put your van somewhere else.</summary>
        public void PutVan(StreetPlayer.Pose to) => _van = to;

        void Update()
        {
            var street = _street ? _street.Passersby : null;
            if (!street || _job.Over || street.VisitAsked <= _began) return; // that was from before you came in
            var visit = street.Visit;
            if (visit is not { on: true })
            {
                _pets.Clear();
                if (_guest) PutOut ??= string.IsNullOrEmpty(visit?.why) ? "You lost touch with the server, so you're back outside." : visit.why;
                else if (_together)
                {
                    _together = false;
                    foreach (var thing in _things.Values) (thing.State, thing.Heard) = (thing.Start, 0); // the next one in hasn't heard any of it
                }
                return;
            }
            _together = true;
            HearDog(visit, street.VisitAsked);
            foreach (var told in visit.things ?? Array.Empty<OnlineHouse.ThingText>())
                if (told.key != null && _things.TryGetValue(told.key, out var thing) && !thing.Saying && told.n > thing.Heard) Hear(thing, told);
            if ((_wait -= Time.unscaledDeltaTime) > 0) return;
            foreach (var (key, thing) in _things.Select(t => (t.Key, t.Value)))
            {
                int now = Shared(_job.States[thing.Entity].State, thing.IsDoor);
                if (thing.Saying || now == thing.State || thing.IsDoor && now is not (DoorState.Shut or DoorState.Open)) continue;
                Say(key, thing, now);
            }
        }

        /// <summary>If this is the game that runs the dog, it's for everybody in there. If it isn't, the dog does what it's told.</summary>
        void HearDog(OnlineHouse.VisitText visit, float asked)
        {
            if (asked <= _heardDog) return;
            _heardDog = asked;
            if (!visit.lead && BreakIn.TryReadDog(visit.dog, out var mind, out var goal, out var dog)) _job.TellDog(mind, dog, goal);
            foreach (var other in visit.others ?? Array.Empty<OnlineHouse.InsideText>())
            {
                var at = new System.Numerics.Vector3(other.x, other.y, other.z);
                bool known = _pets.TryGetValue(other.id, out int pets);
                if (visit.lead)
                {
                    if (!known) _greeting = other.id;
                    if (_greeting == other.id) _job.GreetToo(at, !known);
                    if (known && other.pets > pets) _job.PetBy(at);
                }
                _pets[other.id] = other.pets;
            }
        }

        /// <summary>What the dog's doing here, unless this game's stopped, and somebody else's had better run it.</summary>
        public void DescribeDog(Passersby.Spot spot)
        {
            if (!_player || _job.Over) return;
            var me = _job.States[_job.Me.Id].Position;
            spot.near = FormattableString.Invariant($"{_job.TimesPetted} {me.X:0.##} {me.Y:0.##} {me.Z:0.##}");
            if (_job.Time != _dogTime) (_dogTime, _dogMoved) = (_job.Time, Time.unscaledTime);
            if (Time.unscaledTime < _dogMoved + 1) spot.dog = _job.DogText;
        }

        void Hear(Thing thing, OnlineHouse.ThingText told)
        {
            (thing.State, thing.Heard) = (told.state, told.n);
            ref var state = ref _job.States[thing.Entity];
            if (Shared(state.State, thing.IsDoor) == told.state) return;
            if (thing.IsDoor)
            {
                if (state.State is not (DoorState.Shut or DoorState.Open or DoorState.Locked)) return; // it's broken
                state.State = told.state;
                Sounds.Play(told.state == DoorState.Open ? "door_open" : "door_close", _player.Frame.InWorld(state.Position));
                return;
            }
            state.State = told.state | state.State & Appliance.Open;
            if (!_guest) _job.Appliances[_job.Entities[thing.Entity].Index].Left = told.state; // yours, so it's saved like that along with the rest
            Sounds.Play("switch_flip", _player.Frame.InWorld(state.Position));
        }

        async void Say(string key, Thing thing, int state)
        {
            (thing.Saying, thing.State) = (true, state);
            try
            {
                thing.Heard = await _home.ShareThing(key, state);
            }
            catch (Exception e) when (Online.Unreachable(e) || e is Online.OutOfDate)
            {
                (thing.State, _wait) = (-1, TryAgain);
            }
            catch (Online.Refused)
            {
                // It isn't in there any more, as far as the server knows. It's only like that for you.
            }
            finally
            {
                thing.Saying = false;
            }
        }

        /// <summary>Fills in where you are in their house, for the rest of the crew, and anyone looking in from the street.</summary>
        public void Describe(Passersby.Spot spot)
        {
            if (!_player) return;
            var at = _street.transform.InverseTransformPoint(_player.transform.position);
            spot.how = Passersby.AtHome;
            (spot.x, spot.y, spot.z, spot.yaw, spot.pitch) = (at.x, at.y, at.z, _player.Yaw - _street.Turn, _player.Pitch);
            (spot.vanX, spot.vanZ, spot.vanYaw) = (_van.At.x, _van.At.z, _van.Yaw);
            var flags = RobberFlags.None;
            if (_player.Motor.Crouched) flags |= RobberFlags.Crouched;
            if (_player.LightOn) flags |= RobberFlags.Light;
            spot.flags = (int)flags;
        }
    }
}
