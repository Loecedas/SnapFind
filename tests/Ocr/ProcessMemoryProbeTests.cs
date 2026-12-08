using SnapFind.Diagnostics;
using Xunit;

namespace SnapFind.Tests.Ocr
{
    public class ProcessMemoryProbeTests
    {
        [Fact]
        public void Self_ReturnsPositivePrivateWorkingSetAndCommitBytes()
        {
            var snap = ProcessMemoryProbe.Self();

            Assert.True(snap.PrivateWorkingSetBytes > 0);
            Assert.True(snap.WorkingSetBytes >= snap.PrivateWorkingSetBytes);
            Assert.True(snap.PrivateBytes > 0);
            Assert.True(snap.PeakWorkingSetBytes >= snap.WorkingSetBytes);
        }
    }
}
