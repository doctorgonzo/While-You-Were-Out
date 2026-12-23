using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using WhileYouWereOut.Rules;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Puts a new version of the game together in a folder of its own, out of the files this one already has and the parts of the
    /// new one's zip that it doesn't. There's no Unity in it, so the tests can have it too.
    /// </summary>
    public static class Patcher
    {
        /// <summary>The server only lets each address download so often, so what's needed is fetched in a few long stretches.</summary>
        public const int MostRequests = 5;

        const long WorthSkipping = 1 << 20;

        /// <summary>One stretch of the zip, and the files in it that are needed.</summary>
        sealed class Stretch
        {
            public long From, To;
            public List<FileList.Entry> Files;
        }

        /// <summary>
        /// Returns how many bytes it had to download. An InvalidDataException means it can't be done this way, and the whole zip will have to do.
        /// </summary>
        public static async Task<long> Build(HttpClient http, string zip, FileList list, string game, string into, Action<float> progress, CancellationToken closing)
        {
            foreach (string folder in list.Files.Select(f => Path.GetDirectoryName(PathIn(into, f.Path))).Distinct()) Directory.CreateDirectory(folder);
            // Unity takes a while to hash this much, so a few at a time, starting with the biggest.
            var kept = new bool[list.Files.Count];
            var order = Enumerable.Range(0, kept.Length).OrderByDescending(i => list.Files[i].Size).ToArray();
            int next = -1;
            await Task.WhenAll(Enumerable.Range(0, Math.Min(4, Environment.ProcessorCount)).Select(_ => Task.Run(() =>
            {
                for (int n; (n = Interlocked.Increment(ref next)) < order.Length;)
                {
                    closing.ThrowIfCancellationRequested();
                    var file = list.Files[order[n]];
                    kept[order[n]] = TryKeep(file, PathIn(game, file.Path.Substring(FileList.Top.Length)), PathIn(into, file.Path));
                }
            })));
            var missing = list.Files.Where((f, i) => !kept[i]).ToList();

            var stretches = Split(missing);
            long all = stretches.Sum(s => s.To - s.From), done = 0;
            string part = into + ".part";
            foreach (var stretch in stretches)
            {
                await Fetch(stretch);
                using var from = File.OpenRead(part);
                foreach (var file in stretch.Files)
                {
                    var packed = new byte[file.Packed];
                    from.Position = file.At - stretch.From;
                    for (int got = 0, n; got < packed.Length; got += n)
                        if ((n = from.Read(packed, got, packed.Length - got)) == 0) throw new InvalidDataException("Part of it is missing.");
                    using var to = File.Create(PathIn(into, file.Path));
                    if (FileList.Unpack(file, packed, to) != file.Sha256) throw new InvalidDataException($"{file.Path} arrived damaged.");
                }
            }
            File.Delete(part);
            return done;

            async Task Fetch(Stretch stretch)
            {
                using var ask = new HttpRequestMessage(HttpMethod.Get, zip);
                ask.Headers.Range = new RangeHeaderValue(stretch.From, stretch.To - 1);
                using var reply = await http.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, closing);
                if (reply.StatusCode != HttpStatusCode.PartialContent || reply.Content.Headers.ContentRange?.From != stretch.From) throw new InvalidDataException("The server didn't send the part that was asked for.");
                using var from = await reply.Content.ReadAsStreamAsync();
                using var to = File.Create(part);
                var buffer = new byte[1 << 17];
                long left = stretch.To - stretch.From;
                for (int n; left > 0 && (n = await from.ReadAsync(buffer, 0, (int)Math.Min(buffer.Length, left), closing)) > 0; left -= n)
                {
                    await to.WriteAsync(buffer, 0, n, closing);
                    progress((float)(done += n) / all);
                }
                if (left > 0) throw new InvalidDataException("The download stopped partway.");
            }
        }

        static string PathIn(string folder, string path) => Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));

        /// <summary>Copies over a file the game already has, if it's exactly the one the new version wants. The copy is what's checked.</summary>
        static bool TryKeep(FileList.Entry file, string have, string to)
        {
            try
            {
                var there = new FileInfo(have);
                if (!there.Exists || there.Length != file.Size) return false;
                using var from = new FileStream(have, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // it may be in use, since the game's running
                using var copy = File.Create(to);
                return FileList.Copy(from, copy, file.Size, out long size) == file.Sha256 && size == file.Size;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        /// <summary>What to ask for: files near each other go together, and then the nearest ones do until there are few enough.</summary>
        static List<Stretch> Split(List<FileList.Entry> missing)
        {
            var all = missing.OrderBy(f => f.At).Select(f => new Stretch { From = f.At, To = f.At + f.Packed, Files = new List<FileList.Entry> { f } }).ToList();
            // One that's empty has nothing to ask for, so it goes along with a neighbor, or asks for a byte it won't use.
            foreach (var s in all) s.To = Math.Max(s.To, s.From + 1);
            while (all.Count > 1)
            {
                int near = Enumerable.Range(1, all.Count - 1).OrderBy(i => all[i].From - all[i - 1].To).First();
                if (all.Count <= MostRequests && all[near].From - all[near - 1].To > WorthSkipping) break;
                all[near - 1].To = Math.Max(all[near - 1].To, all[near].To);
                all[near - 1].Files.AddRange(all[near].Files);
                all.RemoveAt(near);
            }
            return all;
        }
    }
}
