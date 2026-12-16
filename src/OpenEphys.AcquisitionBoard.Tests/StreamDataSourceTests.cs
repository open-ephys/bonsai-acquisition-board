using System.Collections.Generic;
using System.Linq;
using OpenEphys.Onix1;
using Rhythm.Net;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // The data source of each enabled data stream, cross-checked against the C++ plugin: AcqBoardONI::enableHeadstage
    // (AcqBoardONI.cpp:1310-1335) adds the streams of each connected headstage in port slot order,
    // HeadstageONI::getDataStream (HeadstageONI.cpp:108-113) gives the second stream of a 64-channel headstage
    // as its slot's source + 8 (the DDR source), and AcqBoardONI::updateBoardStreams (AcqBoardONI.cpp:1363-1378)
    // enables them in that order and disables the rest.
    public class StreamDataSourceTests
    {
        static Rhd2000ChipId?[] Slots(params Rhd2000ChipId?[] chips)
        {
            var slots = new Rhd2000ChipId?[8];
            chips.CopyTo(slots, 0);
            return slots;
        }

        public static IEnumerable<object[]> Configurations => new[]
        {
            new object[] { Slots(), new BoardDataSource[0] },
            new object[] { Slots(Rhd2000ChipId.Rhd2132), new[] { BoardDataSource.PortA1 } },
            new object[] { Slots(null, Rhd2000ChipId.Rhd2216), new[] { BoardDataSource.PortA2 } },
            new object[] { Slots(Rhd2000ChipId.Rhd2164), new[] { BoardDataSource.PortA1, BoardDataSource.PortA1Ddr } },
            new object[]
            {
                Slots(null, null, Rhd2000ChipId.Rhd2132, Rhd2000ChipId.Rhd2164, null, null, null, Rhd2000ChipId.Rhd2216),
                new[] { BoardDataSource.PortB1, BoardDataSource.PortB2, BoardDataSource.PortB2Ddr, BoardDataSource.PortD2 }
            },
        };

        [Theory]
        [MemberData(nameof(Configurations))]
        public void GetStreamDataSources_ConfiguredChips_AllocatesStreamsInSlotOrder(Rhd2000ChipId?[] chips, BoardDataSource[] expected)
        {
            // NB: Compared as numbers: mono boxes the elements of enum arrays of other assemblies as Int32
            Assert.Equal(expected.Select(x => (int)x), ConfigureRhythmDevice.GetStreamDataSources(chips).Select(x => (int)x));
        }

        // Eight RHD2164 chips use all 16 data streams, each slot's own source and its DDR source
        [Fact]
        public void GetStreamDataSources_EightRhd2164_UsesSixteenStreams()
        {
            var chips = Enumerable.Repeat((Rhd2000ChipId?)Rhd2000ChipId.Rhd2164, 8).ToArray();
            var expected = Enumerable.Range(0, 8).SelectMany(slot => new[] { (BoardDataSource)slot, (BoardDataSource)(slot + 8) });
            var sources = ConfigureRhythmDevice.GetStreamDataSources(chips);
            Assert.Equal(expected.Select(x => (int)x), sources.Select(x => (int)x));
            Assert.Equal(RhythmBoard.MAX_DATA_STREAMS, sources.Count);
        }

        // The streams the decoders expect for the same chips: HeadstageData.GetStreamsPerChip
        [Theory]
        [MemberData(nameof(Configurations))]
        public void GetStreamDataSources_CountMatchesDecoders(Rhd2000ChipId?[] chips, BoardDataSource[] expected)
        {
            var decoderStreams = chips.Where(chip => chip.HasValue).Sum(chip => HeadstageData.GetStreamsPerChip(chip.Value));
            Assert.Equal(expected.Length, decoderStreams);
        }
    }
}
