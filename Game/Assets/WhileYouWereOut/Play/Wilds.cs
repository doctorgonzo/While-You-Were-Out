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
        public Cover CoverAt(Vector3 p)
        {
            var at = new Vector2(p.x, p.z);
            for (int i = 0; i < _lots.Count; i++)
                if (PlotOf(i).Contains(at)) return CoverOn(_lots[i], _lots[i].FromStreet(p));
            if (Mathf.Abs(p.x - StorageAt.x) < StorageYard.HalfWidth + 0.5f && p.z > 0 && p.z < StorageYard.FrontAt + 6.8f) return p.z > StorageYard.FrontAt - 0.5f ? Cover.Building : Cover.Paved;
            if (PoliceStation.Contains(p.x, p.z)) return p.z > PoliceStation.Front - 0.3f ? Cover.Building : Cover.Paved;
            if (Mathf.Abs(Road.From(p.x, p.z).left) < Road.Edge + 0.1f) return Cover.Paved;
            bool beside = false;
            foreach (var bare in _bare)
            {
                if (bare.Contains(at)) return Cover.Paved;
                beside |= at.x > bare.xMin - 1.2f && at.x < bare.xMax + 1.2f && at.y > bare.yMin - 1.2f && at.y < bare.yMax + 1.2f;
            }
            if (beside) return Cover.Lawn; // somebody mows along the paths
            float wild = Mathf.PerlinNoise(p.x * 0.07f + 131, p.z * 0.07f + 57);
            _areas ??= Road.Areas(_perSide);
            bool woods = !_areas.Exists(a => p.x > a.x0 && p.x < a.x1 && p.z > a.z0 && p.z < a.z1);
            if (woods) return wild > 0.55f ? Cover.Waist : Cover.Long;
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
