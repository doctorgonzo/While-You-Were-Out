using System;
using System.Collections.Generic;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// The van a crewmate's driven off a job in. The job draws it until then, and the street after, which are two conversations with the server, and
    /// either can be the first to hear. So the street's starts right where the job last drew it, at that speed. If the street hasn't heard yet, it
    /// keeps rolling till it has. (VanOnJob)
    /// </summary>
    public sealed partial class Passersby
    {
        const float RollsFor = 2, EasesFor = 2; // seconds without a word about it, and to get from where it was drawn to where the street has it

        /// <summary>Where a van's come over from, and how far that is from where the street has it.</summary>
        sealed class HandedOver
        {
            public Vector3 At; // on the street
            public float Yaw, Speed, Since;
            public bool Waits; // the street hasn't said anything about it yet
            public Vector3 Off;
            public float OffYaw;
        }

        (StreetPlayer.Pose pose, float speed, string outfit, float when)? _jobDrew;
        readonly List<(int seat, string skin)> _handedRiders = new List<(int, string)>();

        static Vector3 Ahead(float yaw) => Quaternion.Euler(0, yaw, 0) * Vector3.forward;

        /// <summary>Every frame that the job draws a crewmate driving. Riders is who else is in there, besides you.</summary>
        public void JobDrew(StreetPlayer.Pose pose, float speed, string outfit, IEnumerable<(int seat, string skin)> riders)
        {
            _jobDrew = (pose, speed, outfit, Time.time);
            if (riders == null) return;
            _handedRiders.Clear();
            _handedRiders.AddRange(riders);
        }

        /// <summary>The job's let go of the van, and it's still going. Nothing happens if the street has it already.</summary>
        public void TakeOver()
        {
            if (_jobDrew is not { } drew || Leader is not { taken: 0, locked: false } leader || LeadersPerson != null) return;
            var (along, left) = Road.From(drew.pose.At.x, drew.pose.At.z);
            if (_people.TryGetValue(leader.key, out var old))
            {
                Remove(old);
                _people.Remove(leader.key);
            }
            Hear(new Spot { key = leader.key, mate = true, name = leader.name, how = Driving, outfit = drew.outfit, van = leader.van, vanX = along, vanZ = left, vanYaw = drew.pose.Yaw, x = along, z = left });
            var person = _people[leader.key];
            person.LastHeard = News.Now + RollsFor - GoneAfter;
            person.Handed = new HandedOver { At = drew.pose.At, Yaw = drew.pose.Yaw, Speed = drew.speed, Waits = true };
            Bring(person, drew.pose.At, drew.pose.Yaw);
        }

        /// <summary>Whether the street's still waiting to hear about a van it's been given.</summary>
        static bool IsWaiting(Person person) => person.Handed is { Waits: true };

        /// <summary>The street's first word about whoever's at the wheel. From here on it's theirs, starting from where it was drawn.</summary>
        void HandOver(Person person, Spot spot)
        {
            var from = person.Handed;
            if (from == null && _jobDrew is { } drew && Time.time - drew.when < 0.5f) from = new HandedOver { At = drew.pose.At, Yaw = drew.pose.Yaw, Speed = drew.speed };
            _jobDrew = null;
            person.Handed = null;
            if (from == null || spot.how != Driving) return;
            // Everybody's shown a little late, so it's as far back as it would have been by then.
            var at = OnStreet(spot.vanX, 0, spot.vanZ) - Ahead(spot.vanYaw) * from.Speed * Behind;
            var before = spot.Copy();
            (before.vanX, before.vanZ) = Road.From(at.x, at.z);
            before.time -= Behind;
            person.Heard.Add(before);
            person.Clock = before.time;
            if ((from.At - at).magnitude > 15) return; // that's somewhere else altogether
            person.Handed = new HandedOver { Speed = from.Speed, Off = from.At - at, OffYaw = Mathf.DeltaAngle(spot.vanYaw, from.Yaw) };
            Bring(person, from.At, from.Yaw);
        }

        /// <summary>There from this very frame, and not only once it's next moved.</summary>
        void Bring(Person person, Vector3 at, float yaw)
        {
            person.Van.SetLocalPositionAndRotation(at, Quaternion.Euler(0, yaw, 0));
            if (OnJob) VanAway = true;
            person.Van.gameObject.SetActive(true);
            if (person.Van.TryGetComponent<VanDoors>(out var doors)) doors.Hold(); // the job had them open, so they swing shut from there
        }

        /// <summary>Where it's drawn while it's changing hands. Past is how long ago the last word about it was, by their clock.</summary>
        void Ease(Person person, Spot a, Spot b, float past, float dt, ref Vector3 at, ref float yaw)
        {
            if (person.Handed is not { } on) return;
            on.Since += dt;
            if (on.Waits)
            {
                on.At += Ahead(on.Yaw) * on.Speed * dt;
                (at, yaw) = (on.At, on.Yaw);
                return;
            }
            if (on.Since >= EasesFor)
            {
                person.Handed = null;
                return;
            }
            // The driver's own game is changing over as well, so there can be a bit to wait for the next word.
            if (past > 0 && b.time > a.time) at += (OnStreet(b.vanX, 0, b.vanZ) - OnStreet(a.vanX, 0, a.vanZ)) * (float)(Math.Min(past, 0.5f) / (b.time - a.time));
            float left = 1 - Mathf.SmoothStep(0, 1, on.Since / EasesFor);
            at += on.Off * left;
            yaw += on.OffYaw * left;
        }
    }
}
