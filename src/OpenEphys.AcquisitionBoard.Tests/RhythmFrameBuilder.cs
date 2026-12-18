using System;
using System.Collections.Generic;
using System.Reactive.Disposables;
using System.Reactive.Linq;

namespace OpenEphys.AcquisitionBoard.Tests
{
    /// <summary>
    /// Builds the payload of a Rhythm device ONI frame, with the layout read by the C++ plugin
    /// (Source/devices/oni/AcqBoardONI.cpp:1822-1910 and rhythm-api/rhd2000ONIdatablock.cpp:143-200):
    /// <code>
    /// hub clock (8 bytes) | magic number (8) | sample count (4) |
    /// aux[3][S] | amplifier[32][S] | filler[S] | ADC[8] | TTL in | TTL out   (16-bit words, stream fastest)
    /// </code>
    /// where S is the number of enabled data streams.
    /// </summary>
    sealed class RhythmFrameBuilder
    {
        public const ulong MagicNumber = 0xc691199927021942; // rhd2000ONIdatablock.h:28
        const int HeaderSize = 8 + 8 + 4;

        readonly ushort[] words;

        public RhythmFrameBuilder(int streams)
        {
            Streams = streams;
            words = new ushort[WordCount(streams)];
        }

        public int Streams { get; }

        public ulong HubClock { get; set; }

        public ulong Magic { get; set; } = MagicNumber;

        public uint SampleCount { get; set; }

        /// <summary>The number of 16-bit words after the header.</summary>
        public static int WordCount(int streams) => 36 * streams + 8 + 2;

        // Word indices of the plugin's layout, computed independently of the library
        public static int AuxWord(int streams, int stream, int slot) => slot * streams + stream;
        public static int AmplifierWord(int streams, int stream, int channel) => (3 + channel) * streams + stream;
        public static int AdcWord(int streams, int channel) => 36 * streams + channel;
        public static int TtlInWord(int streams) => 36 * streams + 8;
        public static int TtlOutWord(int streams) => 36 * streams + 9;

        /// <summary>
        /// A value unique to each word of each sample (for fewer than 100 samples), so that any word read from the
        /// wrong place shows.
        /// </summary>
        public static ushort Code(int word, int sample) => checked((ushort)(word + sample * 587));

        public ushort this[int word]
        {
            get => words[word];
            set => words[word] = value;
        }

        public void FillWithCodes(int sample)
        {
            for (int i = 0; i < words.Length; i++)
            {
                words[i] = Code(i, sample);
            }
        }

        public byte[] ToArray()
        {
            var payload = new byte[HeaderSize + 2 * words.Length];
            BitConverter.GetBytes(HubClock).CopyTo(payload, 0);
            BitConverter.GetBytes(Magic).CopyTo(payload, 8);
            BitConverter.GetBytes(SampleCount).CopyTo(payload, 16);
            Buffer.BlockCopy(words, 0, payload, HeaderSize, 2 * words.Length);
            return payload;
        }

        /// <summary>
        /// A sequence of frames whose data pointers, like those of real frames, are only valid during the
        /// <c>OnNext</c> that delivers them.
        /// </summary>
        public static IObservable<(ulong Clock, IntPtr Data)> ToFrames(IEnumerable<(ulong Clock, byte[] Payload)> frames)
        {
            return Observable.Create<(ulong Clock, IntPtr Data)>(observer =>
            {
                foreach (var (clock, payload) in frames)
                {
                    unsafe
                    {
                        // NB: A copy, cleared after delivery, so that a pointer kept by the library reads garbage
                        var copy = (byte[])payload.Clone();
                        fixed (byte* data = copy)
                        {
                            observer.OnNext((clock, (IntPtr)data));
                        }
                        Array.Clear(copy, 0, copy.Length);
                    }
                }

                observer.OnCompleted();
                return Disposable.Empty;
            });
        }
    }
}
