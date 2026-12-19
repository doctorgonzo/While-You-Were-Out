using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Runs the house's cameras when there's no server to do it.</summary>
    public sealed class Surveillance : MonoBehaviour
    {
        BreakIn _breakIn;
        TapeDeck _deck;

        public List<Tape> Tapes => _deck.Tapes;

        public static Surveillance Watch(BreakIn breakIn)
        {
            var s = new GameObject("Surveillance").AddComponent<Surveillance>();
            s._breakIn = breakIn;
            s._deck = new TapeDeck(breakIn);
            return s;
        }

        void LateUpdate()
        {
            _deck.Watch();
            if (_breakIn.Over) enabled = false;
        }
    }
}
