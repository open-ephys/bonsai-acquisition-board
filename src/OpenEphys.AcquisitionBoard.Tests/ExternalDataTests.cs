using System;
using System.Linq;
using OpenEphys.Onix1;
using Xunit;
using static OpenEphys.AcquisitionBoard.Tests.RhythmTestData;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // ExternalData decoding, cross-checked against the C++ plugin: the 8 board ADC words follow the 36 words of each data
    // stream, then the TTL inputs (AcqBoardONI.cpp:1882-1908, rhd2000ONIdatablock.cpp:184-196)
    public class ExternalDataTests
    {
        const int BufferSize = 8;

        static ExternalDataFrame[] Decode(Rhd2000ChipId?[] chips, int frameCount, Action<RhythmFrameBuilder, int> edit = null, int bufferSize = BufferSize)
        {
            var frames = CreateFrames(TotalStreams(chips), frameCount, edit: edit);
            return Collect(ExternalData.ReadExternalFrames(RhythmFrameBuilder.ToFrames(frames), chips, bufferSize));
        }

        public static TheoryData<Rhd2000ChipId?[]> Configurations => new()
        {
            Slots(),
            Slots(Rhd2000ChipId.Rhd2132),
            Slots(null, Rhd2000ChipId.Rhd2216),
            Slots(Rhd2000ChipId.Rhd2164, null, Rhd2000ChipId.Rhd2132),
            Enumerable.Repeat((Rhd2000ChipId?)Rhd2000ChipId.Rhd2164, 8).ToArray(),
        };

        [Theory]
        [MemberData(nameof(Configurations))]
        public void ReadExternalFrames_AnalogData_FollowsStreamWords(Rhd2000ChipId?[] chips)
        {
            var streams = TotalStreams(chips);
            var frames = Decode(chips, 2 * BufferSize);
            Assert.Equal(2, frames.Length);
            for (int f = 0; f < frames.Length; f++)
            {
                var data = ToArray(frames[f].AnalogData);
                Assert.Equal(8, data.GetLength(0));
                for (int channel = 0; channel < 8; channel++)
                {
                    for (int col = 0; col < BufferSize; col++)
                    {
                        var sample = f * BufferSize + col;
                        Assert.Equal(RhythmFrameBuilder.Code(RhythmFrameBuilder.AdcWord(streams, channel), sample), data[channel, col]);
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(Configurations))]
        public void ReadExternalFrames_DigitalIn_IsLowTtlInWord(Rhd2000ChipId?[] chips)
        {
            var streams = TotalStreams(chips);
            var frames = Decode(chips, BufferSize, (builder, t) =>
            {
                builder[RhythmFrameBuilder.TtlInWord(streams)] = (ushort)(0xA5C3 ^ t);
                builder[RhythmFrameBuilder.TtlOutWord(streams)] = 0xFFFF;
            });
            // NB: Compared as numbers: mono boxes the elements of enum arrays as their underlying type
            Assert.Equal(Enumerable.Range(0, BufferSize).Select(t => (ushort)(0xA5C3 ^ t)), frames[0].DigitalIn.Select(x => (ushort)x));
        }

        [Fact]
        public void ReadExternalFrames_ClockAndSampleCount_AreCopied()
        {
            var frames = Decode(Slots(Rhd2000ChipId.Rhd2132), BufferSize);
            Assert.Equal(Enumerable.Range(0, BufferSize).Select(ClockOf), frames[0].Clock);
            Assert.Equal(Enumerable.Range(0, BufferSize).Select(n => (uint)n), frames[0].SampleCount);
        }

        [Fact]
        public void ReadExternalFrames_EachFrame_HasNewArrays()
        {
            var frames = Decode(Slots(Rhd2000ChipId.Rhd2132), 2 * BufferSize);
            Assert.NotSame(frames[0].Clock, frames[1].Clock);
            Assert.NotSame(frames[0].DigitalIn, frames[1].DigitalIn);
            Assert.NotSame(frames[0].SampleCount, frames[1].SampleCount);
            Assert.NotSame(frames[0].AnalogData, frames[1].AnalogData);
        }

        // A corrupted frame fails, as it does in HeadstageData, instead of becoming silent data
        [Fact]
        public void ReadExternalFrames_BadMagic_Fails()
        {
            var source = ExternalData.ReadExternalFrames(
                RhythmFrameBuilder.ToFrames(CreateFrames(1, BufferSize, edit: (builder, t) => { if (t == 3) builder.Magic = 0x1234; })),
                Slots(Rhd2000ChipId.Rhd2132),
                BufferSize);
            Assert.Throws<InvalidOperationException>(() => Collect(source));
        }

        // A buffer size that is not positive is rejected with a clear error
        [Theory]
        [InlineData(0)]
        [InlineData(-8)]
        public void ReadExternalFrames_BufferSizeNotPositive_ThrowsArgumentOutOfRange(int bufferSize)
        {
            var source = ExternalData.ReadExternalFrames(RhythmFrameBuilder.ToFrames(CreateFrames(1, 4)), Slots(Rhd2000ChipId.Rhd2132), bufferSize);
            Assert.Throws<ArgumentOutOfRangeException>(() => Collect(source));
        }

        // The smallest buffer holds one auxiliary command cycle (4 samples)
        [Fact]
        public void ReadExternalFrames_BufferSizeFour_Works()
        {
            var frames = Decode(Slots(Rhd2000ChipId.Rhd2132), 8, bufferSize: 4);
            Assert.Equal(2, frames.Length);
            Assert.Equal(4, frames[0].AnalogData.Cols);
        }
    }
}
