using System;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    // The gateware version register (device 254, register 2): bits 7-0 patch, 15-8 minor, 23-16 major, 31-24 release
    // candidate tag. Cross-checked against the C++ plugin's Rhd2000ONIBoard::getFirmwareVersion (rhd2000ONIboard.cpp:1218-1233)
    // and the version string it logs (AcqBoardONI.cpp:136-155)
    public class GatewareVersionTests
    {
        [Theory]
        [InlineData(0x00020000u, 2, 0, 0, 0)]
        [InlineData(0x00020103u, 2, 1, 3, 0)]
        [InlineData(0x81020103u, 2, 1, 3, 0x81)]
        [InlineData(0xFFFFFFFFu, 255, 255, 255, 255)]
        public void ParseGatewareVersion_SplitsVersionFields(uint register, int major, int minor, int patch, int rc)
        {
            Assert.Equal(new Version(major, minor, patch, rc), ConfigurePortController.ParseGatewareVersion(register));
        }

        [Theory]
        [InlineData(0x00020103u, "v2.1.3")]
        [InlineData(0x81020103u, "v2.1.3-rc1")]
        [InlineData(0xBF020000u, "v2.0.0-rc63")]
        [InlineData(0xC2010500u, "v1.5.0-experimental2")]
        [InlineData(0x05020001u, "v2.0.1-beta5")]
        [InlineData(0x43020001u, "v2.0.1-beta3")]
        public void CreateGatewareVersionString_FormatsReleaseTag(uint register, string expected)
        {
            Assert.Equal(expected, ConfigurePortController.CreateGatewareVersionString(ConfigurePortController.ParseGatewareVersion(register)));
        }

        // The context checks the same layout on hub 0 (AcquisitionBoardContextTask: major version 2 required)
        [Theory]
        [InlineData(0x00020103u, 2, 1, 3)]
        [InlineData(0x81020103u, 2, 1, 3)]
        [InlineData(0x00000200u, 0, 2, 0)]
        public void GetSemverComponents_SplitsVersionFields(uint register, byte major, byte minor, byte patch)
        {
            Assert.Equal((major, minor, patch), AcquisitionBoardContextTask.GetSemverComponents(register));
        }
    }
}
