using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>The models the house is built from. Anything missing is shown as a plain box.</summary>
    [NoAutoStaticsCleanup] // an asset, safe to keep between runs
    [CreateAssetMenu(menuName = "While You Were Out/Model Set")]
    public sealed class ModelSet : ScriptableObject
    {
        public List<GameObject> All = new List<GameObject>();
        public List<Texture2D> Art = new List<Texture2D>();

        /// <summary>The one with this file name, or null.</summary>
        public Texture2D Drawing(string picture) => Art.Find(a => a && a.name == picture);

        /// <summary>For people and for vans.</summary>
        public List<Texture2D> Skins = new List<Texture2D>();
        public List<AnimationClip> BurglarClips = new List<AnimationClip>();

        /// <summary>The same ones, for somebody two thirds the size.</summary>
        public List<AnimationClip> KidClips = new List<AnimationClip>();

        /// <summary>Krampus has his own, and they don't fit anybody else.</summary>
        public List<AnimationClip> KrampusClips = new List<AnimationClip>();

        /// <summary>For every breed. The name of each one starts with whose it is.</summary>
        public List<AnimationClip> DogClips = new List<AnimationClip>();

        /// <summary>For every other animal, named the same way. (0.8.9)</summary>
        public List<AnimationClip> CritterClips = new List<AnimationClip>();

        /// <summary>Everything that can be sprayed on a wall, the order each one goes on in, and the mist. (0.8.10)</summary>
        public List<Texture2D> Graffiti = new List<Texture2D>();

        /// <summary>The one with this file name, or null.</summary>
        public Texture2D Paint(string picture) => Graffiti.Find(p => p && p.name == picture);

        [System.NonSerialized] Dictionary<string, GameObject> _found;

        /// <summary>The model with this file name, or null if it hasn't been made yet.</summary>
        public GameObject Find(string model) 
        {
            _found ??= new Dictionary<string, GameObject>();
            if (_found.TryGetValue(model, out var known) && known) return known;
            string file = model == Rules.Toolbelt.Can ? "spray_can_red" : model; // it comes in ten colors, and this is the one on the shelf
            return _found[model] = All.Find(m => m && m.name == file);
        }

        static ModelSet _current;

        public static ModelSet Current
        {
            get
            {
                if (!_current) _current = Resources.Load<ModelSet>("Prototype/Models");
                if (!_current) _current = CreateInstance<ModelSet>();
                return _current;
            }
        }
    }
}
