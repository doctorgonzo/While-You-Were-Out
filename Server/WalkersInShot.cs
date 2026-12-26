using System.Numerics;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Server;

/// <summary>Who's in a photo. (Shots)</summary>
public sealed partial class Walkers
{
    /// <summary>Their camera's about where they are, or where their drone is, and they haven't just turned up out of nowhere.</summary>
    public bool IsCameraAt(long account, Vector2 at) => _people.TryGetValue(account, out var p) && p.At is { How: OnFoot } spot && DateTime.UtcNow - p.Heard < GoneAfter
        && DateTime.UtcNow - p.JumpedAt > JumpedFor && Vector2.Distance(spot.Drone ? spot.DroneAt : spot.At, at) < PhotoRoom;

    /// <summary>
    /// Everybody near enough to be in it, the way the street shows them, and nothing that says who they are. Somebody who's robbing a house
    /// is left out, since that isn't something to have on your wall. Whoever took it is only in it if a drone did, but their van is.
    /// </summary>
    public object[] InShot(long account, Vector2 from, float meters)
    {
        var now = DateTime.UtcNow;
        var found = new List<(float away, object shown)>();
        foreach (var (id, person) in _people)
        {
            if (person.At is not { } at) continue;
            bool away = now - person.Heard > GoneAfter && person.Quit is not { Hidden: false } || Inside(id) != null;
            bool body = !away && at.How is OnFoot or AtHome && (id != account || at.Drone), drives = !away && at.How == Driving;
            float far = Math.Min(Vector2.Distance(at.VanAt, from), body ? Vector2.Distance(at.At, from) : float.MaxValue);
            if (far > meters || away && !Stays(id) && !IsLingering(person)) continue;
            var riders = drives ? RidingWith(id).Where(_people.ContainsKey).ToList() : [];
            found.Add((far, new
            {
                body, drives, x = Cm(at.X), y = Cm(at.Y), z = Cm(at.Z), yaw = Turn(at.Yaw), pitch = Turn(at.Pitch), pace = MathF.Round(person.Pace, 1), flags = at.Flags & ~Toolbelt.WornMask | person.Worn,
                outfit = OutfitOf(id, person), can = at.CanFor, arms = body ? at.ArmsFor : null, dirty = IsDirty(person),
                emote = body && now - person.SaidAt < SaidFor && person.Said.StartsWith("emote_") ? person.Said : null, into = MathF.Round((float)(now - person.SaidAt).TotalSeconds % 1000, 2),
                van = Outfits.Van(person.Outfits.Van), vanX = Cm(at.VanX), vanZ = Cm(at.VanZ), vanYaw = Turn(at.VanYaw), doors = !away && at.DoorsFor,
                seats = riders.Select(SeatOf).ToArray(), riders = riders.Select(r => OutfitOf(r, _people[r])).ToArray(),
                drone = body && at.Drone && id != account, droneX = Cm(at.DroneX), droneY = Cm(at.DroneY), droneZ = Cm(at.DroneZ), droneYaw = Turn(at.DroneYaw),
            }));
        }
        return [.. found.OrderBy(f => f.away).Take(MostSeen).Select(f => f.shown)];
    }

    string OutfitOf(long id, Person person) => ClothesOf(id, person);
}
