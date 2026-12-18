using System;
using System.Reactive.Linq;
using OpenEphys.Onix1;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // A Gen3 headstage port in MISO + I2C mode uses its second MISO line for I2C, so it holds a single chip (slot 1).
    // A chip declared on its slot 2 is rejected when the workflow starts (the board node's Process), before the
    // board is opened
    public class PortModeTests
    {
        static readonly bool[] NoI2C = { false, false, false, false };
        static readonly Rhd2000ChipId?[] NoSlot2Chips = { null, null, null, null };

        [Fact]
        public void ValidateSlot2Chips_NoConflict_DoesNotThrow()
        {
            ConfigureAcquisitionBoardGen3.ValidateSlot2Chips(NoI2C, NoSlot2Chips);
            ConfigureAcquisitionBoardGen3.ValidateSlot2Chips(new[] { true, true, true, true }, NoSlot2Chips);
            ConfigureAcquisitionBoardGen3.ValidateSlot2Chips(
                NoI2C, new Rhd2000ChipId?[] { Rhd2000ChipId.Rhd2132, Rhd2000ChipId.Rhd2164, Rhd2000ChipId.Rhd2216, Rhd2000ChipId.Rhd2164 });
        }

        [Fact]
        public void ValidateSlot2Chips_Slot2ChipOnI2CPort_Throws()
        {
            var error = Assert.Throws<InvalidOperationException>(() => ConfigureAcquisitionBoardGen3.ValidateSlot2Chips(
                new[] { false, false, true, false }, new Rhd2000ChipId?[] { null, null, Rhd2000ChipId.Rhd2164, null }));
            Assert.Contains("PortC2Chip", error.Message);
            Assert.Contains("PortCI2CEnabled", error.Message);
        }

        // Every conflicting port is named in one message, and a port without a conflict is not
        [Fact]
        public void ValidateSlot2Chips_SeveralConflicts_NamesEveryPort()
        {
            var error = Assert.Throws<InvalidOperationException>(() => ConfigureAcquisitionBoardGen3.ValidateSlot2Chips(
                new[] { true, true, false, true },
                new Rhd2000ChipId?[] { Rhd2000ChipId.Rhd2132, null, Rhd2000ChipId.Rhd2132, Rhd2000ChipId.Rhd2216 }));
            Assert.Contains("PortA2Chip", error.Message);
            Assert.Contains("PortD2Chip", error.Message);
            Assert.DoesNotContain("PortB2Chip", error.Message);
            Assert.DoesNotContain("PortC2Chip", error.Message);
        }

        static ConfigureAcquisitionBoardGen3 CreateGen3() => new() { Name = "Board" };

        // A chip on slot 1 of a port in MISO + I2C mode (as an RHD2164 with a BNO055) is a valid configuration
        [Fact]
        public void Gen3Process_Slot1ChipOnI2CPort_DoesNotThrow()
        {
            var board = CreateGen3();
            board.PortCI2CEnabled = true;
            board.Rhythm.PortC1Chip = Rhd2000ChipId.Rhd2164;
            board.Process(Observable.Never<AcquisitionBoardContextTask>());
        }

        [Fact]
        public void Gen3Process_Slot2ChipOnI2CPort_Throws()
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

        // Gen2 ports have no MISO + I2C mode: both slots can hold a chip
        [Fact]
        public void Gen2Process_Slot2Chips_DoesNotThrow()
        {
            var board = new ConfigureAcquisitionBoardGen2 { Name = "Board" };
            board.Rhythm.PortA2Chip = board.Rhythm.PortB2Chip = board.Rhythm.PortC2Chip = board.Rhythm.PortD2Chip = Rhd2000ChipId.Rhd2132;
            board.Process(Observable.Never<AcquisitionBoardContextTask>());
        }
    }
}
