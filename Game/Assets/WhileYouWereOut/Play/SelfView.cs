using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// You, from the outside: for as long as an emote takes, or sitting on the bunk in a cell. It borrows the camera, which nobody gets
    /// to steer, and puts it back.
    /// </summary>
    [DefaultExecutionOrder(100)] // whoever's walking has to have moved first
    public sealed class SelfView : MonoBehaviour
    {
        const float Near = 2.3f, Dancing = 3.2f, Above = 0.2f, Ball = 0.14f, Enough = 1.9f, TooClose = 0.5f, Longest = RobberBody.DancesFor + 1;
        const float SwayTakes = 150, Sway = 50, SwayMiddle = 25, SwayBack = 2.9f; // seconds there and back, degrees each way, and which way from straight ahead
        const uint Lit = 1 << 1; // the same rendering layer mirrors use, so the light's only on you

        // In front of you if there's room, and a little off to one side.
        static readonly float[] Angles = { 20, -20, 50, -50, 90, -90, 140, -140 };

        static SelfView _now;

        /// <summary>You're being looked at from outside.</summary>
        public static bool IsUp => _now;

        /// <summary>Back to your own eyes, if it's up.</summary>
        public static void Stop()
        {
            if (_now) _now.Close();
        }

        /// <summary>It's for an emote, so for now all you can do is walk.</summary>
        public static bool IsEmoting => _now && _now._emote;

        Camera _eyes;
        Func<EntityState> _state;
        Func<bool> _still;
        RobberBody _body;
        Light _fill;
        int _sees, _since;
        bool _emote, _closed, _moved;
        float _age, _way, _back = Near; // the last is how far off it is, if there's room
        Rect _cell;
        Vector3 _home, _put; // where the camera is in your head, and where it's been put, both from the player
        Quaternion _homeTurn, _putTurn;
        List<(Transform lamp, Vector3 at, Quaternion turn)> _lamps;
        readonly List<Renderer> _parts = new List<Renderer>(), _hidden = new List<Renderer>();

        /// <summary>One emote, seen from in front. It's over when the emote is, or as soon as still says it isn't a good time.</summary>
        public static SelfView Emote(Camera eyes, Func<EntityState> state, string skin, bool emptyHanded, string what, Func<bool> still)
        {
            if (_now || !still()) return null;
            var view = Open(eyes, state, skin, emptyHanded, still);
            view._emote = true;
            if (RobberBody.IsDance(what)) view._back = Dancing; // down to their feet
            view._body.Emote(what);
            var now = state();
            view._way = now.Yaw + Angles[0];
            float most = 0;
            foreach (float angle in Angles)
            {
                float room = view.Room(now, now.Yaw + angle);
                if (room <= most) continue;
                (most, view._way) = (room, now.Yaw + angle);
                if (room >= Enough) break;
            }
            return view;
        }

        /// <summary>Sitting it out. The camera goes back and forth around them, about as fast as the clock, and stays inside the cell.</summary>
        public static SelfView Sit(Camera eyes, Func<EntityState> state, string skin, Rect cell)
        {
            if (_now) _now.Close();
            var view = Open(eyes, state, skin, true, () => true);
            (view._body.Doing, view._cell) = ("sit_bunk", cell);
            return view;
        }

        /// <summary>An emote while they're sitting there.</summary>
        public void Emote(string what) => _body.Emote(what);

        static SelfView Open(Camera eyes, Func<EntityState> state, string skin, bool emptyHanded, Func<bool> still)
        {
            var view = _now = new GameObject("You, from outside").AddComponent<SelfView>();
            (view._eyes, view._state, view._still, view._sees, view._since) = (eyes, state, still, eyes.cullingMask, Time.frameCount);
            view._body = new GameObject("You").AddComponent<RobberBody>();
            view._body.transform.SetParent(view.transform, false);
            view._body.Build(skin);
            (view._body.IsYou, view._body.EmptyHanded) = (true, emptyHanded);
            view._body.gameObject.SetActive(true);
            view._lamps = eyes.GetComponentsInChildren<Light>(true).Select(l => (l.transform, l.transform.localPosition, l.transform.localRotation)).ToList();
            // Your headlamp's pointing at the camera, so without this you'd be a dark shape behind it.
            view._fill = new GameObject("Fill light").AddComponent<Light>();
            view._fill.transform.SetParent(view.transform, false);
            (view._fill.type, view._fill.range, view._fill.intensity, view._fill.shadows) = (LightType.Point, 6, 1.2f, LightShadows.None);
            view._fill.gameObject.AddComponent<UniversalAdditionalLightData>().renderingLayers = Lit;
            return view;
        }

        static Vector3 Middle(EntityState now) => now.Position.ToUnity() + Vector3.up * ((now.State & (int)RobberFlags.Crouched) != 0 ? 0.75f : 1.2f);

        static Vector3 Away(float way) => (Quaternion.Euler(0, way, 0) * Vector3.forward * Near + Vector3.up * Above).normalized;

        /// <summary>How far back the camera can get that way. Bars and windows stop it too, or it would look in through them.</summary>
        float Room(EntityState now, float way) =>
            Physics.SphereCast(Middle(now), Ball, Away(way), out var wall, _back, 1 << Layers.Solid | 1 << Layers.Glass, QueryTriggerInteraction.Ignore) ? wall.distance : _back;

        void Update()
        {
            if (_closed) return;
            if (!_eyes)
            {
                Close();
                return;
            }
            // Whoever's walking has put it back in their head since, unless they've stopped doing that.
            var eyes = _eyes.transform;
            if (!_moved || eyes.localPosition != _put || eyes.localRotation != _putTurn) (_home, _homeTurn) = (eyes.localPosition, eyes.localRotation);
            _age += Time.deltaTime;
            bool stood = Time.frameCount > _since + 1; // it takes a frame to stand like anybody
            if (!_still() || _emote && stood && (!_body.IsEmoting || _age > Longest))
            {
                Close();
                return;
            }
            var now = _state();
            now.State &= ~(int)(RobberFlags.Light | RobberFlags.Swinging);
            _body.Show(now, Time.deltaTime);
            _body.GetComponentsInChildren(true, _parts); // they might have picked something up
            foreach (var part in _parts)
            {
                part.gameObject.layer = Layers.Yours;
                part.renderingLayerMask |= Lit;
            }
            if (!stood) return;
            Hide();

            float far;
            Vector3 at, from;
            if (_emote)
            {
                from = Middle(now);
                far = Room(now, _way);
                at = from + Away(_way) * far;
            }
            else (at, from, far) = Swaying(now, _age, _cell);
            eyes.SetPositionAndRotation(at, Quaternion.LookRotation(from - at));
            (_put, _putTurn, _moved) = (eyes.localPosition, eyes.localRotation, true);
            _eyes.cullingMask = far < TooClose ? _sees & ~(1 << Layers.Yours) : _sees; // up against a wall, they'd be in the way
            _fill.transform.position = at + Vector3.up * 0.3f;
            // Their light's still on their head.
            var head = Middle(now) + Vector3.up * 0.4f;
            var look = Quaternion.Euler(Mathf.Clamp(now.Pitch, -50, 60), now.Yaw, 0);
            foreach (var (lamp, _, _) in _lamps)
                if (lamp) lamp.SetPositionAndRotation(head + look * new Vector3(0, 0.1f, 0.25f), look);
        }

        /// <summary>Where the camera is that long after they sat down, what it's looking at, and how far off that is.</summary>
        public static (Vector3 at, Vector3 from, float far) Swaying(EntityState now, float age, Rect cell)
        {
            var from = now.Position.ToUnity() + Vector3.up * 0.95f;
            var way = Quaternion.Euler(0, now.Yaw + SwayMiddle + Sway * Mathf.Sin(age / SwayTakes * 2 * Mathf.PI), 0) * Vector3.forward;
            // To the wall or the bars that way, and no farther. They're straight, so it slides along them.
            float Until(float start, float step, float low, float high) => Mathf.Abs(step) < 0.001f ? SwayBack : ((step > 0 ? high : low) - start) / step;
            float far = Mathf.Max(0.3f, Mathf.Min(SwayBack, Until(from.x, way.x, cell.xMin, cell.xMax), Until(from.z, way.z, cell.yMin, cell.yMax)));
            return (from + way * far + Vector3.up * (0.25f * far), from, far);
        }

        /// <summary>Your own hands are in front of the camera wherever it is, so they aren't drawn.</summary>
        void Hide()
        {
            foreach (var part in _eyes.GetComponentsInChildren<Renderer>(true))
            {
                if (part.forceRenderingOff) continue;
                part.forceRenderingOff = true;
                _hidden.Add(part);
            }
        }

        /// <summary>Puts everything back the way it was.</summary>
        public void Close()
        {
            if (_closed) return;
            _closed = true;
            if (_now == this) _now = null;
            foreach (var part in _hidden)
                if (part) part.forceRenderingOff = false;
            if (_eyes)
            {
                _eyes.cullingMask = _sees;
                if (_moved && _eyes.transform.localPosition == _put) _eyes.transform.SetLocalPositionAndRotation(_home, _homeTurn);
                foreach (var (lamp, at, turn) in _lamps)
                    if (lamp) lamp.SetLocalPositionAndRotation(at, turn);
            }
            Destroy(gameObject);
        }

        void OnDestroy() => Close();
    }
}
