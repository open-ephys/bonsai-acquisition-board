using System.Runtime.InteropServices;
using OpenCV.Net;
using OpenEphys.Onix1;

namespace OpenEphys.AcquisitionBoard
{
    /// <summary>
    /// Buffered data from the amplifier chips connected to the acquisition board headstage ports.
    /// </summary>
    [ExpectedSampleRate(30000)]
    public class HeadstageDataFrame : BufferedDataFrame
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="HeadstageDataFrame"/> class.
        /// </summary>
        /// <param name="clock">An array of <see cref="DataFrame.Clock"/> values.</param>
        /// <param name="hubClock">An array of hub clock counter values.</param>
        /// <param name="sampleCount">An array of Rhythm device sample counter values.</param>
        /// <param name="amplifierData">An array of multi-channel amplifier data.</param>
        /// <param name="auxData">An array of multi-channel auxiliary data.</param>
        public HeadstageDataFrame(ulong[] clock, ulong[] hubClock, uint[] sampleCount, Mat amplifierData, Mat auxData)
            : base(clock, hubClock)
        {
            AmplifierData = amplifierData;
            AuxData = auxData;
            SampleCount = sampleCount;
        }

        /// <summary>
        /// Gets the buffered amplifier data array.
        /// </summary>
        /// <remarks>
        /// Amplifier samples are organized in an MxN matrix, with M rows representing amplifier channels and N
        /// columns representing sample index. Channels of all selected chips are concatenated in port order (A1,
        /// A2, B1, ..., D2), and within each chip they follow the chip's input numbering. Each column is an
        /// M-channel vector of ADC samples whose acquisition time is indicated by the corresponding elements in
        /// <see cref="DataFrame.Clock"/> and <see cref="DataFrame.HubClock"/>. Each ADC sample is a 16-bit, offset
        /// binary value encoded as a <see cref="ushort"/>. The following equation can be used to convert a sample to
        /// microvolts:
        /// <code>
        /// Electrode Voltage (µV) = 0.195 × (ADC Sample – 32768)
        /// </code>
        /// </remarks>
        public Mat AmplifierData { get; }

        /// <summary>
        /// Gets the buffered auxiliary data array.
        /// </summary>
        /// <remarks>
        /// Auxiliary samples are organized in a (3·C)xN matrix, where C is the number of selected chips: each
        /// chip contributes three rows, representing auxiliary inputs 1 to 3, and N columns represent sample
        /// index. Auxiliary inputs are sampled at one quarter of the amplifier sample rate, so N is one quarter
        /// of the columns of <see cref="AmplifierData"/>. Column k holds one complete sampling cycle of the three
        /// inputs, the one completed during amplifier samples 4k to 4k + 3; a cycle that started before this
        /// frame is completed with the inputs read in the previous frame. Each ADC sample is a 16-bit <see cref="ushort"/>. The
        /// following equation can be used to convert a sample to volts:
        /// <code>
        /// Auxiliary Voltage (V) = 0.0000374 × ADC Sample
        /// </code>
        /// Note that auxiliary inputs have a 0.10-2.45V input range. Nonlinearities may occur if voltages
        /// outside of this range are applied to auxiliary inputs.
        /// </remarks>
        public Mat AuxData { get; }

        /// <summary>
        /// Gets the buffered array of Rhythm device sample counter values.
        /// </summary>
        /// <remarks>
        /// This counter can be used to align these data with those from other Rhythm device data sources,
        /// such as <see cref="ExternalDataFrame"/> or <see cref="HarpRhythmDataFrame"/>.
        /// </remarks>
        public uint[] SampleCount { get; }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct RhythmPayload
    {
        public ulong HubClock;
        public ulong Magic;
        public uint SampleCount;

        // NB: Actual data sits beyond this, with variable size
    }
}
