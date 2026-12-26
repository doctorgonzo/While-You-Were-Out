using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Your van. There's one for as long as the street's there, wherever you've left it, and whether you're out here or in somebody's house.
    /// On a job it's drawn as part of the house instead, with its doors thrown open. (docs/plan-one-body.md)
    /// </summary>
    public sealed class YourVan : MonoBehaviour
    {
        public const float TopSpeed = 10, HalfWidth = 0.9f, HalfLength = 2;
        const float ReverseSpeed = 3.5f, Pull = 5, Brakes = 12, Coasts = 2.5f, TurningCircle = 4.2f, KerbOverlap = 0.8f;

        Neighborhood _street;
        Light _headlights;
        VanRadio _radio; // as it's heard from outside
        float _nextBump, _jolted = -10;
        bool _braking;

        public float Yaw { get; private set; }

        /// <summary>Meters a second, and backward's below 0.</summary>
        public float Speed { get; private set; }

        public StreetPlayer.Pose At => new StreetPlayer.Pose { At = transform.localPosition, Yaw = Yaw };

        public bool LightsOn { set => _headlights.enabled = value; }

        /// <summary>How far it's thrown the view about, just after hitting something.</summary>
        public float Jolt
        {
            get
            {
                float since = Time.time - _jolted;
                return since < 1 ? Mathf.Exp(-6 * since) * Mathf.Sin(since * 32) : 0;
            }
        }

        public static YourVan Create(Neighborhood street, StreetPlayer.Pose at)
        {
            var made = StreetPlayer.MakeVan(StreetPlayer.Yours, street.transform, out var headlights, Skins.YourVan);
            var van = made.gameObject.AddComponent<YourVan>();
            (van._street, van._headlights, van._radio) = (street, headlights, new VanRadio(made, false));
            van.Park(at);
            return van;
        }

        /// <summary>Stood there with nobody in it, however far off it was.</summary>
        public void Park(StreetPlayer.Pose to)
        {
            Stop();
            Move(to.At, to.Yaw);
            StreetPlayer.SetDriver(transform, false);
            gameObject.SetActive(true);
            Skins.Paint(transform, Skins.YourVan); // it could have been painted while it was put away
        }

        /// <summary>Already under way when the server said it's really here.</summary>
        public void PutBack(StreetPlayer.Pose to, float speed)
        {
            Move(to.At, to.Yaw);
            Speed = speed;
        }

        public void Stop() => (Speed, _headlights.enabled) = (0, false);

        /// <summary>It's part of the house for now.</summary>
        public void PutAway()
        {
            Stop();
            gameObject.SetActive(false);
        }

        void Move(Vector3 at, float yaw)
        {
            Yaw = Mathf.Repeat(yaw, 360);
            transform.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
        }

        /// <summary>What can be heard of the radio from outside, or -1 for nothing.</summary>
        public void Play(int station, float dt) => _radio.Play(station, VanRadio.FromOutside, dt);
        public void Hush() => Play(-1, 10); // at once


        /// <summary>One frame of driving: x is the wheel, and y the pedals.</summary>
        public void Drive(Vector2 input, float dt)
        {
            float pedal = input.y, wheel = input.x;
            bool braking = pedal * Speed < 0 && Mathf.Abs(Speed) > 0.5f;
            if (braking && !_braking && Mathf.Abs(Speed) > 4) Sounds.PlayFlat("van_brake");
            _braking = braking;
            if (pedal == 0) Speed = Mathf.MoveTowards(Speed, 0, Coasts * dt);
            else if (pedal * Speed < 0) Speed = Mathf.MoveTowards(Speed, 0, Brakes * dt);
            else Speed = Mathf.Clamp(Speed + pedal * Pull * dt, -ReverseSpeed, TopSpeed);

            var was = transform.localPosition;
            float yaw = Yaw + wheel * Speed / TurningCircle * Mathf.Rad2Deg * Mathf.InverseLerp(TopSpeed * 2.2f, 0, Mathf.Abs(Speed)) * dt;
            var at = was + Quaternion.Euler(0, yaw, 0) * Vector3.forward * Speed * dt;
            _street.Traffic.JustHit = null;
            if (OnRoad(at, yaw))
            {
                Move(at, yaw);
                if (_street.Life.RunOver(at, Yaw, Speed)) (Speed, _jolted) = (Speed * 0.7f, Time.time);
            }
            else if (_street.Traffic.JustHit is { } hit && Mathf.Abs(Speed) > 1.5f)
            {
                // Into the side of somebody. You both know about it.
                if (!_street.Life.Rammed(hit, Speed)) Bump();
                (Speed, _jolted) = (-Speed * 0.3f, Time.time);
            }
            else if (Scraping(at) is { } along && OnRoad(along, Yaw))
            {
                // Scrape along the kerb.
                Bump();
                Speed = Mathf.MoveTowards(Speed, 0, Brakes * dt);
                Move(along, Yaw);
            }
            else
            {
                Bump();
                Speed = 0;
            }
        }

        void Bump()
        {
            if (Mathf.Abs(Speed) > 2 && Time.time > _nextBump) Sounds.PlayFlat("van_bump");
            if (Mathf.Abs(Speed) > 0.5f) _nextBump = Time.time + 0.6f; // once, however long it's against it
        }

        /// <summary>The same way along the road, without getting any nearer the curb. Null where that's some other piece of road.</summary>
        Vector3? Scraping(Vector3 to)
        {
            var here = transform.localPosition;
            var (_, left) = Road.From(here.x, here.z, out int from);
            var (along, _) = Road.From(to.x, to.z, out int part);
            return part == from ? Neighborhood.OnStreet(along, to.y, left) : (Vector3?)null;
        }

        bool OnRoad(Vector3 at, float yaw)
        {
            var here = transform.localPosition;
            var turn = Quaternion.Euler(0, yaw, 0);
            var was = Quaternion.Euler(0, Yaw, 0);
            if (_street.Passersby && _street.Passersby.RunsInto(at, yaw, here, Yaw)) return false;
            for (int i = 0; i < 6; i++)
            {
                var spot = new Vector3((i & 1) == 0 ? -HalfWidth : HalfWidth, 0, (i / 2 - 1) * HalfLength);
                var corner = at + turn * spot;
                if (_street.HitsCar(corner)) return false;
                // Something that drove into you doesn't hold you there: you can always back out of it.
                if (_street.HitsMoving(corner) && !_street.HitsMoving(here + was * spot)) return false;
                if (StorageLot.IsPaved(new System.Numerics.Vector2(corner.x, corner.z))) continue;
                if (!_street.IsRoad(corner, KerbOverlap)) return false;
            }
            return true;
        }
    }
}
