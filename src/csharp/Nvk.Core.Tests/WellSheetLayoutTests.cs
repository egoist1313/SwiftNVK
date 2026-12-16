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
            WellSheetLayout.TitleOnFrame(20.0, 415.0, 292.0, out x, out y, out w, out h);
            Assert.Equal(217.5, x, 6);
            Assert.Equal(290.0, y, 6);
            Assert.Equal(200.0, w, 6);
            Assert.Equal(2.5, h, 6);
            Assert.True(y < 292.0);
            Assert.True(x - w * 0.5 > 20.0);
            Assert.Equal(278.3, WellSheetLayout.PlanCaptionY(283.7, 290.0, 2.5), 6);
            Assert.Equal(200.0, WellSheetLayout.PlanCaptionY(200.0, 290.0, 2.5), 6);
            Assert.Equal("Исполнительный чертеж сети канализации К2.", WellAlbum.SheetHead("К2"));
            Assert.StartsWith("Исполнительный чертеж сети канализации К2. ", WellAlbum.StampLine(0, "43", "К2"));
            var wide = WellSheetLayout.Band(0, 420, 297);
            Assert.True(wide.Cx - wide.W * 0.5 >= 4.0);
            Assert.True(wide.Cx + wide.W * 0.5 <= 416.0);
        }

        [Fact]
        public void PlaceInCentersContentOnTheAnchor()
        {
            var region = new WellPaper(200.0, 220.0, 192.0, 80.0);
            var box = WellSheetLayout.PlaceIn(region, 60.0, 40.0, 420.0, 297.0);
            Assert.Equal(200.0, box.Cx, 6);
            Assert.Equal(220.0, box.Cy, 6);
            Assert.Equal(60.0, box.W, 6);
            Assert.Equal(40.0, box.H, 6);
        }

        [Fact]
        public void PlaceInKeepsALargeFrameOnTheSheet()
        {
            var region = new WellPaper(200.0, 10.0, 20.0, 20.0);
            var box = WellSheetLayout.PlaceIn(region, 100.0, 80.0, 420.0, 297.0);
            Assert.Equal(100.0, box.W, 6);
            Assert.Equal(80.0, box.H, 6);
            Assert.True(box.Cx - box.W * 0.5 >= 3.9);
            Assert.True(box.Cy - box.H * 0.5 >= 3.9);
            Assert.True(box.Cy + box.H * 0.5 <= 293.1);
        }

        [Fact]
        public void RowCentersOneCutInTheBand()
        {
            var band = new WellPaper(210.0, 150.0, 400.0, 80.0);
            var boxes = WellSheetLayout.Row(band, new[] { 80.0 }, new[] { 50.0 }, 4.0, 420.0, 297.0);
            Assert.Single(boxes);
            Assert.Equal(210.0, boxes[0].Cx, 6);
            Assert.Equal(150.0, boxes[0].Cy, 6);
            Assert.Equal(80.0, boxes[0].W, 6);
            Assert.Equal(50.0, boxes[0].H, 6);
        }

        [Fact]
        public void RowKeepsGapBetweenTwoCuts()
        {
            var band = new WellPaper(210.0, 150.0, 400.0, 80.0);
            var boxes = WellSheetLayout.Row(band, new[] { 80.0, 80.0 }, new[] { 50.0, 60.0 }, 4.0, 420.0, 297.0);
            Assert.Equal(2, boxes.Length);
            Assert.Equal(84.0, boxes[1].Cx - boxes[0].Cx, 6);
            Assert.Equal(150.0, boxes[0].Cy, 6);
            Assert.Equal(150.0, boxes[1].Cy, 6);
            Assert.Equal(50.0, boxes[0].H, 6);
            Assert.Equal(60.0, boxes[1].H, 6);
            Assert.Equal(210.0, (boxes[0].Cx + boxes[1].Cx) * 0.5, 6);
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
