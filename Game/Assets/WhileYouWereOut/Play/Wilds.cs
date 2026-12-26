using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>What's underfoot, for what grows there and who lives in it.</summary>
    public enum Cover { Building, Paved, Lawn, Rough, Long, Waist }

    /// <summary>Which parts of the street are grass, and how long it is. (0.8.9)</summary>
    public sealed partial class Neighborhood
    {
        readonly List<Rect> _bare = new List<Rect>(); // paths, courts, and pieces of road that lie on the ground
        readonly List<Vector3> _feeders = new List<Vector3>(); // the ones in the park
        Rect[] _plots;
        readonly Dictionary<HouseLayout, HashSet<Tile>> _rooms = new Dictionary<HouseLayout, HashSet<Tile>>();
        List<(float x0, float z0, float x1, float z1)> _areas;

        public Meadow Meadow { get; private set; }
        public Wildlife Wildlife { get; private set; }

        void GrowWild()
        {
            Meadow = Meadow.Plant(this);
            Wildlife = Wildlife.Open(this);
        }

        /// <summary>A lot with its yard, on the map.</summary>
        public Rect PlotOf(int lot)
        {
            const float yard = HouseLayout.Yard, far = HouseLayout.LotSize + yard;
            _plots ??= _lots.Select(l => Between(l.ToStreet(new Vector3(-yard, 0, -yard)), l.ToStreet(new Vector3(far, 0, far)))).ToArray();
            return _plots[lot];
        }

        /// <summary>What's on the ground at a spot on the street.</summary>
        public Cover CoverAt(Vector3 p) => CoverAt(p, out _);

        /// <summary>The middle of what counts as mown, rough, long, and waist high, in how wild it is, from 0 to 1. (Issue 49)</summary>
        public static readonly float[] Middles = { 0.15f, 0.41f, 0.62f, 0.86f };

        /// <summary>From outside a rectangle to the nearest edge of it.</summary>
        static float Gap(Rect r, Vector2 p) => new Vector2(p.x - Mathf.Clamp(p.x, r.xMin, r.xMax), p.y - Mathf.Clamp(p.y, r.yMin, r.yMax)).magnitude;

        /// <summary>And how wild it is there, which changes a little at a time: it gets longer the farther it is from anywhere that's mown.</summary>
        public Cover CoverAt(Vector3 p, out float wild)
        {
            wild = Middles[0];
            var at = new Vector2(p.x, p.z);
            float mown = float.MaxValue; // meters to the nearest that is
            for (int i = 0; i < _lots.Count; i++)
            {
                float gap = Gap(PlotOf(i), at);
                if (PlotOf(i).Contains(at)) return CoverOn(_lots[i], _lots[i].FromStreet(p));
                mown = Mathf.Min(mown, gap);
            }
            if (StorageLot.SquareAt(p.x, p.z) is >= 0 and var square && square < Road.SquaresFor(_perSide) && p - StorageAt(square) is var inYard &&
                Mathf.Abs(inYard.x) < StorageYard.HalfWidth + 0.5f && inYard.z > 0 && inYard.z < StorageYard.FrontAt + 6.8f) return inYard.z > StorageYard.FrontAt - 0.5f ? Cover.Building : Cover.Paved;
            var (along, left) = Road.From(p.x, p.z);
            if (Mathf.Abs(left) < Road.EdgeAt(along) + 0.1f || Road.SideAt(along) is { } side && side.Covers(new System.Numerics.Vector2(p.x, p.z), 0.1f)) return Cover.Paved;
            foreach (var bare in _bare)
            {
                if (bare.Contains(at)) return Cover.Paved;
                mown = Mathf.Min(mown, Mathf.Max(0, Gap(bare, at) - 1)); // somebody mows along the paths
            }
            if (CityHall.Building.IsInside(new System.Numerics.Vector2(p.x, p.z))) return Cover.Building;
            if (Jail.IsInside(new System.Numerics.Vector2(p.x, p.z))) return Jail.IsOutdoors(new System.Numerics.Vector2(p.x, p.z)) ? Cover.Paved : Cover.Building;
            foreach (var lawn in Lawns)
            {
                if (lawn.Contains(at)) return Cover.Lawn;
                mown = Mathf.Min(mown, Gap(lawn, at));
            }
            wild = Mathf.Clamp01(Mathf.PerlinNoise(p.x * 0.045f + 131, p.z * 0.045f + 57)); // no quick ups and downs
            _areas ??= Road.Areas(_perSide);
            float woods = float.MaxValue; // meters into them
            foreach (var (x0, z0, x1, z1) in _areas) woods = Mathf.Min(woods, Gap(Rect.MinMaxRect(x0, z0, x1, z1), at));
            wild = Mathf.Lerp(wild, 0.54f + wild * 0.36f, woods / 6);
            wild = Mathf.Clamp(wild, Middles[0], Middles[0] + mown * 0.12f);
            return wild > 0.72f ? Cover.Waist : wild > 0.52f ? Cover.Long : wild > 0.3f ? Cover.Rough : Cover.Lawn;
        }

        /// <summary>The same for a spot on somebody's lot. A yard's always mown, so there's nowhere in it to lose anything.</summary>
        public Cover CoverOn(Lot lot, Vector3 p)
        {
            var house = lot.House;
            if (!_rooms.TryGetValue(house, out var rooms))
            {
                if (_rooms.Count > 80) _rooms.Clear();
                _rooms[house] = rooms = house.Rooms;
            }
            if (rooms.Contains(new Tile(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z)))) return Cover.Building;
            if (house.Business is { } shop) return p.z < shop.Front ? Cover.Paved : Cover.Lawn;
            if (house.TryGetFrontDoor(out var door, out var outward) && outward.Z < -0.5f && p.x > door.X && p.x < door.X + 1 && p.z < door.Z) return Cover.Paved;
            return Cover.Lawn;
        }

        /// <summary>Everywhere birds are fed: in the park, and in anybody's yard.</summary>
        public IEnumerable<Vector3> Feeders() => _feeders.Concat(_lots.SelectMany(l => l.House.Furniture.Where(f => f.Id == Pets.Feeder).Select(f => l.ToStreet(f.Position.ToUnity()))));
    }
}
