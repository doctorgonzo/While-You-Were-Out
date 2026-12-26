using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>A police car that's done at a house. It pulls out and drives off, and it's only gone once nobody can see it.</summary>
    public sealed class PoliceLeaving : MonoBehaviour
    {
        const float AtLeast = 12; // seconds of driving, so it's well away from the curb
        const float MovesOver = 3; // meters a second

        Neighborhood _street;
        Neighborhood.Lot _lot;
        System.Numerics.Vector3 _van;
        AudioSource _engine;
        float _time, _behind, _steers;
        Vector3 _over; // to one side of where it'd be on an empty road
        bool _otherWay;

        /// <summary>Sends off whichever of the two there are. The one behind goes first, and it never came the other way. (PoliceCar.SecondCar)</summary>
        public static void Go(Transform first, Transform second, Neighborhood street, Neighborhood.Lot lot, System.Numerics.Vector3 van, bool otherWay, float spot, float secondSpot)
        {
            if (second) Go(second, street, lot, van, false, secondSpot, 0);
            if (first) Go(first, street, lot, van, otherWay, spot, second ? Police.AfterTheSecond : 0);
        }

        static void Go(Transform car, Neighborhood street, Neighborhood.Lot lot, System.Numerics.Vector3 van, bool otherWay, float behind, float wait)
        {
            car.name = "Police car (leaving)";
            car.SetParent(street.transform, true); // the house can be swapped for another one meanwhile
            if (car.GetComponentInChildren<FlashingLights>() is { } lights && lights) lights.On = false;
            var leaving = car.gameObject.AddComponent<PoliceLeaving>();
            (leaving._street, leaving._lot, leaving._van, leaving._otherWay, leaving._behind, leaving._time) = (street, lot, van, otherWay, behind, -wait);
            leaving._engine = Sounds.Loop("van_idle", car, Vector3.up * 0.6f);
            (leaving._engine.minDistance, leaving._engine.maxDistance) = (3, 28);
            leaving._engine.Play();
        }

        void Update()
        {
            _time += Time.deltaTime;
            if (_time < 0) return;
            var at = Police.Leaving(_street.NumberOf(_lot), _van, _time, _otherWay, out float yaw, _behind).ToUnity();
            // Its own way out from behind the van, and then around whatever's in the road. What's nearest can change from one frame to the next,
            // and so can the better side of it, so it only ever moves over so fast.
            var (over, turned) = (at, yaw);
            if (_time > 6) PoliceCar.Swerve(_street, _lot, transform, 1, ref over, ref turned);
            _over = Vector3.MoveTowards(_over, over - at, MovesOver * Time.deltaTime);
            _steers = Mathf.MoveTowards(_steers, Mathf.DeltaAngle(yaw, turned), 40 * Time.deltaTime);
            (at, yaw) = (at + _over, yaw + _steers);
            transform.SetLocalPositionAndRotation(_lot.At + Quaternion.Euler(0, _lot.Yaw, 0) * at, Quaternion.Euler(0, _lot.Yaw + yaw, 0));
            _engine.pitch = Mathf.MoveTowards(_engine.pitch, _time > 3 ? 1.6f : 1.2f, Time.deltaTime);
            if (_time > AtLeast && !_street.CanBeSeen(transform.localPosition)) Destroy(gameObject);
        }
    }
}
