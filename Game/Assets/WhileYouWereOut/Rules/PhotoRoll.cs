using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Your camera roll: every photo you've kept, of every house, up to <see cref="Most"/>. A photo is named for when it
    /// was taken and kept under the lot it shows, or under <see cref="Street"/> for anything that isn't a house.
    /// </summary>
    public static class PhotoRoll
    {
        public const int Most = 500;
        public const int Street = -1;
        public const string Stamp = "yyyyMMdd-HHmmss-fff";

        public static string NameFor(DateTime taken) => taken.ToString(Stamp, CultureInfo.InvariantCulture);

        public static bool TryTaken(string name, out DateTime taken) =>
            DateTime.TryParseExact(name, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out taken);

        /// <summary>The roll newest first. Each photo is a (lot, name) pair.</summary>
        public static List<(int Lot, string Name)> Newest(IEnumerable<(int Lot, string Name)> photos) =>
            photos.OrderByDescending(p => p.Name, StringComparer.Ordinal).ThenBy(p => p.Lot).ToList();

        /// <summary>The photos that have to go so the roll fits: always the oldest.</summary>
        public static List<(int Lot, string Name)> Over(IEnumerable<(int Lot, string Name)> photos, int most = Most) =>
            Newest(photos).Skip(most).ToList();
    }
}
