using System;
using OpenEphys.Onix1;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    [Collection(TestDriverCollection.Name)]
    public class AcquisitionBoardContextTaskTests
    {
        // A context whose gateware is not 2.x must release the hardware, so that opening it again fails the same
        // way rather than because the first context still holds it (commit d9f8425). The test driver's hubs report
        // firmware version 0x0200, whose major version (bits 16-23) is 0
        [Fact]
        public void Constructor_UnsupportedGateware_ReleasesHardware()
        {
            Assert.Throws<NotSupportedException>(() => new AcquisitionBoardContextTask(TestDriver.Name, TestDriver.Index, ValidationLevel.Normal));

            // NB: If the first context was not disposed, it still holds the host index, and the test driver
            // refuses to open it again with ONI_ERETRIG, which is thrown as an ONIException
            Assert.Throws<NotSupportedException>(() => new AcquisitionBoardContextTask(TestDriver.Name, TestDriver.Index, ValidationLevel.Normal));
        }

        // Shows that the test above can fail: a host index held by another context cannot be opened
        [Fact]
        public void Constructor_HostIndexHeld_ThrowsRetrigger()
        {
            using (var held = new oni.Context(TestDriver.Name, TestDriver.Index))
            {
                var error = Assert.Throws<oni.ONIException>(() => new AcquisitionBoardContextTask(TestDriver.Name, TestDriver.Index, ValidationLevel.Normal));
                Assert.Equal(TestDriver.RetriggerError, error.Number);
            }

            Assert.Throws<NotSupportedException>(() => new AcquisitionBoardContextTask(TestDriver.Name, TestDriver.Index, ValidationLevel.Normal));
        }

        [Fact]
        public void Constructor_DefaultDriver_IsFt600()
        {
            Assert.Equal("ft600", AcquisitionBoardContextTask.Driver);
        }
    }
}
