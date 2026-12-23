using System;
using System.Reactive.Linq;
using OpenEphys.Onix1;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // A Gen3 headstage port in MISO + I2C mode uses its second MISO line for I2C, so it holds a single chip, on MISO
    // line 1. A chip set on its MISO line 2 is rejected when the workflow starts (the board node's Process), before
    // the board is opened
    public class PortModeTests
    {
        static readonly bool[] NoI2C = { false, false, false, false };
        static readonly Rhd2000ChipId?[] NoLine2Chips = { null, null, null, null };

        [Fact]
        public void ValidateMisoLine2Chips_NoConflict_DoesNotThrow()
        {
            ConfigureAcquisitionBoardGen3.ValidateMisoLine2Chips(NoI2C, NoLine2Chips);
            ConfigureAcquisitionBoardGen3.ValidateMisoLine2Chips(new[] { true, true, true, true }, NoLine2Chips);
            ConfigureAcquisitionBoardGen3.ValidateMisoLine2Chips(
                NoI2C, new Rhd2000ChipId?[] { Rhd2000ChipId.Rhd2132, Rhd2000ChipId.Rhd2164, Rhd2000ChipId.Rhd2216, Rhd2000ChipId.Rhd2164 });
        }

        [Fact]
        public void ValidateMisoLine2Chips_Line2ChipOnI2CPort_Throws()
        {
            var error = Assert.Throws<InvalidOperationException>(() => ConfigureAcquisitionBoardGen3.ValidateMisoLine2Chips(
                new[] { false, false, true, false }, new Rhd2000ChipId?[] { null, null, Rhd2000ChipId.Rhd2164, null }));
            Assert.Equal("PortC2Chip must be empty while PortCI2CEnabled is true.", error.Message);
        }

        // Every conflicting port is named in one message, and a port without a conflict is not
        [Fact]
        public void ValidateMisoLine2Chips_SeveralConflicts_NamesEveryPort()
        {
            var error = Assert.Throws<InvalidOperationException>(() => ConfigureAcquisitionBoardGen3.ValidateMisoLine2Chips(
                new[] { true, true, false, true },
                new Rhd2000ChipId?[] { Rhd2000ChipId.Rhd2132, null, Rhd2000ChipId.Rhd2132, Rhd2000ChipId.Rhd2216 }));
            Assert.Equal(
                "PortA2Chip must be empty while PortAI2CEnabled is true. PortD2Chip must be empty while PortDI2CEnabled is true.",
                error.Message);
        }

        static ConfigureAcquisitionBoardGen3 CreateGen3() => new() { Name = "Board" };

        // A chip on MISO line 1 of a port in MISO + I2C mode (as an RHD2164 with a BNO055) is a valid configuration
        [Fact]
        public void Gen3Process_Line1ChipOnI2CPort_DoesNotThrow()
        {
            var board = CreateGen3();
            board.PortCI2CEnabled = true;
            board.Rhythm.PortC1Chip = Rhd2000ChipId.Rhd2164;
            board.Process(Observable.Never<AcquisitionBoardContextTask>());
        }

        [Fact]
        public void Gen3Process_Line2ChipOnI2CPort_Throws()
        {
            var board = CreateGen3();
            board.PortCI2CEnabled = true;
            board.Rhythm.PortC2Chip = Rhd2000ChipId.Rhd2164;
            var error = Assert.Throws<InvalidOperationException>(() => board.Process(Observable.Never<AcquisitionBoardContextTask>()));
            Assert.Contains("PortC2Chip", error.Message);
        }

        // The check reads the Rhythm device currently assigned, as when a workflow is loaded
        [Fact]
        public void Gen3Process_ReplacedRhythmDevice_IsChecked()
        {
            var board = CreateGen3();
            board.PortAI2CEnabled = true;
            board.Rhythm = new ConfigureRhythmDevice { PortA2Chip = Rhd2000ChipId.Rhd2132 };
            var error = Assert.Throws<InvalidOperationException>(() => board.Process(Observable.Never<AcquisitionBoardContextTask>()));
            Assert.Contains("PortA2Chip", error.Message);
        }

        // Gen2 ports have no MISO + I2C mode: both MISO lines can hold a chip
        [Fact]
        public void Gen2Process_Line2Chips_DoesNotThrow()
        {
            var board = new ConfigureAcquisitionBoardGen2 { Name = "Board" };
            board.Rhythm.PortA2Chip = board.Rhythm.PortB2Chip = board.Rhythm.PortC2Chip = board.Rhythm.PortD2Chip = Rhd2000ChipId.Rhd2132;
            board.Process(Observable.Never<AcquisitionBoardContextTask>());
        }
    }
}
