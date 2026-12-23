using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace WhileYouWereOut.Rules
{
    /// <summary>
    /// Everything in one version of the game: what each file should be, and where it sits in that version's zip. With it, a game
    /// that's behind only has to fetch the parts of the zip it doesn't have. It's signed like the zip is, since it stands in for it.
    /// </summary>
    public sealed class FileList
    {
        public const string Top = "While You Were Out/";
        const string Title = "While You Were Out files"; // never how a zip's own signed words start, so neither signature passes for the other

        public sealed class Entry
        {
            public string Path, Sha256;
            public long Size, At, Packed; // At and Packed are its bytes in the zip
            public bool Deflated;
        }

        public string Version { get; private set; }
        public IReadOnlyList<Entry> Files { get; private set; }

        /// <summary>The list as it's handed out: our signature on the first line, and what it signs after that. Null if it isn't ours, or is for another version.</summary>
        public static FileList Read(string text, string version)
        {
            int end = text?.IndexOf('\n') ?? -1;
            if (end < 0) return null;
            string words = text.Substring(end + 1);
            if (!Signed.IsOurs(Encoding.UTF8.GetBytes(words), text.Substring(0, end))) return null;
            try
            {
                var list = Parse(words);
                return list.Version == version ? list : null;
            }
            catch (FormatException)
            {
                return null;
            }
        }

        /// <summary>Only the list itself, with nobody's word for it. Read is the one that checks.</summary>
        public static FileList Parse(string words)
        {
            var lines = words.Split('\n');
            if (lines.Length < 3 || lines[0] != Title || lines[lines.Length - 1] != "") throw new FormatException("That isn't a list of files.");
            var files = new List<Entry>();
            foreach (string line in lines.Skip(2).Take(lines.Length - 3))
            {
                var parts = line.Split(new[] { ' ' }, 6);
                if (parts.Length != 6 || parts[0].Length != 64) throw new FormatException("A line of it is damaged.");
                long Number(int i) => long.Parse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture);
                var file = new Entry { Sha256 = parts[0], Size = Number(1), At = Number(2), Packed = Number(3), Deflated = parts[4] == "deflated", Path = parts[5] };
                if (!IsSafe(file.Path) || file.Packed > int.MaxValue) throw new FormatException("It has a file that can't be right.");
                files.Add(file);
            }
            return new FileList { Version = lines[1], Files = files };
        }

        static bool IsSafe(string path) => path.StartsWith(Top, StringComparison.Ordinal) && path.IndexOfAny(new[] { '\\', ':', '\0' }) < 0 && path.Split('/').All(p => p != "" && p != "." && p != "..");

        /// <summary>What gets signed.</summary>
        public string Words() => $"{Title}\n{Version}\n" + string.Concat(Files.Select(f =>
            FormattableString.Invariant($"{f.Sha256} {f.Size} {f.At} {f.Packed} {(f.Deflated ? "deflated" : "stored")} {f.Path}\n")));

        /// <summary>Lists what's in a version's zip. Each file is taken back out of it on the way, by the same means the game will use.</summary>
        public static FileList Make(string version, string zip)
        {
            using var from = File.OpenRead(zip);
            byte[] Bytes(long at, int count)
            {
                var bytes = new byte[count];
                from.Position = at;
                for (int got = 0, n; got < count; got += n)
                    if ((n = from.Read(bytes, got, count - got)) == 0) throw new InvalidDataException("The zip ends too soon.");
                return bytes;
            }
            uint Four(byte[] b, int i) => BitConverter.ToUInt32(b, i);
            int Two(byte[] b, int i) => BitConverter.ToUInt16(b, i);

            // The zip's own list of contents is at the very end of it.
            var end = Bytes(from.Length - 22, 22);
            if (Four(end, 0) != 0x06054b50 || Two(end, 10) == 0xffff || Four(end, 16) == uint.MaxValue) throw new InvalidDataException("It's not the kind of zip a release makes.");
            var contents = Bytes(Four(end, 16), (int)Four(end, 12));
            var files = new List<Entry>();
            for (int i = 0, p = 0; i < Two(end, 10); i++)
            {
                int method = Two(contents, p + 10), name = Two(contents, p + 28);
                if (Four(contents, p) != 0x02014b50 || method != 0 && method != 8) throw new InvalidDataException("It's not the kind of zip a release makes.");
                long header = Four(contents, p + 42);
                var file = new Entry { Path = Encoding.UTF8.GetString(contents, p + 46, name), Deflated = method == 8, Packed = Four(contents, p + 20), Size = Four(contents, p + 24) };
                p += 46 + name + Two(contents, p + 30) + Two(contents, p + 32);
                if (file.Path.EndsWith("/")) continue; // a folder
                if (!IsSafe(file.Path)) throw new InvalidDataException($"{file.Path} can't be in an update.");
                var local = Bytes(header, 30);
                file.At = header + 30 + Two(local, 26) + Two(local, 28);
                file.Sha256 = Unpack(file, Bytes(file.At, (int)file.Packed), Stream.Null);
                files.Add(file);
            }
            return new FileList { Version = version, Files = files };
        }

        /// <summary>Unpacks one file's bytes from the zip, and returns the hash of what came out. It never writes more than the file's size.</summary>
        public static string Unpack(Entry file, byte[] packed, Stream to)
        {
            using var bytes = new MemoryStream(packed);
            using var from = file.Deflated ? new DeflateStream(bytes, CompressionMode.Decompress) : (Stream)bytes;
            string hash = Copy(from, to, file.Size, out long size);
            return size == file.Size ? hash : throw new InvalidDataException($"{file.Path} isn't the size it should be.");
        }

        /// <summary>Copies until the end, or until there's more than there should be, and returns the hash of what it copied.</summary>
        public static string Copy(Stream from, Stream to, long most, out long size)
        {
            using var sha = SHA256.Create();
            var buffer = new byte[1 << 17];
            size = 0;
            for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0;)
            {
                if ((size += n) > most) return null;
                sha.TransformBlock(buffer, 0, n, null, 0);
                to.Write(buffer, 0, n);
            }
            sha.TransformFinalBlock(buffer, 0, 0);
            return string.Concat(sha.Hash.Select(b => b.ToString("x2")));
        }
    }
}
