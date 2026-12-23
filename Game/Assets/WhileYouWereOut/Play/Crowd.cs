using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>Everybody there's a body for, people and dogs, and who of them is in your way.</summary>
    public static class Crowd
    {
        const float Room = 0.45f, KidsRoom = 0.38f, DogsRoom = 0.42f, SmallDogsRoom = 0.34f; // from your middle to theirs
        const float Patience = 0.5f, Politer = 0.25f; // seconds of leaning on them. Players and dogs get out of the way sooner
        const float Near = 2;

        public static readonly HashSet<RobberBody> People = new HashSet<RobberBody>();
        public static readonly HashSet<DogBody> Dogs = new HashSet<DogBody>();

        /// <summary>Whoever's standing close enough to there to matter.</summary>
        public static void Around(Vector3 at, List<Bystander> found)
        {
            found.Clear();
            foreach (var body in People)
                if (body && body.IsSolid && (body.transform.position is var p) && (p - at).sqrMagnitude < Near * Near)
                    found.Add(new Bystander(p.ToRules(), body.Size < 1 ? KidsRoom : Room, 1.6f * body.Size, !body.IsPlayer, body.IsPlayer ? Politer : Patience));
            foreach (var dog in Dogs)
                if (dog && (dog.transform.position is var d) && (d - at).sqrMagnitude < Near * Near)
                    found.Add(new Bystander(d.ToRules(), dog.IsSmall ? SmallDogsRoom : DogsRoom, dog.IsSmall ? 0.3f : 0.6f, false, Politer));
        }
    }
}
