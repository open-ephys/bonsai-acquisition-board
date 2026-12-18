using System;
using System.Collections.Generic;
using System.Diagnostics;
using OpenEphys.Onix1;
using Rhythm.Net;

namespace OpenEphys.AcquisitionBoard
{
    internal class RhythmBoard
    {
        readonly DeviceContext device;

        enum RhythmMode
        {
            SPI_RUN_CONTINUOUS = 1,
            DSP_SETTLE = 2,
            TTL_OUT_MODE = 3,
            LED_ENABLE = 4
        }

        const uint RHYTHM_HUB_MANAGER = 0x01FE;
        const uint HUB_CLOCK_SEL = 0x2000;
        const uint HUB_CLOCK_BUSY = 0x2001;

        // NB: the clock switch takes a few clock cycles; this only bounds a board that never clears the busy flag
        static readonly TimeSpan HubClockTimeout = TimeSpan.FromSeconds(1);

        internal const int MAX_DATA_STREAMS = 16;

        // NB: the DAC data stream that plays the values written to the analog output device
        internal const int HostDacStream = MAX_DATA_STREAMS;
        AmplifierSampleRate sampleRate;
        int numDataStreams; // total number of data streams currently enabled
        bool[] dataStreamEnabled = new bool[MAX_DATA_STREAMS];
        int[] cableDelay = new int[4];

        public RhythmBoard(DeviceContext device)
        {
            this.device = device;
        }

        void WriteRegMask(uint registerAddress, uint value, uint mask)
        {
            uint registerValue = device.ReadRegister(registerAddress);
            registerValue = (registerValue & ~mask) | (value & mask);
            device.WriteRegister(registerAddress, registerValue);
        }

        public void Initialize()
        {
            // NB: The board must be reset manually before this call

            SelectAuxCommandBank(BoardPort.PortA, AuxCmdSlot.AuxCmd1, 0);
            SelectAuxCommandBank(BoardPort.PortB, AuxCmdSlot.AuxCmd1, 0);
            SelectAuxCommandBank(BoardPort.PortC, AuxCmdSlot.AuxCmd1, 0);
            SelectAuxCommandBank(BoardPort.PortD, AuxCmdSlot.AuxCmd1, 0);
            SelectAuxCommandBank(BoardPort.PortA, AuxCmdSlot.AuxCmd2, 0);
            SelectAuxCommandBank(BoardPort.PortB, AuxCmdSlot.AuxCmd2, 0);
            SelectAuxCommandBank(BoardPort.PortC, AuxCmdSlot.AuxCmd2, 0);
            SelectAuxCommandBank(BoardPort.PortD, AuxCmdSlot.AuxCmd2, 0);
            SelectAuxCommandBank(BoardPort.PortA, AuxCmdSlot.AuxCmd3, 0);
            SelectAuxCommandBank(BoardPort.PortB, AuxCmdSlot.AuxCmd3, 0);
            SelectAuxCommandBank(BoardPort.PortC, AuxCmdSlot.AuxCmd3, 0);
            SelectAuxCommandBank(BoardPort.PortD, AuxCmdSlot.AuxCmd3, 0);
            SelectAuxCommandLength(AuxCmdSlot.AuxCmd1, 0, 0);
            SelectAuxCommandLength(AuxCmdSlot.AuxCmd2, 0, 0);
            SelectAuxCommandLength(AuxCmdSlot.AuxCmd3, 0, 0);
            SetContinuousRunMode(true);
            SetMaxTimeStep(uint.MaxValue);

            SetCableDelay(BoardPort.PortA, 2);
            SetCableDelay(BoardPort.PortB, 2);
            SetCableDelay(BoardPort.PortC, 2);
            SetCableDelay(BoardPort.PortD, 2);

            SetDspSettle(false);

            // Map USB data streams 0-7 to amplifier ports in the order A1,A2,B1,B2,C1,C2,D1,D2
            SetDataSource(0, BoardDataSource.PortA1);
            SetDataSource(1, BoardDataSource.PortA2);
            SetDataSource(2, BoardDataSource.PortB1);
            SetDataSource(3, BoardDataSource.PortB2);
            SetDataSource(4, BoardDataSource.PortC1);
            SetDataSource(5, BoardDataSource.PortC2);
            SetDataSource(6, BoardDataSource.PortD1);
            SetDataSource(7, BoardDataSource.PortD2);

            // Streams 8-15 use the DDR (Ddr) versions of the same ports
            SetDataSource(8, BoardDataSource.PortA1Ddr);
            SetDataSource(9, BoardDataSource.PortA2Ddr);
            SetDataSource(10, BoardDataSource.PortB1Ddr);
            SetDataSource(11, BoardDataSource.PortB2Ddr);
            SetDataSource(12, BoardDataSource.PortC1Ddr);
            SetDataSource(13, BoardDataSource.PortC2Ddr);
            SetDataSource(14, BoardDataSource.PortD1Ddr);
            SetDataSource(15, BoardDataSource.PortD2Ddr);

            for (int i = 0; i < MAX_DATA_STREAMS; i++)
            {
                EnableDataStream(i, true);
            }

            EnableDac(0, false);
            EnableDac(1, false);
            EnableDac(2, false);
            EnableDac(3, false);
            EnableDac(4, false);
            EnableDac(5, false);
            EnableDac(6, false);
            EnableDac(7, false);
            SelectDacDataStream(0, 0);
            SelectDacDataStream(1, 0);
            SelectDacDataStream(2, 0);
            SelectDacDataStream(3, 0);
            SelectDacDataStream(4, 0);
            SelectDacDataStream(5, 0);
            SelectDacDataStream(6, 0);
            SelectDacDataStream(7, 0);
            SelectDacDataChannel(0, 0);
            SelectDacDataChannel(1, 0);
            SelectDacDataChannel(2, 0);
            SelectDacDataChannel(3, 0);
            SelectDacDataChannel(4, 0);
            SelectDacDataChannel(5, 0);
            SelectDacDataChannel(6, 0);
            SelectDacDataChannel(7, 0);

            SetDacGain(0);
            SetAudioNoiseSuppress(0);

            SetTtlMode(0);
            SetClockDivider(0);

            SetDacThreshold(0, 32768, true);
            SetDacThreshold(1, 32768, true);
            SetDacThreshold(2, 32768, true);
            SetDacThreshold(3, 32768, true);
            SetDacThreshold(4, 32768, true);
            SetDacThreshold(5, 32768, true);
            SetDacThreshold(6, 32768, true);
            SetDacThreshold(7, 32768, true);

            EnableExternalFastSettle(false);
            SetExternalFastSettleChannel(0);

            EnableExternalDigOut(BoardPort.PortA, false);
            EnableExternalDigOut(BoardPort.PortB, false);
            EnableExternalDigOut(BoardPort.PortC, false);
            EnableExternalDigOut(BoardPort.PortD, false);
            SetExternalDigOutChannel(BoardPort.PortA, 0);
            SetExternalDigOutChannel(BoardPort.PortB, 0);
            SetExternalDigOutChannel(BoardPort.PortC, 0);
            SetExternalDigOutChannel(BoardPort.PortD, 0);
            device.WriteRegister(RhythmDevice.ENABLE, 1);
        }

        /// <summary>
        /// Sets the board LED state.
        /// </summary>
        public void SetBoardLeds(bool enable)
        {
            uint value = enable ? (uint)(1 << (int)RhythmMode.LED_ENABLE) : 0;
            WriteRegMask(RhythmDevice.MODE, value, (1 << (int)RhythmMode.LED_ENABLE));
        }

        /// <summary>
        /// Sets the clock divider for the SYNC_CLKOUT output of the acquisition board.
        /// </summary>
        /// <param name="divider">The clock divider value.</param>
        /// <remarks>
        /// A value of 0 corresponds to a divide-by-1 (no division), a value of 1 corresponds to a divide-by-2, and so on.
        /// </remarks>
        public void SetClockDivider(uint divider)
        {
            device.WriteRegister(RhythmDevice.SYNC_CLKOUT_DIVIDE, divider);
        }

        /// <summary>
        /// Sets the per-channel sampling rate of the RHD2000 chips connected to the Rhythm FPGA.
        /// </summary>
        /// <param name="newSampleRate">The new per-channel sampling rate for RHD2000 chips connected to the Rhythm FPGA.</param>
        /// <exception cref="InvalidOperationException">The board did not finish switching the clock in time.</exception>
        public void SetSampleRate(AmplifierSampleRate newSampleRate)
        {
            uint hubClockSel = GetHubClockSelect(newSampleRate);
            device.Context.WriteRegister(RHYTHM_HUB_MANAGER, HUB_CLOCK_SEL, hubClockSel);
            var timeout = Stopwatch.StartNew();
            while (device.Context.ReadRegister(RHYTHM_HUB_MANAGER, HUB_CLOCK_BUSY) != 0)
            {
                if (timeout.Elapsed > HubClockTimeout)
                {
                    throw new InvalidOperationException($"The acquisition board did not finish switching its sample " +
                        $"clock to {newSampleRate} within {HubClockTimeout.TotalMilliseconds} ms. Power-cycle the " +
                        $"board and try again.");
                }
            }

            sampleRate = newSampleRate;
        }

        /// <summary>
        /// Gets the value of the Rhythm hub manager clock selection register for a per-channel sampling rate.
        /// </summary>
        internal static uint GetHubClockSelect(AmplifierSampleRate sampleRate)
        {
            /*
            * Sample rate in the new board is controlled by a register in the Rhythm hub manager.
            * To control it, 3 main clocks are created through PLLs. Clock can be chosen from one
            * of these and, optionally, be divided by any even number.
            * To access the register, device address is 510 register 8192. Its value is as follows:
            * Bit0: 0 = Clock directly from one of the PLL outputs. 1 = Clock will be divided
            * Bits1-2: "00" or "11" 84 MHz clock for 30KS/s. "01" 70MHz Clock for 25KS/s. "10" 56MHz clock for 20KS/s
            * Bits3-6: if bit 0 is "1" the selected clock will be divided by this 2*(value + 1) (i.e.: 0 is a /2)
            */
            uint divEn;
            uint clockSel;
            uint divider;
            switch (sampleRate)
            {
                case AmplifierSampleRate.SampleRate1000Hz:
                    divEn = 1;
                    clockSel = 2;
                    divider = 9;
                    break;
                case AmplifierSampleRate.SampleRate1250Hz:
                    divEn = 1;
                    clockSel = 1;
                    divider = 9;
                    break;
                case AmplifierSampleRate.SampleRate1500Hz:
                    divEn = 1;
                    clockSel = 0;
                    divider = 9;
                    break;
                case AmplifierSampleRate.SampleRate2000Hz:
                    divEn = 1;
                    clockSel = 2;
                    divider = 4;
                    break;
                case AmplifierSampleRate.SampleRate2500Hz:
                    divEn = 1;
                    clockSel = 1;
                    divider = 4;
                    break;
                case AmplifierSampleRate.SampleRate3000Hz:
                    divEn = 1;
                    clockSel = 0;
                    divider = 4;
                    break;
                case AmplifierSampleRate.SampleRate3333Hz:
                    divEn = 1;
                    clockSel = 2;
                    divider = 2;
                    break;
                case AmplifierSampleRate.SampleRate5000Hz:
                    divEn = 1;
                    clockSel = 2;
                    divider = 1;
                    break;
                case AmplifierSampleRate.SampleRate6250Hz:
                    divEn = 1;
                    clockSel = 1;
                    divider = 1;
                    break;
                case AmplifierSampleRate.SampleRate10000Hz:
                    divEn = 1;
                    clockSel = 2;
                    divider = 0;
                    break;
                case AmplifierSampleRate.SampleRate12500Hz:
                    divEn = 1;
                    clockSel = 1;
                    divider = 0;
                    break;
                case AmplifierSampleRate.SampleRate15000Hz:
                    divEn = 1;
                    clockSel = 0;
                    divider = 0;
                    break;
                case AmplifierSampleRate.SampleRate20000Hz:
                    divEn = 0;
                    clockSel = 2;
                    divider = 0;
                    break;
                case AmplifierSampleRate.SampleRate25000Hz:
                    divEn = 0;
                    clockSel = 1;
                    divider = 0;
                    break;
                case AmplifierSampleRate.SampleRate30000Hz:
                    divEn = 0;
                    clockSel = 0;
                    divider = 0;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(sampleRate), sampleRate, $"Unsupported sample rate: {sampleRate}.");
            }
            return ((divider & 0xF) << 3) + ((clockSel & 0x3) << 1) + (divEn & 0x1);
        }

        /// <summary>
        /// Returns the current per-channel sampling rate (in Hz) as a floating-point number.
        /// </summary>
        /// <returns>The current per-channel sampling rate (in Hz) as a floating-point number.</returns>
        public double GetSampleRate() => GetSampleRate(sampleRate);

        /// <summary>
        /// Returns a per-channel sampling rate (in Hz) as a floating-point number, or -1 if it is not supported.
        /// </summary>
        internal static double GetSampleRate(AmplifierSampleRate sampleRate)
        {
            switch (sampleRate)
            {
                case AmplifierSampleRate.SampleRate1000Hz:
                    return 1000.0;
                case AmplifierSampleRate.SampleRate1250Hz:
                    return 1250.0;
                case AmplifierSampleRate.SampleRate1500Hz:
                    return 1500.0;
                case AmplifierSampleRate.SampleRate2000Hz:
                    return 2000.0;
                case AmplifierSampleRate.SampleRate2500Hz:
                    return 2500.0;
                case AmplifierSampleRate.SampleRate3000Hz:
                    return 3000.0;
                case AmplifierSampleRate.SampleRate3333Hz:
                    return (10000.0 / 3.0);
                case AmplifierSampleRate.SampleRate5000Hz:
                    return 5000.0;
                case AmplifierSampleRate.SampleRate6250Hz:
                    return 6250.0;
                case AmplifierSampleRate.SampleRate10000Hz:
                    return 10000.0;
                case AmplifierSampleRate.SampleRate12500Hz:
                    return 12500.0;
                case AmplifierSampleRate.SampleRate15000Hz:
                    return 15000.0;
                case AmplifierSampleRate.SampleRate20000Hz:
                    return 20000.0;
                case AmplifierSampleRate.SampleRate25000Hz:
                    return 25000.0;
                case AmplifierSampleRate.SampleRate30000Hz:
                    return 30000.0;
                default:
                    return -1.0;
            }
        }

        /// <summary>
        /// Gets the current per-channel sampling rate as an <see cref="AmplifierSampleRate"/> enumeration.
        /// </summary>
        /// <returns>The current per-channel sampling rate as an <see cref="AmplifierSampleRate"/> enumeration.</returns>
        public AmplifierSampleRate GetSampleRateEnum()
        {
            return sampleRate;
        }

        /// <summary>
        /// Uploads a command list (generated by an instance of the <see cref="Rhd2000Registers"/> class) to a particular auxiliary command slot and
        /// RAM bank (0-15) on the FPGA.
        /// </summary>
        /// <param name="commandList">A command list generated by an instance of the <see cref="Rhd2000Registers"/> class.</param>
        /// <param name="auxCommandSlot">The auxiliary command slot on which to upload the command list.</param>
        /// <param name="bank">The RAM bank (0-15) on which to upload the command list.</param>
        public void UploadCommandList(List<int> commandList, AuxCmdSlot auxCommandSlot, uint bank)
        {
            uint address = GetCommandListAddress(auxCommandSlot, bank);
            for (uint i = 0; i < commandList.Count; ++i)
            {
                device.WriteRegister(address + i, (uint)commandList[(int)i]);
            }
        }

        /// <summary>
        /// Gets the register address of the first command of an auxiliary command slot and RAM bank (0-15).
        /// </summary>
        internal static uint GetCommandListAddress(AuxCmdSlot auxCommandSlot, uint bank)
        {
            if (auxCommandSlot != AuxCmdSlot.AuxCmd1 && auxCommandSlot != AuxCmdSlot.AuxCmd2 && auxCommandSlot != AuxCmdSlot.AuxCmd3)
            {
                throw new ArgumentOutOfRangeException(nameof(auxCommandSlot), auxCommandSlot, $"Unsupported auxiliary command slot: {auxCommandSlot}.");
            }

            if (bank < 0 || bank > 15)
            {
                throw new ArgumentOutOfRangeException(nameof(bank), bank, $"{nameof(bank)} must be between 0 and 15.");
            }

            uint base_address = RhythmDevice.COMMAND_MEM_BASE;

            uint bank_select = (bank << 10);

            uint aux_select;
            switch (auxCommandSlot)
            {
                case AuxCmdSlot.AuxCmd1:
                    aux_select = (0 << 14);
                    break;
                case AuxCmdSlot.AuxCmd2:
                    aux_select = (1 << 14);
                    break;
                case AuxCmdSlot.AuxCmd3:
                    aux_select = (2 << 14);
                    break;
                default:
                    aux_select = 0;
                    break;
            }
            return base_address + bank_select + aux_select;
        }

        /// <summary>
        /// Selects an auxiliary command slot (AuxCmd1, AuxCmd2, or AuxCmd3) and bank (0-15) for a particular SPI port.
        /// </summary>
        /// <param name="port">The SPI port on which the auxiliary command slot is selected.</param>
        /// <param name="auxCommandSlot">The auxiliary command slot to be selected.</param>
        /// <param name="bank">The RAM bank (0-15) to be selected.</param>
        public void SelectAuxCommandBank(BoardPort port, AuxCmdSlot auxCommandSlot, int bank)
        {
            var (registerAddress, value, mask) = GetAuxCommandBankField(port, auxCommandSlot, bank);
            WriteRegMask(registerAddress, value, mask);
        }

        /// <summary>
        /// Gets the register, value and mask that select an auxiliary command bank (0-15) of a slot for a SPI port.
        /// </summary>
        internal static (uint Register, uint Value, uint Mask) GetAuxCommandBankField(BoardPort port, AuxCmdSlot auxCommandSlot, int bank)
        {
            int bitShift;

            if (auxCommandSlot != AuxCmdSlot.AuxCmd1 && auxCommandSlot != AuxCmdSlot.AuxCmd2 && auxCommandSlot != AuxCmdSlot.AuxCmd3)
            {
                throw new ArgumentOutOfRangeException(nameof(auxCommandSlot), auxCommandSlot, $"Unsupported auxiliary command slot: {auxCommandSlot}.");
            }

            if (bank < 0 || bank > 15)
            {
                throw new ArgumentOutOfRangeException(nameof(bank), bank, $"{nameof(bank)} must be between 0 and 15.");
            }

            switch (port)
            {
                case BoardPort.PortA:
                    bitShift = 0;
                    break;
                case BoardPort.PortB:
                    bitShift = 4;
                    break;
                case BoardPort.PortC:
                    bitShift = 8;
                    break;
                case BoardPort.PortD:
                    bitShift = 12;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(port), port, $"Unsupported port: {port}.");
            }

            var registerAddress = auxCommandSlot switch
            {
                AuxCmdSlot.AuxCmd1 => RhythmDevice.AUXCMD_BANK_1,
                AuxCmdSlot.AuxCmd2 => RhythmDevice.AUXCMD_BANK_2,
                _ => RhythmDevice.AUXCMD_BANK_3,
            };
            return (registerAddress, (uint)(bank << bitShift), (uint)(0x000f << bitShift));
        }

        /// <summary>
        /// Specifies a command sequence end point (endIndex = 0-1023) and command loop index (loopIndex = 0-1023) for a particular
        /// auxiliary command slot (AuxCmd1, AuxCmd2, or AuxCmd3).
        /// </summary>
        /// <param name="auxCommandSlot">The auxiliary command slot on which to specify the command sequence length.</param>
        /// <param name="loopIndex">The command sequence loop index (0-1023).</param>
        /// <param name="endIndex">The command sequence end point index (0-1023).</param>
        public void SelectAuxCommandLength(AuxCmdSlot auxCommandSlot, int loopIndex, int endIndex)
        {
            var (loopRegister, endRegister) = GetAuxCommandLengthRegisters(auxCommandSlot, loopIndex, endIndex);
            device.WriteRegister(loopRegister, (uint)loopIndex);
            device.WriteRegister(endRegister, (uint)endIndex);
        }

        /// <summary>
        /// Gets the loop index and end index registers of an auxiliary command slot, checking both indices (0-1023).
        /// </summary>
        internal static (uint LoopRegister, uint EndRegister) GetAuxCommandLengthRegisters(AuxCmdSlot auxCommandSlot, int loopIndex, int endIndex)
        {
            if (auxCommandSlot != AuxCmdSlot.AuxCmd1 && auxCommandSlot != AuxCmdSlot.AuxCmd2 && auxCommandSlot != AuxCmdSlot.AuxCmd3)
            {
                throw new ArgumentOutOfRangeException(nameof(auxCommandSlot), auxCommandSlot, $"Unsupported auxiliary command slot: {auxCommandSlot}.");
            }

            if (loopIndex < 0 || loopIndex > 1023)
            {
                throw new ArgumentOutOfRangeException(nameof(loopIndex), loopIndex, $"{nameof(loopIndex)} must be between 0 and 1023.");
            }

            if (endIndex < 0 || endIndex > 1023)
            {
                throw new ArgumentOutOfRangeException(nameof(endIndex), endIndex, $"{nameof(endIndex)} must be between 0 and 1023.");
            }

            return auxCommandSlot switch
            {
                AuxCmdSlot.AuxCmd1 => (RhythmDevice.LOOP_AUXCMD_INDEX_1, RhythmDevice.MAX_AUXCMD_INDEX_1),
                AuxCmdSlot.AuxCmd2 => (RhythmDevice.LOOP_AUXCMD_INDEX_2, RhythmDevice.MAX_AUXCMD_INDEX_2),
                _ => (RhythmDevice.LOOP_AUXCMD_INDEX_3, RhythmDevice.MAX_AUXCMD_INDEX_3),
            };
        }

        /// <summary>
        /// Sets the FPGA to run continuously once started (if continuousMode is set to true) or to run until
        /// maxTimeStep is reached (if continuousMode is set to false).
        /// </summary>
        /// <param name="continuousMode">
        /// Set the FPGA to run continuously once started if set to true or to run until
        /// maxTimeStep is reached if set to false.
        /// </param>
        public void SetContinuousRunMode(bool continuousMode)
        {
            uint value = continuousMode ? (uint)(1 << (int)RhythmMode.SPI_RUN_CONTINUOUS) : 0;
            WriteRegMask(RhythmDevice.MODE, value, (1 << (int)RhythmMode.SPI_RUN_CONTINUOUS));
        }

        /// <summary>
        /// Sets maxTimeStep for cases where continuousMode is set to false.
        /// </summary>
        /// <param name="maxTimeStep">
        /// The maxTimeStep (in number of samples) for which to run the
        /// interface when continuousMode is set to false.
        /// </param>
        public void SetMaxTimeStep(uint maxTimeStep)
        {
            device.WriteRegister(RhythmDevice.MAX_TIMESTEP, maxTimeStep);
        }

        /// <summary>
        /// Returns true if the FPGA is currently running SPI data acquisition.
        /// </summary>
        /// <returns>True if the FPGA is currently running SPI data acquisition, false otherwise.</returns>
        public bool IsRunning()
        {
            uint value = device.ReadRegister(RhythmDevice.SPI_RUNNING);
            return value != 0;
        }

        /// <summary>
        /// Sets the delay for sampling the MISO line on a particular SPI port (PortA - PortD), in integer clock
        /// steps, where each clock step is 1/2800 of a per-channel sampling period.
        /// </summary>
        /// <param name="port">The SPI port for which to set the MISO line sampling delay.</param>
        /// <param name="delay">The delay for sampling the MISO line, in integer clock steps.</param>
        /// <remarks>
        /// Cable delay must be updated after any changes are made to the sampling rate, since cable delay
        /// calculations are based on the clock period.
        /// </remarks>
        public void SetCableDelay(BoardPort port, int delay)
        {
            var (value, mask) = GetCableDelayField(port, delay);
            cableDelay[(int)port] = delay;
            WriteRegMask(RhythmDevice.CABLE_DELAY, value, mask);
        }

        /// <summary>
        /// Gets the value and mask of the cable delay register field of a SPI port, checking the delay (0-15).
        /// </summary>
        internal static (uint Value, uint Mask) GetCableDelayField(BoardPort port, int delay)
        {
            int bitShift;

            if (delay < 0 || delay > 15)
            {
                throw new ArgumentOutOfRangeException(nameof(delay), delay, $"{nameof(delay)} must be between 0 and 15.");
            }

            switch (port)
            {
                case BoardPort.PortA:
                    bitShift = 0;
                    break;
                case BoardPort.PortB:
                    bitShift = 4;
                    break;
                case BoardPort.PortC:
                    bitShift = 8;
                    break;
                case BoardPort.PortD:
                    bitShift = 12;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(port), port, $"Unsupported port: {port}.");
            }

            return ((uint)(delay << bitShift), (uint)(0x000f << bitShift));
        }

        /// <summary>
        /// Turns on or off the DSP settle function in the FPGA. This only executes when CONVERT commands are executed
        /// by the RHD2000.
        /// </summary>
        /// <param name="enabled">Turns on DSP settle if set to true, turns it off otherwise.</param>
        public void SetDspSettle(bool enabled)
        {
            uint value = enabled ? (uint)(1 << (int)RhythmMode.DSP_SETTLE) : 0;
            WriteRegMask(RhythmDevice.MODE, value, 1 << (int)RhythmMode.DSP_SETTLE);
        }

        /// <summary>
        /// Assigns a particular data source (e.g., PortA1, PortA2, PortB1,...) to one of the eight
        /// available USB data streams (0-7).
        /// </summary>
        /// <param name="stream">The USB data stream (0-7) for which to assign the data source.</param>
        /// <param name="dataSource">
        /// The particular data source (e.g., PortA1, PortA2, PortB1,...) to assign
        /// to one of the available USB data streams.
        /// </param>
        public void SetDataSource(int stream, BoardDataSource dataSource)
        {
            var (registerAddress, value, mask) = GetDataSourceField(stream, dataSource);
            WriteRegMask(registerAddress, value, mask);
        }

        /// <summary>
        /// Gets the register, value and mask that assign a data source to a data stream (0-15).
        /// </summary>
        internal static (uint Register, uint Value, uint Mask) GetDataSourceField(int stream, BoardDataSource dataSource)
        {
            if (stream < 0 || stream > (MAX_DATA_STREAMS - 1))
            {
                throw new ArgumentOutOfRangeException(nameof(stream), stream, $"{nameof(stream)} must be between 0 and {MAX_DATA_STREAMS - 1}.");
            }
            uint registerAddress = RhythmDevice.DATA_STREAM_1_8_SEL + (uint)(stream / 8);
            int bitShift = 4 * (stream % 8);
            return (registerAddress, (uint)dataSource << (int)bitShift, (uint)(0x000f << bitShift));
        }

        /// <summary>
        /// Enables or disables one of the eight available USB data streams (0-7).
        /// </summary>
        /// <param name="stream">The USB data stream (0-7) to enable or disable.</param>
        /// <param name="enabled">Enables the USB data stream if set to true or disables it if set to false.</param>
        public void EnableDataStream(int stream, bool enabled)
        {
            var (value, mask) = GetDataStreamEnableField(stream, enabled);

            if (enabled)
            {
                if (!dataStreamEnabled[stream])
                {
                    WriteRegMask(RhythmDevice.DATA_STREAM_EN, value, mask);
                    dataStreamEnabled[stream] = true;
                    ++numDataStreams;
                }
            }
            else
            {
                if (dataStreamEnabled[stream])
                {
                    WriteRegMask(RhythmDevice.DATA_STREAM_EN, value, mask);
                    dataStreamEnabled[stream] = false;
                    numDataStreams--;
                }
            }
        }

        /// <summary>
        /// Gets the value and mask of the data stream enable register field of a data stream (0-15).
        /// </summary>
        internal static (uint Value, uint Mask) GetDataStreamEnableField(int stream, bool enabled)
        {
            if (stream < 0 || stream > (MAX_DATA_STREAMS - 1))
            {
                throw new ArgumentOutOfRangeException(nameof(stream), stream, $"{nameof(stream)} must be between 0 and {MAX_DATA_STREAMS - 1}.");
            }

            return ((uint)((enabled ? 0x0001 : 0x0000) << stream), (uint)(0x0001 << stream));
        }

        /// <summary>
        /// Returns the number of enabled USB data streams.
        /// </summary>
        /// <returns>The number of enabled USB data streams.</returns>
        public int GetNumEnabledDataStreams()
        {
            return numDataStreams;
        }

        /// <summary>
        /// Enables or disables the AD5662 DACs connected to the FPGA.
        /// </summary>
        /// <param name="dacChannel">The AD5662 DAC channel (0-7) to enable or disable.</param>
        /// <param name="enabled">Enables the channel if set to true or disables it if set to false.</param>
        public void EnableDac(int dacChannel, bool enabled)
        {
            var (registerAddress, value, mask) = GetDacEnableField(dacChannel, enabled);
            WriteRegMask(registerAddress, value, mask);
        }

        /// <summary>
        /// Gets the register, value and mask that enable or disable a DAC channel (0-7).
        /// </summary>
        internal static (uint Register, uint Value, uint Mask) GetDacEnableField(int dacChannel, bool enabled)
        {
            if (dacChannel < 0 || dacChannel > 7)
            {
                throw new ArgumentOutOfRangeException(nameof(dacChannel), dacChannel, $"{nameof(dacChannel)} must be between 0 and 7.");
            }
            uint registerAddress = RhythmDevice.DAC_SEL_1 + (uint)dacChannel;
            uint value = enabled ? (uint)0x0400 : 0;
            return (registerAddress, value, (uint)0x0400);
        }

        /// <summary>
        /// Scales the digital signals to all eight AD5662 DACs by a factor of 2^<paramref name="gain"/>.
        /// </summary>
        /// <param name="gain">A number between 0 and 7 indicating the power of two by which to scale digital signals.</param>
        public void SetDacGain(int gain)
        {
            var (value, mask) = GetDacGainField(gain);
            WriteRegMask(RhythmDevice.DAC_CTL, value, mask);
        }

        /// <summary>
        /// Gets the value and mask of the DAC gain field (0-7) of the DAC control register.
        /// </summary>
        internal static (uint Value, uint Mask) GetDacGainField(int gain)
        {
            if (gain < 0 || gain > 7)
            {
                throw new ArgumentOutOfRangeException(nameof(gain), gain, $"{nameof(gain)} must be between 0 and 7.");
            }
            return ((uint)gain << 7, (uint)0x07 << 7);
        }

        /// <summary>
        /// Sets the noise slicing region for DAC channels 1 and 2 (i.e., audio left and right) to +/-16*<paramref name="noiseSuppress"/> LSBs,
        /// where noiseSuppress is between 0 and 127. This improves the audibility of weak neural spikes in noisy waveforms.
        /// </summary>
        /// <param name="noiseSuppress">A number between 0 and 127 specifying the audio noise suppression factor.</param>
        public void SetAudioNoiseSuppress(int noiseSuppress)
        {
            var (value, mask) = GetAudioNoiseSuppressField(noiseSuppress);
            WriteRegMask(RhythmDevice.DAC_CTL, value, mask);
        }

        /// <summary>
        /// Gets the value and mask of the audio noise suppression field (0-127) of the DAC control register.
        /// </summary>
        internal static (uint Value, uint Mask) GetAudioNoiseSuppressField(int noiseSuppress)
        {
            if (noiseSuppress < 0 || noiseSuppress > 127)
            {
                throw new ArgumentOutOfRangeException(nameof(noiseSuppress), noiseSuppress, $"{nameof(noiseSuppress)} must be between 0 and 127.");
            }

            return ((uint)noiseSuppress, (uint)0x7F);
        }

        /// <summary>
        /// Assigns a data stream (0-15) to a DAC channel (0-7). Setting stream to
        /// <see cref="HostDacStream"/> (16) selects the value of that channel written by <see cref="AnalogOutput"/>.
        /// </summary>
        /// <param name="dacChannel">The DAC channel to which the data stream will be assigned.</param>
        /// <param name="stream">The data stream to assign to the DAC channel.</param>
        public void SelectDacDataStream(int dacChannel, int stream)
        {
            var (registerAddress, value, mask) = GetDacDataStreamField(dacChannel, stream);
            WriteRegMask(registerAddress, value, mask);
        }

        /// <summary>
        /// Gets the register, value and mask that assign a data stream to a DAC channel (0-7).
        /// </summary>
        internal static (uint Register, uint Value, uint Mask) GetDacDataStreamField(int dacChannel, int stream)
        {
            if (dacChannel < 0 || dacChannel > 7)
            {
                throw new ArgumentOutOfRangeException(nameof(dacChannel), dacChannel, $"{nameof(dacChannel)} must be between 0 and 7.");
            }

            if (stream < 0 || stream > MAX_DATA_STREAMS + 1)
            {
                throw new ArgumentOutOfRangeException(nameof(stream), stream, $"{nameof(stream)} must be between 0 and {MAX_DATA_STREAMS + 1}.");
            }

            uint registerAddress = RhythmDevice.DAC_SEL_1 + (uint)dacChannel;
            uint value = (uint)stream << 5;
            return (registerAddress, value, 0x1F << 5);
        }

        /// <summary>
        /// Assigns a particular amplifier channel (0-31) to an AD5662 DAC channel (0-7).
        /// </summary>
        /// <param name="dacChannel">The DAC channel to which the amplifier channel will be assigned.</param>
        /// <param name="dataChannel">The amplifier channel to assign to the DAC channel.</param>
        public void SelectDacDataChannel(int dacChannel, int dataChannel)
        {
            var (registerAddress, value, mask) = GetDacDataChannelField(dacChannel, dataChannel);
            WriteRegMask(registerAddress, value, mask);
        }

        /// <summary>
        /// Gets the register, value and mask that assign an amplifier channel (0-31) to a DAC channel (0-7).
        /// </summary>
        internal static (uint Register, uint Value, uint Mask) GetDacDataChannelField(int dacChannel, int dataChannel)
        {
            if (dacChannel < 0 || dacChannel > 7)
            {
                throw new ArgumentOutOfRangeException(nameof(dacChannel), dacChannel, $"{nameof(dacChannel)} must be between 0 and 7.");
            }

            if (dataChannel < 0 || dataChannel > 31)
            {
                throw new ArgumentOutOfRangeException(nameof(dataChannel), dataChannel, $"{nameof(dataChannel)} must be between 0 and 31.");
            }

            uint registerAddress = RhythmDevice.DAC_SEL_1 + (uint)dacChannel;
            uint value = (uint)dataChannel;
            return (registerAddress, value, 0x1F);
        }

        /// <summary>
        /// Enables or disables optional FPGA-implemented digital high-pass filters associated with DAC
        /// outputs of the acquisition board.
        /// </summary>
        /// <param name="enable">
        /// Enables optional high-pass filters associated with DAC outputs if set to true or disables
        /// them if set to false.
        /// </param>
        /// <remarks>
        /// These one-pole filters can be used to record wideband neural data while viewing only spikes
        /// without LFPs on the DAC outputs, for example.  This is useful when using the low-latency
        /// FPGA thresholds to detect spikes and produce digital pulses on the TTL outputs, for example.
        /// </remarks>
        public void EnableDacHighpassFilter(bool enable)
        {
            uint value = enable ? (uint)1 << 16 : 0;
            WriteRegMask(RhythmDevice.HPF, value, 1 << 16);
        }

        /// <summary>
        /// Sets cutoff frequency (in Hz) for optional FPGA-implemented digital high-pass filters
        /// associated with DAC outputs of the acquisition board.
        /// </summary>
        /// <param name="cutoff">
        /// The cutoff frequency (in Hz) for the DAC output high-pass filters.
        /// </param>
        /// <remarks>
        /// These one-pole filters can be used to record wideband neural data while viewing only spikes
        /// without LFPs on the DAC outputs, for example.  This is useful when using the low-latency
        /// FPGA thresholds to detect spikes and produce digital pulses on the TTL outputs, for example.
        /// </remarks>
        public void SetDacHighpassFilter(double cutoff)
        {
            var filterCoefficient = GetDacHighpassFilterCoefficient(cutoff, GetSampleRate());
            WriteRegMask(RhythmDevice.HPF, filterCoefficient, 0xFFFF);
        }

        /// <summary>
        /// Gets the 16-bit coefficient of the DAC high-pass filters for a cutoff frequency and sampling rate (in Hz).
        /// </summary>
        internal static uint GetDacHighpassFilterCoefficient(double cutoff, double sampleRate)
        {
            double b;
            int filterCoefficient;

            // Note that the filter coefficient is a function of the amplifier sample rate, so this
            // function should be called after the sample rate is changed.
            b = 1.0 - Math.Exp(-2.0 * Math.PI * cutoff / sampleRate);

            // In hardware, the filter coefficient is represented as a 16-bit number.
            filterCoefficient = (int)Math.Floor(65536.0 * b + 0.5);

            if (filterCoefficient < 1)
            {
                filterCoefficient = 1;
            }
            else if (filterCoefficient > 65535)
            {
                filterCoefficient = 65535;
            }

            return (uint)filterCoefficient;
        }

        /// <summary>
        /// Sets thresholds for DAC channels; threshold output signals appear on TTL outputs 0-7.
        /// </summary>
        /// <param name="dacChannel"></param>
        /// <param name="threshold">
        /// The RHD2000 chip ADC output value, falling in the range of 0 to 65535, where the
        /// 'zero' level is 32768.
        /// </param>
        /// <param name="trigPolarity">
        /// If trigPolarity is true, voltages equaling or rising above the threshold produce a high TTL
        /// output; otherwise, voltages equaling or falling below the threshold produce a high TTL output.
        /// </param>
        public void SetDacThreshold(int dacChannel, int threshold, bool trigPolarity)
        {
            var (registerAddress, value) = GetDacThresholdRegister(dacChannel, threshold, trigPolarity);
            device.WriteRegister(registerAddress, value);
        }

        /// <summary>
        /// Gets the register and value that set the threshold (0-65535) and polarity of a DAC channel (0-7).
        /// </summary>
        internal static (uint Register, uint Value) GetDacThresholdRegister(int dacChannel, int threshold, bool trigPolarity)
        {
            if (dacChannel < 0 || dacChannel > 7)
            {
                throw new ArgumentOutOfRangeException(nameof(dacChannel), dacChannel, $"{nameof(dacChannel)} must be between 0 and 7.");
            }

            if (threshold < 0 || threshold > 65535)
            {
                throw new ArgumentOutOfRangeException(nameof(threshold), threshold, $"{nameof(threshold)} must be between 0 and 65535.");
            }

            uint registerAddress = RhythmDevice.DAC_THRESH_1 + (uint)dacChannel;
            uint value = (uint)((threshold & 0x0FFFF) + ((trigPolarity ? 1 : 0) << 16));

            return (registerAddress, value);
        }

        /// <summary>
        /// Enables or disables external triggering of amplifier hardware 'fast settle' function (blanking).
        /// </summary>
        /// <param name="enable">
        /// Enables external triggering of 'fast settle' function if set to true or disables it
        /// if set to false.
        /// </param>
        /// <remarks>
        /// If external triggering is enabled, the fast settling of amplifiers on all connected
        /// chips will be controlled in real time via one of the 16 TTL inputs.
        /// </remarks>
        public void EnableExternalFastSettle(bool enable)
        {
            uint value = enable ? (uint)1 << 4 : 0;
            WriteRegMask(RhythmDevice.EXTERNAL_FAST_SETTLE, value, 1 << 4);
        }

        /// <summary>
        /// Selects which of the TTL inputs 0-15 is used to perform a hardware 'fast settle' (blanking)
        /// of the amplifiers if external triggering of fast settling is enabled.
        /// </summary>
        /// <param name="channel">
        /// The TTL input channel used to trigger a 'fast settle' of all connected chips.
        /// </param>
        public void SetExternalFastSettleChannel(int channel)
        {
            var (value, mask) = GetTtlInputChannelField(channel);
            WriteRegMask(RhythmDevice.EXTERNAL_FAST_SETTLE, value, mask);
        }

        /// <summary>
        /// Gets the value and mask of the TTL input (0-15) field shared by the external fast settle and
        /// external digital output registers.
        /// </summary>
        internal static (uint Value, uint Mask) GetTtlInputChannelField(int channel)
        {
            if (channel < 0 || channel > 15)
            {
                throw new ArgumentOutOfRangeException(nameof(channel), channel, $"{nameof(channel)} must be between 0 and 15.");
            }

            return ((uint)channel, 0x0F);
        }

        /// <summary>
        /// Enables or disables external control of RHD2000 auxiliary digital output pin (auxout).
        /// </summary>
        /// <param name="port">
        /// The SPI port for which to enable or disable external control of RHD2000 auxiliary
        /// digital output pin.
        /// </param>
        /// <param name="enable">
        /// Enables external control of RHD2000 auxiliary digital output pin if set to true or
        /// disables it if set to false.
        /// </param>
        /// <remarks>
        /// If external control is enabled, the digital output of all chips connected to a
        /// selected SPI port will be controlled in real time via one of the 16 TTL inputs.
        /// </remarks>
        public void EnableExternalDigOut(BoardPort port, bool enable)
        {
            uint value = enable ? (uint)1 << 4 : 0;
            WriteRegMask(GetExternalDigOutRegister(port), value, 1 << 4);
        }

        /// <summary>
        /// Selects which of the TTL inputs 0-15 is used to control the auxiliary digital output
        /// pin of the chips connected to a particular SPI port, if external control of auxout is enabled.
        /// </summary>
        /// <param name="port">
        /// Specifies the SPI port where the controlled auxiliary digital output pins are connected.
        /// </param>
        /// <param name="channel">
        /// The TTL input channel used to control the auxiliary digital output pin of the chips connected
        /// to the specified SPI port.
        /// </param>
        public void SetExternalDigOutChannel(BoardPort port, int channel)
        {
            var (value, mask) = GetTtlInputChannelField(channel);
            WriteRegMask(GetExternalDigOutRegister(port), value, mask);
        }

        /// <summary>
        /// Gets the external digital output register of a SPI port.
        /// </summary>
        internal static uint GetExternalDigOutRegister(BoardPort port) => RhythmDevice.EXTERNAL_DIGOUT_A + (uint)port;

        /// <summary>
        /// Sets the TTL output mode of the board.
        /// </summary>
        /// <param name="mode">
        /// If set to 0, all 16 TTL outputs are under manual control; if set to 1,
        /// the top 8 TTL outputs are under manual control; while the bottom 8 TTL
        /// outputs are outputs of DAC comparators.
        /// </param>
        public void SetTtlMode(int mode)
        {
            var (value, mask) = GetTtlModeField(mode);
            WriteRegMask(RhythmDevice.MODE, value, mask);
        }

        /// <summary>
        /// Gets the value and mask of the TTL output mode field (0-1) of the mode register.
        /// </summary>
        internal static (uint Value, uint Mask) GetTtlModeField(int mode)
        {
            if (mode < 0 || mode > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(mode), mode, $"{nameof(mode)} must be between 0 and 1.");
            }

            return ((uint)mode << (int)RhythmMode.TTL_OUT_MODE, 1 << (int)RhythmMode.TTL_OUT_MODE);
        }
    }
}
