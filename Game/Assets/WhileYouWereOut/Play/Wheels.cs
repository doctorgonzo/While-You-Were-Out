using System.Collections.Generic;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>Something on the street with an engine that nobody's playing: a police car, or a crew's truck. Traffic has people mind it for as long as it's here. (Issue 22)</summary>
    public sealed class Wheels : MonoBehaviour
    {
        public static readonly List<Wheels> All = new List<Wheels>();

        public float HalfWide { get; private set; }
        public float HalfLong { get; private set; }

        /// <summary>What the server calls it, if it's something that drives through by itself: the kind it is and which one, or 0.</summary>
        public int Kind, Id;

        public static Wheels Add(Transform to, float halfWide = 1, float halfLong = 2.5f)
        {
            var wheels = to.gameObject.AddComponent<Wheels>();
            (wheels.HalfWide, wheels.HalfLong) = (halfWide, halfLong);
            to.gameObject.AddComponent<VanWheels>(); // the ones it rolls on
            return wheels;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);
    }
}
