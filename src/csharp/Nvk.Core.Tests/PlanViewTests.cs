using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class PlanViewTests
    {
        [Fact]
        public void RotatedSizeZeroIsAxisBox()
        {
            double w, h;
            PlanView.RotatedSize(0, 0, 10, 4, 0, out w, out h);
            Assert.Equal(10.0, w, 6);
            Assert.Equal(4.0, h, 6);
        }

        [Fact]
        public void RotatedSize45IsDiagonal()
        {
            double w, h;
            PlanView.RotatedSize(0, 0, 2, 2, 45, out w, out h);
            Assert.Equal(2.0 * System.Math.Sqrt(2.0), w, 6);
            Assert.Equal(2.0 * System.Math.Sqrt(2.0), h, 6);
        }

        [Fact]
        public void SplitAndJoinLayers()
        {
            var a = PlanView.SplitLayers("NVK-PLAN; 0 ;NVK-PLAN,C-ROAD");
            Assert.Equal(3, a.Count);
            Assert.Equal("NVK-PLAN", a[0]);
            Assert.Equal("0", a[1]);
            Assert.Equal("C-ROAD", a[2]);
            Assert.Equal("NVK-PLAN;0;C-ROAD", PlanView.JoinLayers(a));
        }

        [Fact]
        public void EmptyOnListKeepsOursOnly()
        {
            Assert.False(PlanView.IsOn("C-ROAD", null));
            Assert.False(PlanView.IsOn("C-ROAD", new string[0]));
            Assert.True(PlanView.IsOn("NVK-PLAN", null));
            Assert.True(PlanView.IsOn("NVK-PLAN", new string[0]));
            Assert.True(PlanView.IsOn("0", new[] { "NVK-PLAN" }));
            Assert.True(PlanView.IsOn("Defpoints", new string[0]));
            Assert.False(PlanView.IsOn("C-ROAD", new[] { "NVK-PLAN" }));
            Assert.True(PlanView.IsOn("NVK-PLAN", new[] { "nvk-plan" }));
            Assert.True(PlanView.IsOn("C-ROAD", new[] { "C-ROAD" }));
        }

        [Fact]
        public void AngleDegFromTwoPoints()
        {
            Assert.Equal(0.0, PlanView.AngleDeg(0, 0, 10, 0), 6);
            Assert.Equal(90.0, PlanView.AngleDeg(0, 0, 0, 5), 6);
            Assert.Equal(180.0, PlanView.AngleDeg(0, 0, -4, 0), 6);
            Assert.Equal(-90.0, PlanView.AngleDeg(0, 0, 0, -2), 6);
            Assert.Equal(45.0, PlanView.AngleDeg(1, 1, 3, 3), 6);
            Assert.Equal(0.0, PlanView.AngleDeg(2, 2, 2, 2), 6);
        }

        [Fact]
        public void TwistRadMakesPickedXHorizontal()
        {
            Assert.Equal(0.0, PlanView.TwistRad(0), 9);
            Assert.Equal(-System.Math.PI / 2.0, PlanView.TwistRad(90), 9);
            Assert.Equal(System.Math.PI / 4.0, PlanView.TwistRad(-45), 9);
        }

        [Fact]
        public void WellSheetTwistFollowsPitNotPsk()
        {
            Assert.Equal(51.4, PlanView.WellSheetTwistDeg(0.0, true, 51.4), 6);
            Assert.Equal(51.4, PlanView.WellSheetTwistDeg(-38.67, true, 51.4), 6);
            Assert.Equal(12.0, PlanView.WellSheetTwistDeg(12.0, false, 51.4), 6);
        }

        [Fact]
        public void StaleSavedAngleDoesNotReplaceCurrentWells()
        {
            var wells = new[]
            {
                new PlanView.FloorVote(232.2, 0, 0),
                new PlanView.FloorVote(227.8, 4, 0)
            };
            var floor = PlanView.FloorPlan(wells);
            Assert.Equal(PlanView.FloorPlanKind.Square, floor.Kind);
            Assert.Equal(232.2, floor.Deg, 6);
            Assert.False(PlanView.SameSquare(21.456, floor.Deg));
            Assert.True(PlanView.SameSquare(21.456, 201.456));
            Assert.False(PlanView.UseSessionPlanPick(false, true));
            double twist = PlanView.UseSessionPlanPick(false, true) ? 21.456 : floor.Deg;
            Assert.Equal(232.2, twist, 6);
            Assert.Equal(-232.2 * System.Math.PI / 180.0, PlanView.TwistRad(twist), 9);
            Assert.True(PlanView.UseSessionPlanPick(true, true));
            Assert.Equal(21.456, PlanView.UseSessionPlanPick(true, true) ? 21.456 : floor.Deg, 6);
            Assert.False(PlanView.UseSessionPlanPick(true, false));
        }

        [Fact]
        public void OneWellUsesItsFloorSquare()
        {
            var axis = PlanView.FloorPlan(new[] { new PlanView.FloorVote(201.5, 0, 0) });
            Assert.Equal(PlanView.FloorPlanKind.Square, axis.Kind);
            Assert.Equal(201.5, axis.Deg, 6);
        }

        [Fact]
        public void OppositeSquareEdgesCountAsOne()
        {
            var wells = new[]
            {
                new PlanView.FloorVote(110.9, 0, 0),
                new PlanView.FloorVote(290.9, 4, 1)
            };
            var axis = PlanView.FloorPlan(wells);
            Assert.Equal(PlanView.FloorPlanKind.Square, axis.Kind);
            Assert.Equal(110.9, axis.Deg, 6);
            Assert.Equal(2, axis.Votes);
        }

        [Fact]
        public void MajorityFloorBeatsOneSideSquare()
        {
            var wells = new[]
            {
                new PlanView.FloorVote(201.5, 0, 0),
                new PlanView.FloorVote(110.9, 2, 0),
                new PlanView.FloorVote(290.0, 4, 0)
            };
            var axis = PlanView.FloorPlan(wells);
            Assert.Equal(PlanView.FloorPlanKind.Majority, axis.Kind);
            Assert.Equal(110.9, axis.Deg, 6);
            Assert.Equal(2, axis.Votes);
            Assert.Equal(3, axis.Total);
        }

        [Fact]
        public void SplitFloorsUseFirstAndLastCenters()
        {
            var wells = new[]
            {
                new PlanView.FloorVote(201.5, 0, 0),
                new PlanView.FloorVote(110.9, 0, 5)
            };
            var axis = PlanView.FloorPlan(wells);
            Assert.Equal(PlanView.FloorPlanKind.Centers, axis.Kind);
            Assert.Equal(90.0, axis.Deg, 6);
        }

        [Fact]
        public void LeaderRotFollowsPlanX()
        {
            Assert.Equal(0.0, PlanView.LeaderRotRad(0), 9);
            Assert.Equal(System.Math.PI / 2.0, PlanView.LeaderRotRad(90), 9);
            Assert.Equal(-PlanView.TwistRad(30), PlanView.LeaderRotRad(30), 9);
        }

        [Fact]
        public void OffsetAlongPlanY()
        {
            double ox, oy;
            PlanView.Offset(10, 20, 0, 5, out ox, out oy);
            Assert.Equal(10.0, ox, 6);
            Assert.Equal(25.0, oy, 6);
            PlanView.Offset(0, 0, 90, 5, out ox, out oy);
            Assert.Equal(-5.0, ox, 6);
            Assert.Equal(0.0, oy, 6);
        }

        [Fact]
        public void PaperMmToModelAtPlanScale()
        {
            Assert.Equal(1.25, PlanView.PaperMmToModel(2.5, 500), 6);
            Assert.Equal(0.5, PlanView.PaperMmToModel(2.5, 200), 6);
            Assert.Equal(1.25, PlanView.PaperMmToModel(2.5, 0), 6);
        }

        [Fact]
        public void SituationLeaderSizedAt5000()
        {
            Assert.Equal(5000, PlanView.SitScale);
            Assert.Equal(12.5, PlanView.SitPaperM(WellPlanNote.TextMm), 6);
            Assert.Equal(10.0, PlanView.SitShelfM(WellPlanNote.TextMm), 6);
        }

        [Fact]
        public void PlanLeadersTakeTheirViewportScale()
        {
            Assert.Equal(5000, PlanView.LeaderAnnoN(PlanView.LayerSit, 500, 100));
            Assert.Equal(500, PlanView.LeaderAnnoN(PlanView.LayerMh, 500, 200));
            Assert.Equal(100, PlanView.LeaderAnnoN(PlanView.LayerSamp, 100, 200));
            Assert.Equal(200, PlanView.LeaderAnnoN("NVK-MH-TXT", 500, 200));
            Assert.Equal(100, PlanView.LeaderAnnoN("NVK-MH-В-РАЗР", 500, 100));
            Assert.Equal(100, PlanView.LeaderAnnoN("NVK-MH-В-ПЕСОК", 500, 100));
            Assert.Equal(200, PlanView.LeaderAnnoN("NVK-MH-В-ЗАС", 500, 200));
            Assert.Equal(200, PlanView.LeaderAnnoN(WellAlbum.LayerSampSand, 500, 200));
            Assert.Equal(200, PlanView.LeaderAnnoN(WellAlbum.LayerSampPit, 500, 0));
            Assert.Equal(500, PlanView.LeaderAnnoN(PlanView.LayerMh, 0, 200));
            Assert.Equal(0, PlanView.LeaderAnnoN("NVK-CS", 500, 200));
            Assert.Equal(0, PlanView.LeaderAnnoN("", 500, 200));
            Assert.Equal(100, PlanView.DimAnnoN(WellAlbum.LayerDim, 500, 100));
            Assert.Equal(200, PlanView.DimAnnoN(WellAlbum.LayerDim, 500, 0));
            Assert.Equal(500, PlanView.DimAnnoN(PlanView.LayerDim, 500, 100));
            Assert.Equal(100, PlanView.DimAnnoN(PlanView.LayerDim, 100, 200));
            Assert.Equal(0, PlanView.DimAnnoN("NVK-CS", 500, 100));
            Assert.Equal(0, PlanView.DimAnnoN("", 500, 100));
        }

        [Fact]
        public void SampLayerOffOnPipePlan()
        {
            Assert.True(PlanView.IsSampLeader(PlanView.LayerSamp));
            Assert.False(PlanView.IsSampLeader(PlanView.LayerMh));
            Assert.False(PlanView.IsOn(PlanView.LayerSamp, null, true));
            Assert.True(PlanView.IsOn(PlanView.LayerMh, null, true));
            Assert.True(PlanView.IsOn(PlanView.LayerSamp, null, false));
            Assert.False(PlanView.IsOn(PlanView.LayerSamp, new[] { PlanView.LayerMh }, true));
        }

        [Fact]
        public void IsOursMatchesNvkPrefix()
        {
            Assert.True(PlanView.IsOurs("NVK-PLAN"));
            Assert.True(PlanView.IsOurs(PlanView.LayerSit));
            Assert.True(PlanView.IsOurs("nvk-ep-razr"));
            Assert.True(PlanView.IsOurs("0"));
            Assert.True(PlanView.IsOurs("Defpoints"));
            Assert.False(PlanView.IsOurs("C-ROAD"));
            Assert.False(PlanView.IsOurs(PlanView.LayerCover));
            Assert.False(PlanView.IsOurs(""));
        }

        [Fact]
        public void SitOffCoverOnByDefault()
        {
            Assert.False(PlanView.IsOn(PlanView.LayerSit, null));
            Assert.False(PlanView.IsOn(PlanView.LayerSit, new string[0]));
            Assert.False(PlanView.IsOn(PlanView.LayerSit, new[] { "NVK-PLAN" }));
            Assert.True(PlanView.IsOn(PlanView.LayerSit, new[] { PlanView.LayerSit }));
            Assert.True(PlanView.IsOn(PlanView.LayerCover, null));
            Assert.True(PlanView.IsOn(PlanView.LayerCover, new string[0]));
            Assert.True(PlanView.IsOn(PlanView.LayerCover, new[] { "NVK-PLAN" }));
            Assert.True(PlanView.IsOn(PlanView.LayerCover, null, true));
            Assert.False(PlanView.IsOn(PlanView.LayerSit, null, true));
            Assert.False(PlanView.IsOn(PlanView.LayerSit, null, false));
        }

        [Fact]
        public void SitOnListFreezesDims()
        {
            var on = new[] { PlanView.LayerSit, "NVK-PLAN" };
            Assert.False(PlanView.IsOn(PlanView.LayerDim, on, true));
            Assert.False(PlanView.IsOn(PlanView.LayerMh, on, true));
            Assert.True(PlanView.IsOn(PlanView.LayerSit, on, true));
            Assert.True(PlanView.IsOn("NVK-PLAN", on, true));
            Assert.True(PlanView.IsOurs(PlanView.LayerDim));
            Assert.True(PlanView.IsOn(PlanView.LayerDim, null, true));
            Assert.True(PlanView.IsOn(PlanView.LayerMh, null, true));
            Assert.Equal("NVK-PLAN-DIM", PlanView.LayerDim);
        }

        [Fact]
        public void WellPlanFreezesForeignLayersLikeTheTrench()
        {
            Assert.False(PlanView.ThawOnPlan("C-TOPO", null, false, null));
            Assert.False(PlanView.ThawOnPlan("Трубы", new string[0], false, true));
            Assert.True(PlanView.ThawOnPlan("0", null, false, false));
            Assert.True(PlanView.ThawOnPlan("Defpoints", null, false, false));
            Assert.True(PlanView.ThawOnPlan(PlanView.LayerCover, null, false, false));
            Assert.True(PlanView.ThawOnPlan("NVK-PLAN", null, false, false));
            Assert.False(PlanView.ThawOnPlan(PlanView.LayerSit, null, false, true));
            Assert.False(PlanView.ThawOnPlan("NVK-MH-В-ПЕСОК", null, false, false));
            Assert.True(PlanView.ThawOnPlan("NVK-MH-В-ПЕСОК", null, false, true));
            Assert.False(PlanView.ThawOnPlan(PlanView.LayerSamp, null, true, true));
            Assert.True(PlanView.ThawOnPlan("C-TOPO", new[] { "C-TOPO" }, false, false));
            Assert.False(PlanView.ThawOnPlan("NVK-MH-В-ПЕСОК", new[] { "NVK-PLAN" }, false, true));
            var sit = new[] { PlanView.LayerSit, "NVK-PLAN" };
            Assert.True(PlanView.ThawOnPlan(PlanView.LayerSit, sit, true, null));
            Assert.False(PlanView.ThawOnPlan("NVK-MH-PIT", sit, true, null));
            Assert.False(PlanView.ThawOnPlan("C-TOPO", sit, true, null));
            Assert.True(PlanView.ThawOnPlan("0", sit, true, null));
            Assert.True(PlanView.ThawOnPlan(PlanView.LayerCover, null, false, true));
            Assert.False(PlanView.ThawOnWellPlan(PlanView.LayerCover, null, false, true));
            Assert.False(PlanView.ThawOnWellPlan("покрытия", new[] { PlanView.LayerCover }, false, true));
            Assert.True(PlanView.ThawOnWellPlan("NVK-MH-SLOPE", null, false, true));
            Assert.False(PlanView.ThawOnWellPlan("NVK-MH-SLOPE", null, false, false));
            Assert.True(PlanView.ThawOnWellPlan("NVK-PLAN", null, false, false));
            Assert.False(PlanView.IsOn(PlanView.LayerFence, null, false));
            Assert.False(PlanView.IsOn(PlanView.LayerFence, new[] { PlanView.LayerFence }, false));
            Assert.False(PlanView.ThawOnPlan(PlanView.LayerFence, null, false, true));
            Assert.False(PlanView.ThawOnWellPlan(PlanView.LayerFence, null, false, true));
            Assert.False(WellAlbum.PlanLayerOn(0, PlanView.LayerFence));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Pesok, PlanView.LayerFence));
        }

        [Fact]
        public void CoverIsAlwaysOn()
        {
            Assert.True(PlanView.IsAlwaysOn("0"));
            Assert.True(PlanView.IsAlwaysOn("Defpoints"));
            Assert.True(PlanView.IsAlwaysOn(PlanView.LayerCover));
            Assert.True(PlanView.IsAlwaysOn("покрытия"));
            Assert.False(PlanView.IsAlwaysOn(PlanView.LayerSit));
            Assert.False(PlanView.IsAlwaysOn("NVK-PLAN"));
            Assert.True(PlanView.IsSit(PlanView.LayerSit));
            Assert.True(PlanView.IsCover("Покрытия"));
        }

        [Fact]
        public void SitHalfAndPaperClamp()
        {
            Assert.Equal(0.5, PlanGeom.ClampSitHalf(0.0), 9);
            Assert.Equal(0.5, PlanGeom.ClampSitHalf(-3.0), 9);
            Assert.Equal(10.0, PlanGeom.ClampSitHalf(10.0), 9);
            double w = 5.0, h = 0.0;
            PlanGeom.ClampSitPaper(ref w, ref h);
            Assert.Equal(20.0, w, 9);
            Assert.Equal(20.0, h, 9);
            w = 108.0; h = 104.0;
            PlanGeom.ClampSitPaper(ref w, ref h);
            Assert.Equal(108.0, w, 9);
            Assert.Equal(104.0, h, 9);
        }
    }
}
