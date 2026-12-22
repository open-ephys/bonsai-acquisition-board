using System;
using OpenEphys.Onix1;

namespace OpenEphys.AcquisitionBoard
{
    /// <summary>
    /// Static helper class for the Rhythm device.
    /// </summary>
    static class RhythmHelper
    {
        /// <summary>
        /// Checks the magic number of the Rhythm data frame to ensure it is valid.
        /// </summary>
        /// <param name="magic">The magic number to check.</param>
        /// <exception cref="InvalidOperationException">Thrown if the magic number is invalid.</exception>
        internal static void CheckMagic(ulong magic)
        {
            if (magic != RhythmDevice.MAGIC_NUMBER)
            {
                throw new InvalidOperationException("Invalid Rhythm data frame.");
            }
        }

        internal static void ValidateBufferSize(int bufferSize)
        {
            if (bufferSize < RhythmDevice.AuxCommandCycle)
            {
                throw new ArgumentOutOfRangeException(nameof(bufferSize), bufferSize,
                    $"The {nameof(ConfigureRhythmDevice.BufferSize)} of the Rhythm device must be at least {RhythmDevice.AuxCommandCycle}.");
            }
        }

        internal static int GetStreamsPerChip(Rhd2000ChipId chipId) => chipId switch
        {
            Rhd2000ChipId.Rhd2164 => 2,
            Rhd2000ChipId.Rhd2132 => 1,
            Rhd2000ChipId.Rhd2216 => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(chipId), $"Unsupported chip ID: {chipId}."),
        };

        internal static int GetNumChannelsPerChip(Rhd2000ChipId chipId) => chipId switch
        {
            Rhd2000ChipId.Rhd2164 => 64,
            Rhd2000ChipId.Rhd2132 => 32,
            Rhd2000ChipId.Rhd2216 => 16,
            _ => throw new ArgumentOutOfRangeException(nameof(chipId), $"Unsupported chip ID: {chipId}."),
        };

        internal static int GetNumChannelsPerStream(Rhd2000ChipId chipId) => chipId switch
        {
            Rhd2000ChipId.Rhd2164 => 32,
            Rhd2000ChipId.Rhd2132 => 32,
            Rhd2000ChipId.Rhd2216 => 16,
            _ => throw new ArgumentOutOfRangeException(nameof(chipId), $"Unsupported chip ID: {chipId}."),
        };

        /// <summary>
        /// Gets the name of a headstage port ("A" to "D") from its index (0-3).
        /// </summary>
        internal static string GetPortName(int port) => ((char)('A' + port)).ToString();

        /// <summary>
        /// Gets the name of a MISO line ("A1" to "D2") from its index (0-7), in the order of
        /// <see cref="ConfigureRhythmDevice.PortA1Chip"/> to <see cref="ConfigureRhythmDevice.PortD2Chip"/>.
        /// </summary>
        internal static string GetMisoLineName(int misoLine) => GetPortName(misoLine / 2) + (misoLine % 2 + 1);
    }
}
