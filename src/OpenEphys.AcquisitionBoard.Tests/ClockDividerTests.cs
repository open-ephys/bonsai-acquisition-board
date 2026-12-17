using System.IO;
using System.Xml.Serialization;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    public class ClockDividerTests
    {
        [Fact]
        public void ClockDivider_Default_IsOne()
        {
            Assert.Equal(1u, new ConfigureAcquisitionBoardGen2().Rhythm.ClockDivider);
        }

        // The SYNC_CLKOUT_DIVIDE register is 0 for a ratio of 1 and ratio / 2 otherwise; the plugin writes the same
        // (AcqBoardONI.cpp:1622-1647, rhd2000ONIboard.cpp:1042-1049: "Ratio 1 -> 0, >= 2 -> Ratio/2")
        [Theory]
        [InlineData(1u, 0u)]
        [InlineData(2u, 1u)]
        public void GetClockDivideFactor_RatioOneOrTwo_ReturnsRegisterValue(uint ratio, uint expected)
        {
            Assert.Equal(expected, ConfigureRhythmDevice.GetClockDivideFactor(ratio));
        }

        // Ratios above 2. The board's clock divider passes the clock through for N = 0 and divides by 2N for N > 0
        // (the plugin writes the same values). Odd ratios, which the hardware cannot produce, are not asserted
        [Theory]
        [InlineData(4u, 2u)]
        [InlineData(10u, 5u)]
        [InlineData(65534u, 32767u)]
        public void GetClockDivideFactor_EvenRatio_IsHalfRatio(uint ratio, uint expected)
        {
            Assert.Equal(expected, ConfigureRhythmDevice.GetClockDivideFactor(ratio));
        }

        // The board only divides by even numbers: an odd ratio above 1 is rounded down to the even ratio below it
        [Theory]
        [InlineData(3u, 1u)]
        [InlineData(5u, 2u)]
        [InlineData(11u, 5u)]
        [InlineData(65535u, 32767u)]
        public void GetClockDivideFactor_OddRatio_RoundsDown(uint ratio, uint expected)
        {
            Assert.Equal(expected, ConfigureRhythmDevice.GetClockDivideFactor(ratio));
        }

        // Ratios outside 1-65535 are rejected when they are applied
        [Theory]
        [InlineData(0u)]
        [InlineData(65536u)]
        [InlineData(uint.MaxValue)]
        public void GetClockDivideFactor_OutOfRange_Throws(uint ratio)
        {
            Assert.Throws<System.InvalidOperationException>(() => ConfigureRhythmDevice.GetClockDivideFactor(ratio));
        }

        // The property keeps the ratio as set, whether or not it is valid (validation happens when applied)
        [Theory]
        [InlineData(0u)]
        [InlineData(4u)]
        [InlineData(7u)]
        [InlineData(65534u)]
        public void ClockDivider_Set_IsReturnedUnchanged(uint value)
        {
            var board = new ConfigureAcquisitionBoardGen2();
            board.Rhythm.ClockDivider = value;
            Assert.Equal(value, board.Rhythm.ClockDivider);
        }

        // Loading a workflow never throws: out-of-range values are rejected when applied, not in the setter
        [Theory]
        [InlineData(0u)]
        [InlineData(65536u)]
        public void ClockDivider_OutOfRange_DoesNotThrowWhenSet(uint value)
        {
            var board = new ConfigureAcquisitionBoardGen2();
            board.Rhythm.ClockDivider = value;
        }

        [Fact]
        public void ClockDivider_OutOfRangeInWorkflow_Loads()
        {
            var writer = new StringWriter();
            new XmlSerializer(typeof(ConfigureAcquisitionBoardGen2)).Serialize(writer, new ConfigureAcquisitionBoardGen2());
            var xml = writer.ToString().Replace("<ClockDivider>1</ClockDivider>", "<ClockDivider>0</ClockDivider>");
            Assert.Contains("<ClockDivider>0</ClockDivider>", xml);
            new XmlSerializer(typeof(ConfigureAcquisitionBoardGen2)).Deserialize(new StringReader(xml));
        }
    }
}
