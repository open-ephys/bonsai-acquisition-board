using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Linq;
using OpenEphys.Onix1;
using Xunit;
using static OpenEphys.AcquisitionBoard.Tests.RhythmTestData;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // Chip detection at start-up, cross-checked against the C++ plugin's AcqBoardONI::getIntanChipId
    // (Source/devices/oni/AcqBoardONI.cpp:940-968): the AuxCmd3 results of the register read-back
    // sequence hold the ROM registers, at the sample index of each command: "RHD" at 24-26, "INTAN" at 32-36,
    // the chip ID (register 63) at 19 and register 59 at 23.
    public class ChipDetectionTests
    {
        const int Samples = 64; // ConfigureRhythmDevice.InitFrameCount

        // AcqBoardONI.h:35-40
        const ushort ChipIdRhd2132 = 1;
        const ushort ChipIdRhd2216 = 2;
        const ushort ChipIdRhd2164 = 4;
        const ushort Register59MisoA = 53;
        const ushort Register59MisoB = 58;

        static void WriteChip(Action<int, ushort> write, ushort chipId, ushort register59)
        {
            foreach (var (index, c) in new[] { (24, 'R'), (25, 'H'), (26, 'D'), (32, 'I'), (33, 'N'), (34, 'T'), (35, 'A'), (36, 'N') })
            {
                write(index, c);
            }

            write(19, chipId);
            write(23, register59);
        }

        // The aux results as ConfigureRhythmDevice.ReadChipIds collects them: [stream, result, sample]
        static ushort[,,] CreateData(int streams) => new ushort[streams, RhythmDevice.ResultsPerStream, Samples];

        static void WriteChip(ushort[,,] data, int stream, ushort chipId, ushort register59 = 0) =>
            WriteChip((t, value) => data[stream, 2, t] = value, chipId, register59);

        // Fills the data streams the way the hardware would for the chips connected to each MISO line
        static ushort[,,] CreateData(params ushort?[] connected)
        {
            var streams = connected.Sum(id => id == ChipIdRhd2164 ? 2 : id.HasValue ? 1 : 0);
            var data = CreateData(streams);
            int stream = 0;
            foreach (var id in connected.Where(id => id.HasValue))
            {
                if (id == ChipIdRhd2164)
                {
                    WriteChip(data, stream, ChipIdRhd2164, Register59MisoA);
                    WriteChip(data, stream + 1, ChipIdRhd2164, Register59MisoB);
                    stream += 2;
                }
                else
                {
                    WriteChip(data, stream++, id.Value);
                }
            }

            return data;
        }

        [Theory]
        [InlineData(ChipIdRhd2132, Rhd2000ChipId.Rhd2132)]
        [InlineData(ChipIdRhd2216, Rhd2000ChipId.Rhd2216)]
        [InlineData(ChipIdRhd2164, Rhd2000ChipId.Rhd2164)]
        public void ReadDeviceId_IntanChip_ReturnsChipId(ushort code, Rhd2000ChipId expected)
        {
            var data = CreateData(1);
            WriteChip(data, 0, code);
            Assert.Equal(expected, ConfigureRhythmDevice.ReadDeviceId(data, 0));
        }

        // An ID the plugin does not know as an amplifier (e.g. 3, the RHD2232 of the old evaluation boards)
        [Theory]
        [InlineData(0)]
        [InlineData(3)]
        [InlineData(1000)]
        public void ReadDeviceId_UnknownChipId_ReturnsNull(ushort code)
        {
            var data = CreateData(1);
            WriteChip(data, 0, code);
            Assert.Null(ConfigureRhythmDevice.ReadDeviceId(data, 0));
        }

        // AcqBoardONI.cpp:954: every ROM character is checked, so bad SPI data is never taken for a chip
        [Theory]
        [InlineData(24)]
        [InlineData(26)]
        [InlineData(32)]
        [InlineData(36)]
        public void ReadDeviceId_CorruptRom_ReturnsNull(int corruptIndex)
        {
            var data = CreateData(1);
            WriteChip(data, 0, ChipIdRhd2132);
            data[0, 2, corruptIndex] = 0;
            Assert.Null(ConfigureRhythmDevice.ReadDeviceId(data, 0));
        }

        [Fact]
        public void ReadDeviceId_NoChip_ReturnsNull()
        {
            Assert.Null(ConfigureRhythmDevice.ReadDeviceId(CreateData(1), 0));
        }

        // The data of another stream must not be read for this one
        [Fact]
        public void ReadDeviceId_ChipOnOtherStream_ReadsOwnStream()
        {
            var data = CreateData(2);
            WriteChip(data, 1, ChipIdRhd2216);
            Assert.Null(ConfigureRhythmDevice.ReadDeviceId(data, 0));
            Assert.Equal(Rhd2000ChipId.Rhd2216, ConfigureRhythmDevice.ReadDeviceId(data, 1));
        }

        public static IEnumerable<object[]> MatchingConfigurations => new[]
        {
            new object[] { Chips(Rhd2000ChipId.Rhd2132), new ushort?[] { ChipIdRhd2132 } },
            new object[] { Chips(Rhd2000ChipId.Rhd2164), new ushort?[] { ChipIdRhd2164 } },
            new object[] { Chips(null, null, null, null, null, null, null, Rhd2000ChipId.Rhd2216), new ushort?[] { null, null, null, null, null, null, null, ChipIdRhd2216 } },
            new object[]
            {
                Chips(Rhd2000ChipId.Rhd2164, null, Rhd2000ChipId.Rhd2132, Rhd2000ChipId.Rhd2216, null, Rhd2000ChipId.Rhd2164),
                new ushort?[] { ChipIdRhd2164, null, ChipIdRhd2132, ChipIdRhd2216, null, ChipIdRhd2164 }
            },
            new object[]
            {
                Enumerable.Repeat((Rhd2000ChipId?)Rhd2000ChipId.Rhd2164, 8).ToArray(),
                Enumerable.Repeat((ushort?)ChipIdRhd2164, 8).ToArray()
            },
        };

        [Theory]
        [MemberData(nameof(MatchingConfigurations))]
        public void VerifyChipIds_ConnectedChipsMatch_DoesNotThrow(Rhd2000ChipId?[] configured, ushort?[] connected)
        {
            ConfigureRhythmDevice.VerifyChipIds(CreateData(connected), configured);
        }

        static ushort ChipCode(Rhd2000ChipId chip) => chip switch
        {
            Rhd2000ChipId.Rhd2132 => ChipIdRhd2132,
            Rhd2000ChipId.Rhd2216 => ChipIdRhd2216,
            _ => ChipIdRhd2164,
        };

        // The data for the chips set in configured, every one answering correctly except the one on failingLine,
        // whose streams are left empty for each test to write what goes wrong there
        static (ushort[,,] Data, int FailingStream) CreateDataExcept(Rhd2000ChipId?[] configured, int failingLine)
        {
            var data = CreateData(RhythmTestData.TotalStreams(configured));
            for (int misoLine = 0; misoLine < configured.Length; misoLine++)
            {
                var chip = configured[misoLine];
                if (!chip.HasValue || misoLine == failingLine)
                {
                    continue;
                }

                var stream = RhythmTestData.FirstStream(configured, misoLine);
                if (chip == Rhd2000ChipId.Rhd2164)
                {
                    WriteChip(data, stream, ChipIdRhd2164, Register59MisoA);
                    WriteChip(data, stream + 1, ChipIdRhd2164, Register59MisoB);
                }
                else
                {
                    WriteChip(data, stream, ChipCode(chip.Value));
                }
            }

            return (data, RhythmTestData.FirstStream(configured, failingLine));
        }

        // The failing chip on different MISO lines, with the line index and its first stream differing in all but
        // the first case: errors must name the port, never the stream
        public static IEnumerable<object[]> FailingLines(Rhd2000ChipId failingChip)
        {
            var cases = new (Rhd2000ChipId?[] Others, int Line, string Port, string CableDelayPort)[]
            {
                (Chips(), 0, "A1", "A"),                                  // stream 0
                (Chips(Rhd2000ChipId.Rhd2132), 3, "B2", "B"),             // stream 1
                (Chips(null, Rhd2000ChipId.Rhd2164), 4, "C1", "C"),       // stream 2
                (Chips(Rhd2000ChipId.Rhd2164, Rhd2000ChipId.Rhd2132, null, Rhd2000ChipId.Rhd2216,
                    Rhd2000ChipId.Rhd2164, null, Rhd2000ChipId.Rhd2132), 7, "D2", "D"), // stream 7
            };

            foreach (var c in cases)
            {
                var configured = (Rhd2000ChipId?[])c.Others.Clone();
                configured[c.Line] = failingChip;
                yield return new object[] { configured, c.Line, c.Port, c.CableDelayPort };
            }
        }

        // NB: The configured chip has its stream enabled, but nothing answers on it
        [Theory]
        [MemberData(nameof(FailingLines), Rhd2000ChipId.Rhd2132)]
        public void VerifyChipIds_NoChipOnPort_NamesPortAndCableDelay(Rhd2000ChipId?[] configured, int failingLine, string port, string cableDelayPort)
        {
            var (data, _) = CreateDataExcept(configured, failingLine);
            var error = Assert.Throws<InvalidOperationException>(() => ConfigureRhythmDevice.VerifyChipIds(data, configured));
            Assert.Contains($"No chip detected on port {port}, but Port{port}Chip is set to Rhd2132.", error.Message);
            Assert.Contains($"Port{cableDelayPort}CableDelay", error.Message);
        }

        [Theory]
        [MemberData(nameof(FailingLines), Rhd2000ChipId.Rhd2216)]
        public void VerifyChipIds_OtherChipOnPort_NamesPortAndChips(Rhd2000ChipId?[] configured, int failingLine, string port, string cableDelayPort)
        {
            var (data, stream) = CreateDataExcept(configured, failingLine);
            WriteChip(data, stream, ChipIdRhd2132);
            var error = Assert.Throws<InvalidOperationException>(() => ConfigureRhythmDevice.VerifyChipIds(data, configured));
            Assert.Equal($"Detected Rhd2132 on port {port}, but Port{port}Chip is set to Rhd2216.", error.Message);
            Assert.DoesNotContain($"Port{cableDelayPort}CableDelay", error.Message);
        }

        [Theory]
        [MemberData(nameof(FailingLines), Rhd2000ChipId.Rhd2164)]
        public void CheckRhd2164Streams_WrongRegister59_NamesPortAndCableDelay(Rhd2000ChipId?[] configured, int failingLine, string port, string cableDelayPort)
        {
            var (data, stream) = CreateDataExcept(configured, failingLine);
            WriteChip(data, stream, ChipIdRhd2164, Register59MisoA);
            WriteChip(data, stream + 1, ChipIdRhd2164, Register59MisoA);
            var error = Assert.Throws<InvalidOperationException>(() => ConfigureRhythmDevice.VerifyChipIds(data, configured));
            Assert.Equal($"Cannot read both data streams of the RHD2164 on port {port}. Check Port{cableDelayPort}CableDelay.", error.Message);
        }

        [Theory]
        [InlineData(ChipIdRhd2132, Rhd2000ChipId.Rhd2216)]
        [InlineData(ChipIdRhd2216, Rhd2000ChipId.Rhd2132)]
        [InlineData(ChipIdRhd2132, Rhd2000ChipId.Rhd2164)]
        public void VerifyChipIds_OtherChipConnected_Throws(ushort connected, Rhd2000ChipId configured)
        {
            var data = CreateData(configured == Rhd2000ChipId.Rhd2164 ? 2 : 1);
            WriteChip(data, 0, connected);
            Assert.Throws<InvalidOperationException>(() => ConfigureRhythmDevice.VerifyChipIds(data, Chips(configured)));
        }

        // A configured chip after a mismatched RHD2164 is reported for the port that differs, not shifted
        [Fact]
        public void VerifyChipIds_Rhd2164ConfiguredAsRhd2132_ReportsThatPort()
        {
            var data = CreateData(new ushort?[] { ChipIdRhd2164 });
            var error = Assert.Throws<InvalidOperationException>(() => ConfigureRhythmDevice.VerifyChipIds(data, Chips(Rhd2000ChipId.Rhd2132)));
            Assert.Contains("Detected Rhd2164 on port A1", error.Message);
        }

        // AcqBoardONI.cpp:771: an RHD2164 is only accepted when its first stream reads MISO A (register 59 = 53),
        // and its second, MISO B (58)
        [Theory]
        [InlineData(Register59MisoB, Register59MisoB)]
        [InlineData(Register59MisoA, Register59MisoA)]
        [InlineData(Register59MisoB, Register59MisoA)]
        public void CheckRhd2164Streams_WrongRegister59_Throws(ushort first, ushort second)
        {
            var data = CreateData(2);
            WriteChip(data, 0, ChipIdRhd2164, first);
            WriteChip(data, 1, ChipIdRhd2164, second);
            Assert.Throws<InvalidOperationException>(() => ConfigureRhythmDevice.VerifyChipIds(data, Chips(Rhd2000ChipId.Rhd2164)));
        }

        // The frames read at start-up: the payload layout of the plugin's Rhd2000ONIDataBlock::fillFromUsbBuffer
        // (rhythm-api/rhd2000ONIdatablock.cpp:143-200), the AuxCmd3 results of each stream holding the ROM read-back
        static IObservable<(ulong Clock, IntPtr Data)> CreateFrames(ushort?[] connected, int count = Samples)
        {
            var data = CreateData(connected);
            var streams = data.GetLength(0);
            var frames = new List<(ulong, byte[])>();
            for (int t = 0; t < count; t++)
            {
                var builder = new RhythmFrameBuilder(streams) { SampleCount = (uint)t };
                builder.FillWithCodes(t);
                for (int stream = 0; stream < streams; stream++)
                {
                    for (int result = 0; result < RhythmDevice.ResultsPerStream; result++)
                    {
                        var word = result < 3
                            ? RhythmFrameBuilder.AuxWord(streams, stream, result)
                            : RhythmFrameBuilder.AmplifierWord(streams, stream, result - 3);
                        builder[word] = result == 2 && t < Samples ? data[stream, 2, t] : (ushort)0;
                    }
                }

                frames.Add(((ulong)t, builder.ToArray()));
            }

            return RhythmFrameBuilder.ToFrames(frames);
        }

        [Theory]
        [MemberData(nameof(MatchingConfigurations))]
        public void ReadChipIds_ConnectedChipsMatch_Completes(Rhd2000ChipId?[] configured, ushort?[] connected)
        {
            var count = ConfigureRhythmDevice.ReadChipIds(CreateFrames(connected), configured).Count().Wait();
            Assert.Equal(Samples, count);
        }

        [Fact]
        public void ReadChipIds_OtherChipConnected_Fails()
        {
            var frames = CreateFrames(new ushort?[] { ChipIdRhd2132, ChipIdRhd2164 });
            var configured = Chips(Rhd2000ChipId.Rhd2132, Rhd2000ChipId.Rhd2216);
            Assert.Throws<InvalidOperationException>(() => ConfigureRhythmDevice.ReadChipIds(frames, configured).Wait());
        }

        // Only the first frames are read; later frames are left for acquisition
        [Fact]
        public void ReadChipIds_MoreFrames_ReadsOnlyInitFrames()
        {
            var frames = CreateFrames(new ushort?[] { ChipIdRhd2132 }, Samples + 10);
            var count = ConfigureRhythmDevice.ReadChipIds(frames, Chips(Rhd2000ChipId.Rhd2132)).Count().Wait();
            Assert.Equal(Samples, count);
        }
    }
}
