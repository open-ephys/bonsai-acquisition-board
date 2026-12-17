using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Serialization;
using OpenEphys.Onix1;
using Rhythm.Net;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // The board models as device groups: device addresses, cross-checked against the C++ plugin's device indices
    // (rhythm-api/rhd2000ONIboard.h:195-207), device names, and what saved workflows keep (onix1's
    // MultiDeviceFactoryTests pattern)
    public class FactoryTests
    {
        public static TheoryData<Type> FactoryTypes => new() { typeof(ConfigureAcquisitionBoardGen2), typeof(ConfigureAcquisitionBoardGen3) };

        static AcquisitionBoardFactory Create(Type type) => (AcquisitionBoardFactory)Activator.CreateInstance(type);

        // The devices of a group through its public properties, so that saved workflows see the same thing
        static IEnumerable<(string Property, string Name, uint Address)> GetDevices(AcquisitionBoardFactory factory)
        {
            foreach (var property in factory.GetType().GetProperties().Where(p => p.CanRead && p.CanWrite))
            {
                var value = property.GetValue(factory);
                var type = value?.GetType();
                var name = type?.GetProperty("DeviceName");
                var address = type?.GetProperty("DeviceAddress");
                if (name != null && address != null)
                {
                    yield return (property.Name, (string)name.GetValue(value), (uint)address.GetValue(value));
                }
            }
        }

        // NB: Through reflection: these methods return onix1's internal IDeviceConfiguration, which this assembly
        // cannot name (onix1 grants InternalsVisibleTo to the library only)
        static object[] Invoke(AcquisitionBoardFactory factory, string method) =>
            ((System.Collections.IEnumerable)factory.GetType()
                .GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(factory, null)).Cast<object>().ToArray();

        static string Serialize(object factory)
        {
            var writer = new StringWriter();
            new XmlSerializer(factory.GetType()).Serialize(writer, factory);
            return writer.ToString();
        }

        static object Deserialize(Type type, string xml) => new XmlSerializer(type).Deserialize(new StringReader(xml));

        static string ReplaceElements(string xml, string elementName, string value) =>
            Regex.Replace(xml, $@"<(\w+:)?{elementName}>[^<]*</(\w+:)?{elementName}>",
                value == null ? string.Empty : $"<$1{elementName}>{value}</$1{elementName}>");

        // rhd2000ONIboard.h:195-207 (DEVICE_INFO 254, DEVICE_RHYTHM 0x0101, DEVICE_TTL 0x0102, DEVICE_DAC 0x0103,
        // DEVICE_HEARTBEAT 0, DEVICE_MEMORY 1). The Harp device (0x0104) only exists in this library
        [Theory]
        [MemberData(nameof(FactoryTypes))]
        public void DeviceAddresses_AreBoardDeviceIndices(Type type)
        {
            var factory = Create(type);
            Assert.Equal(254u, factory.PortControl.DeviceAddress);
            Assert.Equal(0x0101u, factory.Rhythm.DeviceAddress);
            Assert.Equal(0x0102u, factory.TTLOutput.DeviceAddress);
            Assert.Equal(0x0103u, factory.AnalogOutput.DeviceAddress);
            Assert.Equal(0u, factory.Heartbeat.DeviceAddress);
            Assert.Equal(1u, factory.MemoryMonitor.DeviceAddress);
            Assert.Equal(0x0104u, factory.HarpRhythm.DeviceAddress);
        }

        // rhd2000ONIboard.h:201-208: DEVICE_BNO_A to D are 2, 4, 6 and 8
        [Fact]
        public void Gen3Bno055Addresses_AreEvenIndices()
        {
            var factory = new ConfigureAcquisitionBoardGen3();
            Assert.Equal(new uint[] { 2, 4, 6, 8 },
                new[] { factory.Bno055A, factory.Bno055B, factory.Bno055C, factory.Bno055D }.Select(device => device.DeviceAddress));
        }

        [Theory]
        [MemberData(nameof(FactoryTypes))]
        public void DeviceAddresses_AreUnique(Type type)
        {
            var addresses = GetDevices(Create(type)).Select(device => device.Address).Append(254u).ToArray();
            Assert.Equal(addresses.Length, addresses.Distinct().Count());
        }

        [Theory]
        [MemberData(nameof(FactoryTypes))]
        public void DeviceNames_DerivedFromGroupName(Type type)
        {
            var factory = Create(type);
            factory.Name = "Board";
            foreach (var (property, name, _) in GetDevices(factory))
            {
                var device = factory.GetType().GetProperty(property).GetValue(factory);
                var deviceType = (Type)device.GetType().GetProperty("DeviceType").GetValue(device);
                var expected = property.StartsWith("Bno055") ? $"Board/Bno055_{property.Last()}" : $"Board/{deviceType.Name}";
                Assert.Equal(expected, name);
            }
        }

        [Theory]
        [MemberData(nameof(FactoryTypes))]
        public void DeviceNames_AreUnique(Type type)
        {
            var factory = Create(type);
            factory.Name = "Board";
            var names = GetDevices(factory).Select(device => device.Name).ToArray();
            Assert.Equal(names.Length, names.Distinct().Count());
        }

        // Bonsai loads a workflow by assigning each device element to its property as a new object; the names and
        // addresses are derived again rather than taken from the file
        [Theory]
        [MemberData(nameof(FactoryTypes))]
        public void Deserialize_DeviceNamesAndAddressesMissing_DerivesThem(Type type)
        {
            var factory = Create(type);
            factory.Name = "Board";
            var expected = GetDevices(factory).ToArray();

            var xml = ReplaceElements(Serialize(factory), "DeviceName", null);
            xml = ReplaceElements(xml, "DeviceAddress", null);

            Assert.Equal(expected, GetDevices((AcquisitionBoardFactory)Deserialize(type, xml)));
        }

        [Theory]
        [MemberData(nameof(FactoryTypes))]
        public void Deserialize_DeviceNamesAndAddressesEdited_DerivesThem(Type type)
        {
            var factory = Create(type);
            factory.Name = "Board";
            var expected = GetDevices(factory).ToArray();

            var xml = ReplaceElements(Serialize(factory), "DeviceName", "Edited");
            xml = ReplaceElements(xml, "DeviceAddress", "4095");

            Assert.Equal(expected, GetDevices((AcquisitionBoardFactory)Deserialize(type, xml)));
        }

        // Every saved setting of the Rhythm device survives a save and load
        [Theory]
        [MemberData(nameof(FactoryTypes))]
        public void Serialize_RhythmSettings_RoundTrip(Type type)
        {
            var factory = Create(type);
            var rhythm = factory.Rhythm;
            rhythm.SampleRate = AcquisitionBoardSampleRate.SampleRate20000Hz;
            rhythm.LowerBandwidth = 0.5;
            rhythm.UpperBandwidth = 6000;
            rhythm.DspCutoffFrequency = 2;
            rhythm.DspEnabled = false;
            rhythm.BufferSize = 64;
            rhythm.ExternalFastSettleEnabled = true;
            rhythm.ExternalFastSettleInput = 11;
            rhythm.PortA1Chip = Rhd2000ChipId.Rhd2164;
            rhythm.PortB2Chip = Rhd2000ChipId.Rhd2216;
            rhythm.PortD1Chip = Rhd2000ChipId.Rhd2132;
            rhythm.PortACableDelay = 3;
            rhythm.PortDCableDelay = 15;
            rhythm.BoardLeds = false;
            rhythm.ClockDivider = 8;

            var loaded = ((AcquisitionBoardFactory)Deserialize(type, Serialize(factory))).Rhythm;

            Assert.Equal(rhythm.SampleRate, loaded.SampleRate);
            Assert.Equal(rhythm.LowerBandwidth, loaded.LowerBandwidth);
            Assert.Equal(rhythm.UpperBandwidth, loaded.UpperBandwidth);
            Assert.Equal(rhythm.DspCutoffFrequency, loaded.DspCutoffFrequency);
            Assert.Equal(rhythm.DspEnabled, loaded.DspEnabled);
            Assert.Equal(rhythm.BufferSize, loaded.BufferSize);
            Assert.Equal(rhythm.ExternalFastSettleEnabled, loaded.ExternalFastSettleEnabled);
            Assert.Equal(rhythm.ExternalFastSettleInput, loaded.ExternalFastSettleInput);
            Assert.Equal(
                new[] { rhythm.PortA1Chip, rhythm.PortA2Chip, rhythm.PortB1Chip, rhythm.PortB2Chip, rhythm.PortC1Chip, rhythm.PortC2Chip, rhythm.PortD1Chip, rhythm.PortD2Chip },
                new[] { loaded.PortA1Chip, loaded.PortA2Chip, loaded.PortB1Chip, loaded.PortB2Chip, loaded.PortC1Chip, loaded.PortC2Chip, loaded.PortD1Chip, loaded.PortD2Chip });
            Assert.Equal(
                new[] { rhythm.PortACableDelay, rhythm.PortBCableDelay, rhythm.PortCCableDelay, rhythm.PortDCableDelay },
                new[] { loaded.PortACableDelay, loaded.PortBCableDelay, loaded.PortCCableDelay, loaded.PortDCableDelay });
            Assert.Equal(rhythm.BoardLeds, loaded.BoardLeds);
            Assert.Equal(rhythm.ClockDivider, loaded.ClockDivider);
        }

        [Fact]
        public void Serialize_Gen3PortModes_RoundTrip()
        {
            var factory = new ConfigureAcquisitionBoardGen3 { PortAI2CEnabled = true, PortCI2CEnabled = true };
            var loaded = (ConfigureAcquisitionBoardGen3)Deserialize(typeof(ConfigureAcquisitionBoardGen3), Serialize(factory));
            Assert.Equal(new[] { true, false, true, false },
                new[] { loaded.PortAI2CEnabled, loaded.PortBI2CEnabled, loaded.PortCI2CEnabled, loaded.PortDI2CEnabled });
        }

        // The gateware version is read from the hardware: never saved
        [Theory]
        [MemberData(nameof(FactoryTypes))]
        public void Serialize_GatewareVersion_IsNotSaved(Type type)
        {
            Assert.DoesNotContain("GatewareVersion", Serialize(Create(type)));
        }

        // A Bno055 controller only exists while its port is in MISO + I2C mode (ConfigureAcquisitionBoardGen3.GetModelDevices),
        // and the plugin's BNO devices are on the same ports (AcqBoardONI.cpp:1937-1949)
        [Fact]
        public void Gen3GetModelDevices_OnlyPortsInI2CMode()
        {
            var factory = new ConfigureAcquisitionBoardGen3 { PortBI2CEnabled = true, PortDI2CEnabled = true };
            Assert.Equal(new object[] { factory.Bno055B, factory.Bno055D }, Invoke(factory, "GetModelDevices"));
        }

        [Fact]
        public void Gen2GetModelDevices_IsEmpty()
        {
            Assert.Empty(Invoke(new ConfigureAcquisitionBoardGen2(), "GetModelDevices"));
        }

        // The port controller is configured first (ConfigureAndLatchController: I2C modes before the devices behind
        // them), and every public device is configured
        [Theory]
        [MemberData(nameof(FactoryTypes))]
        public void GetDevices_PortControllerFirstAndEveryDevice(Type type)
        {
            var factory = Create(type);
            if (factory is ConfigureAcquisitionBoardGen3 gen3)
            {
                gen3.PortAI2CEnabled = gen3.PortBI2CEnabled = gen3.PortCI2CEnabled = gen3.PortDI2CEnabled = true;
            }

            var devices = Invoke(factory, "GetDevices");
            Assert.Same(factory.PortControl, devices[0]);
            foreach (var (property, _, _) in GetDevices(factory))
            {
                Assert.Contains(factory.GetType().GetProperty(property).GetValue(factory), devices);
            }
        }

        [Fact]
        public void CreateContext_Defaults()
        {
            var node = new CreateContext();
            Assert.Equal(-1, node.Index);
            Assert.Equal(ValidationLevel.Normal, node.ValidationLevel);
            Assert.True(node.ShouldSerializeValidationLevel());
        }
    }
}
