using System;
using System.Collections.Generic;
using System.Linq;
using OpenEphys.Onix1;
using Xunit;
using static OpenEphys.AcquisitionBoard.Tests.RhythmTestData;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // HeadstageData decoding, cross-checked against the C++ plugin's AcqBoardONI::run (AcqBoardONI.cpp:1822-1882): which
    // words of each Rhythm frame become amplifier and auxiliary samples, and in which order.
    public class HeadstageDataTests
    {
        const int BufferSize = 8;
        const string DeviceName = "Board/Rhythm";

        static HeadstageDataFrame[] Decode(Rhd2000ChipId?[] chips, HeadstagePort port, int frameCount, uint firstSampleCount = 0, int bufferSize = BufferSize)
        {
            var frames = CreateFrames(TotalStreams(chips), frameCount, firstSampleCount);
            return Collect(HeadstageData.ReadHeadstageFrames(RhythmFrameBuilder.ToFrames(frames), chips, bufferSize, port, DeviceName));
        }

        // The selected chips in port order, each with its first stream
        static IEnumerable<(int MisoLine, Rhd2000ChipId Chip, int FirstStream)> SelectedChips(Rhd2000ChipId?[] chips, HeadstagePort port)
        {
            for (int misoLine = 0; misoLine < chips.Length; misoLine++)
            {
                var selected = port.HasFlag(HeadstagePort.AllConnected) || port.HasFlag((HeadstagePort)(1 << misoLine));
                if (chips[misoLine].HasValue && selected)
                {
                    yield return (misoLine, chips[misoLine].Value, FirstStream(chips, misoLine));
                }
            }
        }

        // AcqBoardONI.cpp:1837-1854: the channels of each selected chip, stream by stream, in port order. The
        // amplifier word of channel c in stream s is (3 + c) * S + s
        static int[] ExpectedAmplifierWords(Rhd2000ChipId?[] chips, HeadstagePort port)
        {
            var streams = TotalStreams(chips);
            return SelectedChips(chips, port)
                .SelectMany(selected => Enumerable.Range(0, StreamsPerChip(selected.Chip))
                    .SelectMany(k => Enumerable.Range(0, ChannelsPerStream(selected.Chip))
                        .Select(c => RhythmFrameBuilder.AmplifierWord(streams, selected.FirstStream + k, c))))
                .ToArray();
        }

        public static IEnumerable<object[]> Configurations => new[]
        {
            new object[] { Chips(Rhd2000ChipId.Rhd2132), HeadstagePort.AllConnected },
            new object[] { Chips(Rhd2000ChipId.Rhd2216), HeadstagePort.AllConnected },
            new object[] { Chips(Rhd2000ChipId.Rhd2164), HeadstagePort.AllConnected },
            new object[] { Chips(null, null, null, Rhd2000ChipId.Rhd2216), HeadstagePort.B2 },
            new object[] { Chips(Rhd2000ChipId.Rhd2164, Rhd2000ChipId.Rhd2132, Rhd2000ChipId.Rhd2216), HeadstagePort.AllConnected },
            new object[] { Chips(Rhd2000ChipId.Rhd2164, Rhd2000ChipId.Rhd2132, Rhd2000ChipId.Rhd2216), HeadstagePort.A2 },
            new object[] { Chips(Rhd2000ChipId.Rhd2164, Rhd2000ChipId.Rhd2132, Rhd2000ChipId.Rhd2216), HeadstagePort.B1 },
            new object[] { Chips(Rhd2000ChipId.Rhd2164, Rhd2000ChipId.Rhd2132, Rhd2000ChipId.Rhd2216), HeadstagePort.A1 | HeadstagePort.B1 },
            new object[] { Chips(Rhd2000ChipId.Rhd2132, null, Rhd2000ChipId.Rhd2164, null, null, Rhd2000ChipId.Rhd2216, Rhd2000ChipId.Rhd2164, Rhd2000ChipId.Rhd2132), HeadstagePort.AllConnected },
            new object[] { Chips(Rhd2000ChipId.Rhd2132, null, Rhd2000ChipId.Rhd2164, null, null, Rhd2000ChipId.Rhd2216, Rhd2000ChipId.Rhd2164, Rhd2000ChipId.Rhd2132), HeadstagePort.B1 | HeadstagePort.D1 },
            new object[] { Enumerable.Repeat((Rhd2000ChipId?)Rhd2000ChipId.Rhd2164, 8).ToArray(), HeadstagePort.All },
            new object[] { Enumerable.Repeat((Rhd2000ChipId?)Rhd2000ChipId.Rhd2132, 8).ToArray(), HeadstagePort.C2 },
        };

        [Theory]
        [MemberData(nameof(Configurations))]
        public void ReadHeadstageFrames_AmplifierData_ChannelsInPortAndStreamOrder(Rhd2000ChipId?[] chips, HeadstagePort port)
        {
            var frames = Decode(chips, port, 2 * BufferSize);
            var expectedWords = ExpectedAmplifierWords(chips, port);

            Assert.Equal(2, frames.Length);
            for (int f = 0; f < frames.Length; f++)
            {
                var data = ToArray(frames[f].AmplifierData);
                Assert.Equal(expectedWords.Length, data.GetLength(0));
                Assert.Equal(BufferSize, data.GetLength(1));
                for (int row = 0; row < expectedWords.Length; row++)
                {
                    for (int col = 0; col < BufferSize; col++)
                    {
                        var sample = f * BufferSize + col;
                        Assert.True(RhythmFrameBuilder.Code(expectedWords[row], sample) == data[row, col],
                            $"Frame {f}, channel {row}, sample {col}: expected word {expectedWords[row]}, got the code {data[row, col]}.");
                    }
                }
            }
        }

        // AcqBoardONI.cpp:1856-1878: the auxiliary inputs come from the AuxCmd2 results of the first
        // stream of each chip (the plugin skips the second stream of an RHD2164). The result of the command sent at
        // sample count n arrives at n + 1, so aux input (n + 3) % 4 (0-2; 3 is unused) is read at each sample. Each
        // aux column holds one command cycle
        [Theory]
        [MemberData(nameof(Configurations))]
        public void ReadHeadstageFrames_AuxData_FromAuxCmd2OfFirstStream(Rhd2000ChipId?[] chips, HeadstagePort port)
        {
            var frames = Decode(chips, port, 2 * BufferSize);
            var streams = TotalStreams(chips);
            var selected = SelectedChips(chips, port).ToArray();

            for (int f = 0; f < frames.Length; f++)
            {
                var aux = ToArray(frames[f].AuxData);
                Assert.Equal(3 * selected.Length, aux.GetLength(0));
                Assert.Equal(BufferSize / 4, aux.GetLength(1));
                for (int col = 0; col < BufferSize; col++)
                {
                    var sample = f * BufferSize + col;
                    var auxInput = (sample + 3) % 4;
                    if (auxInput == 3) continue;
                    for (int chip = 0; chip < selected.Length; chip++)
                    {
                        var word = RhythmFrameBuilder.AuxWord(streams, selected[chip].FirstStream, 1);
                        Assert.Equal(RhythmFrameBuilder.Code(word, sample), aux[3 * chip + auxInput, col / 4]);
                    }
                }
            }
        }

        [Fact]
        public void ReadHeadstageFrames_ClockAndSampleCount_AreCopied()
        {
            var frames = Decode(Chips(Rhd2000ChipId.Rhd2132), HeadstagePort.AllConnected, 2 * BufferSize, firstSampleCount: 100);
            for (int f = 0; f < frames.Length; f++)
            {
                Assert.Equal(Enumerable.Range(f * BufferSize, BufferSize).Select(ClockOf), frames[f].Clock);
                Assert.Equal(Enumerable.Range(100 + f * BufferSize, BufferSize).Select(n => (uint)n), frames[f].SampleCount);
                Assert.Equal(BufferSize, frames[f].HubClock.Length);
            }
        }

        // Consumers keep the frames they receive: every frame must have its own arrays
        [Fact]
        public void ReadHeadstageFrames_EachFrame_HasNewArrays()
        {
            var frames = Decode(Chips(Rhd2000ChipId.Rhd2132), HeadstagePort.AllConnected, 2 * BufferSize);
            Assert.NotSame(frames[0].Clock, frames[1].Clock);
            Assert.NotSame(frames[0].HubClock, frames[1].HubClock);
            Assert.NotSame(frames[0].SampleCount, frames[1].SampleCount);
            Assert.NotSame(frames[0].AmplifierData, frames[1].AmplifierData);
            Assert.NotSame(frames[0].AuxData, frames[1].AuxData);
            Assert.NotEqual(ToArray(frames[0].AmplifierData), ToArray(frames[1].AmplifierData));
        }

        // Samples that do not fill a buffer are not emitted
        [Fact]
        public void ReadHeadstageFrames_PartialBuffer_IsNotEmitted()
        {
            Assert.Single(Decode(Chips(Rhd2000ChipId.Rhd2132), HeadstagePort.AllConnected, 2 * BufferSize - 1));
        }

        // A selected line without a chip set: the first one is named, with the property to set and the device
        [Theory]
        [InlineData(HeadstagePort.A2, "A2")]
        [InlineData(HeadstagePort.All, "A2")]
        [InlineData(HeadstagePort.A1 | HeadstagePort.D2, "D2")]
        public void GetSelectedPorts_SelectedPortWithoutChip_NamesFirstPort(HeadstagePort selected, string port)
        {
            var error = Assert.Throws<InvalidOperationException>(() => HeadstageData.GetSelectedPorts(Chips(Rhd2000ChipId.Rhd2132), selected, DeviceName));
            Assert.Equal($"Port includes {port}, but Port{port}Chip is not set on 'Board/Rhythm'.", error.Message);
        }

        // HeadstagePort.None leaves no channel: the error names the property to change
        [Fact]
        public void GetSelectedPorts_NoPortSelected_NamesPort()
        {
            var error = Assert.Throws<InvalidOperationException>(() => HeadstageData.GetSelectedPorts(Chips(Rhd2000ChipId.Rhd2132), HeadstagePort.None, DeviceName));
            Assert.Equal("Port selects no headstage port: select at least one port, or AllConnected.", error.Message);
        }

        // AllConnected with no chip set on any line leaves no channel either
        [Fact]
        public void GetSelectedPorts_AllConnectedWithoutChips_NamesDevice()
        {
            var error = Assert.Throws<InvalidOperationException>(() => HeadstageData.GetSelectedPorts(Chips(), HeadstagePort.AllConnected, DeviceName));
            Assert.Equal("No chip is set on 'Board/Rhythm' (PortA1Chip to PortD2Chip), so there is no channel to acquire.", error.Message);
        }

        // The decoding path runs the selection checks: each error is a clear one, not an OpenCV one
        [Fact]
        public void ReadHeadstageFrames_SelectedPortWithoutChip_Throws()
        {
            var error = Assert.Throws<InvalidOperationException>(() => Decode(Chips(Rhd2000ChipId.Rhd2132), HeadstagePort.A2, BufferSize));
            Assert.Equal("Port includes A2, but PortA2Chip is not set on 'Board/Rhythm'.", error.Message);
        }

        [Fact]
        public void ReadHeadstageFrames_NoPortSelected_ThrowsInvalidOperation()
        {
            Assert.Throws<InvalidOperationException>(() => Decode(Chips(Rhd2000ChipId.Rhd2132), HeadstagePort.None, BufferSize));
        }

        [Fact]
        public void ReadHeadstageFrames_AllConnectedWithoutChips_ThrowsInvalidOperation()
        {
            Assert.Throws<InvalidOperationException>(() => Decode(Chips(), HeadstagePort.AllConnected, BufferSize));
        }

        // The smallest buffer holds one auxiliary command cycle (4 samples)
        [Fact]
        public void ReadHeadstageFrames_BufferSizeFour_Works()
        {
            var frames = Decode(Chips(Rhd2000ChipId.Rhd2132), HeadstagePort.AllConnected, 8, bufferSize: 4);
            Assert.Equal(2, frames.Length);
            Assert.Equal(4, frames[0].AmplifierData.Cols);
            Assert.Equal(1, frames[0].AuxData.Cols);
        }

        // The buffer size error names the property to change
        [Fact]
        public void ReadHeadstageFrames_BufferSizeNotPositive_MessageNamesBufferSize()
        {
            var source = HeadstageData.ReadHeadstageFrames(RhythmFrameBuilder.ToFrames(CreateFrames(1, 4)), Chips(Rhd2000ChipId.Rhd2132), 0, HeadstagePort.AllConnected, DeviceName);
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => Collect(source));
            Assert.Contains("BufferSize", error.Message);
        }

        // AllConnected selects every configured chip, together with any other selected port
        [Fact]
        public void ReadHeadstageFrames_AllConnected_SelectsEveryConfiguredChip()
        {
            var chips = Chips(null, Rhd2000ChipId.Rhd2164, null, Rhd2000ChipId.Rhd2216);
            var all = Decode(chips, HeadstagePort.AllConnected, BufferSize);
            var explicitPorts = Decode(chips, HeadstagePort.A2 | HeadstagePort.B2, BufferSize);
            Assert.Equal(ToArray(explicitPorts[0].AmplifierData), ToArray(all[0].AmplifierData));
            Assert.Equal(ToArray(explicitPorts[0].AuxData), ToArray(all[0].AuxData));
            Assert.Equal(64 + 16, all[0].AmplifierData.Rows);
        }

        // HeadstageData checks the magic number of every frame (RhythmHelper.CheckMagic), as the plugin's
        // Rhd2000ONIDataBlock::checkUsbHeader does (AcqBoardONI.cpp:1824)
        [Fact]
        public void ReadHeadstageFrames_BadMagic_Fails()
        {
            var frames = CreateFrames(1, BufferSize, edit: (builder, t) => { if (t == 3) builder.Magic = 0x1234; });
            var source = HeadstageData.ReadHeadstageFrames(RhythmFrameBuilder.ToFrames(frames), Chips(Rhd2000ChipId.Rhd2132), BufferSize, HeadstagePort.AllConnected, DeviceName);
            Assert.Throws<InvalidOperationException>(() => Collect(source));
        }

        // The aux input phase follows the sample count across its wrap-around: (n + 3) % 4 is continuous because
        // 2^32 is a multiple of 4
        [Fact]
        public void ReadHeadstageFrames_SampleCountWraps_AuxPhaseIsContinuous()
        {
            var chips = Chips(Rhd2000ChipId.Rhd2132);
            var first = uint.MaxValue - 3; // a multiple of 4, so each buffer starts a command cycle
            var frames = Decode(chips, HeadstagePort.AllConnected, 2 * BufferSize, first);
            var word = RhythmFrameBuilder.AuxWord(1, 0, 1);
            for (int f = 0; f < frames.Length; f++)
            {
                var aux = ToArray(frames[f].AuxData);
                for (int col = 0; col < BufferSize; col++)
                {
                    var sample = f * BufferSize + col;
                    var auxInput = (int)(unchecked(first + (uint)sample + 3) % 4);
                    if (auxInput == 3) continue;
                    Assert.Equal(RhythmFrameBuilder.Code(word, sample), aux[auxInput, col / 4]);
                }
            }
        }

        // An aux column must hold the three inputs of a single command cycle (cycle (n - 1) / 4 for the result read
        // at sample count n). A buffer starting at a sample count of 0 or 1 (mod 4) keeps them together
        [Theory]
        [InlineData(0u)]
        [InlineData(1u)]
        public void ReadHeadstageFrames_AlignedSampleCount_AuxColumnsHoldOneCycle(uint firstSampleCount)
        {
            AssertAuxColumnsHoldOneCycle(firstSampleCount);
        }

        // A buffer starting at a sample count of 2 or 3 (mod 4), as after a dropped frame or an unaligned start,
        // also keeps each command cycle in one column
        [Theory]
        [InlineData(2u)]
        [InlineData(3u)]
        public void ReadHeadstageFrames_UnalignedSampleCount_AuxColumnsHoldOneCycle(uint firstSampleCount)
        {
            AssertAuxColumnsHoldOneCycle(firstSampleCount);
        }

        // A cycle whose first input is the last sample of a buffer is completed in the first column of the next
        // buffer, holding that input with the two that follow it
        [Fact]
        public void ReadHeadstageFrames_CycleSplitAcrossBuffers_IsCompletedInNextBuffer()
        {
            // NB: starting at sample count 2, the last sample of the first buffer (index 7, sample count 9) is aux input 1
            var word = RhythmFrameBuilder.AuxWord(1, 0, 1);
            var frames = Decode(Chips(Rhd2000ChipId.Rhd2132), HeadstagePort.AllConnected, 2 * BufferSize, firstSampleCount: 2);
            var aux = ToArray(frames[1].AuxData);
            for (int input = 0; input < 3; input++)
            {
                Assert.Equal(RhythmFrameBuilder.Code(word, BufferSize - 1 + input), aux[input, 0]);
            }
        }

        static void AssertAuxColumnsHoldOneCycle(uint firstSampleCount)
        {
            var chips = Chips(Rhd2000ChipId.Rhd2132);
            var word = RhythmFrameBuilder.AuxWord(1, 0, 1);
            var frames = Decode(chips, HeadstagePort.AllConnected, 2 * BufferSize, firstSampleCount);
            for (int f = 0; f < frames.Length; f++)
            {
                var aux = ToArray(frames[f].AuxData);
                for (int col = 0; col < aux.GetLength(1); col++)
                {
                    var cycles = new HashSet<long>();
                    for (int input = 0; input < 3; input++)
                    {
                        // NB: Recover the sample from its code (word + sample * 587)
                        var code = aux[input, col];
                        if (code == 0) continue;
                        var sample = (code - word) / 587;
                        var sampleCount = firstSampleCount + (long)sample;
                        cycles.Add((sampleCount - 1) / 4);
                    }

                    Assert.True(cycles.Count <= 1, $"Frame {f}, aux column {col} mixes command cycles {string.Join(", ", cycles)}.");
                }
            }
        }

        // A buffer size that is not positive is rejected with a clear error, not an IndexOutOfRangeException or
        // OverflowException at run time
        [Theory]
        [InlineData(0)]
        [InlineData(-8)]
        public void ReadHeadstageFrames_BufferSizeNotPositive_ThrowsArgumentOutOfRange(int bufferSize)
        {
            var frames = CreateFrames(1, 4);
            var source = HeadstageData.ReadHeadstageFrames(RhythmFrameBuilder.ToFrames(frames), Chips(Rhd2000ChipId.Rhd2132), bufferSize, HeadstagePort.AllConnected, DeviceName);
            Assert.Throws<ArgumentOutOfRangeException>(() => Collect(source));
        }

        [Fact]
        public void BufferSize_DeclaresPositiveRange()
        {
            var property = typeof(ConfigureRhythmDevice).GetProperty(nameof(ConfigureRhythmDevice.BufferSize));
            var range = (Bonsai.RangeAttribute)Attribute.GetCustomAttribute(property, typeof(Bonsai.RangeAttribute));
            Assert.NotNull(range);
            Assert.True(range.Minimum >= 4, $"The minimum buffer size is {range.Minimum}.");
        }

        [Theory]
        [InlineData(1, 4)]
        [InlineData(4, 4)]
        [InlineData(5, 8)]
        [InlineData(30, 32)]
        public void BufferSize_NotMultipleOfFour_IsRoundedUp(int value, int expected)
        {
            var board = new ConfigureAcquisitionBoardGen2();
            board.Rhythm.BufferSize = value;
            Assert.Equal(expected, board.Rhythm.BufferSize);
        }
    }
}
