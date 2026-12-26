using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// What the police stand out front of a place they've taped off. It isn't there till they've gone, since it'd be right where their car is, and
    /// it goes up while nobody's looking.
    /// </summary>
    public sealed class PoliceSigns : MonoBehaviour
    {
        const float Clear = 16, Every = 0.5f, Unseen = 45; // meters to the nearest police car, seconds between looks, and too far off to notice it

        readonly List<GameObject> _held = new List<GameObject>();
        Neighborhood _street;
        float _next;

        public void Hold(GameObject thing)
        {
            thing.SetActive(false);
            _held.Add(thing);
        }

        void Start()
        {
            _street = GetComponentInParent<Neighborhood>();
            _next = Time.time + 1; // whoever's out there has been heard about by then
        }

        void Update()
        {
            if (_street && (Time.time < _next || !IsClear())) return;
            foreach (var thing in _held) if (thing) thing.SetActive(true);
            enabled = false;
        }

        static bool IsSeen(Vector3 at)
        {
            foreach (var eyes in Camera.allCameras)
            {
                if (eyes.targetTexture || (eyes.transform.position - at).magnitude > Unseen) continue;
                var spot = eyes.WorldToViewportPoint(at + Vector3.up * 0.6f);
                if (spot.z > -1 && spot.x > -0.3f && spot.x < 1.3f) return true; // a bit wider than the screen, since they're wide themselves
            }
            return false;
        }

        bool IsClear()
        {
            _next = Time.time + Every;
            foreach (var thing in _held)
                if (thing && IsSeen(thing.transform.position)) return false;
            foreach (var lights in _street.GetComponentsInChildren<FlashingLights>())
                if (lights.IsPolice && _held.Exists(h => h && Vector3.Distance(h.transform.position, lights.transform.position) < Clear)) return false;
            var lot = _street.Lots.FirstOrDefault(l => l.View && transform.IsChildOf(l.View.transform));
            return lot == null || !_street.TryGetComponent<SharedPolice>(out var police) || !police.HasOfficers(lot);
        }
    }
}
