using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Linq;
using OpenCV.Net;
using OpenEphys.Onix1;

namespace OpenEphys.AcquisitionBoard.Tests
{
    static class RhythmTestData
    {
        public static Rhd2000ChipId?[] Chips(params Rhd2000ChipId?[] chips)
        {
            var lines = new Rhd2000ChipId?[8];
            chips.CopyTo(lines, 0);
            return lines;
        }

        public static int StreamsPerChip(Rhd2000ChipId chip) => chip == Rhd2000ChipId.Rhd2164 ? 2 : 1;

        // The amplifier channels read from each stream of a chip (AcqBoardONI.cpp:1837-1854: the plugin reads the
        // first 16 channels of an RHD2216's stream, all 32 otherwise)
        public static int ChannelsPerStream(Rhd2000ChipId chip) => chip == Rhd2000ChipId.Rhd2216 ? 16 : 32;

        public static int TotalStreams(Rhd2000ChipId?[] chips) =>
            chips.Where(chip => chip.HasValue).Sum(chip => StreamsPerChip(chip.Value));

        // The first data stream of the chip on a MISO line: the streams of every chip set are enabled, in port
        // order (see StreamDataSourceTests)
        public static int FirstStream(Rhd2000ChipId?[] chips, int misoLine) =>
            chips.Take(misoLine).Where(chip => chip.HasValue).Sum(chip => StreamsPerChip(chip.Value));

        public static List<(ulong Clock, byte[] Payload)> CreateFrames(int streams, int count, uint firstSampleCount = 0, Action<RhythmFrameBuilder, int> edit = null)
        {
            var frames = new List<(ulong, byte[])>();
            for (int t = 0; t < count; t++)
            {
                var builder = new RhythmFrameBuilder(streams)
                {
                    SampleCount = unchecked(firstSampleCount + (uint)t),
                    HubClock = 1000 + (ulong)t,
                };
                builder.FillWithCodes(t);
                edit?.Invoke(builder, t);
                frames.Add((ClockOf(t), builder.ToArray()));
            }

            return frames;
        }

        public static ulong ClockOf(int sample) => 5000 + 3 * (ulong)sample;

        public static ushort[,] ToArray(Mat mat)
        {
            var flat = new ushort[mat.Rows * mat.Cols];
            using (var header = Mat.CreateMatHeader(flat, mat.Rows, mat.Cols, Depth.U16, 1))
            {
                CV.Copy(mat, header);
            }

            var result = new ushort[mat.Rows, mat.Cols];
            Buffer.BlockCopy(flat, 0, result, 0, 2 * flat.Length);
            return result;
        }

        public static T[] Collect<T>(IObservable<T> source) => source.ToArray().Wait();
    }
}
