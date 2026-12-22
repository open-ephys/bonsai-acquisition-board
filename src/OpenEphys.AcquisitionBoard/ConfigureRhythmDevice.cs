using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using Bonsai;
using OpenEphys.Onix1;
using Rhythm.Net;

namespace OpenEphys.AcquisitionBoard
{
    /// <summary>
    /// Configures the Rhythm device of the acquisition board.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The Rhythm device controls the Intan RHD2000-series amplifier chips on the headstages connected to the
    /// acquisition board ports, as well as the analog and digital inputs of the board, which are sampled
    /// synchronously with the amplifier data.
    /// </para>
    /// <para>
    /// The amplifier chip on each port, from A1 to D2 (<see cref="PortA1Chip"/> to <see cref="PortD2Chip"/>),
    /// and the cable delay of each port, from A to D (e.g. <see cref="PortACableDelay"/>), are set in the
    /// properties of this operator. When acquisition starts, the chip ID of every chip that is set is checked
    /// against the chip detected on its port, and an ADC calibration is performed on all chips. A mismatch stops
    /// acquisition with an error.
    /// </para>
    /// <para>
    /// This configuration operator can be linked to data IO operators, such as <see cref="HeadstageData"/>
    /// and <see cref="ExternalData"/>, using a shared <c>DeviceName</c>.
    /// </para>
    /// </remarks>
    [Description("Configures the Rhythm device of the acquisition board.")]
    public class ConfigureRhythmDevice : SingleDeviceFactory<AcquisitionBoardContextTask>
    {
        const string PortsCategory = "Port Configuration";
        const uint InitFrameCount = 64;

        // NB: InitFrameCount frames take 64 ms at the slowest sample rate (1 kHz); the rest is margin for the start itself
        static readonly TimeSpan PreAcquisitionTimeout = TimeSpan.FromSeconds(1);

        readonly BehaviorSubject<bool> boardLed = new(true);
        readonly BehaviorSubject<uint> clockDivider = new(1);
        int bufferSize = 32;

        /// <summary>
        /// Initializes a new instance of the <see cref="ConfigureRhythmDevice"/> class.
        /// </summary>
        internal ConfigureRhythmDevice() :
            base(typeof(RhythmDevice))
        {
        }

        /// <summary>
        /// Gets or sets a value indicating whether the on-board LEDs are enabled.
        /// </summary>
        /// <remarks>
        /// If set to true, the on-board LEDs show the board activity. If set to false, they are turned off.
        /// </remarks>
        [Category(AcquisitionCategory)]
        [Description("Specifies whether the on-board LEDs are enabled.")]
        public bool BoardLeds
        {
            get
            {
                return boardLed.Value;
            }
            set
            {
                boardLed.OnNext(value);
            }
        }

        /// <summary>
        /// Gets or sets the clock divider for the sample clock output of the acquisition board.
        /// </summary>
        /// <remarks>
        /// A value of 1 outputs the sample clock without division, and an even value divides it by that value. The
        /// board can only divide by even numbers, so an odd value above 1 is rounded down to the even number below
        /// it (e.g. 5 divides by 4).
        /// </remarks>
        [Category(AcquisitionCategory)]
        [Description("The clock divider for the sample clock output of the acquisition board (odd values above 1 are rounded down).")]
        [Range(1, 65535)]
        public uint ClockDivider
        {
            get => clockDivider.Value;
            set => clockDivider.OnNext(value);
        }

        /// <summary>
        /// Gets or sets the per-channel sampling rate of the headstages.
        /// </summary>
        [Category(ConfigurationCategory)]
        [Description("The per-channel sampling rate of the headstages.")]
        public AcquisitionBoardSampleRate SampleRate { get; set; } = AcquisitionBoardSampleRate.SampleRate30000Hz;

        /// <summary>
        /// Gets or sets a value indicating whether external fast settle is enabled.
        /// </summary>
        /// <remarks>
        /// If set to true, the TTL input selected by <see cref="ExternalFastSettleInput"/> triggers a fast settle
        /// (blanking) of all connected amplifiers. If set to false, the TTL inputs do not trigger fast settle.
        /// </remarks>
        [Category(ConfigurationCategory)]
        [Description("Specifies whether external fast settle is enabled.")]
        public bool ExternalFastSettleEnabled { get; set; } = false;

        /// <summary>
        /// Gets or sets the TTL input that triggers external fast settle.
        /// </summary>
        /// <remarks>
        /// This input is only used when <see cref="ExternalFastSettleEnabled"/> is set to true.
        /// </remarks>
        [Category(ConfigurationCategory)]
        [Description("The TTL input (0-15) that triggers external fast settle.")]
        [Range(0, 15)]
        public uint ExternalFastSettleInput { get; set; } = 0;

        /// <summary>
        /// Gets or sets the lower cutoff frequency of the amplifier on-chip analog filter in Hz.
        /// </summary>
        /// <remarks>
        /// The value must be between 0.1 and 500 Hz, and below <see cref="UpperBandwidth"/>; otherwise the
        /// workflow fails to start. The amplifiers use the closest cutoff frequency that they can achieve.
        /// </remarks>
        [Category(ConfigurationCategory)]
        [Description("The lower cutoff frequency of the amplifier on-chip analog filter (Hz).")]
        [Range(RhythmDevice.MinLowerBandwidth, RhythmDevice.MaxLowerBandwidth)]
        public double LowerBandwidth { get; set; } = 1.0;

        /// <summary>
        /// Gets or sets the upper cutoff frequency of the amplifier on-chip analog filter in Hz.
        /// </summary>
        /// <remarks>
        /// The value must be between 100 and 20000 Hz, and above <see cref="LowerBandwidth"/>; otherwise the
        /// workflow fails to start. The amplifiers use the closest cutoff frequency that they can achieve.
        /// </remarks>
        [Category(ConfigurationCategory)]
        [Description("The upper cutoff frequency of the amplifier on-chip analog filter (Hz).")]
        [Range(RhythmDevice.MinUpperBandwidth, RhythmDevice.MaxUpperBandwidth)]
        public double UpperBandwidth { get; set; } = 7500.0;

        /// <summary>
        /// Gets or sets the cutoff frequency of the DSP offset removal filter in Hz.
        /// </summary>
        /// <remarks>
        /// The available cutoff frequencies depend on the sample rate: fs × ln(2ⁿ / (2ⁿ − 1)) / 2π for n = 1 to
        /// 15, where fs is the sample rate (e.g. 0.146 to 3310 Hz at 30 kHz). The amplifiers use the closest one
        /// to the requested value. When <see cref="DspEnabled"/> is true, a value outside that range makes the
        /// workflow fail to start; when it is false, this value is not used.
        /// </remarks>
        [Category(ConfigurationCategory)]
        [Description("The cutoff frequency of the DSP offset removal filter (Hz).")]
        public double DspCutoffFrequency { get; set; } = 0.5;

        /// <summary>
        /// Gets or sets a value indicating whether the DSP offset removal filter is enabled.
        /// </summary>
        /// <remarks>
        /// If set to true, the amplifiers remove the DC offset with a high-pass filter whose cutoff is set by
        /// <see cref="DspCutoffFrequency"/>. If set to false, no offset removal is applied.
        /// </remarks>
        [Category(ConfigurationCategory)]
        [Description("Specifies whether the DSP offset removal filter is enabled.")]
        public bool DspEnabled { get; set; } = true;

        /// <summary>
        /// Gets or sets the buffer size.
        /// </summary>
        /// <remarks>
        /// This property determines the number of samples that are buffered for each channel before data is
        /// propagated. Auxiliary inputs are sampled at one quarter of the sample rate, so the buffer size is always
        /// a multiple of 4, and at least 4. If a value that is not a multiple of 4 is set, it is rounded up to the
        /// next multiple of 4. A value below 4 makes the data operators linked to this device fail when acquisition
        /// starts.
        /// </remarks>
        [Description("The number of samples that are buffered for each channel before data is propagated.")]
        [Category(ConfigurationCategory)]
        [Range(4, int.MaxValue)]
        public int BufferSize
        {
            get => bufferSize;
            set => bufferSize = 4 * ((value + 3) / 4);
        }

        /// <summary>
        /// Gets or sets the chip identifier connected to port A1.
        /// </summary>
        /// <remarks>Use <see langword="null"/> when no chip is connected to port A1.</remarks>
        [Category(PortsCategory)]
        [Description("The chip connected to port A1.")]
        public Rhd2000ChipId? PortA1Chip { get; set; } = null;

        /// <summary>
        /// Gets or sets the chip identifier connected to port A2.
        /// </summary>
        /// <remarks>
        /// Use <see langword="null"/> when no chip is connected to port A2. It must be <see langword="null"/> when
        /// port A is in MISO + I2C mode (<see cref="ConfigureAcquisitionBoardGen3.PortAI2CEnabled"/>).
        /// </remarks>
        [Category(PortsCategory)]
        [Description("The chip connected to port A2.")]
        public Rhd2000ChipId? PortA2Chip { get; set; } = null;

        /// <summary>
        /// Gets or sets the SPI cable delay for port A.
        /// </summary>
        /// <remarks>
        /// The SPI cable delay for port A in clock cycles.
        /// </remarks>
        [Category(PortsCategory)]
        [Description("The SPI cable delay for port A.")]
        [Range(0, 15)]
        public uint PortACableDelay { get; set; } = 0;

        /// <summary>
        /// Gets or sets the chip identifier connected to port B1.
        /// </summary>
        /// <remarks>Use <see langword="null"/> when no chip is connected to port B1.</remarks>
        [Category(PortsCategory)]
        [Description("The chip connected to port B1.")]
        public Rhd2000ChipId? PortB1Chip { get; set; } = null;

        /// <summary>
        /// Gets or sets the chip identifier connected to port B2.
        /// </summary>
        /// <remarks>
        /// Use <see langword="null"/> when no chip is connected to port B2. It must be <see langword="null"/> when
        /// port B is in MISO + I2C mode (<see cref="ConfigureAcquisitionBoardGen3.PortBI2CEnabled"/>).
        /// </remarks>
        [Category(PortsCategory)]
        [Description("The chip connected to port B2.")]
        public Rhd2000ChipId? PortB2Chip { get; set; } = null;

        /// <summary>
        /// Gets or sets the SPI cable delay for port B.
        /// </summary>
        /// <remarks>
        /// The SPI cable delay for port B in clock cycles.
        /// </remarks>
        [Category(PortsCategory)]
        [Description("The SPI cable delay for port B.")]
        [Range(0, 15)]
        public uint PortBCableDelay { get; set; } = 0;

        /// <summary>
        /// Gets or sets the chip identifier connected to port C1.
        /// </summary>
        /// <remarks>Use <see langword="null"/> when no chip is connected to port C1.</remarks>
        [Category(PortsCategory)]
        [Description("The chip connected to port C1.")]
        public Rhd2000ChipId? PortC1Chip { get; set; } = null;

        /// <summary>
        /// Gets or sets the chip identifier connected to port C2.
        /// </summary>
        /// <remarks>
        /// Use <see langword="null"/> when no chip is connected to port C2. It must be <see langword="null"/> when
        /// port C is in MISO + I2C mode (<see cref="ConfigureAcquisitionBoardGen3.PortCI2CEnabled"/>).
        /// </remarks>
        [Category(PortsCategory)]
        [Description("The chip connected to port C2.")]
        public Rhd2000ChipId? PortC2Chip { get; set; } = null;

        /// <summary>
        /// Gets or sets the SPI cable delay for port C.
        /// </summary>
        /// <remarks>
        /// The SPI cable delay for port C in clock cycles.
        /// </remarks>
        [Category(PortsCategory)]
        [Description("The SPI cable delay for port C.")]
        [Range(0, 15)]
        public uint PortCCableDelay { get; set; } = 0;

        /// <summary>
        /// Gets or sets the chip identifier connected to port D1.
        /// </summary>
        /// <remarks>Use <see langword="null"/> when no chip is connected to port D1.</remarks>
        [Category(PortsCategory)]
        [Description("The chip connected to port D1.")]
        public Rhd2000ChipId? PortD1Chip { get; set; } = null;

        /// <summary>
        /// Gets or sets the chip identifier connected to port D2.
        /// </summary>
        /// <remarks>
        /// Use <see langword="null"/> when no chip is connected to port D2. It must be <see langword="null"/> when
        /// port D is in MISO + I2C mode (<see cref="ConfigureAcquisitionBoardGen3.PortDI2CEnabled"/>).
        /// </remarks>
        [Category(PortsCategory)]
        [Description("The chip connected to port D2.")]
        public Rhd2000ChipId? PortD2Chip { get; set; } = null;

        /// <summary>
        /// Gets or sets the SPI cable delay for port D.
        /// </summary>
        /// <remarks>
        /// The SPI cable delay for port D in clock cycles.
        /// </remarks>
        [Category(PortsCategory)]
        [Description("The SPI cable delay for port D.")]
        [Range(0, 15)]
        public uint PortDCableDelay { get; set; } = 0;

        internal const uint MaxClockDivider = 65535;

        /// <summary>
        /// Gets the value of the clock divider register for a <see cref="ClockDivider"/> value.
        /// </summary>
        /// <remarks>
        /// The board passes the sample clock through when the register is 0, and divides it by twice the register
        /// value otherwise, so only 1 and even ratios can be produced. An odd ratio above 1 is silently rounded down
        /// to the even ratio below it (the integer division does it), as the C++ plugin does.
        /// </remarks>
        internal static uint GetClockDivideFactor(uint clockDivider)
        {
            if (clockDivider == 0 || clockDivider > MaxClockDivider)
            {
                throw new InvalidOperationException(
                    $"Invalid {nameof(ClockDivider)} value {clockDivider}: it must be between 1 and {MaxClockDivider}.");
            }

            // NB: odd ratios above 1 are rounded down (5 / 2 = 2, i.e. divide by 4)
            return clockDivider == 1 ? 0 : clockDivider / 2;
        }

        /// <summary>
        /// Configures the Rhythm device.
        /// </summary>
        /// <remarks>
        /// This will schedule configuration actions to be applied by a <see cref="StartAcquisition"/> instance
        /// prior to data acquisition.
        /// </remarks>
        /// <param name="source">A sequence of <see cref="AcquisitionBoardContextTask"/> instances that holds configuration actions.</param>
        /// <returns>The original sequence modified by adding additional configuration actions required to configure the Rhythm device.</returns>
        public override IObservable<AcquisitionBoardContextTask> Process(IObservable<AcquisitionBoardContextTask> source)
        {
            RhythmBoard board = null;
            var deviceAddress = DeviceAddress;
            var deviceName = DeviceName;
            var samplesPerBuffer = BufferSize;
            var chipIds = new Rhd2000ChipId?[8] { PortA1Chip, PortA2Chip, PortB1Chip, PortB2Chip, PortC1Chip, PortC2Chip, PortD1Chip, PortD2Chip };
            var portDelays = new uint[4] { PortACableDelay, PortBCableDelay, PortCCableDelay, PortDCableDelay };
            var externalFastSettleEnabled = ExternalFastSettleEnabled;
            var externalFastSettleInput = ExternalFastSettleInput;
            // NB: the amplifier filters are set here, so the configure action uses the values of this moment; it only
            // uploads the command lists built from them. Invalid values fail now, before the board is opened
            var sampleRate = (AmplifierSampleRate)SampleRate;
            var chipRegisters = CreateChipRegisters(sampleRate);
            var lowerBandwidth = LowerBandwidth;
            var upperBandwidth = UpperBandwidth;
            var dspCutoffFrequency = DspCutoffFrequency;
            var dspEnabled = DspEnabled;
            ValidateBandwidth(lowerBandwidth, upperBandwidth);
            if (dspEnabled)
            {
                ValidateDspCutoff(RhythmBoard.GetSampleRate(sampleRate), dspCutoffFrequency);
            }

            chipRegisters.SetDspCutoffFreq(dspCutoffFrequency);
            chipRegisters.SetLowerBandwidth(lowerBandwidth);
            chipRegisters.SetUpperBandwidth(upperBandwidth);
            chipRegisters.EnableDsp(dspEnabled);
            return source
                .ConfigureAndLatchDevice((context, observer) =>
                {
                    var device = context.GetDeviceContext(deviceAddress, DeviceType);
                    board = new RhythmBoard(device);
                    board.Initialize();
                    UploadCommonCommands(board);
                    ChangeSampleRate(board, sampleRate, chipRegisters);
                    SetCableDelays(board, portDelays);
                    board.SetExternalFastSettleChannel((int)externalFastSettleInput);
                    board.SetContinuousRunMode(true);
                    EnableConnectedAmplifiers(board, chipIds);
                    RouteDacsToAnalogOutput(board);

                    var deviceInfo = new RhythmDeviceInfo(device, DeviceType, chipIds, samplesPerBuffer);
                    return new CompositeDisposable(
                        DeviceManager.RegisterDevice(deviceName, deviceInfo),
                        boardLed.SubscribeSafe(observer, value => board.SetBoardLeds(value)),
                        clockDivider.SubscribeSafe(observer, value => board.SetClockDivider(GetClockDivideFactor(value))));
                }).ConfigurePreAcquisition(deviceAddress, DeviceType, PreAcquisitionTimeout,
                frames => ReadChipIds(frames.Select(frame => (frame.Clock, frame.Data)), chipIds),
                context =>
                {
                    board.SelectAuxCommandBank(BoardPort.PortA, AuxCmdSlot.AuxCmd3, 0);
                    board.SelectAuxCommandBank(BoardPort.PortB, AuxCmdSlot.AuxCmd3, 0);
                    board.SelectAuxCommandBank(BoardPort.PortC, AuxCmdSlot.AuxCmd3, 0);
                    board.SelectAuxCommandBank(BoardPort.PortD, AuxCmdSlot.AuxCmd3, 0);

                    return Disposable.Create(() =>
                    {
                        UpdateRegisterConfiguration(board, false);
                        board.EnableExternalFastSettle(externalFastSettleEnabled);
                    });
                });
        }

        // NB: Each frame's data pointer is only valid during the OnNext that delivers it
        internal static unsafe IObservable<(ulong Clock, IntPtr Data)> ReadChipIds(IObservable<(ulong Clock, IntPtr Data)> frames, Rhd2000ChipId?[] chipIds)
        {
            // NB: only the enabled streams are present in each frame (an RHD2164 uses two)
            var numStreams = chipIds
                .Where(c => c.HasValue)
                .Sum(c => c.Value == Rhd2000ChipId.Rhd2164 ? 2 : 1);
            var data = new ushort[numStreams, RhythmDevice.ResultsPerStream, InitFrameCount];
            var frameIndex = 0;
            return frames
                .Take((int)InitFrameCount)
                .Do(frame =>
                {
                    var frameData = (ushort*)frame.Data.ToPointer();
                    for (int result = 0; result < RhythmDevice.ResultsPerStream; result++)
                    {
                        for (int stream = 0; stream < numStreams; stream++)
                        {
                            data[stream, result, frameIndex] = frameData[sizeof(RhythmPayload) / sizeof(ushort) + result * numStreams + stream];
                        }
                    }
                    frameIndex++;
                },
                // NB: an exception here terminates this sequence with an error, which fails acquisition start and is
                // reported to this operator's observer by the pre-acquisition stage
                () => VerifyChipIds(data, chipIds));
        }

        // Sets up an RHD2000 register object for a sample rate, which optimizes the MUX-related register settings
        internal static Rhd2000Registers CreateChipRegisters(AmplifierSampleRate sampleRate)
        {
            var sampleRateHz = RhythmBoard.GetSampleRate(sampleRate);
            if (sampleRateHz < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(SampleRate), sampleRate,
                    $"The {nameof(SampleRate)} {sampleRate} is not supported by the acquisition board.");
            }

            return new Rhd2000Registers(sampleRateHz);
        }

        internal static void ValidateBandwidth(double lowerBandwidth, double upperBandwidth)
        {
            // NB: written as "not within" so that NaN is rejected too
            if (!(lowerBandwidth >= RhythmDevice.MinLowerBandwidth && lowerBandwidth <= RhythmDevice.MaxLowerBandwidth))
            {
                throw new ArgumentOutOfRangeException(nameof(LowerBandwidth), lowerBandwidth,
                    $"The {nameof(LowerBandwidth)} must be between {RhythmDevice.MinLowerBandwidth} and {RhythmDevice.MaxLowerBandwidth} Hz.");
            }

            if (!(upperBandwidth >= RhythmDevice.MinUpperBandwidth && upperBandwidth <= RhythmDevice.MaxUpperBandwidth))
            {
                throw new ArgumentOutOfRangeException(nameof(UpperBandwidth), upperBandwidth,
                    $"The {nameof(UpperBandwidth)} must be between {RhythmDevice.MinUpperBandwidth} and {RhythmDevice.MaxUpperBandwidth} Hz.");
            }

            if (lowerBandwidth >= upperBandwidth)
            {
                throw new InvalidOperationException(
                    $"The {nameof(LowerBandwidth)} ({lowerBandwidth} Hz) must be below the {nameof(UpperBandwidth)} ({upperBandwidth} Hz).");
            }
        }

        // NB: the DSP filter has 15 cutoff frequencies, fs * ln(2^n / (2^n - 1)) / (2 * pi) for n = 1 to 15 (RHD2000
        // datasheet), from which the amplifiers use the closest to the requested one
        internal static void ValidateDspCutoff(double sampleRate, double dspCutoffFrequency)
        {
            var maxCutoff = GetDspCutoff(sampleRate, 1);
            var minCutoff = GetDspCutoff(sampleRate, 15);
            // NB: written as "not within" so that NaN is rejected too
            if (!(dspCutoffFrequency >= minCutoff && dspCutoffFrequency <= maxCutoff))
            {
                throw new ArgumentOutOfRangeException(nameof(DspCutoffFrequency), dspCutoffFrequency,
                    $"The {nameof(DspCutoffFrequency)} must be between {minCutoff:G4} and {maxCutoff:G4} Hz at a sample rate of {sampleRate} Hz.");
            }

            static double GetDspCutoff(double sampleRate, int n) => sampleRate * Math.Log(Math.Pow(2, n) / (Math.Pow(2, n) - 1)) / (2 * Math.PI);
        }

        static void ChangeSampleRate(RhythmBoard board, AmplifierSampleRate sampleRate, Rhd2000Registers chipRegisters)
        {
            board.SetSampleRate(sampleRate);

            var commandList = new List<int>();

            // For the AuxCmd3 slot, three command sequences are created, one per RAM bank. All of them
            // configure and read back the RHD2000 chip registers, using the amplifier bandwidth parameters
            // set in Process. The sequence in bank 0 also runs ADC calibration, and the one in bank 2 also
            // enables amplifier fast settle.

            // Upload version with ADC calibration to AuxCmd3 RAM Bank 0.
            var sequenceLength = chipRegisters.CreateCommandListRegisterConfig(commandList, true);
            board.UploadCommandList(commandList, AuxCmdSlot.AuxCmd3, 0);
            board.SelectAuxCommandLength(AuxCmdSlot.AuxCmd3, 0, sequenceLength - 1);

            // Upload version with no ADC calibration to AuxCmd3 RAM Bank 1.
            sequenceLength = chipRegisters.CreateCommandListRegisterConfig(commandList, false);
            board.UploadCommandList(commandList, AuxCmdSlot.AuxCmd3, 1);
            board.SelectAuxCommandLength(AuxCmdSlot.AuxCmd3, 0, sequenceLength - 1);

            // Upload version with fast settle enabled to AuxCmd3 RAM Bank 2.
            chipRegisters.SetFastSettle(true);
            sequenceLength = chipRegisters.CreateCommandListRegisterConfig(commandList, false);
            board.UploadCommandList(commandList, AuxCmdSlot.AuxCmd3, 2);
            board.SelectAuxCommandLength(AuxCmdSlot.AuxCmd3, 0, sequenceLength - 1);
            chipRegisters.SetFastSettle(false);

            UpdateRegisterConfiguration(board, false);
        }

        /// <summary>
        /// Uploads command lists not related to sample rate, so they only need to be set once.
        /// </summary>
        static void UploadCommonCommands(RhythmBoard board)
        {
            // Set up an RHD2000 register object using this sample rate to
            // optimize MUX-related register settings.
            var sampleRate = board.GetSampleRate();
            Rhd2000Registers chipRegisters = new Rhd2000Registers(sampleRate);
            var commandList = new List<int>();

            // Create a command list for the AuxCmd1 slot. This command sequence is a placeholder: it drives
            // the impedance test DAC with a 250 Hz, zero-amplitude sine wave (i.e., a flatline).
            var sequenceLength = chipRegisters.CreateCommandListZcheckDac(commandList, 250, 0);
            board.UploadCommandList(commandList, AuxCmdSlot.AuxCmd1, 0);
            board.SelectAuxCommandLength(AuxCmdSlot.AuxCmd1, 0, sequenceLength - 1);
            board.SelectAuxCommandBank(BoardPort.PortA, AuxCmdSlot.AuxCmd1, 0);
            board.SelectAuxCommandBank(BoardPort.PortB, AuxCmdSlot.AuxCmd1, 0);
            board.SelectAuxCommandBank(BoardPort.PortC, AuxCmdSlot.AuxCmd1, 0);
            board.SelectAuxCommandBank(BoardPort.PortD, AuxCmdSlot.AuxCmd1, 0);

            // Create a command list for the AuxCmd2 slot. This command sequence samples the temperature
            // sensor and the auxiliary ADC inputs.
            sequenceLength = chipRegisters.CreateCommandListTempSensor(commandList);
            board.UploadCommandList(commandList, AuxCmdSlot.AuxCmd2, 0);
            board.SelectAuxCommandLength(AuxCmdSlot.AuxCmd2, 0, sequenceLength - 1);
            board.SelectAuxCommandBank(BoardPort.PortA, AuxCmdSlot.AuxCmd2, 0);
            board.SelectAuxCommandBank(BoardPort.PortB, AuxCmdSlot.AuxCmd2, 0);
            board.SelectAuxCommandBank(BoardPort.PortC, AuxCmdSlot.AuxCmd2, 0);
            board.SelectAuxCommandBank(BoardPort.PortD, AuxCmdSlot.AuxCmd2, 0);
        }

        static void UpdateRegisterConfiguration(RhythmBoard board, bool fastSettle)
        {
            board.SelectAuxCommandBank(BoardPort.PortA, AuxCmdSlot.AuxCmd3, fastSettle ? 2 : 1);
            board.SelectAuxCommandBank(BoardPort.PortB, AuxCmdSlot.AuxCmd3, fastSettle ? 2 : 1);
            board.SelectAuxCommandBank(BoardPort.PortC, AuxCmdSlot.AuxCmd3, fastSettle ? 2 : 1);
            board.SelectAuxCommandBank(BoardPort.PortD, AuxCmdSlot.AuxCmd3, fastSettle ? 2 : 1);
        }

        static void EnableConnectedAmplifiers(RhythmBoard board, Rhd2000ChipId?[] chipIds)
        {
            var dataSources = GetStreamDataSources(chipIds);
            for (int stream = 0; stream < dataSources.Count; stream++)
            {
                board.EnableDataStream(stream, true);
                board.SetDataSource(stream, dataSources[stream]);
            }

            // Disable data streams where no chips are present.
            for (int stream = dataSources.Count; stream < RhythmBoard.MAX_DATA_STREAMS; stream++)
            {
                board.EnableDataStream(stream, false);
            }
        }

        /// <summary>
        /// Gets the data source of each enabled data stream, in stream order, for the configured chips.
        /// </summary>
        internal static List<BoardDataSource> GetStreamDataSources(Rhd2000ChipId?[] chipIds)
        {
            var dataSources = new List<BoardDataSource>();
            for (int misoLine = 0; misoLine < chipIds.Length; ++misoLine)
            {
                var chipId = chipIds[misoLine];
                if (chipId.HasValue)
                {
                    dataSources.Add((BoardDataSource)misoLine);
                    if (chipId.Value == Rhd2000ChipId.Rhd2164)
                    {
                        dataSources.Add((BoardDataSource)(misoLine + BoardDataSource.PortA1Ddr));
                    }
                }
            }

            return dataSources;
        }

        static void RouteDacsToAnalogOutput(RhythmBoard board)
        {
            // NB: every DAC plays the values written by AnalogOutput. A disabled DAC outputs 0 V whatever it selects
            for (int dac = 0; dac < AnalogOut.ChannelCount; dac++)
            {
                board.SelectDacDataStream(dac, RhythmBoard.HostDacStream);
                board.SelectDacDataChannel(dac, 0);
                board.EnableDac(dac, true);
            }

            // NB: so that the values reach the outputs unfiltered (the DAC gain and noise suppression are already
            // zero after RhythmBoard.Initialize)
            board.EnableDacHighpassFilter(false);
        }

        static void SetCableDelays(RhythmBoard board, uint[] portDelays)
        {
            board.SetCableDelay(BoardPort.PortA, (int)portDelays[0]);
            board.SetCableDelay(BoardPort.PortB, (int)portDelays[1]);
            board.SetCableDelay(BoardPort.PortC, (int)portDelays[2]);
            board.SetCableDelay(BoardPort.PortD, (int)portDelays[3]);
        }

        internal static Rhd2000ChipId? ReadDeviceId(ushort[,,] data, int stream)
        {
            // First, check ROM registers 32-36 to verify that they hold 'INTAN', and
            // the initial chip name ROM registers 24-26 that hold 'RHD'.
            // This is just used to verify that we are getting good data over the SPI
            // communication channel.

            var intanChipPresent = (
                (char)data[stream, 2, 32] == 'I' &&
                (char)data[stream, 2, 33] == 'N' &&
                (char)data[stream, 2, 34] == 'T' &&
                (char)data[stream, 2, 35] == 'A' &&
                (char)data[stream, 2, 36] == 'N' &&
                (char)data[stream, 2, 24] == 'R' &&
                (char)data[stream, 2, 25] == 'H' &&
                (char)data[stream, 2, 26] == 'D');

            // If the SPI communication is bad, return null. Otherwise, return the Intan
            // chip ID number stored in ROM register 63.
            if (!intanChipPresent)
            {
                return null;
            }

            return data[stream, 2, 19] switch // chip ID (Register 63)
            {
                1 => Rhd2000ChipId.Rhd2132,
                2 => Rhd2000ChipId.Rhd2216,
                4 => Rhd2000ChipId.Rhd2164,
                _ => null
            };
        }

        internal static void CheckRhd2164Streams(ushort[,,] data, int stream, int misoLine)
        {
            // NB: an RHD2164 sends two DDR data streams (Intan's MISO A and MISO B) over a single MISO line, in two
            // consecutive data streams. Both return the same values for every identification register, so a cable
            // delay that captures only one phase of the line passes the chip ID check. Register 59 is the only one
            // that differs between them, so it confirms that the delay captures both phases
            var register59StreamA = data[stream, 2, 23];
            var register59StreamB = data[stream + 1, 2, 23];
            if (register59StreamA != RhythmDevice.REGISTER_59_MISO_A || register59StreamB != RhythmDevice.REGISTER_59_MISO_B)
            {
                throw new InvalidOperationException(
                    $"Cannot read both data streams of the RHD2164 on port {RhythmHelper.GetMisoLineName(misoLine)}. " +
                    $"Check Port{RhythmHelper.GetPortName(misoLine / 2)}CableDelay.");
            }
        }

        internal static void VerifyChipIds(ushort[,,] data, Rhd2000ChipId?[] expected)
        {
            // NB: only connected chips have an enabled stream, in the same order as expected.
            // An RHD2164 uses two consecutive streams.
            int stream = 0;
            for (int misoLine = 0; misoLine < expected.Length; misoLine++)
            {
                var expectedId = expected[misoLine];
                if (!expectedId.HasValue)
                {
                    continue;
                }

                var id = ReadDeviceId(data, stream);
                if (id != expectedId)
                {
                    var port = RhythmHelper.GetMisoLineName(misoLine);
                    throw new InvalidOperationException(id.HasValue
                        ? $"Detected {id.Value} on port {port}, but Port{port}Chip is set to {expectedId.Value}."
                        : $"No chip detected on port {port}, but Port{port}Chip is set to {expectedId.Value}. " +
                          $"Check the headstage connection and Port{RhythmHelper.GetPortName(misoLine / 2)}CableDelay.");
                }

                // NB: only after the chip matches the configuration, which guarantees that both of its streams
                // were read: a mismatched RHD2164 has a single stream allocated
                if (id == Rhd2000ChipId.Rhd2164)
                {
                    CheckRhd2164Streams(data, stream, misoLine);
                }
                stream += expectedId.Value == Rhd2000ChipId.Rhd2164 ? 2 : 1;
            }
        }
    }

    static class RhythmDevice
    {
        public const int ID = 65537;
        public const uint MinimumVersion = 1;

        // managed registers
        public const uint ENABLE = 0;
        public const uint MODE = 1;
        public const uint MAX_TIMESTEP = 2;
        public const uint CABLE_DELAY = 3;
        public const uint AUXCMD_BANK_1 = 4;
        public const uint AUXCMD_BANK_2 = 5;
        public const uint AUXCMD_BANK_3 = 6;
        public const uint MAX_AUXCMD_INDEX_1 = 7;
        public const uint MAX_AUXCMD_INDEX_2 = 8;
        public const uint MAX_AUXCMD_INDEX_3 = 9;
        public const uint LOOP_AUXCMD_INDEX_1 = 10;
        public const uint LOOP_AUXCMD_INDEX_2 = 11;
        public const uint LOOP_AUXCMD_INDEX_3 = 12;
        public const uint DATA_STREAM_1_8_SEL = 13;
        public const uint DATA_STREAM_9_16_SEL = 14;
        public const uint DATA_STREAM_EN = 15;
        public const uint EXTERNAL_FAST_SETTLE = 16;
        public const uint EXTERNAL_DIGOUT_A = 17;
        public const uint EXTERNAL_DIGOUT_B = 18;
        public const uint EXTERNAL_DIGOUT_C = 19;
        public const uint EXTERNAL_DIGOUT_D = 20;
        public const uint SYNC_CLKOUT_DIVIDE = 21;
        public const uint DAC_CTL = 22;
        public const uint DAC_SEL_1 = 23;
        public const uint DAC_SEL_2 = 24;
        public const uint DAC_SEL_3 = 25;
        public const uint DAC_SEL_4 = 26;
        public const uint DAC_SEL_5 = 27;
        public const uint DAC_SEL_6 = 28;
        public const uint DAC_SEL_7 = 29;
        public const uint DAC_SEL_8 = 30;
        public const uint DAC_THRESH_1 = 31;
        public const uint DAC_THRESH_2 = 32;
        public const uint DAC_THRESH_3 = 33;
        public const uint DAC_THRESH_4 = 34;
        public const uint DAC_THRESH_5 = 35;
        public const uint DAC_THRESH_6 = 36;
        public const uint DAC_THRESH_7 = 37;
        public const uint DAC_THRESH_8 = 38;
        public const uint HPF = 39;
        public const uint SPI_RUNNING = 40;

        public const uint COMMAND_MEM_BASE = 0x4000;

        // constants
        public const ulong MAGIC_NUMBER = 0xc691199927021942;
        public const int REGISTER_59_MISO_A = 53;
        public const int REGISTER_59_MISO_B = 58;
        public const int AdcChannels = 8;

        // frame layout
        public const int AuxResultsPerStream = 3; // MISO results 1-3: AuxCmd1-3 from the previous sample period
        public const int AmplifierChannelsPerStream = 32; // MISO results 4-35
        public const int ResultsPerStream = AuxResultsPerStream + AmplifierChannelsPerStream;
        public const int WordsPerStream = ResultsPerStream + 1; // each enabled stream adds one filler word
        public const int AuxInputsPerChip = 3; // AuxIn1-3, sampled through AuxCmd2
        public const int AuxCommandCycle = 4; // AuxCmd2 sequence: AuxIn1-3, then one phase that is not used

        // amplifier bandwidth ranges (RHD2000 datasheet)
        public const double MinLowerBandwidth = 0.1;
        public const double MaxLowerBandwidth = 500;
        public const double MinUpperBandwidth = 100;
        public const double MaxUpperBandwidth = 20000;

        internal class NameConverter : DeviceNameConverter
        {
            public NameConverter()
                : base(typeof(RhythmDevice))
            {
            }
        }
    }

    class RhythmDeviceInfo : DeviceInfo
    {
        public RhythmDeviceInfo(DeviceContext device, Type deviceType, Rhd2000ChipId?[] chipIds, int bufferSize)
            : base(device, deviceType)
        {
            ChipIds = chipIds;
            BufferSize = bufferSize;
        }

        public Rhd2000ChipId?[] ChipIds { get; }

        public int BufferSize { get; }
    }

    /// <summary>
    /// Specifies the per-channel sampling rates of the headstages that the acquisition board supports.
    /// </summary>
    public enum AcquisitionBoardSampleRate
    {
        // NB: the names and values are those of Rhythm.Net's AmplifierSampleRate, without the rates that no clock of
        // this board produces (4000 and 8000 Hz), so a cast converts between the two types

        /// <summary>
        /// Specifies a sampling rate of 1000 Hz.
        /// </summary>
        SampleRate1000Hz = (int)AmplifierSampleRate.SampleRate1000Hz,

        /// <summary>
        /// Specifies a sampling rate of 1250 Hz.
        /// </summary>
        SampleRate1250Hz = (int)AmplifierSampleRate.SampleRate1250Hz,

        /// <summary>
        /// Specifies a sampling rate of 1500 Hz.
        /// </summary>
        SampleRate1500Hz = (int)AmplifierSampleRate.SampleRate1500Hz,

        /// <summary>
        /// Specifies a sampling rate of 2000 Hz.
        /// </summary>
        SampleRate2000Hz = (int)AmplifierSampleRate.SampleRate2000Hz,

        /// <summary>
        /// Specifies a sampling rate of 2500 Hz.
        /// </summary>
        SampleRate2500Hz = (int)AmplifierSampleRate.SampleRate2500Hz,

        /// <summary>
        /// Specifies a sampling rate of 3000 Hz.
        /// </summary>
        SampleRate3000Hz = (int)AmplifierSampleRate.SampleRate3000Hz,

        /// <summary>
        /// Specifies a sampling rate of 3333.33 Hz.
        /// </summary>
        SampleRate3333Hz = (int)AmplifierSampleRate.SampleRate3333Hz,

        /// <summary>
        /// Specifies a sampling rate of 5000 Hz.
        /// </summary>
        SampleRate5000Hz = (int)AmplifierSampleRate.SampleRate5000Hz,

        /// <summary>
        /// Specifies a sampling rate of 6250 Hz.
        /// </summary>
        SampleRate6250Hz = (int)AmplifierSampleRate.SampleRate6250Hz,

        /// <summary>
        /// Specifies a sampling rate of 10000 Hz.
        /// </summary>
        SampleRate10000Hz = (int)AmplifierSampleRate.SampleRate10000Hz,

        /// <summary>
        /// Specifies a sampling rate of 12500 Hz.
        /// </summary>
        SampleRate12500Hz = (int)AmplifierSampleRate.SampleRate12500Hz,

        /// <summary>
        /// Specifies a sampling rate of 15000 Hz.
        /// </summary>
        SampleRate15000Hz = (int)AmplifierSampleRate.SampleRate15000Hz,

        /// <summary>
        /// Specifies a sampling rate of 20000 Hz.
        /// </summary>
        SampleRate20000Hz = (int)AmplifierSampleRate.SampleRate20000Hz,

        /// <summary>
        /// Specifies a sampling rate of 25000 Hz.
        /// </summary>
        SampleRate25000Hz = (int)AmplifierSampleRate.SampleRate25000Hz,

        /// <summary>
        /// Specifies a sampling rate of 30000 Hz.
        /// </summary>
        SampleRate30000Hz = (int)AmplifierSampleRate.SampleRate30000Hz,
    }
}
