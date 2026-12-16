using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using Xunit;

namespace OpenEphys.AcquisitionBoard.Tests
{
    /// <summary>
    /// The ONI test driver that ships with liboni (as in onix1's tests). Like hardware, it lets one context at
    /// a time hold a host index. Its device table has none of the acquisition board's devices, so it is only
    /// used for the lifecycle of the context itself.
    /// </summary>
    static class TestDriver
    {
        internal const string Name = "test";

        /// <summary>A host index that opens without injected failures. Its hubs report firmware version
        /// 0x0200 (liboni drivers/test/onidriver_test.c, TEST_HUB_FIRMWAREVER).</summary>
        internal const int Index = 0;

        // liboni error codes
        internal const int RetriggerError = -13; // ONI_ERETRIG: the host index is held by another context
    }

    /// <summary>
    /// Makes the ONI drivers in the test output loadable.
    /// </summary>
    /// <remarks>
    /// liboni loads drivers with LOAD_LIBRARY_SEARCH_DEFAULT_DIRS, which searches the directory of the
    /// executable. Under a test runner that is the runner's own directory, not the test output, so the
    /// output directory is added to the search path.
    /// </remarks>
    public sealed class TestDriverFixture
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr AddDllDirectory(string newDirectory);

        public TestDriverFixture()
        {
            // NB: Not Assembly.Location, which is a shadow copy without the native libraries when the
            // runner shadow copies test assemblies.
            var directory = Path.GetDirectoryName(new Uri(typeof(TestDriverFixture).Assembly.CodeBase).LocalPath);
            if (AddDllDirectory(directory) == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"Could not add {directory} to the DLL search path.");
        }
    }

    /// <summary>
    /// Tests that open the ONI test driver. They run one at a time, as tests that open the same
    /// hardware would have to.
    /// </summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class TestDriverCollection : ICollectionFixture<TestDriverFixture>
    {
        public const string Name = "ONI test driver";
    }
}
