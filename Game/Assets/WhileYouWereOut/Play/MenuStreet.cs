using System;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The street behind the start screen, as it is right now: your house from across the road, with the hour, the weather, the patrols and
    /// the kids that everybody else has. It only looks. Nobody out there can tell, since whoever's at the menu isn't on the street yet.
    /// </summary>
    public sealed class MenuStreet : MonoBehaviour
    {
        const float Swing = 22, Middle = 11, SwingSeconds = 90; // degrees either side of the middle, which is off to the side away from the van, and there and back again
        const float Away = 16, FadeIn = 2, FadeOut = 0.5f;
        const float Ready = 45, LongestWait = 8; // the houses this near are up before it's shown, unless that takes too long
        const float Aside = 0.36f; // how far right of the middle the house is, as a share of half the screen. The menu's on the left

        Camera _eyes;
        Light _moon;
        Rain _rain;
        Neighborhood _street;
        Neighborhood.Lot _at;
        Passersby _others;
        TimeSpan _ahead;
        float _top, _since, _shown;
        Action _next;

        /// <summary>From 0, when there's nothing to see, to 1.</summary>
        public float Shown => Mathf.SmoothStep(0, 1, _shown);

        public static MenuStreet Behind(Camera eyes, Light moon)
        {
            var menu = eyes.gameObject.AddComponent<MenuStreet>();
            (menu._eyes, menu._moon) = (eyes, moon);
            (eyes.fieldOfView, eyes.nearClipPlane) = (50, 0.1f);
            return menu;
        }

        /// <summary>Fades to this street, from whichever was there. Without a plan it's the offline one, and nobody else is on it.</summary>
        public void Show(HouseLayout mine, OnlineHouse.StreetPlan plan, TimeSpan ahead, string van, Online online = null) => _next = () => Open(mine, plan, ahead, van, online);

        /// <summary>Fades back to the picture.</summary>
        public void Hide() => _next = () => { };

        void Open(HouseLayout mine, OnlineHouse.StreetPlan plan, TimeSpan ahead, string van, Online online)
        {
            _ahead = ahead;
            _street = Neighborhood.Open(mine, plan, gently: true);
            // An empty lot's nothing to look at, so then it's the nearest house to it.
            bool HasHouse(Neighborhood.Lot lot) => lot.House.TryGetFrontDoor(out _, out _);
            _at = HasHouse(_street.Mine) ? _street.Mine
                : _street.Lots.Where(l => l.House.Business == null && HasHouse(l)).OrderBy(l => (l.At - _street.Mine.At).sqrMagnitude).FirstOrDefault() ?? _street.Mine;
            _street.PutUp(_at);
            _top = (_at.House.Rooms.Select(t => t.Y).DefaultIfEmpty(0).Max() + 1) * HouseLayout.StoryHeight;
            if (_at.IsMine)
            {
                var parked = StreetPlayer.MakeVan("Your van", _street.transform, out var headlights, Outfits.Van(van));
                parked.SetLocalPositionAndRotation(_at.ToStreet(_at.House.Van.ToUnity()), Quaternion.Euler(0, _at.Yaw + 270, 0));
                headlights.enabled = false;
            }
            _others = online == null ? null : Passersby.Watch(_street, online);
            _since = 0;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (_next != null)
            {
                _shown = _street ? Mathf.MoveTowards(_shown, 0, dt / FadeOut) : 0;
                if (_shown <= 0)
                {
                    TakeDown();
                    var next = _next;
                    _next = null;
                    next();
                }
            }
            if (!_street) return;
            _since += dt;
            Look();
            Live(dt);
            if (_next == null && (_since > LongestWait || _street.IsUpWithin(Ready))) _shown = Mathf.MoveTowards(_shown, 1, dt / FadeIn);
            _eyes.cullingMask = _shown > 0 ? ~0 : 0;
        }

        /// <summary>From over the road, slowly from one side of the front to the other and back. Any further round and it'd be in next door's kitchen.</summary>
        void Look()
        {
            const float middle = HouseLayout.LotSize / 2f, front = 3;
            float turn = (Middle + Swing * Mathf.Sin(_since / SwingSeconds * 2 * Mathf.PI)) * Mathf.Deg2Rad;
            // Over the roofs of the vans going by. Higher, and looking higher, for a tall one.
            var from = new Vector3(middle + Mathf.Sin(turn) * Away, 3.4f + _top * 0.12f, front - Mathf.Cos(turn) * Away);
            var to = new Vector3(middle, Mathf.Max(1.8f, _top * 0.5f), front);
            var way = Quaternion.LookRotation(_at.ToStreet(to) - _at.ToStreet(from)).eulerAngles;
            float half = Mathf.Tan(_eyes.fieldOfView / 2 * Mathf.Deg2Rad) * _eyes.aspect;
            transform.SetPositionAndRotation(_at.ToStreet(from), Quaternion.Euler(way.x, way.y - Mathf.Atan(Aside * half) * Mathf.Rad2Deg, 0));
        }

        /// <summary>What Prototype does for the street every frame, for somebody who isn't on it.</summary>
        void Live(float dt)
        {
            var town = DateTime.UtcNow + _ahead;
            float hour = TownClock.HourAt(town), fall = Weather.FallAt(town);
            bool dark = Sky.IsDark(hour);
            var eyes = transform.position;
            Sky.Set(hour, _moon, _eyes, _street.Turn, fall);
            if (!_rain) _rain = Rain.Make(_street.transform);
            _rain.Run(eyes, Weather.RainAt(town), Weather.WetAt(town), Sky.Light(hour), Weather.SnowAt(town));
            Winter.LookFrom(eyes);
            _street.Crews.Run(town, null, dt);
            _street.Life.Run(town, null, dark, dt);
            if (_others) _others.Dark = dark;
            _street.KeepNear(eyes);
            _street.Look(eyes, dark);
            _street.StaffShops(hour, TownClock.DayAt(town), eyes, dt, Lives.Clock(town));
        }

        /// <summary>Gone at once, so the next street isn't built on top of it.</summary>
        public void TakeDown()
        {
            _shown = 0;
            if (_eyes) (_eyes.cullingMask, _eyes.clearFlags, _eyes.backgroundColor) = (0, CameraClearFlags.SolidColor, new Color(0.03f, 0.035f, 0.055f));
            if (!_street) return;
            // Its rain dries the ground as it goes, and that can't wait until the next street's wet.
            if (_rain) DestroyImmediate(_rain.gameObject);
            _street.gameObject.SetActive(false);
            Destroy(_street.gameObject);
            (_street, _at, _rain, _others) = (null, null, null, null);
        }

        void OnDestroy()
        {
            if (_street) Destroy(_street.gameObject);
        }
    }
}
