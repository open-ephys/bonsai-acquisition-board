using System;
using System.Linq;
using OpenCV.Net;
using OpenEphys.Onix1;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // AnalogOutput's conversion of each input type to the offset-binary DAC samples written to device 0x0103
    // (DAC mid-scale 32768 = 0 V, 5 V / 32768 per division). The C++ plugin does not use this device
    public class AnalogOutputTests
    {
        static ushort[] ConvertMat(float[] volts)
        {
            using var input = Mat.FromArray(ToRow(volts));
            using var output = new Mat(input.Size, Depth.U16, 1);
            AnalogOutput.ToDacSamples(input, output, AnalogIODataType.Volts);
            return RhythmTestData.ToArray(output).Cast<ushort>().ToArray();
        }

        static float[,] ToRow(float[] values)
        {
            var row = new float[1, values.Length];
            for (int i = 0; i < values.Length; i++) row[0, i] = values[i];
            return row;
        }

        static short[,] ToRow(short[] values)
        {
            var row = new short[1, values.Length];
            for (int i = 0; i < values.Length; i++) row[0, i] = values[i];
            return row;
        }

        // The board has 8 analog outputs
        [Fact]
        public void ChannelCount_IsHardwareOutputCount()
        {
            Assert.Equal(8, AnalogOut.ChannelCount);
        }

        [Fact]
        public void AssertChannelCount_EightChannels_DoesNotThrow()
        {
            AnalogOutput.AssertChannelCount(8);
        }

        [Fact]
        public void AssertChannelCount_SixteenChannels_Throws()
        {
            Assert.Throws<InvalidOperationException>(() => AnalogOutput.AssertChannelCount(16));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(7)]
        [InlineData(9)]
        public void AssertChannelCount_WrongCount_Throws(int channels)
        {
            Assert.Throws<InvalidOperationException>(() => AnalogOutput.AssertChannelCount(channels));
        }

        // A matrix input is one single-channel row per analog output, of the depth matching the data type
        [Theory]
        [InlineData(AnalogIODataType.S16, Depth.S16, 1)]
        [InlineData(AnalogIODataType.S16, Depth.S16, 32)]
        [InlineData(AnalogIODataType.Volts, Depth.F32, 1)]
        public void ValidateInput_EightSingleChannelRows_DoesNotThrow(AnalogIODataType dataType, Depth depth, int columns)
        {
            using var input = new Mat(8, columns, depth, 1);
            AnalogOutput.ValidateInput(input, dataType);
        }

        [Theory]
        [InlineData(7)]
        [InlineData(9)]
        [InlineData(16)]
        public void ValidateInput_WrongRowCount_Throws(int rows)
        {
            using var input = new Mat(rows, 1, Depth.S16, 1);
            Assert.Throws<InvalidOperationException>(() => AnalogOutput.ValidateInput(input, AnalogIODataType.S16));
        }

        [Theory]
        [InlineData(2)]
        [InlineData(4)]
        public void ValidateInput_MultiChannelMatrix_Throws(int channels)
        {
            using var input = new Mat(8, 1, Depth.S16, channels);
            Assert.Throws<InvalidOperationException>(() => AnalogOutput.ValidateInput(input, AnalogIODataType.S16));
        }

        [Theory]
        [InlineData(AnalogIODataType.S16, Depth.F32)]
        [InlineData(AnalogIODataType.S16, Depth.U16)]
        [InlineData(AnalogIODataType.Volts, Depth.S16)]
        public void ValidateInput_DepthNotMatchingDataType_Throws(AnalogIODataType dataType, Depth depth)
        {
            using var input = new Mat(8, 1, depth, 1);
            Assert.Throws<InvalidOperationException>(() => AnalogOutput.ValidateInput(input, dataType));
        }

        [Fact]
        public void ToDacSamples_Int16_IsOffsetBinary()
        {
            var input = new short[] { short.MinValue, -1, 0, 1, 12345, short.MaxValue };
            Assert.Equal(new ushort[] { 0, 32767, 32768, 32769, 45113, 65535 }, AnalogOutput.ToDacSamples(input));
        }

        // The Mat overload must give the same samples as the array overload
        [Fact]
        public void ToDacSamples_Int16Mat_MatchesArray()
        {
            var input = new short[] { short.MinValue, -1, 0, 1, 12345, short.MaxValue };
            using var mat = Mat.FromArray(ToRow(input));
            using var output = new Mat(mat.Size, Depth.S16, 1);
            AnalogOutput.ToDacSamples(mat, output, AnalogIODataType.S16);
            using var header = new Mat(output.Size, Depth.U16, 1, output.Data);
            Assert.Equal(AnalogOutput.ToDacSamples(input), RhythmTestData.ToArray(header).Cast<ushort>());
        }

        [Theory]
        [InlineData(0.0f, 32768)]
        [InlineData(-5.0f, 0)]
        [InlineData(2.5f, 49152)]
        [InlineData(-2.5f, 16384)]
        public void ToDacSamples_VoltsInRange_IsScaled(float volts, int expected)
        {
            Assert.Equal((ushort)expected, AnalogOutput.ToDacSamples(new[] { volts })[0]);
        }

        // Inside the range, the two overloads may only differ by rounding (the Mat overload rounds, the array
        // overload truncates)
        [Fact]
        public void ToDacSamples_VoltsInRange_ArrayAndMatAgree()
        {
            var volts = Enumerable.Range(-4999, 9998).Select(i => i / 1000f).ToArray();
            var fromArray = AnalogOutput.ToDacSamples(volts);
            var fromMat = ConvertMat(volts);
            for (int i = 0; i < volts.Length; i++)
            {
                Assert.True(Math.Abs(fromArray[i] - fromMat[i]) <= 1, $"{volts[i]} V: array {fromArray[i]}, Mat {fromMat[i]}.");
            }
        }

        // +5 V, documented as valid, must give full scale. Rounding vs truncation is not asserted, so only the
        // full-scale end is checked
        [Fact]
        public void ToDacSamples_PlusFiveVolts_IsFullScale()
        {
            Assert.True(AnalogOutput.ToDacSamples(new[] { 5.0f })[0] >= 65534, $"+5 V gave {AnalogOutput.ToDacSamples(new[] { 5.0f })[0]}.");
        }

        // Volts beyond the +-5 V range saturate at the rails
        [Theory]
        [InlineData(5.5f, 65535)]
        [InlineData(100f, 65535)]
        [InlineData(-5.5f, 0)]
        [InlineData(-100f, 0)]
        public void ToDacSamples_VoltsOutOfRange_Saturates(float volts, int expected)
        {
            Assert.Equal((ushort)expected, AnalogOutput.ToDacSamples(new[] { volts })[0]);
        }

        [Fact]
        public void ToDacSamples_Volts_IsMonotonic()
        {
            var volts = Enumerable.Range(-600, 1201).Select(i => i / 100f).ToArray();
            var samples = AnalogOutput.ToDacSamples(volts);
            for (int i = 1; i < samples.Length; i++)
            {
                Assert.True(samples[i] >= samples[i - 1], $"{volts[i - 1]} V gave {samples[i - 1]} but {volts[i]} V gave {samples[i]}.");
            }
        }

        // The float[] and Mat conversions agree at and beyond the range edges
        [Fact]
        public void ToDacSamples_VoltsAtAndBeyondRange_ArrayAndMatAgree()
        {
            var volts = new[] { -100f, -5.5f, -5f, 5f, 5.5f, 100f };
            var fromArray = AnalogOutput.ToDacSamples(volts);
            var fromMat = ConvertMat(volts);
            for (int i = 0; i < volts.Length; i++)
            {
                Assert.True(Math.Abs(fromArray[i] - fromMat[i]) <= 1, $"{volts[i]} V: array {fromArray[i]}, Mat {fromMat[i]}.");
            }
        }
    }
}
