using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace WhileYouWereOut.Play
{
    /// <summary>
    /// Writes an MP4 with what's already in Windows (Media Foundation), so nothing extra has to come with the game. Pictures
    /// go in one at a time, and sound in pieces of any length. If it isn't finished, the file goes.
    /// </summary>
    public sealed class Mp4 : IDisposable
    {
        public const int SoundRate = 44100;
        const int SoundBytes = 16000; // a second, once it's squeezed
        const long Second = 10_000_000; // Windows counts in tenths of a microsecond

        [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
        [DllImport("mfplat.dll")] static extern int MFShutdown();
        [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out IntPtr type);
        [DllImport("mfplat.dll")] static extern int MFCreateSample(out IntPtr sample);
        [DllImport("mfplat.dll")] static extern int MFCreateMemoryBuffer(int size, out IntPtr buffer);
        [DllImport("mfreadwrite.dll")] static extern int MFCreateSinkWriterFromURL([MarshalAs(UnmanagedType.LPWStr)] string path, IntPtr stream, IntPtr options, out IntPtr writer);

        // The parts of Windows this talks to are lists of functions. Each of these is the shape of one, and the number beside it below is its place in the list.
        delegate int Plain(IntPtr self);
        delegate int SetInt(IntPtr self, ref Guid key, int value);
        delegate int SetLong(IntPtr self, ref Guid key, long value);
        delegate int SetGuid(IntPtr self, ref Guid key, ref Guid value);
        delegate int AddStream(IntPtr self, IntPtr type, out int stream);
        delegate int SetInput(IntPtr self, int stream, IntPtr type, IntPtr options);
        delegate int WriteSample(IntPtr self, int stream, IntPtr sample);
        delegate int SetTime(IntPtr self, long time);
        delegate int SetLength(IntPtr self, int length);
        delegate int AddBuffer(IntPtr self, IntPtr buffer);
        delegate int LockBuffer(IntPtr self, out IntPtr data, IntPtr most, IntPtr length);

        static T Of<T>(IntPtr thing, int place) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(thing), place * IntPtr.Size));

        static void Check(int result)
        {
            if (result < 0) throw new IOException($"Windows couldn't make the video (0x{result:X8}).");
        }

        static Guid Kind(uint code) => new Guid($"{code:x8}-0000-0010-8000-00aa00389b71");
        static readonly Guid Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
            BitRate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), Interlace = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"),
            FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
            PixelShape = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"),
            PerSecond = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"), BytesPerSecond = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731"),
            BlockSize = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d"), BitsPerSample = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");

        readonly string _path;
        readonly int _width, _height, _rate, _pictures, _sounds;
        readonly byte[] _bytes;
        readonly bool _started;
        byte[] _soundBytes = new byte[0];
        IntPtr _writer;
        long _frame, _heard;
        bool _finished;

        /// <summary>Width and height have to be even.</summary>
        public Mp4(string path, int width, int height, int rate, int bitsPerSecond)
        {
            (_path, _width, _height, _rate) = (path, width, height, rate);
            _bytes = new byte[width * height * 4];
            try
            {
                Check(MFStartup(0x00020070, 0));
                _started = true;
                Check(MFCreateSinkWriterFromURL(path, IntPtr.Zero, IntPtr.Zero, out _writer));
                _pictures = Stream(type => Picture(type, 0x34363248, bitsPerSecond), type => Picture(type, 22, 0)); // H264, from 32-bit color
                _sounds = Stream(type => Sound(type, 0x1610, SoundBytes), type => Sound(type, 1, SoundRate * 2)); // AAC, from plain samples
                Check(Of<Plain>(_writer, 5)(_writer)); // BeginWriting
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static void Int(IntPtr type, Guid key, int value) => Check(Of<SetInt>(type, 21)(type, ref key, value));
        static void Pair(IntPtr type, Guid key, int first, int second) => Check(Of<SetLong>(type, 22)(type, ref key, (long)first << 32 | (uint)second));
        static void Id(IntPtr type, Guid key, Guid value) => Check(Of<SetGuid>(type, 24)(type, ref key, ref value));

        void Picture(IntPtr type, uint kind, int bits)
        {
            Id(type, Major, Kind(0x73646976));
            Id(type, Sub, Kind(kind));
            if (bits > 0) Int(type, BitRate, bits);
            Int(type, Interlace, 2); // it isn't
            Pair(type, FrameSize, _width, _height);
            Pair(type, FrameRate, _rate, 1);
            Pair(type, PixelShape, 1, 1);
        }

        static void Sound(IntPtr type, uint kind, int bytesPerSecond)
        {
            Id(type, Major, Kind(0x73647561));
            Id(type, Sub, Kind(kind));
            Int(type, Channels, 1);
            Int(type, PerSecond, SoundRate);
            Int(type, BitsPerSample, 16);
            Int(type, BytesPerSecond, bytesPerSecond);
            if (kind == 1) Int(type, BlockSize, 2);
        }

        int Stream(Action<IntPtr> outward, Action<IntPtr> inward)
        {
            IntPtr into = IntPtr.Zero, from = IntPtr.Zero;
            try
            {
                Check(MFCreateMediaType(out into));
                outward(into);
                Check(Of<AddStream>(_writer, 3)(_writer, into, out int stream));
                Check(MFCreateMediaType(out from));
                inward(from);
                Check(Of<SetInput>(_writer, 4)(_writer, stream, from, IntPtr.Zero));
                return stream;
            }
            finally
            {
                if (into != IntPtr.Zero) Marshal.Release(into);
                if (from != IntPtr.Zero) Marshal.Release(from);
            }
        }

        void Write(int stream, byte[] data, int length, long at, long lasts)
        {
            IntPtr buffer = IntPtr.Zero, sample = IntPtr.Zero;
            try
            {
                Check(MFCreateMemoryBuffer(length, out buffer));
                Check(Of<LockBuffer>(buffer, 3)(buffer, out var to, IntPtr.Zero, IntPtr.Zero));
                Marshal.Copy(data, 0, to, length);
                Check(Of<Plain>(buffer, 4)(buffer)); // Unlock
                Check(Of<SetLength>(buffer, 6)(buffer, length));
                Check(MFCreateSample(out sample));
                Check(Of<AddBuffer>(sample, 42)(sample, buffer));
                Check(Of<SetTime>(sample, 36)(sample, at));
                Check(Of<SetTime>(sample, 38)(sample, lasts));
                Check(Of<WriteSample>(_writer, 6)(_writer, stream, sample));
            }
            finally
            {
                if (sample != IntPtr.Zero) Marshal.Release(sample);
                if (buffer != IntPtr.Zero) Marshal.Release(buffer);
            }
        }

        /// <summary>The next picture, from the bottom row up, the way Unity keeps them.</summary>
        public void Add(Color32[] picture)
        {
            if (picture.Length * 4 != _bytes.Length) throw new ArgumentException("That picture's the wrong size.");
            for (int i = 0, b = 0; i < picture.Length; i++, b += 4)
            {
                var p = picture[i];
                _bytes[b] = p.b;
                _bytes[b + 1] = p.g;
                _bytes[b + 2] = p.r;
                _bytes[b + 3] = 255;
            }
            long at = _frame * Second / _rate, next = ++_frame * Second / _rate;
            Write(_pictures, _bytes, _bytes.Length, at, next - at);
        }

        /// <summary>The next bit of sound.</summary>
        public void Add(float[] sound, int count)
        {
            if (count == 0) return;
            if (_soundBytes.Length < count * 2) _soundBytes = new byte[count * 2];
            for (int i = 0; i < count; i++)
            {
                short s = (short)(Mathf.Clamp(sound[i], -1, 1) * 32767);
                _soundBytes[i * 2] = (byte)s;
                _soundBytes[i * 2 + 1] = (byte)(s >> 8);
            }
            long at = _heard * Second / SoundRate;
            _heard += count;
            Write(_sounds, _soundBytes, count * 2, at, _heard * Second / SoundRate - at);
        }

        /// <summary>Nothing's watchable until this is done.</summary>
        public void Finish()
        {
            Check(Of<Plain>(_writer, 11)(_writer)); // Finalize
            _finished = true;
            Dispose();
        }

        public void Dispose()
        {
            if (_writer == IntPtr.Zero && !_started) return;
            if (_writer != IntPtr.Zero) Marshal.Release(_writer);
            _writer = IntPtr.Zero;
            if (!_gone) MFShutdown();
            if (!_gone && !_finished)
                try { File.Delete(_path); }
                catch (IOException) { } // it's only a scrap
            _gone = true;
        }

        bool _gone;
    }
}
