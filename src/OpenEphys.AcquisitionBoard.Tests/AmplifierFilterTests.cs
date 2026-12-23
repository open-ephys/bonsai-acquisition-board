using System;
using System.Reactive.Linq;
using Rhythm.Net;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // The amplifier filter settings and the sample rate of the Rhythm device are checked when the workflow starts
    // (ConfigureRhythmDevice.Process), before the board is opened: values the amplifiers cannot use are rejected,
    // not silently replaced by the closest achievable one
    public class AmplifierFilterTests
    {
        // The DSP cutoff frequencies the amplifiers can use (RHD2000 datasheet): fs * ln(2^n / (2^n - 1)) / (2 * pi)
        static double DspCutoff(double sampleRate, int n) => sampleRate * Math.Log(Math.Pow(2, n) / (Math.Pow(2, n) - 1)) / (2 * Math.PI);

        [Theory]
        [InlineData(1.0, 7500.0)]
        [InlineData(0.1, 20000.0)]
        [InlineData(500.0, 501.0)]
        [InlineData(0.1, 100.0)]
        public void ValidateBandwidth_InRange_DoesNotThrow(double lower, double upper)
        {
            ConfigureRhythmDevice.ValidateBandwidth(lower, upper);
        }

        [Theory]
        [InlineData(0.05)]
        [InlineData(0.0)]
        [InlineData(-1.0)]
        [InlineData(501.0)]
        [InlineData(double.NaN)]
        public void ValidateBandwidth_LowerOutOfRange_Throws(double lower)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => ConfigureRhythmDevice.ValidateBandwidth(lower, 7500));
            Assert.Contains("LowerBandwidth", error.Message);
        }

        [Theory]
        [InlineData(99.0)]
        [InlineData(20001.0)]
        [InlineData(30000.0)]
        [InlineData(double.NaN)]
        public void ValidateBandwidth_UpperOutOfRange_Throws(double upper)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => ConfigureRhythmDevice.ValidateBandwidth(1, upper));
            Assert.Contains("UpperBandwidth", error.Message);
        }

        [Theory]
        [InlineData(300.0, 200.0)]
        [InlineData(250.0, 250.0)]
        public void ValidateBandwidth_LowerNotBelowUpper_Throws(double lower, double upper)
        {
            var error = Assert.Throws<InvalidOperationException>(() => ConfigureRhythmDevice.ValidateBandwidth(lower, upper));
            Assert.Contains("must be below", error.Message);
        }

        // The editor limits are the ones checked at start
        [Theory]
        [InlineData(nameof(ConfigureRhythmDevice.LowerBandwidth), RhythmDevice.MinLowerBandwidth, RhythmDevice.MaxLowerBandwidth)]
        [InlineData(nameof(ConfigureRhythmDevice.UpperBandwidth), RhythmDevice.MinUpperBandwidth, RhythmDevice.MaxUpperBandwidth)]
        public void BandwidthRange_MatchesValidation(string property, double min, double max)
        {
            var range = (Bonsai.RangeAttribute)Attribute.GetCustomAttribute(
                typeof(ConfigureRhythmDevice).GetProperty(property), typeof(Bonsai.RangeAttribute));
            Assert.Equal((decimal)min, range.Minimum);
            Assert.Equal((decimal)max, range.Maximum);
        }

        [Theory]
        [InlineData(30000.0, 0.5)]
        [InlineData(30000.0, 1000.0)]
        [InlineData(1000.0, 0.01)]
        public void ValidateDspCutoff_InRange_DoesNotThrow(double sampleRate, double cutoff)
        {
            ConfigureRhythmDevice.ValidateDspCutoff(sampleRate, cutoff);
        }

        // The first and last achievable cutoffs are accepted
        [Theory]
        [InlineData(30000.0)]
        [InlineData(1000.0)]
        [InlineData(20000.0)]
        public void ValidateDspCutoff_RangeEnds_DoNotThrow(double sampleRate)
        {
            ConfigureRhythmDevice.ValidateDspCutoff(sampleRate, DspCutoff(sampleRate, 1));
            ConfigureRhythmDevice.ValidateDspCutoff(sampleRate, DspCutoff(sampleRate, 15));
        }

        // At 30 kHz the achievable cutoffs span 0.146 to 3310 Hz
        [Theory]
        [InlineData(30000.0, 0.1)]
        [InlineData(30000.0, 4000.0)]
        [InlineData(1000.0, 500.0)]
        [InlineData(30000.0, 0.0)]
        [InlineData(30000.0, double.NaN)]
        public void ValidateDspCutoff_OutOfRange_Throws(double sampleRate, double cutoff)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => ConfigureRhythmDevice.ValidateDspCutoff(sampleRate, cutoff));
            Assert.Contains("DspCutoffFrequency", error.Message);
        }

        [Fact]
        public void ValidateDspCutoff_Message_GivesRangeForSampleRate()
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => ConfigureRhythmDevice.ValidateDspCutoff(30000, 5000));
            Assert.Contains($"{0.1457} and 3310 Hz", error.Message);
        }

        [Theory]
        [InlineData(AmplifierSampleRate.SampleRate4000Hz)]
        [InlineData(AmplifierSampleRate.SampleRate8000Hz)]
        public void CreateChipRegisters_UnsupportedSampleRate_Throws(AmplifierSampleRate sampleRate)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => ConfigureRhythmDevice.CreateChipRegisters(sampleRate));
            Assert.Contains("SampleRate", error.Message);
        }

        [Fact]
        public void CreateChipRegisters_SupportedSampleRate_DoesNotThrow()
        {
            Assert.NotNull(ConfigureRhythmDevice.CreateChipRegisters(AmplifierSampleRate.SampleRate30000Hz));
        }

        static void Process(ConfigureRhythmDevice rhythm) => rhythm.Process(Observable.Never<AcquisitionBoardContextTask>());

        [Fact]
        public void Process_Defaults_DoesNotThrow()
        {
            Process(new ConfigureRhythmDevice());
        }

        [Fact]
        public void Process_InvalidBandwidth_Throws()
        {
            Assert.Throws<InvalidOperationException>(() => Process(new ConfigureRhythmDevice { LowerBandwidth = 300, UpperBandwidth = 200 }));
        }

        [Fact]
        public void Process_UnsupportedSampleRate_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Process(new ConfigureRhythmDevice { SampleRate = (AcquisitionBoardSampleRate)AmplifierSampleRate.SampleRate4000Hz }));
        }

        [Fact]
        public void Process_DspEnabledWithOutOfRangeCutoff_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Process(new ConfigureRhythmDevice { DspEnabled = true, DspCutoffFrequency = 5000 }));
        }

        // The cutoff is not used when the DSP filter is disabled
        [Fact]
        public void Process_DspDisabledWithOutOfRangeCutoff_DoesNotThrow()
        {
            Process(new ConfigureRhythmDevice { DspEnabled = false, DspCutoffFrequency = 5000 });
        }
    }
}
