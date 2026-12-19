using System.Collections.Generic;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>The recorded sounds. They aren't in the public repository, so this can be empty.</summary>
    public sealed class SoundSet : ScriptableObject
    {
        public List<AudioClip> All = new List<AudioClip>();
    }
}
