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

        // The context reads the same register as the firmware version of hub 0
        [Theory]
        [InlineData(0x00020103u, 2, 1, 3)]
        [InlineData(0x81020103u, 2, 1, 3)]
        [InlineData(0x00000200u, 0, 2, 0)]
        public void GetSemverComponents_SplitsVersionFields(uint register, byte major, byte minor, byte patch)
        {
            Assert.Equal((major, minor, patch), AcquisitionBoardContextTask.GetSemverComponents(register));
        }
    
        // Only gateware 2.x.x is accepted, release tags included
        [Theory]
        [InlineData(0x00020000u)]
        [InlineData(0x00020103u)]
        [InlineData(0x81020103u)]
        [InlineData(0x0002FFFFu)]
        public void ValidateGatewareVersion_Major2_IsAccepted(uint register)
        {
            AcquisitionBoardContextTask.ValidateGatewareVersion(register);
        }

        // Older gateware asks for a gateware update and names the board's version
        [Theory]
        [InlineData(0x00000200u, "0.2.0")]
        [InlineData(0x00010500u, "1.5.0")]
        [InlineData(0x81010501u, "1.5.1-rc1")]
        public void ValidateGatewareVersion_Older_AsksForGatewareUpdate(uint register, string version)
        {
            var error = Assert.Throws<NotSupportedException>(() => AcquisitionBoardContextTask.ValidateGatewareVersion(register));
            Assert.Contains("gateware update", error.Message);
            Assert.Contains(version, error.Message);
        }

        // Newer gateware asks for a library update, not a gateware update
        [Theory]
        [InlineData(0x00030000u, "3.0.0")]
        [InlineData(0x00FF0000u, "255.0.0")]
        public void ValidateGatewareVersion_Newer_AsksForLibraryUpdate(uint register, string version)
        {
            var error = Assert.Throws<NotSupportedException>(() => AcquisitionBoardContextTask.ValidateGatewareVersion(register));
            Assert.Contains("update the OpenEphys.AcquisitionBoard package", error.Message);
            Assert.DoesNotContain("gateware update", error.Message);
            Assert.Contains(version, error.Message);
        }
    }
}
