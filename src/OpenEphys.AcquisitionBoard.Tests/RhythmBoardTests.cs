using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Rhythm.Net;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // The register values the RhythmBoard methods write. The C++ plugin's Rhd2000ONIBoard
    // (Source/devices/oni/rhythm-api/rhd2000ONIboard.cpp and .h), in production on the same gateware, writes the
    // same values: its code is cited next to each test as a cross-check. The writes
    // themselves (and their order) need a device and are not tested here.
    public class RhythmBoardTests
    {
        const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // rhd2000ONIboard.h:218-261: the register addresses are the ordinals of enum Rhythm_Registers
        [Theory]
        [InlineData(nameof(RhythmDevice.ENABLE), 0)]
        [InlineData(nameof(RhythmDevice.MODE), 1)]
        [InlineData(nameof(RhythmDevice.MAX_TIMESTEP), 2)]
        [InlineData(nameof(RhythmDevice.CABLE_DELAY), 3)]
        [InlineData(nameof(RhythmDevice.AUXCMD_BANK_1), 4)]
        [InlineData(nameof(RhythmDevice.AUXCMD_BANK_2), 5)]
        [InlineData(nameof(RhythmDevice.AUXCMD_BANK_3), 6)]
        [InlineData(nameof(RhythmDevice.MAX_AUXCMD_INDEX_1), 7)]
        [InlineData(nameof(RhythmDevice.MAX_AUXCMD_INDEX_2), 8)]
        [InlineData(nameof(RhythmDevice.MAX_AUXCMD_INDEX_3), 9)]
        [InlineData(nameof(RhythmDevice.LOOP_AUXCMD_INDEX_1), 10)]
        [InlineData(nameof(RhythmDevice.LOOP_AUXCMD_INDEX_2), 11)]
        [InlineData(nameof(RhythmDevice.LOOP_AUXCMD_INDEX_3), 12)]
        [InlineData(nameof(RhythmDevice.DATA_STREAM_1_8_SEL), 13)]
        [InlineData(nameof(RhythmDevice.DATA_STREAM_9_16_SEL), 14)]
        [InlineData(nameof(RhythmDevice.DATA_STREAM_EN), 15)]
        [InlineData(nameof(RhythmDevice.EXTERNAL_FAST_SETTLE), 16)]
        [InlineData(nameof(RhythmDevice.EXTERNAL_DIGOUT_A), 17)]
        [InlineData(nameof(RhythmDevice.EXTERNAL_DIGOUT_B), 18)]
        [InlineData(nameof(RhythmDevice.EXTERNAL_DIGOUT_C), 19)]
        [InlineData(nameof(RhythmDevice.EXTERNAL_DIGOUT_D), 20)]
        [InlineData(nameof(RhythmDevice.SYNC_CLKOUT_DIVIDE), 21)]
        [InlineData(nameof(RhythmDevice.DAC_CTL), 22)]
        [InlineData(nameof(RhythmDevice.DAC_SEL_1), 23)]
        [InlineData(nameof(RhythmDevice.DAC_SEL_8), 30)]
        [InlineData(nameof(RhythmDevice.DAC_THRESH_1), 31)]
        [InlineData(nameof(RhythmDevice.DAC_THRESH_8), 38)]
        [InlineData(nameof(RhythmDevice.HPF), 39)]
        [InlineData(nameof(RhythmDevice.SPI_RUNNING), 40)]
        [InlineData(nameof(RhythmDevice.COMMAND_MEM_BASE), 0x4000)] // rhd2000ONIboard.cpp:505
        public void RegisterAddress_IsRegisterIndex(string name, uint expected)
        {
            var field = typeof(RhythmDevice).GetField(name, AnyStatic);
            Assert.Equal(expected, (uint)field.GetRawConstantValue());
        }

        // rhd2000ONIboard.h:271-273
        [Theory]
        [InlineData("RHYTHM_HUB_MANAGER", 0x01FE)]
        [InlineData("HUB_CLOCK_SEL", 0x2000)]
        [InlineData("HUB_CLOCK_BUSY", 0x2001)]
        public void HubManagerRegister_IsRegisterIndex(string name, uint expected)
        {
            var field = typeof(RhythmBoard).GetField(name, AnyStatic);
            Assert.Equal(expected, (uint)field.GetRawConstantValue());
        }

        // rhd2000ONIboard.h:20-54: the Rhythm.Net enumerations the register values are built from must have the
        // plugin's numeric values, since they are written to the registers as they are
        [Fact]
        public void RhythmNetEnums_HaveRegisterValues()
        {
            Assert.Equal(new[] { 0, 1, 2 }, new[] { AuxCmdSlot.AuxCmd1, AuxCmdSlot.AuxCmd2, AuxCmdSlot.AuxCmd3 }.Select(x => (int)x));
            Assert.Equal(new[] { 0, 1, 2, 3 }, new[] { BoardPort.PortA, BoardPort.PortB, BoardPort.PortC, BoardPort.PortD }.Select(x => (int)x));
            var sources = new[]
            {
                BoardDataSource.PortA1, BoardDataSource.PortA2, BoardDataSource.PortB1, BoardDataSource.PortB2,
                BoardDataSource.PortC1, BoardDataSource.PortC2, BoardDataSource.PortD1, BoardDataSource.PortD2,
                BoardDataSource.PortA1Ddr, BoardDataSource.PortA2Ddr, BoardDataSource.PortB1Ddr, BoardDataSource.PortB2Ddr,
                BoardDataSource.PortC1Ddr, BoardDataSource.PortC2Ddr, BoardDataSource.PortD1Ddr, BoardDataSource.PortD2Ddr,
            };
            Assert.Equal(Enumerable.Range(0, 16), sources.Select(x => (int)x));
        }

        // rhd2000ONIboard.cpp:228-308 (divEn, clockSel, divider per rate) and :310: ((divider & 0xF) << 3) +
        // ((clockSel & 0x3) << 1) + (divEn & 0x1)
        [Theory]
        [InlineData(AmplifierSampleRate.SampleRate1000Hz, 77u)]
        [InlineData(AmplifierSampleRate.SampleRate1250Hz, 75u)]
        [InlineData(AmplifierSampleRate.SampleRate1500Hz, 73u)]
        [InlineData(AmplifierSampleRate.SampleRate2000Hz, 37u)]
        [InlineData(AmplifierSampleRate.SampleRate2500Hz, 35u)]
        [InlineData(AmplifierSampleRate.SampleRate3000Hz, 33u)]
        [InlineData(AmplifierSampleRate.SampleRate3333Hz, 21u)]
        [InlineData(AmplifierSampleRate.SampleRate5000Hz, 13u)]
        [InlineData(AmplifierSampleRate.SampleRate6250Hz, 11u)]
        [InlineData(AmplifierSampleRate.SampleRate10000Hz, 5u)]
        [InlineData(AmplifierSampleRate.SampleRate12500Hz, 3u)]
        [InlineData(AmplifierSampleRate.SampleRate15000Hz, 1u)]
        [InlineData(AmplifierSampleRate.SampleRate20000Hz, 4u)]
        [InlineData(AmplifierSampleRate.SampleRate25000Hz, 2u)]
        [InlineData(AmplifierSampleRate.SampleRate30000Hz, 0u)]
        public void GetHubClockSelect_SupportedRate_ReturnsClockSelect(AmplifierSampleRate sampleRate, uint expected)
        {
            Assert.Equal(expected, RhythmBoard.GetHubClockSelect(sampleRate));
        }

        // The rates of the plugin's AmplifierSampleRate (rhd2000ONIboard.h:56-73), which the board's clocks can produce
        public static TheoryData<AmplifierSampleRate> SampleRates => new()
        {
            AmplifierSampleRate.SampleRate1000Hz, AmplifierSampleRate.SampleRate1250Hz, AmplifierSampleRate.SampleRate1500Hz,
            AmplifierSampleRate.SampleRate2000Hz, AmplifierSampleRate.SampleRate2500Hz, AmplifierSampleRate.SampleRate3000Hz,
            AmplifierSampleRate.SampleRate3333Hz, AmplifierSampleRate.SampleRate5000Hz, AmplifierSampleRate.SampleRate6250Hz,
            AmplifierSampleRate.SampleRate10000Hz, AmplifierSampleRate.SampleRate12500Hz, AmplifierSampleRate.SampleRate15000Hz,
            AmplifierSampleRate.SampleRate20000Hz, AmplifierSampleRate.SampleRate25000Hz, AmplifierSampleRate.SampleRate30000Hz,
        };

        // Rhythm.Net's AmplifierSampleRate also has 4000 and 8000 Hz (from the Opal Kelly evaluation board). No clock
        // of this board produces them (84, 70 or 56 MHz divided by an even number, 2800 cycles per sample), so they
        // are rejected with a message naming the rate; AcquisitionBoardSampleRate, the type of
        // ConfigureRhythmDevice.SampleRate, leaves them out
        [Theory]
        [InlineData(AmplifierSampleRate.SampleRate4000Hz)]
        [InlineData(AmplifierSampleRate.SampleRate8000Hz)]
        public void GetHubClockSelect_RateWithoutBoardClock_ThrowsNamingRate(AmplifierSampleRate sampleRate)
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetHubClockSelect(sampleRate));
            Assert.Contains(sampleRate.ToString(), error.Message);
        }

        [Fact]
        public void SampleRates_CoverEveryOtherRhythmNetRate()
        {
            var unsupported = new[] { AmplifierSampleRate.SampleRate4000Hz, AmplifierSampleRate.SampleRate8000Hz };
            var expected = Enum.GetValues(typeof(AmplifierSampleRate)).Cast<AmplifierSampleRate>().Except(unsupported).Select(x => (int)x).OrderBy(x => x);
            Assert.Equal(expected, SampleRates.Cast<object[]>().Select(row => (int)(AmplifierSampleRate)row[0]).OrderBy(x => x));
        }

        // The library's sample rates are exactly the rates the board's clocks produce, with Rhythm.Net's names and
        // values, so a cast converts between the two types and saved workflows keep the same names
        [Fact]
        public void AcquisitionBoardSampleRate_MatchesSupportedRhythmNetRates()
        {
            var rates = Enum.GetValues(typeof(AcquisitionBoardSampleRate)).Cast<AcquisitionBoardSampleRate>().ToArray();
            Assert.Equal(SampleRates.Cast<object[]>().Select(row => (int)(AmplifierSampleRate)row[0]).OrderBy(x => x), rates.Select(x => (int)x).OrderBy(x => x));
            foreach (var rate in rates)
            {
                Assert.Equal(rate.ToString(), ((AmplifierSampleRate)rate).ToString());
            }
        }

        // The hub clock selection must produce the rate it is chosen for. Decoded with the register description
        // (rhd2000ONIboard.cpp:230-238): bits 1-2 select an 84, 70 or 56 MHz clock, bit 0 enables a division by
        // 2 * (bits 3-6 + 1), and each sample takes 2800 clock cycles
        [Theory]
        [MemberData(nameof(SampleRates))]
        public void GetHubClockSelect_ProducesItsSampleRate(AmplifierSampleRate sampleRate)
        {
            var value = RhythmBoard.GetHubClockSelect(sampleRate);
            var clockHz = new[] { 84e6, 70e6, 56e6, 84e6 }[(value >> 1) & 0x3];
            var division = (value & 0x1) != 0 ? 2 * (((value >> 3) & 0xF) + 1) : 1;
            Assert.Equal(clockHz / division / 2800, RhythmBoard.GetSampleRate(sampleRate), 6);
        }

        // rhd2000ONIboard.cpp:340-392
        [Theory]
        [InlineData(AmplifierSampleRate.SampleRate1000Hz, 1000.0)]
        [InlineData(AmplifierSampleRate.SampleRate3333Hz, 10000.0 / 3.0)]
        [InlineData(AmplifierSampleRate.SampleRate30000Hz, 30000.0)]
        public void GetSampleRate_SupportedRate_ReturnsHertz(AmplifierSampleRate sampleRate, double expected)
        {
            Assert.Equal(expected, RhythmBoard.GetSampleRate(sampleRate));
        }

        [Fact]
        public void GetHubClockSelect_UnknownRate_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetHubClockSelect((AmplifierSampleRate)99));
        }

        // rhd2000ONIboard.cpp:661-702: delay << 4 * port, mask 0xF << 4 * port
        [Theory]
        [InlineData(BoardPort.PortA, 0, 0x0u, 0x000Fu)]
        [InlineData(BoardPort.PortA, 15, 0xFu, 0x000Fu)]
        [InlineData(BoardPort.PortB, 2, 0x20u, 0x00F0u)]
        [InlineData(BoardPort.PortC, 7, 0x700u, 0x0F00u)]
        [InlineData(BoardPort.PortD, 15, 0xF000u, 0xF000u)]
        public void GetCableDelayField_EachPort_PacksDelayInPortField(BoardPort port, int delay, uint value, uint mask)
        {
            Assert.Equal((value, mask), RhythmBoard.GetCableDelayField(port, delay));
        }

        // Intended difference: the plugin clamps an out-of-range delay with a warning (rhd2000ONIboard.cpp:665-673);
        // this library rejects it (commit 89a655b)
        [Theory]
        [InlineData(-1)]
        [InlineData(16)]
        public void GetCableDelayField_OutOfRange_Throws(int delay)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetCableDelayField(BoardPort.PortA, delay));
        }

        // rhd2000ONIboard.cpp:489-529: 0x4000 + (bank << 10) + (slot << 14)
        [Theory]
        [InlineData(AuxCmdSlot.AuxCmd1, 0u, 0x4000u)]
        [InlineData(AuxCmdSlot.AuxCmd2, 0u, 0x8000u)]
        [InlineData(AuxCmdSlot.AuxCmd3, 0u, 0xC000u)]
        [InlineData(AuxCmdSlot.AuxCmd1, 1u, 0x4400u)]
        [InlineData(AuxCmdSlot.AuxCmd3, 2u, 0xC800u)]
        [InlineData(AuxCmdSlot.AuxCmd3, 15u, 0xFC00u)]
        public void GetCommandListAddress_SlotAndBank_ReturnsRamAddress(AuxCmdSlot slot, uint bank, uint expected)
        {
            Assert.Equal(expected, RhythmBoard.GetCommandListAddress(slot, bank));
        }

        [Fact]
        public void GetCommandListAddress_BankOutOfRange_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetCommandListAddress(AuxCmdSlot.AuxCmd1, 16));
        }

        // A command list of up to 1024 commands (the sequence end index is 0-1023) must stay inside its own bank
        // and slot, so that no upload overwrites another
        [Fact]
        public void GetCommandListAddress_BanksAndSlotsDoNotOverlap()
        {
            var ranges = new List<(uint Start, uint End)>();
            foreach (AuxCmdSlot slot in new[] { AuxCmdSlot.AuxCmd1, AuxCmdSlot.AuxCmd2, AuxCmdSlot.AuxCmd3 })
            {
                for (uint bank = 0; bank < 16; bank++)
                {
                    var start = RhythmBoard.GetCommandListAddress(slot, bank);
                    ranges.Add((start, start + 1023));
                }
            }

            var sorted = ranges.OrderBy(range => range.Start).ToArray();
            for (int i = 1; i < sorted.Length; i++)
            {
                Assert.True(sorted[i].Start > sorted[i - 1].End, $"Command lists at 0x{sorted[i - 1].Start:X} and 0x{sorted[i].Start:X} overlap.");
            }
        }

        // rhd2000ONIboard.cpp:532-577
        [Theory]
        [InlineData(BoardPort.PortA, AuxCmdSlot.AuxCmd1, 0, 4u, 0x0u, 0x000Fu)]
        [InlineData(BoardPort.PortB, AuxCmdSlot.AuxCmd2, 3, 5u, 0x30u, 0x00F0u)]
        [InlineData(BoardPort.PortC, AuxCmdSlot.AuxCmd3, 2, 6u, 0x200u, 0x0F00u)]
        [InlineData(BoardPort.PortD, AuxCmdSlot.AuxCmd3, 15, 6u, 0xF000u, 0xF000u)]
        public void GetAuxCommandBankField_PortAndSlot_ReturnsBankField(BoardPort port, AuxCmdSlot slot, int bank, uint register, uint value, uint mask)
        {
            Assert.Equal((register, value, mask), RhythmBoard.GetAuxCommandBankField(port, slot, bank));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(16)]
        public void GetAuxCommandBankField_BankOutOfRange_Throws(int bank)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetAuxCommandBankField(BoardPort.PortA, AuxCmdSlot.AuxCmd1, bank));
        }

        // rhd2000ONIboard.cpp:579-614
        [Theory]
        [InlineData(AuxCmdSlot.AuxCmd1, 10u, 7u)]
        [InlineData(AuxCmdSlot.AuxCmd2, 11u, 8u)]
        [InlineData(AuxCmdSlot.AuxCmd3, 12u, 9u)]
        public void GetAuxCommandLengthRegisters_EachSlot_ReturnsLoopAndEndRegisters(AuxCmdSlot slot, uint loopRegister, uint endRegister)
        {
            Assert.Equal((loopRegister, endRegister), RhythmBoard.GetAuxCommandLengthRegisters(slot, 0, 1023));
        }

        [Theory]
        [InlineData(-1, 0)]
        [InlineData(1024, 0)]
        [InlineData(0, -1)]
        [InlineData(0, 1024)]
        public void GetAuxCommandLengthRegisters_IndexOutOfRange_Throws(int loopIndex, int endIndex)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetAuxCommandLengthRegisters(AuxCmdSlot.AuxCmd1, loopIndex, endIndex));
        }

        public static IEnumerable<object[]> Streams => Enumerable.Range(0, 16).Select(stream => new object[] { stream });

        // rhd2000ONIboard.cpp:766-777: register DATA_STREAM_1_8_SEL + stream / 8, shift 4 * (stream % 8)
        [Theory]
        [MemberData(nameof(Streams))]
        public void GetDataSourceField_EachStream_ReturnsSourceField(int stream)
        {
            var source = (BoardDataSource)(15 - stream);
            var shift = 4 * (stream % 8);
            Assert.Equal((13u + (uint)(stream / 8), (uint)(15 - stream) << shift, 0xFu << shift), RhythmBoard.GetDataSourceField(stream, source));
        }

        // rhd2000ONIboard.cpp:779-805
        [Theory]
        [MemberData(nameof(Streams))]
        public void GetDataStreamEnableField_EachStream_ReturnsEnableBit(int stream)
        {
            Assert.Equal((1u << stream, 1u << stream), RhythmBoard.GetDataStreamEnableField(stream, true));
            Assert.Equal((0u, 1u << stream), RhythmBoard.GetDataStreamEnableField(stream, false));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(16)]
        public void DataStreamFields_StreamOutOfRange_Throw(int stream)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetDataSourceField(stream, BoardDataSource.PortA1));
            Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetDataStreamEnableField(stream, true));
        }

        // rhd2000ONIboard.cpp:821-832
        [Theory]
        [InlineData(0, true, 23u, 0x400u)]
        [InlineData(7, true, 30u, 0x400u)]
        [InlineData(3, false, 26u, 0x0u)]
        public void GetDacEnableField_EachChannel_ReturnsEnableBit(int dacChannel, bool enabled, uint register, uint value)
        {
            Assert.Equal((register, value, 0x400u), RhythmBoard.GetDacEnableField(dacChannel, enabled));
        }

        // rhd2000ONIboard.cpp:834-857
        [Theory]
        [InlineData(0)]
        [InlineData(5)]
        [InlineData(7)]
        public void GetDacGainField_EachGain_ReturnsGainField(int gain)
        {
            Assert.Equal(((uint)gain << 7, 0x7u << 7), RhythmBoard.GetDacGainField(gain));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(64)]
        [InlineData(127)]
        public void GetAudioNoiseSuppressField_EachValue_ReturnsField(int noiseSuppress)
        {
            Assert.Equal(((uint)noiseSuppress, 0x7Fu), RhythmBoard.GetAudioNoiseSuppressField(noiseSuppress));
        }

        // The DAC gain (bits 7-9) and the noise suppression (bits 0-6) share DAC_CTL: their masks must not overlap
        [Fact]
        public void DacControlFields_DoNotOverlap()
        {
            Assert.Equal(0u, RhythmBoard.GetDacGainField(0).Mask & RhythmBoard.GetAudioNoiseSuppressField(0).Mask);
        }

        // rhd2000ONIboard.cpp:859-899
        [Theory]
        [InlineData(0, 0, 23u, 0u)]
        [InlineData(2, 15, 25u, 15u << 5)]
        [InlineData(7, 17, 30u, 17u << 5)]
        public void GetDacDataStreamField_EachChannel_ReturnsStreamField(int dacChannel, int stream, uint register, uint value)
        {
            Assert.Equal((register, value, 0x1Fu << 5), RhythmBoard.GetDacDataStreamField(dacChannel, stream));
        }

        [Theory]
        [InlineData(0, 0, 23u)]
        [InlineData(4, 31, 27u)]
        public void GetDacDataChannelField_EachChannel_ReturnsChannelField(int dacChannel, int dataChannel, uint register)
        {
            Assert.Equal((register, (uint)dataChannel, 0x1Fu), RhythmBoard.GetDacDataChannelField(dacChannel, dataChannel));
        }

        // The enable bit, data stream and data channel fields share each DAC_SEL register
        [Fact]
        public void DacSelectFields_DoNotOverlap()
        {
            var enable = RhythmBoard.GetDacEnableField(0, true).Mask;
            var stream = RhythmBoard.GetDacDataStreamField(0, 0).Mask;
            var channel = RhythmBoard.GetDacDataChannelField(0, 0).Mask;
            Assert.Equal(0u, enable & stream);
            Assert.Equal(0u, enable & channel);
            Assert.Equal(0u, stream & channel);
        }

        [Theory]
        [InlineData(-1, 0)]
        [InlineData(8, 0)]
        [InlineData(0, -1)]
        [InlineData(0, 18)]
        public void GetDacDataStreamField_OutOfRange_Throws(int dacChannel, int stream)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetDacDataStreamField(dacChannel, stream));
        }

        // rhd2000ONIboard.cpp:993-1015
        [Theory]
        [InlineData(0, 32768, true, 31u, 0x18000u)]
        [InlineData(7, 0, false, 38u, 0x0u)]
        [InlineData(3, 65535, false, 34u, 0xFFFFu)]
        public void GetDacThresholdRegister_EachChannel_ReturnsThresholdWord(int dacChannel, int threshold, bool polarity, uint register, uint value)
        {
            Assert.Equal((register, value), RhythmBoard.GetDacThresholdRegister(dacChannel, threshold, polarity));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(65536)]
        public void GetDacThresholdRegister_ThresholdOutOfRange_Throws(int threshold)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetDacThresholdRegister(0, threshold, true));
        }

        // rhd2000ONIboard.cpp:962-991, with the plugin's own value of pi, over every sampling rate
        [Theory]
        [MemberData(nameof(SampleRates))]
        public void GetDacHighpassFilterCoefficient_EachRate_IsFirstOrderCoefficient(AmplifierSampleRate sampleRate)
        {
            var rate = RhythmBoard.GetSampleRate(sampleRate);
            for (double cutoff = 0; cutoff <= rate; cutoff += rate / 500)
            {
                const double pi = 3.1415926535897;
                var b = 1.0 - Math.Exp(-2.0 * pi * cutoff / rate);
                var expected = Math.Min(Math.Max((int)Math.Floor(65536.0 * b + 0.5), 1), 65535);
                Assert.Equal((uint)expected, RhythmBoard.GetDacHighpassFilterCoefficient(cutoff, rate));
            }
        }

        // rhd2000ONIboard.cpp:909-947: the TTL input of the external fast settle and digital output registers
        [Theory]
        [InlineData(0)]
        [InlineData(9)]
        [InlineData(15)]
        public void GetTtlInputChannelField_EachChannel_ReturnsChannelField(int channel)
        {
            Assert.Equal(((uint)channel, 0xFu), RhythmBoard.GetTtlInputChannelField(channel));
        }

        // ConfigureRhythmDevice.ExternalFastSettleInput accepts 0-15 ([Range(0, 15)], commit 7ab3c7a)
        [Theory]
        [InlineData(-1)]
        [InlineData(16)]
        public void GetTtlInputChannelField_OutOfRange_Throws(int channel)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetTtlInputChannelField(channel));
        }

        // rhd2000ONIboard.cpp:924-949: EXTERNAL_DIGOUT_A + port
        [Theory]
        [InlineData(BoardPort.PortA, 17u)]
        [InlineData(BoardPort.PortB, 18u)]
        [InlineData(BoardPort.PortC, 19u)]
        [InlineData(BoardPort.PortD, 20u)]
        public void GetExternalDigOutRegister_EachPort_ReturnsPortRegister(BoardPort port, uint expected)
        {
            Assert.Equal(expected, RhythmBoard.GetExternalDigOutRegister(port));
        }

        // rhd2000ONIboard.cpp:1017-1026: mode << TTL_OUT_MODE (3)
        [Theory]
        [InlineData(0, 0u)]
        [InlineData(1, 8u)]
        public void GetTtlModeField_EachMode_ReturnsModeBit(int mode, uint value)
        {
            Assert.Equal((value, 8u), RhythmBoard.GetTtlModeField(mode));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(2)]
        public void GetTtlModeField_OutOfRange_Throws(int mode)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => RhythmBoard.GetTtlModeField(mode));
        }
    }
}
