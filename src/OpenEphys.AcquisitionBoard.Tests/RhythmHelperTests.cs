using System;
using OpenEphys.Onix1;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // What HeadstageData and ExternalData share about Rhythm frames: the frame check, the smallest buffer and the chip
    // geometry (streams and amplifier channels of each chip type)
    public class RhythmHelperTests
    {
        [Theory]
        [InlineData(Rhd2000ChipId.Rhd2132, 1, 32, 32)]
        [InlineData(Rhd2000ChipId.Rhd2216, 1, 16, 16)]
        [InlineData(Rhd2000ChipId.Rhd2164, 2, 64, 32)]
        public void ChipGeometry_MatchesChipType(Rhd2000ChipId chip, int streams, int channels, int channelsPerStream)
        {
            Assert.Equal(streams, RhythmHelper.GetStreamsPerChip(chip));
            Assert.Equal(channels, RhythmHelper.GetNumChannelsPerChip(chip));
            Assert.Equal(channelsPerStream, RhythmHelper.GetNumChannelsPerStream(chip));
        }

        [Fact]
        public void CheckMagic_ValidMagic_DoesNotThrow()
        {
            RhythmHelper.CheckMagic(RhythmDevice.MAGIC_NUMBER);
        }

        [Theory]
        [InlineData(0ul)]
        [InlineData(0x1234ul)]
        [InlineData(ulong.MaxValue)]
        public void CheckMagic_InvalidMagic_Throws(ulong magic)
        {
            Assert.Throws<InvalidOperationException>(() => RhythmHelper.CheckMagic(magic));
        }

        // The smallest buffer holds one auxiliary command cycle (4 samples)
        [Theory]
        [InlineData(4)]
        [InlineData(8)]
        [InlineData(int.MaxValue)]
        public void ValidateBufferSize_AtLeastFour_DoesNotThrow(int bufferSize)
        {
            RhythmHelper.ValidateBufferSize(bufferSize);
        }

        [Theory]
        [InlineData(3)]
        [InlineData(0)]
        [InlineData(int.MinValue)]
        public void ValidateBufferSize_BelowFour_Throws(int bufferSize)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => RhythmHelper.ValidateBufferSize(bufferSize));
            Assert.Contains("BufferSize", error.Message);
        }

        // Error messages build property names from the port and MISO line names, so every name must match a real property
        [Fact]
        public void PortAndMisoLineNames_MatchConfigureRhythmDeviceProperties()
        {
            for (int misoLine = 0; misoLine < 8; misoLine++)
            {
                Assert.NotNull(typeof(ConfigureRhythmDevice).GetProperty($"Port{RhythmHelper.GetMisoLineName(misoLine)}Chip"));
            }

            for (int port = 0; port < 4; port++)
            {
                Assert.NotNull(typeof(ConfigureRhythmDevice).GetProperty($"Port{RhythmHelper.GetPortName(port)}CableDelay"));
            }
        }
    }
}
