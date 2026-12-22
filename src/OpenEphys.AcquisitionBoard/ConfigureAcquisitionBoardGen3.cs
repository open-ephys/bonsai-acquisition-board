using System;
using System.Collections.Generic;
using System.ComponentModel;
using OpenEphys.Onix1;

namespace OpenEphys.AcquisitionBoard
{
    /// <summary>
    /// Configures an Open Ephys Acquisition Board (Gen3).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The Open Ephys Acquisition Board (Gen3) is a system for acquiring electrophysiology data from headstages
    /// based on Intan RHD2000-series amplifier chips. It provides the following features:
    /// <list type="bullet">
    /// <item><description>4x headstage ports (A to D), each with two MISO lines, named after the port: A1 and A2
    /// for port A, B1 and B2 for port B, and so on. A port can operate in dual MISO mode, supporting two
    /// amplifier chips, one on each line, or MISO + I2C mode, where its second MISO line carries I2C, supporting
    /// a single amplifier chip and I2C devices such as a Bno055 9-axis IMU.</description></item>
    /// <item><description>Analog and digital inputs sampled synchronously with the amplifier
    /// data.</description></item>
    /// <item><description>Analog and digital (TTL) outputs.</description></item>
    /// <item><description>A Harp clock synchronization input.</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// This operator configures all devices on the acquisition board as a group and should be
    /// placed directly after a <see cref="CreateContext"/> operator. Data from each device can then be
    /// acquired using the corresponding data IO operator, such as <see cref="HeadstageData"/> or <see
    /// cref="ExternalData"/>, linked to the device configuration through a shared <c>DeviceName</c>.
    /// </para>
    /// </remarks>
    [Description("Configures an Open Ephys Acquisition Board (Gen3).")]
    public class ConfigureAcquisitionBoardGen3 : AcquisitionBoardFactory
    {
        const uint BNO_BASE_ADDRESS = 2;

        readonly ConfigurePortController portControl = new(PortController.GEN3_HUB_ID);
        ConfigureDetachableBno055 bno055A = new();
        ConfigureDetachableBno055 bno055B = new();
        ConfigureDetachableBno055 bno055C = new();
        ConfigureDetachableBno055 bno055D = new();

        /// <summary>
        /// Initializes a new instance of the <see cref="ConfigureAcquisitionBoardGen3"/> class.
        /// </summary>
        public ConfigureAcquisitionBoardGen3()
        {
        }

        internal override ConfigurePortController PortControl => portControl;

        /// <summary>
        /// Gets or sets the Bno055 device configuration for port A.
        /// </summary>
        /// <remarks>
        /// This configuration is only applied when <see cref="PortAI2CEnabled"/> is true. Otherwise, the
        /// Bno055 controller for this port is disabled and this device is not available.
        /// </remarks>
        [TypeConverter(typeof(SingleDeviceFactoryConverter))]
        [Description("Specifies the configuration for the Bno055 device in port A. Only applied when port A is in MISO + I2C mode.")]
        [Category(DevicesCategory)]
        public ConfigureDetachableBno055 Bno055A
        {
            get => bno055A;
            set => SetDevice(ref bno055A, value);
        }

        /// <summary>
        /// Gets or sets the Bno055 device configuration for port B.
        /// </summary>
        /// <remarks>
        /// This configuration is only applied when <see cref="PortBI2CEnabled"/> is true. Otherwise, the
        /// Bno055 controller for this port is disabled and this device is not available.
        /// </remarks>
        [TypeConverter(typeof(SingleDeviceFactoryConverter))]
        [Description("Specifies the configuration for the Bno055 device in port B. Only applied when port B is in MISO + I2C mode.")]
        [Category(DevicesCategory)]
        public ConfigureDetachableBno055 Bno055B
        {
            get => bno055B;
            set => SetDevice(ref bno055B, value);
        }

        /// <summary>
        /// Gets or sets the Bno055 device configuration for port C.
        /// </summary>
        /// <remarks>
        /// This configuration is only applied when <see cref="PortCI2CEnabled"/> is true. Otherwise, the
        /// Bno055 controller for this port is disabled and this device is not available.
        /// </remarks>
        [TypeConverter(typeof(SingleDeviceFactoryConverter))]
        [Description("Specifies the configuration for the Bno055 device in port C. Only applied when port C is in MISO + I2C mode.")]
        [Category(DevicesCategory)]
        public ConfigureDetachableBno055 Bno055C
        {
            get => bno055C;
            set => SetDevice(ref bno055C, value);
        }

        /// <summary>
        /// Gets or sets the Bno055 device configuration for port D.
        /// </summary>
        /// <remarks>
        /// This configuration is only applied when <see cref="PortDI2CEnabled"/> is true. Otherwise, the
        /// Bno055 controller for this port is disabled and this device is not available.
        /// </remarks>
        [TypeConverter(typeof(SingleDeviceFactoryConverter))]
        [Description("Specifies the configuration for the Bno055 device in port D. Only applied when port D is in MISO + I2C mode.")]
        [Category(DevicesCategory)]
        public ConfigureDetachableBno055 Bno055D
        {
            get => bno055D;
            set => SetDevice(ref bno055D, value);
        }

        /// <summary>
        /// Gets or sets a value specifying whether port A is in MISO + I2C mode.
        /// </summary>
        /// <remarks>
        /// If true, port A is in MISO + I2C mode, which allows a single acquisition chip and I2C devices
        /// such as <see cref="Bno055A"/>. If false (default), port A is in dual MISO mode, which allows two
        /// acquisition chips but disables all I2C devices on the port. In MISO + I2C mode the second MISO line of
        /// port A (A2) carries I2C, so <see cref="ConfigureRhythmDevice.PortA2Chip"/> must be empty; otherwise the
        /// workflow fails to start.
        /// </remarks>
        [Description("Specifies whether port A is in MISO + I2C mode (true) or dual MISO mode (false).")]
        [Category(ConfigurationCategory)]
        public bool PortAI2CEnabled
        {
            get => PortControl.PortAI2CEnabled;
            set => PortControl.PortAI2CEnabled = value;
        }

        /// <summary>
        /// Gets or sets a value specifying whether port B is in MISO + I2C mode.
        /// </summary>
        /// <remarks>
        /// If true, port B is in MISO + I2C mode, which allows a single acquisition chip and I2C devices
        /// such as <see cref="Bno055B"/>. If false (default), port B is in dual MISO mode, which allows two
        /// acquisition chips but disables all I2C devices on the port. In MISO + I2C mode the second MISO line of
        /// port B (B2) carries I2C, so <see cref="ConfigureRhythmDevice.PortB2Chip"/> must be empty; otherwise the
        /// workflow fails to start.
        /// </remarks>
        [Description("Specifies whether port B is in MISO + I2C mode (true) or dual MISO mode (false).")]
        [Category(ConfigurationCategory)]
        public bool PortBI2CEnabled
        {
            get => PortControl.PortBI2CEnabled;
            set => PortControl.PortBI2CEnabled = value;
        }

        /// <summary>
        /// Gets or sets a value specifying whether port C is in MISO + I2C mode.
        /// </summary>
        /// <remarks>
        /// If true, port C is in MISO + I2C mode, which allows a single acquisition chip and I2C devices
        /// such as <see cref="Bno055C"/>. If false (default), port C is in dual MISO mode, which allows two
        /// acquisition chips but disables all I2C devices on the port. In MISO + I2C mode the second MISO line of
        /// port C (C2) carries I2C, so <see cref="ConfigureRhythmDevice.PortC2Chip"/> must be empty; otherwise the
        /// workflow fails to start.
        /// </remarks>
        [Description("Specifies whether port C is in MISO + I2C mode (true) or dual MISO mode (false).")]
        [Category(ConfigurationCategory)]
        public bool PortCI2CEnabled
        {
            get => PortControl.PortCI2CEnabled;
            set => PortControl.PortCI2CEnabled = value;
        }

        /// <summary>
        /// Gets or sets a value specifying whether port D is in MISO + I2C mode.
        /// </summary>
        /// <remarks>
        /// If true, port D is in MISO + I2C mode, which allows a single acquisition chip and I2C devices
        /// such as <see cref="Bno055D"/>. If false (default), port D is in dual MISO mode, which allows two
        /// acquisition chips but disables all I2C devices on the port. In MISO + I2C mode the second MISO line of
        /// port D (D2) carries I2C, so <see cref="ConfigureRhythmDevice.PortD2Chip"/> must be empty; otherwise the
        /// workflow fails to start.
        /// </remarks>
        [Description("Specifies whether port D is in MISO + I2C mode (true) or dual MISO mode (false).")]
        [Category(ConfigurationCategory)]
        public bool PortDI2CEnabled
        {
            get => PortControl.PortDI2CEnabled;
            set => PortControl.PortDI2CEnabled = value;
        }

        ConfigureDetachableBno055[] Bno055Devices => new[] { Bno055A, Bno055B, Bno055C, Bno055D };

        internal override void UpdateDeviceNames()
        {
            base.UpdateDeviceNames();

            // NB: name every Bno055 after its port, including those not returned by GetDevices
            var bno055Devices = Bno055Devices;
            for (int i = 0; i < bno055Devices.Length; i++)
            {
                bno055Devices[i].DeviceName = GetFullDeviceName("Bno055_" + RhythmHelper.GetPortName(i));
            }
        }

        internal override void UpdateDeviceAddresses()
        {
            base.UpdateDeviceAddresses();

            var bno055Devices = Bno055Devices;
            for (int i = 0; i < bno055Devices.Length; i++)
            {
                bno055Devices[i].DeviceAddress = (uint)(BNO_BASE_ADDRESS + i * 2);
            }
        }

        internal override IEnumerable<IDeviceConfiguration<AcquisitionBoardContextTask>> GetModelDevices()
        {
            // NB: a Bno055 controller only exists while its port is in MISO + I2C mode
            if (PortAI2CEnabled) yield return Bno055A;
            if (PortBI2CEnabled) yield return Bno055B;
            if (PortCI2CEnabled) yield return Bno055C;
            if (PortDI2CEnabled) yield return Bno055D;
        }

        private protected override void PrepareDevices()
        {
            // NB: in MISO + I2C mode the second MISO line carries I2C, so a chip on MISO line 2 cannot be read; caught
            // here, when the workflow starts and before the board is opened, rather than by the chip ID check
            ValidateMisoLine2Chips(
                new[] { PortAI2CEnabled, PortBI2CEnabled, PortCI2CEnabled, PortDI2CEnabled },
                new[] { Rhythm.PortA2Chip, Rhythm.PortB2Chip, Rhythm.PortC2Chip, Rhythm.PortD2Chip });
        }

        internal static void ValidateMisoLine2Chips(bool[] portI2CEnabled, Rhd2000ChipId?[] misoLine2Chips)
        {
            var conflicts = new List<string>();
            for (int i = 0; i < portI2CEnabled.Length; i++)
            {
                if (portI2CEnabled[i] && misoLine2Chips[i].HasValue)
                {
                    var port = RhythmHelper.GetPortName(i);
                    conflicts.Add($"Port{port}2Chip must be empty while Port{port}I2CEnabled is true.");
                }
            }

            if (conflicts.Count > 0)
            {
                throw new InvalidOperationException(string.Join(" ", conflicts));
            }
        }
    }
}
