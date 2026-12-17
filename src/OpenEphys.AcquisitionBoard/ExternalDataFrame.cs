using OpenCV.Net;
using OpenEphys.Onix1;

namespace OpenEphys.AcquisitionBoard
{
    /// <summary>
    /// Buffered data from the analog and digital inputs of the acquisition board.
    /// </summary>
    [ExpectedSampleRate(30000)]
    public class ExternalDataFrame : BufferedDataFrame
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ExternalDataFrame"/> class.
        /// </summary>
        /// <param name="clock">An array of <see cref="DataFrame.Clock"/> values.</param>
        /// <param name="hubClock">An array of hub clock counter values.</param>
        /// <param name="sampleCount">An array of Rhythm device sample counter values.</param>
        /// <param name="analogData">An array of multi-channel analog input data.</param>
        /// <param name="digitalIn">An array of digital input states.</param>
        public ExternalDataFrame(ulong[] clock, ulong[] hubClock, uint[] sampleCount, Mat analogData, TTLState[] digitalIn)
            : base(clock, hubClock)
        {
            AnalogData = analogData;
            DigitalIn = digitalIn;
            SampleCount = sampleCount;
        }

        /// <summary>
        /// Gets the buffered analog input data array.
        /// </summary>
        /// <remarks>
        /// Analog samples are organized in an 8xN matrix, with rows representing the analog inputs of the
        /// acquisition board and N columns representing sample index. Each column is an 8-channel vector of ADC
        /// samples whose acquisition time is indicated by the corresponding elements in
        /// <see cref="DataFrame.Clock"/> and <see cref="DataFrame.HubClock"/>. Each ADC sample is a 16-bit
        /// <see cref="ushort"/>. The analog front end differs between board models, so the following equations
        /// can be used to convert a sample to volts:
        /// <code>
        /// Gen3: Voltage (V) = 0.00015258789 × ADC Sample – 5
        /// Gen2: Voltage (V) = 0.00015258789 × ADC Sample – 5.4096
        /// </code>
        /// </remarks>
        public Mat AnalogData { get; }

        /// <summary>
        /// Gets the buffered array of digital input states.
        /// </summary>
        /// <remarks>
        /// Each element holds the state of the digital input pins of the acquisition board at a given
        /// sample.
        /// </remarks>
        public TTLState[] DigitalIn { get; }

        /// <summary>
        /// Gets the buffered array of Rhythm device sample counter values.
        /// </summary>
        /// <remarks>
        /// This counter can be used to align these data with those from other Rhythm device data sources,
        /// such as <see cref="HeadstageDataFrame"/> or <see cref="HarpRhythmDataFrame"/>.
        /// </remarks>
        public uint[] SampleCount { get; }
    }
}
