using System;
using System.ComponentModel;
using System.Reactive.Linq;
using Bonsai;
using OpenCV.Net;
using OpenEphys.Onix1;

namespace OpenEphys.AcquisitionBoard
{
    /// <summary>
    /// Sends analog output data to the acquisition board's DAC outputs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This data IO operator must be linked to an appropriate configuration, such as a <see
    /// cref="ConfigureAnalogOutput"/>, using a shared <c>DeviceName</c>.
    /// </para>
    /// <para>
    /// The analog outputs are driven during acquisition. Until this operator sends values, the output voltages
    /// are undefined.
    /// </para>
    /// </remarks>
    [Description("Sends analog output data to the acquisition board's DAC outputs.")]
    public class AnalogOutput : Sink<Mat>
    {
        /// <inheritdoc cref = "SingleDeviceFactory{TContext}.DeviceName"/>
        [TypeConverter(typeof(AnalogOut.NameConverter))]
        [Description(DeviceFactoryStrings.DeviceNameDescription)]
        [Category(DeviceFactoryStrings.ConfigurationCategory)]
        public string DeviceName { get; set; }

        /// <summary>
        /// Gets or sets the data type used to represent analog samples.
        /// </summary>
        /// <remarks>
        /// If <see cref="AnalogIODataType.S16"/> is selected, each DAC value is represented by a
        /// signed, twos-complement encoded 16-bit integer. In this case, the output voltage always
        /// corresponds to the DAC's fixed &#177;5 V range. When <see cref="AnalogIODataType.Volts"/>
        /// is selected, 32-bit floating point voltages between -5 and 5 volts are sent directly to
        /// the DACs.
        /// </remarks>
        [Description("The data type used to represent analog samples.")]
        [Category(DeviceFactoryStrings.ConfigurationCategory)]
        public AnalogIODataType DataType { get; set; } = AnalogIODataType.S16;

        /// <summary>
        /// Send a matrix of samples to all enabled analog outputs.
        /// </summary>
        /// <remarks>
        /// Data output is performed at the sample rate of the Rhythm device. The data within each
        /// input matrix must have <see cref="Depth.S16"/> when <c>DataType</c> is set to <see
        /// cref="AnalogIODataType.S16"/> or <see cref="Depth.F32"/> when <c>DataType</c> is set to
        /// <see cref="AnalogIODataType.Volts"/>.
        /// </remarks>
        /// <param name="source">A sequence of 8xN single-channel sample matrices containing the analog data to
        /// write to channels 0 to 7.</param>
        /// <returns> A sequence of 8xN sample matrices containing the analog data that were written to
        /// channels 0 to 7.</returns>
        public override IObservable<Mat> Process(IObservable<Mat> source)
        {
            var dataType = DataType;
            return DeviceManager.GetDevice(DeviceName).SelectMany(deviceInfo =>
            {
                var bufferSize = 0;
                var transposeBuffer = default(Mat);
                var outputBuffer = default(Mat);
                var device = deviceInfo.GetDeviceContext(typeof(AnalogOut));
                return source.Do(data =>
                {
                    ValidateInput(data, dataType);
                    if (bufferSize != data.Cols)
                    {
                        bufferSize = data.Cols;
                        transposeBuffer = bufferSize > 1
                            ? new Mat(data.Cols, data.Rows, data.Depth, 1)
                            : null;

                        // NB: The conversion always writes into a buffer owned by this operator, so that
                        // the input matrix is never modified.
                        outputBuffer = dataType == AnalogIODataType.Volts
                            ? new Mat(transposeBuffer?.Size ?? data.Size, Depth.U16, 1)
                            : transposeBuffer ?? new Mat(data.Size, Depth.S16, 1);
                    }

                    var inputBuffer = data;
                    if (transposeBuffer != null)
                    {
                        CV.Transpose(inputBuffer, transposeBuffer);
                        inputBuffer = transposeBuffer;
                    }

                    ToDacSamples(inputBuffer, outputBuffer, dataType);
                    var dataSize = outputBuffer.Step * outputBuffer.Rows;
                    device.Write(outputBuffer.Data, dataSize);
                });
            });
        }

        /// <summary>
        /// Send an 8-element array of values to update all enabled analog outputs.
        /// </summary>
        /// <remarks>
        /// This overload should be used when <c>DataType</c> is set to <see
        /// cref="AnalogIODataType.S16"/> and values should be within -32,768 to 32,767, which
        /// correspond to -5.0 to 5.0 volts.
        /// </remarks>
        /// <param name="source">A sequence of 8-element arrays each containing the analog data to write
        /// to channels 0 to 7.</param>
        /// <returns> A sequence of 8-element arrays each containing the analog data to write to channels 0
        /// to 7.</returns>
        public IObservable<short[]> Process(IObservable<short[]> source)
        {
            if (DataType != AnalogIODataType.S16)
                ThrowDataTypeException(Depth.S16);

            return DeviceManager.GetDevice(DeviceName).SelectMany(deviceInfo =>
            {
                var device = deviceInfo.GetDeviceContext(typeof(AnalogOut));
                return source.Do(data =>
                {
                    AssertChannelCount(data.Length);
                    device.Write(ToDacSamples(data));
                });
            });
        }

        /// <summary>
        /// Send an 8-element array of values to update all enabled analog outputs.
        /// </summary>
        /// <remarks>
        /// This overload should be used when <c>DataType</c> is set to <see
        /// cref="AnalogIODataType.Volts"/> and values should be within -5.0 to 5.0 volts.
        /// </remarks>
        /// <param name="source">A sequence of 8-element arrays each containing the analog data to write
        /// to channels 0 to 7.</param>
        /// <returns> A sequence of 8-element arrays each containing the analog data to write to channels 0
        /// to 7.</returns>
        public IObservable<float[]> Process(IObservable<float[]> source)
        {
            if (DataType != AnalogIODataType.Volts)
                ThrowDataTypeException(Depth.F32);

            return DeviceManager.GetDevice(DeviceName).SelectMany(deviceInfo =>
            {
                var device = deviceInfo.GetDeviceContext(typeof(AnalogOut));
                return source.Do(data =>
                {
                    AssertChannelCount(data.Length);
                    device.Write(ToDacSamples(data));
                });
            });
        }

        // NB: The input and output buffers are owned by the caller; the output is always U16
        internal static void ToDacSamples(Mat input, Mat output, AnalogIODataType dataType)
        {
            if (dataType == AnalogIODataType.Volts)
            {
                CV.ConvertScale(input, output, 1 / AnalogOut.VoltsPerDivision, AnalogOut.DacMidScale);
            }
            else
            {
                // twos-complement to offset binary
                const short Mask = -32768;
                CV.XorS(input, new Scalar(Mask, 0, 0), output);
            }
        }

        internal static ushort[] ToDacSamples(short[] data)
        {
            var samples = new ushort[data.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                const short Mask = -32768;
                samples[i] = unchecked((ushort)(data[i] ^ Mask)); // twos-complement to offset binary
            }

            return samples;
        }

        internal static ushort[] ToDacSamples(float[] data)
        {
            var divisionsPerVolt = 1 / AnalogOut.VoltsPerDivision;
            var samples = new ushort[data.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                // NB: rounds and saturates at the rails, like the conversion of the Mat overload
                var sample = Math.Round(data[i] * divisionsPerVolt + AnalogOut.DacMidScale);
                samples[i] = (ushort)Math.Max(ushort.MinValue, Math.Min(ushort.MaxValue, sample));
            }

            return samples;
        }

        internal static void ValidateInput(Mat data, AnalogIODataType dataType)
        {
            if (dataType == AnalogIODataType.S16 && data.Depth != Depth.S16 ||
                dataType == AnalogIODataType.Volts && data.Depth != Depth.F32)
            {
                ThrowDataTypeException(data.Depth);
            }

            // NB: rows are the analog outputs; a multi-channel matrix would interleave values of several outputs
            if (data.Channels != 1)
            {
                throw new InvalidOperationException(
                    $"The input matrix must have a single channel, but it has {data.Channels}. Use one row per analog output."
                );
            }

            AssertChannelCount(data.Rows);
        }

        internal static void AssertChannelCount(int channels)
        {
            if (channels != AnalogOut.ChannelCount)
            {
                throw new InvalidOperationException(
                    $"The input data must have exactly {AnalogOut.ChannelCount} channels."
                );
            }
        }

        static void ThrowDataTypeException(Depth depth)
        {
            throw new InvalidOperationException(
                $"Invalid input data type '{depth}' for the specified analog IO configuration."
            );
        }
    }
}
