using System.Linq;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// A photo frame on the wall, with one of its owner's photos in it. The photo itself is kept on the server under a number,
    /// and the frame remembers the number the way a lamp remembers being left on.
    /// </summary>
    public static class PhotoFrame
    {
        /// <summary>Photo numbers fit exactly in a house file's numbers, which are read as floats.</summary>
        public const int Highest = 1 << 24;

        /// <summary>The biggest photo the server takes, in bytes. One from the camera is well under it.</summary>
        public const int Biggest = 256 * 1024;

        /// <summary>How many hung photos the server keeps for each player. Older ones fall out of their frames.</summary>
        public const int KeptEach = 24;

        public static bool IsPhoto(int number) => number > 0 && number < Highest;

        /// <summary>Puts a photo in a frame, found the way appliances are found. False if there's no frame there.</summary>
        public static bool Hang(HouseLayout house, string name, int photo)
        {
            if (!IsPhoto(photo)) return false;
            var frame = house.Furniture.FirstOrDefault(f => f.Id == Catalog.Frame && Appliance.NameOf(f) == name);
            if (frame == null) return false;
            frame.Left = photo;
            return true;
        }

        /// <summary>Whether this looks like a JPEG from the camera, and isn't too big.</summary>
        public static bool LooksLikePhoto(byte[] bytes) =>
            bytes.Length > 4 && bytes.Length <= Biggest && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF && bytes[bytes.Length - 2] == 0xFF && bytes[bytes.Length - 1] == 0xD9;
    }
}
