using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>The models the house is built from. Any left empty are shown as plain boxes.</summary>
    [NoAutoStaticsCleanup] // an asset, safe to keep between runs
    [CreateAssetMenu(menuName = "While You Were Out/Model Set")]
    public sealed class ModelSet : ScriptableObject
    {
        public GameObject floor;
        public GameObject wall;
        public GameObject post;
        public GameObject doorway; // holds its door as a child named door_plain
        public GameObject window; // holds its pane as a child named glass_window
        public GameObject windowBroken; // holds its shards as a child named glass_window_broken
        public GameObject roof;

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
