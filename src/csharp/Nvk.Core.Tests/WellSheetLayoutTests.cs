using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class WellSheetLayoutTests
    {
        [Fact]
        public void AlbumMatchesTheWellReferenceNotTheTrenchSlots()
        {
            for (int s = 0; s < 4; s++)
            {
                var plan = WellSheetLayout.Plan(s, 420, 297);
                var sit = WellSheetLayout.Sit(420, 297);
                var band = WellSheetLayout.Band(s, 420, 297);
                Assert.True(plan.W > 180.0);
                Assert.True(plan.H > 70.0);
                Assert.True(plan.Cy > band.Cy);
                Assert.True(sit.Cx < plan.Cx);
                Inside(plan);
                Inside(sit);
                Inside(band);
                Assert.True(band.W > 300.0);
                Assert.True(band.Cy > WellSheetLayout.Volume().Cy);
            }
            double x, y, w, h;
            WellSheetLayout.VolumeOnStamp(230.0, 415.0, 60.0, out x, out y, out w, out h);
            Assert.Equal(413.0, x, 6);
            Assert.Equal(62.6, y, 6);
            Assert.Equal(177.6, w, 6);
            Assert.Equal(2.5, h, 6);
            WellSheetLayout.NoteOnSheet(out x, out y, out w, out h);
            Assert.Equal(22.0, x, 6);
            Assert.Equal(74.3, y, 6);
            Assert.Equal(175.0, w, 6);
            Assert.Equal(2.5, h, 6);
            Assert.True(x + w < 230.0);
            var wide = WellSheetLayout.Band(0, 420, 297);
            Assert.True(wide.Cx - wide.W * 0.5 >= 4.0);
            Assert.True(wide.Cx + wide.W * 0.5 <= 416.0);
        }

        static void Inside(WellPaper b)
        {
            Assert.True(b.Cx - b.W * 0.5 >= 3.9);
            Assert.True(b.Cx + b.W * 0.5 <= 416.1);
            Assert.True(b.Cy - b.H * 0.5 >= 3.9);
            Assert.True(b.Cy + b.H * 0.5 <= 293.1);
        }
    }
}
