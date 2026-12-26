using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// A tool somebody had on their belt when they died in here. It stays on the floor until somebody takes it. Each has a spot of its own,
    /// so there's only more than one in here once a house has as many lying about as it can keep track of.
    /// </summary>
    public sealed class ToolPile
    {
        public int Id;
        public Vector3 Position;
        public float Yaw;

        /// <summary>The account it belongs to if nobody else can have it, or 0. A new player's tools were bought with their starting cash.</summary>
        public long Only;
        public readonly Dictionary<string, int> Tools = new Dictionary<string, int>();

        /// <summary>All on one line, as "id|x y z yaw|only|brick 3,saw 1", with a semicolon between piles. For somebody's game, only is just 1 or 0: whether it's shut to them.</summary>
        public static string Write(IEnumerable<ToolPile> piles, long? to = null) => string.Join(";", piles.Select(p => FormattableString.Invariant(
            $"{p.Id}|{p.Position.X:0.###} {p.Position.Y:0.###} {p.Position.Z:0.###} {p.Yaw:0.#}|{(to is long who ? p.Only == 0 || p.Only == who ? 0 : 1 : p.Only)}|{Toolbelt.Write(p.Tools)}")));

        public static List<ToolPile> Read(string text)
        {
            var piles = new List<ToolPile>();
            foreach (string entry in (text ?? "").Split(';'))
            {
                var parts = entry.Split('|');
                if (parts.Length != 4) continue;
                var at = parts[1].Split(' ');
                float Number(int i) => float.Parse(at[i], CultureInfo.InvariantCulture);
                try
                {
                    var pile = new ToolPile { Id = int.Parse(parts[0]), Position = new Vector3(Number(0), Number(1), Number(2)), Yaw = Number(3), Only = long.Parse(parts[2]) };
                    Toolbelt.Read(parts[3], pile.Tools);
                    if (pile.Tools.Count > 0) piles.Add(pile);
                }
                catch (Exception e) when (e is FormatException || e is OverflowException || e is IndexOutOfRangeException)
                {
                    // Somebody else's server. There's just nothing there.
                }
            }
            return piles;
        }
    }

    // Dead burglars' tools. They aren't entities, since those are numbered when the house is built and there's no knowing how many there'll be.
    public sealed partial class BreakIn
    {
        readonly List<ToolPile> _piles = new List<ToolPile>();
        public IReadOnlyList<ToolPile> Piles => _piles;

        /// <summary>Goes up whenever there's anything different about them, so they're only drawn again then.</summary>
        public int PilesChanged { get; private set; }

        static readonly Vector3 PileBox = new Vector3(0.7f, 0.15f, 0.7f); // with room around it to see each one
        const int MostPiles = 60;

        /// <summary>How things are on the floor in here, all of it. If the house could have been changed since, each is moved to where it can still be reached.</summary>
        public void HearPiles(string text, bool moved = false)
        {
            _piles.Clear();
            foreach (var pile in ToolPile.Read(text))
            {
                if (moved) pile.Position = SafeSpot(PileBox, -1, pile.Position, pile.Position) ?? SafeSpot(PileBox, -1, House.Start, House.Start) ?? House.Start;
                _piles.Add(pile);
            }
            PilesChanged++;
        }

        /// <summary>The floor where they died, which is where their things are, or null if they didn't. Giving up isn't dying, and nor is dying while proving your own house.</summary>
        public Vector3? Body => Outcome != Outcome.Died || Proving || CauseOfDeath == GaveUp ? (Vector3?)null : UnderMe;

        Vector3 UnderMe
        {
            get
            {
                var at = States[Me.Id].Position;
                return new Vector3(at.X, HouseLayout.StoryOf(at.Y) * HouseLayout.StoryHeight, at.Z);
            }
        }

        /// <summary>Whether somebody whose eyes are here has got back to a body: right by it, and on the same floor.</summary>
        public static bool IsAtBody(Vector3 body, Vector3 eyes) =>
            new Vector2(eyes.X - body.X, eyes.Z - body.Z).Length() < 2 && eyes.Y > body.Y && eyes.Y < body.Y + HouseLayout.StoryHeight;

        /// <summary>They died, and everything on their belt is scattered on the floor around them. only is who can have it, or 0 for anybody.</summary>
        public void DropTools(long only)
        {
            if (Tools.Count == 0) return;
            var me = States[Me.Id];
            var feet = UnderMe;
            // Outward from them in a spiral, the way seeds sit in a sunflower, each pointing away from the middle.
            var around = Enumerable.Range(0, 40).Select(i => feet + HouseLayout.Facing(me.Yaw + i * 137.5f) * (0.6f * MathF.Sqrt(i + 0.6f))).ToArray();
            foreach (var tool in Toolbelt.Every)
                for (int n = Toolbelt.Count(Tools, tool.Id); n > 0; n--)
                {
                    var at = SafeSpot(PileBox, -1, feet, around) ?? me.Position;
                    PutPile(at, at == feet ? me.Yaw : HouseLayout.YawOf(at - feet), only, new Dictionary<string, int> { [tool.Id] = 1 });
                }
            Tools.Clear();
            Me.PickedUp.Clear();
        }

        void PutPile(Vector3 at, float yaw, long only, Dictionary<string, int> tools)
        {
            // A house that kills everybody would fill up, so past a point they go in with the nearest.
            var pile = _piles.Count < MostPiles ? null : _piles.Where(p => p.Only == only).OrderBy(p => (p.Position - at).LengthSquared()).FirstOrDefault();
            if (pile == null) _piles.Add(pile = new ToolPile { Id = _piles.Select(p => p.Id).DefaultIfEmpty(0).Max() + 1, Position = at, Yaw = yaw, Only = only });
            foreach (var tool in tools) Toolbelt.Add(pile.Tools, tool.Key, tool.Value);
            PilesChanged++;
        }

        /// <summary>Their game went quiet, so they've still got what they came with. Anything they'd picked up goes back where it was.</summary>
        public void PutBackPiles()
        {
            foreach (var pile in Me.PickedUp) PutPile(pile.Position, pile.Yaw, pile.Only, pile.Tools);
            Me.PickedUp.Clear();
        }

        public ToolPile PileOf(int id) => _piles.Find(p => p.Id == id);

        /// <summary>What there's room for out of it. Tools go on the belt, and snacks in the pocket.</summary>
        public Dictionary<string, int> FitsFrom(ToolPile pile)
        {
            var fits = new Dictionary<string, int>();
            int room = Me.ToolRoom - Toolbelt.RoomTaken(Tools), pocket = Toolbelt.Pocket - Toolbelt.SnacksIn(Tools);
            foreach (var tool in Toolbelt.Every)
            {
                int some = Math.Min(Toolbelt.Count(pile.Tools, tool.Id), tool.IsSnack ? pocket : room / tool.Room);
                if (some <= 0) continue;
                fits[tool.Id] = some;
                if (tool.IsSnack) pocket -= some;
                else room -= some * tool.Room;
            }
            return fits;
        }

        public bool CanReachPile(ToolPile pile) =>
            !Over && !Living && !Visiting && CanSwing && (pile.Position + Vector3.UnitY * 0.1f - States[Me.Id].Position - Vector3.UnitY * EyeHeight).Length() <= Reach;

        public bool TryTakeTools(int id)
        {
            if (!(PileOf(id) is ToolPile pile) || !CanReachPile(pile) || pile.Only != 0 && pile.Only != Me.Account) return false;
            var fits = FitsFrom(pile);
            if (fits.Count == 0) return false;
            TurnBurglar();
            var had = new ToolPile { Position = pile.Position, Yaw = pile.Yaw, Only = pile.Only };
            foreach (var tool in fits)
            {
                Toolbelt.Add(Tools, tool.Key, tool.Value);
                Toolbelt.Add(had.Tools, tool.Key, tool.Value);
                Toolbelt.Add(pile.Tools, tool.Key, -tool.Value);
            }
            Me.PickedUp.Add(had);
            if (pile.Tools.Count == 0) _piles.Remove(pile);
            PilesChanged++;
            Did?.Invoke($"tools {id}");
            return true;
        }

        /// <summary>The owner's got them, out of a house that's still going on without anybody in it.</summary>
        public void LosePile(int id)
        {
            if (_piles.RemoveAll(p => p.Id == id) > 0) PilesChanged++;
        }
    }
}
