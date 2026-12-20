using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class FactShiftTests
    {
        [Fact]
        public void SameMarkHasNoDelta()
        {
            Assert.Equal(0.0, FactShift.Delta(203.45, 203.4502), 6);
            Assert.Equal(0.03, FactShift.Delta(203.48, 203.45), 6);
        }

        [Fact]
        public void EditStartTiltsTowardTheFarEnd()
        {
            Assert.Equal(0.04, FactShift.Lerp(0.0, 0.04, 0.0), 6);
            Assert.Equal(0.02, FactShift.Lerp(0.5, 0.04, 0.0), 6);
            Assert.Equal(0.0, FactShift.Lerp(1.0, 0.04, 0.0), 6);
        }

        [Fact]
        public void ExtraFollowsThePipeThatHoldsTheStation()
        {
            var rows = new[]
            {
                new PipeFactShift { Ch0 = 0, Ch1 = 10, D0Inv = 0.04, D1Inv = 0.0 },
                new PipeFactShift { Ch0 = 10, Ch1 = 20, D0Inv = -0.02, D1Inv = -0.02 }
            };
            Assert.Equal(0.02, FactShift.Extra(rows, 5, 2), 6);
            Assert.Equal(-0.02, FactShift.Extra(rows, 10, 2), 6);
            Assert.Equal(-0.02, FactShift.Extra(rows, 20, 2), 6);
            Assert.Equal(0.0, FactShift.Extra(rows, 5, FactShift.LayerOf(HeightSrc.SandTop)), 6);
        }
    }
}
