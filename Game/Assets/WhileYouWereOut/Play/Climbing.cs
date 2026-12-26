using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Everybody else getting in and out of vans and police cars, instead of being in the seat from one moment to the next. (Boarding)</summary>
    public sealed partial class Passersby
    {
        /// <summary>Somebody on their way into a seat, or out of it.</summary>
        sealed class Climb
        {
            public Transform Car;
            public Boarding Way;
            public bool Out, ByTheBack, Slid, IsPolice;
            public float Time;
        }

        /// <summary>What somebody's sitting in, as far as this game can show it. Null if they're on foot, or it isn't around.</summary>
        (Transform car, int seat, bool isPolice)? SeatOf(Person person, Spot spot)
        {
            if (spot.taken != 0) return _street.Life && _street.Life.JailCar(spot.taken) is { } police && police ? (police, 0, true) : ((Transform, int, bool)?)null;
            if (spot.how == Driving) return person.Van.gameObject.activeSelf ? (person.Van, 0, false) : ((Transform, int, bool)?)null;
            return spot.how == Riding && spot.seat > 0 && VanOf(spot) is { } van && van && van.gameObject.activeInHierarchy ? (van, spot.seat, false) : ((Transform, int, bool)?)null;
        }

        /// <summary>The van somebody's riding in: yours, if nobody else has it.</summary>
        Transform VanOf(Spot spot) => _people.TryGetValue(spot.driver, out var driver) ? driver.Van : You && spot.mate && Leader == null ? You.OwnVan : null;

        /// <summary>Whether they're still on their way in, so there's nobody in the seat yet.</summary>
        static bool IsGettingIn(Person person) => person.Climb is { Out: false };

        /// <summary>Whether somebody's in a van or a police car as they're shown here, or getting in or out of one.</summary>
        public bool IsInOrAt(int key) => _people.TryGetValue(key, out var person) && person.Heard.Count > 0 && (person.Sat != null || person.Climb != null);

        /// <summary>The same, but as of the last anybody heard, which is a moment sooner.</summary>
        public bool HasSatDown(int key) => _people.TryGetValue(key, out var person) && person.Heard.Count > 0 && person.Heard[person.Heard.Count - 1].how is Driving or Riding;

        /// <summary>Starts one if they've just got in or out, and moves it on. True while there is one, with where they are in the world.</summary>
        bool RunClimb(Person person, Spot now, bool visible, bool seen, Vector3 standing, float dt, out Vector3 at, out float yaw, out bool ducks)
        {
            (at, yaw, ducks) = (standing, 0, false);
            var seat = visible ? null : SeatOf(person, now);
            if (visible && person.OnJob) (person.Climb, person.Sat) = (null, null);
            else if (visible && person.Sat is { } was)
            {
                var climb = was.car ? Begin(was, standing) : null;
                if (climb != null)
                {
                    climb.Out = true;
                    // They'd only got so far in.
                    if (person.Climb is { Out: false } halfway) climb.Time = Mathf.Max(0, climb.Way.Takes - halfway.Time);
                    else Sounds.Play("van_door", was.car.position + Vector3.up);
                }
                (person.Climb, person.Sat) = (climb, null);
            }
            else if (seat is { } moved && person.Sat != null) person.Sat = moved;
            else if (seat is { } into) (person.Climb, person.Sat) = (seen ? Begin(into, person.Feet) : null, into);
            else if (!visible && !IsOut(now)) (person.Climb, person.Sat) = (null, null);

            if (person.Climb is not { } on) return false;
            on.Time += dt;
            if (!on.Car || on.Time >= on.Way.Takes)
            {
                person.Climb = null;
                return false;
            }
            if (on.ByTheBack && on.Car.TryGetComponent<VanDoors>(out var doors)) doors.Hold();
            var (local, way, sliding) = on.Way.At(on.Out ? on.Way.Takes - on.Time : on.Time);
            at = on.Car.TransformPoint(local.ToUnity());
            // It can still be rolling to a stop, or they can be walking off already, so they end up right where they're standing.
            if (on.Out) at += (standing - on.Car.TransformPoint(on.Way.At(0).at.ToUnity())) * (on.Time / on.Way.Takes);
            var facing = on.Car.TransformDirection(way.ToUnity()) * (on.Out ? -1 : 1);
            yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            if (sliding && !on.Slid && !on.Out) Sounds.Play("van_door", at + Vector3.up);
            on.Slid = sliding;
            ducks = sliding || on.Way.At((on.Out ? on.Way.Takes - on.Time : on.Time) + Ducks).isSliding; // down before they get to it
            return true;
        }

        const float Ducks = 0.2f; // seconds
        const float VanRoof = 2.05f, CarRoof = 1.3f; // the underneath of it

        /// <summary>Keeps their head under the roof on the way through, and makes them as small as everybody is in the back of a police car. After they've been shown.</summary>
        static void KeepUnder(Person person)
        {
            if (person.Climb is { } on && on.Car) KeepUnder(person.Body, on.Car, on.IsPolice, on.Slid);
        }

        /// <summary>The same for anybody. Slid is whether they're past the door.</summary>
        public static void KeepUnder(RobberBody them, Transform car, bool isPolice, bool slid)
        {
            var body = them.transform;
            var local = car.InverseTransformPoint(body.position);
            float inside = Mathf.InverseLerp(1.35f, 1, Mathf.Abs(local.x)); // from the door to under the edge of the roof
            if (isPolice) body.localScale = Vector3.one * Mathf.Lerp(1, CopCar.Fits, inside); // showing them puts it back
            if (!slid) return;
            float over = them.Top - car.TransformPoint(Vector3.up * (isPolice ? CarRoof : VanRoof)).y;
            if (over > 0) body.position += Vector3.down * over * Mathf.Clamp01(inside / 0.9f); // all the way down by the edge of the roof, and never at once
        }

        /// <summary>Null if it's too far off, or there's a wall in the way.</summary>
        static Climb Begin((Transform car, int seat, bool isPolice) into, Vector3 from)
        {
            var local = into.car.InverseTransformPoint(from).ToRules();
            local.Y = 0;
            var way = into.isPolice ? Boarding.Car(local) : Boarding.Van(local, into.seat);
            if (way == null) return null;
            var middle = into.car.position + Vector3.up;
            if (Physics.Linecast(from + Vector3.up, middle, out var hit, 1 << Layers.Solid, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(into.car) && Vector3.Distance(hit.point, middle) > 3) return null;
            return new Climb { Car = into.car, Way = way, IsPolice = into.isPolice, ByTheBack = way.OpensTheBack };
        }
    }
}
