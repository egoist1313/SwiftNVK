using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class PlanKeepTests
    {
        [Fact]
        public void DimMarkIgnoresDirection()
        {
            string ab = PlanKeep.DimMark("Уг6", 1, 2, "5", 3, 4);
            string ba = PlanKeep.DimMark("5", 3, 4, "Уг6", 1, 2);
            Assert.Equal(ab, ba);
            Assert.StartsWith("DIM:", ab);
        }

        [Fact]
        public void UnnamedSlotUsesCentimetres()
        {
            string m = PlanKeep.DimMark("—", 10.126, 20.2, "", 11, 21);
            Assert.Contains("10.13,20.20", m);
            Assert.Contains("11.00,21.00", m);
        }

        [Fact]
        public void ClosestSkipsUsedAndFar()
        {
            var x1 = new[] { 0.0, 100.0 };
            var y1 = new[] { 0.0, 100.0 };
            var x2 = new[] { 10.0, 110.0 };
            var y2 = new[] { 0.0, 100.0 };
            var used = new[] { false, false };
            Assert.Equal(0, PlanKeep.Closest(0, 0, 10, 0, x1, y1, x2, y2, used, 8));
            used[0] = true;
            Assert.Equal(-1, PlanKeep.Closest(0, 0, 10, 0, x1, y1, x2, y2, used, 8));
            Assert.Equal(1, PlanKeep.Closest(100, 100, 110, 100, x1, y1, x2, y2, used, 8));
        }
    }
}
