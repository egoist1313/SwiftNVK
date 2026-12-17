using System;
using System.Collections.Generic;
using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class WellAlbumTests
    {
        [Fact]
        public void SandVolumeIsPadAreaTimesThickness()
        {
            double area = 1.4 * 1.4;
            Assert.Equal(0.196, WellAlbum.SandVolume(area, 0.10), 3);
            Assert.Equal(0.0, WellAlbum.SandVolume(area, 0.0), 6);
        }

        [Fact]
        public void ExcavationIsPitPrismMinusTrench()
        {
            double prism = WellAlbum.PitPrism(10.0, 4.0, 2.0, 2.0);
            Assert.Equal(14.0, prism, 6);
            double net = WellAlbum.ExcavationVolume(10.0, 4.0, 2.0, 2.0, 1.0);
            Assert.Equal(12.0, net, 6);
            Assert.Equal(12.0 - 0.196, WellAlbum.BackfillVolume(net, 0.196), 3);
        }

        [Fact]
        public void TrenchAreaInsideBermIgnoresThePartOutside()
        {
            var berm = Square(-5, 5);
            var trench = new List<List<WellPt>>
            {
                new List<WellPt>
                {
                    new WellPt(0, -0.5, 0), new WellPt(8, -0.5, 0),
                    new WellPt(8, 0.5, 0), new WellPt(0, 0.5, 0)
                }
            };
            double a = WellAlbum.AreaInside(berm, trench, 0.25);
            Assert.InRange(a, 4.0, 6.0);
        }

        [Fact]
        public void SampleOnSandStaysInThePad()
        {
            var sand = Square(-0.7, 0.7);
            double x, y;
            Assert.True(WellAlbum.SamplePoint(sand, null, 42, out x, out y));
            Assert.True(WellPitGeom.PointInPoly(sand, x, y));
        }

        [Fact]
        public void SampleOnFloorMissesTheTrench()
        {
            var floor = Square(-2, 2);
            var trench = new List<List<WellPt>>
            {
                new List<WellPt>
                {
                    new WellPt(-2, -0.4, 0), new WellPt(2, -0.4, 0),
                    new WellPt(2, 0.4, 0), new WellPt(-2, 0.4, 0)
                }
            };
            double x, y;
            Assert.True(WellAlbum.SamplePoint(floor, trench, 7, out x, out y));
            Assert.True(WellPitGeom.PointInPoly(floor, x, y));
            Assert.False(WellPitGeom.PointInPoly(trench[0], x, y));
            Assert.True(System.Math.Abs(y) > 0.4);
        }

        [Fact]
        public void FactStaysInsideTheAmpAndRepeats()
        {
            double a = WellAlbum.Fact(203.70, 0.05, WellAlbum.SeedOf("1A2B"), 3);
            double b = WellAlbum.Fact(203.70, 0.05, WellAlbum.SeedOf("1A2B"), 3);
            Assert.Equal(a, b, 9);
            Assert.InRange(a, 203.65, 203.75);
            Assert.Equal(1.10, WellAlbum.Fact(1.10, 0.0, 5, 1), 6);
        }

        [Fact]
        public void SandThicknessFollowsThePitBottom()
        {
            double thick, bot;
            WellAlbum.SandFromBottom(0.10, 50.0, -0.04, 0.0, out thick, out bot);
            Assert.Equal(0.14, thick, 6);
            Assert.Equal(49.96, bot, 6);
            WellAlbum.SandFromBottom(0.10, 50.0, 0.04, 0.0, out thick, out bot);
            Assert.Equal(0.06, thick, 6);
            Assert.Equal(50.04, bot, 6);
            WellAlbum.SandFromBottom(0.10, 50.0, 0.40, 0.0, out thick, out bot);
            Assert.Equal(0.0, thick, 6);
            Assert.Equal(50.40, bot, 6);
            WellAlbum.SandFromBottom(0.10, 50.0, -0.08, 0.02, out thick, out bot);
            Assert.Equal(0.12, thick, 6);
            Assert.Equal(49.92, bot, 6);
            int seed = WellAlbum.FactSeed("1A2B", 3);
            Assert.Equal(seed, WellAlbum.FactSeed("1A2B", 3));
            double d1 = WellAlbum.Fact(0.0, 0.05, seed, 16);
            double d2 = WellAlbum.Fact(0.0, 0.05, seed, 16);
            Assert.Equal(d1, d2, 9);
            Assert.InRange(d1, -0.05, 0.05);
            WellAlbum.SandFromBottom(0.10, 50.0, d1, 0.05, out thick, out bot);
            Assert.Equal(50.0 + d1, bot, 9);
            Assert.Equal(0.10 - d1, thick, 9);
            double layerT, layerB, layerTop;
            WellAlbum.SandLayer(0.10, 50.0, -0.04, 0.03, 0.0, out layerT, out layerB, out layerTop);
            Assert.Equal(49.96, layerB, 6);
            Assert.Equal(50.13, layerTop, 6);
            Assert.Equal(0.17, layerT, 6);
            WellAlbum.SandLayer(0.10, 50.0, -0.08, 0.01, 0.02, out layerT, out layerB, out layerTop);
            Assert.Equal(49.92, layerB, 6);
            Assert.Equal(50.05, layerTop, 6);
            Assert.Equal(0.13, layerT, 6);
        }

        [Fact]
        public void AlbumLayoutsAreNotPipeSheets()
        {
            Assert.Equal(4, WellAlbum.LayoutNames.Length);
            Assert.Equal("Кол. песок", WellAlbum.LayoutNames[0]);
            Assert.Equal("Кол. разработка", WellAlbum.LayoutNames[1]);
            Assert.Equal("Кол. положение", WellAlbum.LayoutNames[2]);
            Assert.Equal("Кол. засыпка", WellAlbum.LayoutNames[3]);
            for (int i = 0; i < WellAlbum.LayoutNames.Length; i++)
            {
                string n = WellAlbum.LayoutNames[i];
                Assert.NotEqual("Разработка", n);
                Assert.NotEqual("Труба", n);
                Assert.NotEqual("Обратная засыпка", n);
                Assert.False(n.StartsWith("Песок"));
                Assert.False(n.StartsWith("Защитный слой"));
                Assert.False(WellAlbum.PlanLayerOn(i, "NVK-MH-HATCH-TR"));
                Assert.False(WellAlbum.PlanLayerOn(i, "NVK-MH-РАЗРАБОТКА"));
            }
            Assert.True(WellAlbum.PlanLayerOn(0, "NVK-MH-КОЛ-ПЕСОК"));
            Assert.False(WellAlbum.PlanLayerOn(1, "NVK-MH-КОЛ-ПЕСОК"));
            Assert.True(WellAlbum.PlanLayerOn(1, "NVK-MH-В-РАЗР"));
            Assert.False(WellAlbum.PlanLayerOn(1, "NVK-MH-В-ПЕСОК"));
            Assert.True(WellAlbum.PlanLayerOn(0, "NVK-MH-В-ПЕСОК"));
            Assert.False(WellAlbum.PlanLayerOn(0, "NVK-MH-В-РАЗР"));
            Assert.False(WellAlbum.PlanLayerOn(3, "NVK-MH-В-РАЗР"));
            Assert.True(WellAlbum.PlanLayerOn(3, "NVK-MH-PIT"));
            Assert.False(WellAlbum.PlanLayerOn(3, "NVK-MH-В-ПЕСОК"));
            Assert.Equal(ProfileKind.Pesok, WellAlbum.SheetKind(0));
            Assert.Equal(ProfileKind.Razrabotka, WellAlbum.SheetKind(1));
            Assert.Equal(ProfileKind.Truba, WellAlbum.SheetKind(2));
            Assert.Equal(ProfileKind.Zasypka, WellAlbum.SheetKind(3));
            string stamp = WellAlbum.StampLine(1, "3, 6", "К1");
            Assert.Contains("Исполнительный чертеж", stamp);
            Assert.DoesNotContain("Исполнительная схема", stamp);
            Assert.Contains("котлована", stamp);
            Assert.Contains("К1", stamp);
            Assert.Contains("3, 6", stamp);
            string marks = "сети %%СЕТЬ%%. Монтаж %%ОКОНЧ%% %%КОЛОДЦЫ%%.";
            Assert.Equal("сети К1. Монтаж колодца 5.", WellAlbum.ApplyWellMarks(marks, "К1", "5", 1));
            Assert.Equal("сети К1. Монтаж колодцев 3, 6.", WellAlbum.ApplyWellMarks(marks, "К1", "3, 6", 2));
            Assert.Equal("как было", WellAlbum.ApplyWellMarks("как было", "К1", "5", 1));
            Assert.Equal("сеть %%СЕТЬ%%", WellAlbum.ApplyWellMarks("сеть %%СЕТЬ%%", "", "5", 1));
            Assert.DoesNotContain("транш", stamp);
            Assert.DoesNotContain("%%", stamp);
            Assert.Contains("51872", WellAlbum.Boiler());
            Assert.Contains("СП 70", WellAlbum.Tolerance(2));
            Assert.Contains("Условные обозначения", WellAlbum.SignLegend(0));
            Assert.False(WellAlbum.PlanLayerOn(3, "NVK-MH-В-ЗАС"));
            Assert.True(WellAlbum.PlanLayerOn(3, "NVK-MH-ЗАСЫПКА"));
            Assert.False(WellAlbum.PlanLayerOn(3, "NVK-MH-КОЛ-ЗАС"));
            Assert.False(WellAlbum.PlanLayerOn(0, "NVK-MH-ЗАСЫПКА"));
            Assert.False(WellAlbum.PlanLayerOn(2, "NVK-MH-КОЛ-ЗАС"));
            Assert.False(WellAlbum.PlanLayerOn(2, "NVK-MH-КОЛ-Z"));
            Assert.True(WellAlbum.PlanLayerOn(0, "NVK-MH-SLOPE"));
            Assert.True(WellAlbum.PlanLayerOn(1, "NVK-MH-SLOPE"));
            Assert.True(WellAlbum.PlanLayerOn(2, "NVK-MH-SLOPE"));
            Assert.False(WellAlbum.PlanLayerOn(3, "NVK-MH-SLOPE"));
            Assert.True(WellAlbum.PlanLayerOn(0, "NVK-MH-BERM"));
            Assert.True(WellAlbum.PlanLayerOn(2, "NVK-MH-BERM"));
            Assert.False(WellAlbum.PlanLayerOn(0, WellAlbum.LayerBermBlue));
            Assert.False(WellAlbum.PlanLayerOn(3, "NVK-MH-BERM"));
            Assert.True(WellAlbum.PlanLayerOn(3, WellAlbum.LayerBermBlue));
            Assert.True(WellAlbum.PlanLayerOn(1, WellAlbum.LayerDim));
            Assert.True(WellAlbum.PlanLayerOn(3, WellAlbum.LayerSec));
            Assert.Equal(1000, WellAlbum.TableScale);
            Assert.Equal("Таблица координат характерных точек", WellAlbum.CharTableTitle);
            Assert.Equal("Таблица точек отбора проб", WellAlbum.SampTableTitle);
            Assert.Contains("К1", WellAlbum.TitleOf(0, "3, 6", "К1"));
            Assert.Contains("песчаного", WellAlbum.TitleOf(0, "3", "К1"));
            Assert.Contains("котлована", WellAlbum.TitleOf(1, "3", ""));
            Assert.Contains("положение", WellAlbum.TitleOf(2, "3", ""));
            Assert.Contains("засыпка", WellAlbum.TitleOf(3, "3", ""));
            for (int i = 0; i < 4; i++)
                Assert.True(WellAlbum.PlanLayerOn(i, WellAlbum.LayerAxis));
            Assert.True(WellAlbum.PlanLayerOn(0, WellAlbum.LayerWellDash));
            Assert.True(WellAlbum.PlanLayerOn(1, WellAlbum.LayerWellDash));
            Assert.False(WellAlbum.PlanLayerOn(2, WellAlbum.LayerWellDash));
            Assert.False(WellAlbum.PlanLayerOn(3, WellAlbum.LayerWellDash));
            Assert.False(WellAlbum.PlanLayerOn(0, WellAlbum.LayerWellSolid));
            Assert.False(WellAlbum.PlanLayerOn(1, WellAlbum.LayerWellSolid));
            Assert.True(WellAlbum.PlanLayerOn(2, WellAlbum.LayerWellSolid));
            Assert.False(WellAlbum.PlanLayerOn(3, WellAlbum.LayerWellSolid));
            Assert.True(WellAlbum.PlanLayerOn(0, WellAlbum.LayerSampSand));
            Assert.False(WellAlbum.PlanLayerOn(1, WellAlbum.LayerSampSand));
            Assert.False(WellAlbum.PlanLayerOn(2, WellAlbum.LayerSampSand));
            Assert.False(WellAlbum.PlanLayerOn(3, WellAlbum.LayerSampSand));
            Assert.False(WellAlbum.PlanLayerOn(0, WellAlbum.LayerSampPit));
            Assert.True(WellAlbum.PlanLayerOn(1, WellAlbum.LayerSampPit));
            Assert.False(WellAlbum.PlanLayerOn(2, WellAlbum.LayerSampPit));
            Assert.False(WellAlbum.PlanLayerOn(3, WellAlbum.LayerSampPit));
        }

        [Fact]
        public void PlanExtentKeepsThePitAndDropsSectionDimsAndFarDisks()
        {
            double[] xs = { 2338938.7 };
            double[] ys = { 477259.9 };
            Assert.Equal(WellAlbum.PlanExtentKind.Disk, WellAlbum.PlanExtentKindOf(WellAlbum.LayerHatchWell));
            Assert.Equal(WellAlbum.PlanExtentKind.Note, WellAlbum.PlanExtentKindOf(WellAlbum.LayerDim));
            Assert.Equal(WellAlbum.PlanExtentKind.Geom, WellAlbum.PlanExtentKindOf("NVK-MH-BERM"));
            Assert.True(WellAlbum.PlanExtentTakes(
                2338936.8, 477258.0, 2338940.6, 477261.8, WellAlbum.PlanExtentKind.Geom, xs, ys));
            Assert.True(WellAlbum.PlanExtentTakes(
                2338938.2, 477259.4, 2338939.2, 477260.4, WellAlbum.PlanExtentKind.Disk, xs, ys));
            Assert.True(WellAlbum.PlanExtentTakes(
                2338939.3, 477250.7, 2338942.4, 477258.4, WellAlbum.PlanExtentKind.Note, xs, ys));
            Assert.False(WellAlbum.PlanExtentTakes(
                2338931.4, 477264.8, 2338932.4, 477265.8, WellAlbum.PlanExtentKind.Disk, xs, ys));
            Assert.False(WellAlbum.PlanExtentTakes(
                2338975.1, 477273.6, 2338976.1, 477274.6, WellAlbum.PlanExtentKind.Disk, xs, ys));
            Assert.False(WellAlbum.PlanExtentTakes(
                2339030.6, 477212.2, 2339032.6, 477213.4, WellAlbum.PlanExtentKind.Note, xs, ys));
            Assert.True(WellAlbum.PlanExtentTakes(
                0, 0, 1, 1, WellAlbum.PlanExtentKind.Disk, new double[0], new double[0]));
            double[] twoX = { 2338938.7, 2339000.0 };
            double[] twoY = { 477259.9, 477259.9 };
            Assert.True(WellAlbum.PlanExtentTakes(
                2338999.0, 477259.0, 2339001.0, 477261.0, WellAlbum.PlanExtentKind.Geom, twoX, twoY));
        }

        [Fact]
        public void SampleShelfSitsOutsideTheRing()
        {
            var ring = Square(-2, 2);
            double tx, ty;
            WellAlbum.SampleShelf(0, 0, 1, 0, ring, WellAlbum.SampShelfOut, out tx, out ty);
            Assert.Equal(2.5, tx, 6);
            Assert.Equal(0.0, ty, 6);
            Assert.False(WellPitGeom.PointInPoly(ring, tx, ty));
            WellAlbum.SampleShelf(0, 0, 0, 0, ring, 0.5, out tx, out ty);
            Assert.Equal(0.0, tx, 6);
            Assert.Equal(2.5, ty, 6);
            var pad = new List<WellPt>
            {
                new WellPt(1.0, 0.7, 0), new WellPt(1.0, -0.7, 0),
                new WellPt(-1.0, -0.7, 0), new WellPt(-1.0, 0.7, 0)
            };
            double sideA, sideB;
            Assert.True(WellAlbum.RectSides(pad, out sideA, out sideB));
            Assert.Equal(1.4, sideA, 6);
            Assert.Equal(2.0, sideB, 6);
            Assert.Equal(0.28, WellAlbum.BoxVolume(sideA, sideB, 0.10), 6);
            Assert.Equal("т1", WellAlbum.SampleLabel(1));
            Assert.Equal("т12", WellAlbum.SampleLabel(12));
            int a = WellAlbum.SampleSeed("1A2B", 5, 0);
            Assert.Equal(a, WellAlbum.SampleSeed("1A2B", 5, 0));
            Assert.NotEqual(a, WellAlbum.SampleSeed("1A2B", 5, 1));
            Assert.NotEqual(a, WellAlbum.SampleSeed("1A2B", 9, 0));
        }

        [Fact]
        public void PrintedFormulaMatchesTheAreas()
        {
            Assert.Equal(4.84, WellAlbum.SandAreaFact(4.0, 2.0, 2.2), 6);
            var slice = new WellSlice
            {
                SBerm = 24, SBermGross = 24, BfTop = 20,
                SFloor = 6, SFloorGross = 6, SandBot = 5,
                SCapGross = 4, SandTop = 3, BfBot = 3,
                HExc = 1.5, HSand = 0.2, HBf = 1.1
            };
            WellAlbum.ScaleToPlanDims(slice, 1.1, 0.9);
            Assert.Equal(26.4, slice.SBermGross, 6);
            Assert.Equal(22.0, slice.BfTop, 6);
            Assert.Equal(5.4, slice.SFloor, 6);
            Assert.Equal(4.5, slice.SandBot, 6);
            Assert.Equal(3.6, slice.SCapGross, 6);
            Assert.Equal(2.7, slice.SandTop, 6);
            Assert.Equal(2.7, slice.BfBot, 6);
            Assert.Equal(1.5, slice.HExc, 6);
            Assert.Equal(0.2, slice.HSand, 6);
            Assert.Equal(1.1, slice.HBf, 6);
            string sand = WellAlbum.SandFormula(new[] { 2.0 }, new[] { 1.0 }, new[] { 0.50 });
            Assert.Contains("V=a*b*H=2,00*1,00*0,50", sand);
            Assert.Contains("=1,00 м3", sand);
            Assert.Contains("Объем песчаного основания", sand);
            string pit = WellAlbum.ExcavationFormula(
                new[] { 6.0 }, new[] { 1.0 }, new[] { 2.0 }, new[] { 2.0 });
            Assert.Contains("(6,00+2,00)/2*2,00", pit);
            Assert.Contains("8,00", pit);
            string lead = WellAlbum.LeaderRazr(6.46, 1.26, 4.0, 0.40, 1.85);
            Assert.Contains("Sбровка=6,46м2", lead);
            Assert.Contains("Sподошва=4,00м2", lead);
            Assert.DoesNotContain("−", lead);
            Assert.Contains("Hср=1,85м", lead);
            Assert.DoesNotContain("м2, м", lead);
            string sandLead = WellAlbum.LeaderSand(1.40, 1.60, 0.20);
            Assert.Contains("a=1,40м", sandLead);
            Assert.Contains("b=1,60м", sandLead);
            Assert.Contains("h=0,20м", sandLead);
            Assert.DoesNotContain("Sбровка", sandLead);
            Assert.DoesNotContain("Sподошва", sandLead);
            Assert.DoesNotContain("Hср", sandLead);
            Assert.DoesNotContain("Песок:", sandLead);
            Assert.DoesNotContain("Sоснования", sandLead);
            Assert.DoesNotContain("Sверх", sandLead);
            Assert.DoesNotContain("−", sandLead);
            Assert.DoesNotContain("Местный грунт:", sandLead);
            string soil = WellAlbum.LeaderZas(4.60, 0.79, 1.15, 6.46, 2.34);
            Assert.StartsWith("Местный грунт:", soil);
            Assert.Contains("Sосн=4,60м2", soil);
            Assert.Contains("Sбровка=6,46м2", soil);
            Assert.DoesNotContain("−", soil);
            Assert.Contains("Hср=1,15м", soil);
            string note = WellAlbum.WellSchemeNote(105.12, 102.40, 2.72, 0.58, 0.62);
            Assert.Equal("Д105,12\\PД102,40\\PH=2,72\\PД0,58\\PД0,62", note);
            var sandBox = WellAlbum.SandBox(2.40, 0.15);
            Assert.Equal(2.40, sandBox.Width, 6);
            Assert.Equal(0.15, sandBox.Height, 6);
            Assert.Equal(sandBox.Width, sandBox.Left + sandBox.Right, 6);
            var frame = WellAlbum.PitBoxOf(2.20, 2.00, 3.00, 1.80, 2.00);
            Assert.Equal(2.20, frame.Bot, 6);
            Assert.Equal(3.30, frame.Top, 6);
            Assert.Equal(1.80, frame.HeightL, 6);
            Assert.Equal(2.00, frame.HeightR, 6);
            var well = WellAlbum.WellBoxOf(0.58, 0.62, 2.40);
            Assert.Equal(1.20, well.Width, 6);
            Assert.Equal(2.40, well.Height, 6);
            Assert.DoesNotContain("Sпеска", soil);
            Assert.DoesNotContain("Hпеска", soil);
            Assert.DoesNotContain("Hбровка", soil);
            Assert.Equal("0,10\\XД0,12", WellAlbum.ThickDim(0.10, 0.12));
            Assert.Equal("0,00\\XД0,00", WellAlbum.ThickDim(-1.0, -0.05));
            Assert.DoesNotContain("−", sand);
            string back = WellAlbum.BackfillFormula(new[] { 5.0 }, new[] { 3.0 }, new[] { 1.0 });
            Assert.Contains("(5,00+3,00)/2*1,00", back);
            Assert.Contains("4,00", back);
            Assert.Contains("Объем обратной засыпки", back);
            Assert.Contains("∅1000", WellAlbum.PlasticLine(4, 1.0));
        }

        [Fact]
        public void SliceAreasDropTrenchFromPitAndWellFromSand()
        {
            var berm = Square(-4, 4);
            var floor = Square(-2, 2);
            var cap = Square(-3, 3);
            var trench = new List<List<WellPt>>
            {
                new List<WellPt>
                {
                    new WellPt(-4, -0.25, 0), new WellPt(4, -0.25, 0),
                    new WellPt(4, 0.25, 0), new WellPt(-4, 0.25, 0)
                }
            };
            var disk = WellPitGeom.DiskPoly(0, 0, 0.5, 0);
            var m = WellAlbum.Measure(
                berm, floor, cap, trench, disk,
                delegate(double x, double y) { return 103.0; },
                delegate(double x, double y) { return 100.2; },
                100.0, 0.10, 0.05);
            Assert.InRange(m.SBerm, 63.5, 64.5);
            Assert.InRange(m.SFloor, 15.5, 16.5);
            Assert.InRange(m.HExc, 2.95, 3.05);
            double well = System.Math.PI * 0.25;
            Assert.InRange(m.SandTop, 36.0 - well - 0.35, 36.0 - well + 0.35);
            Assert.InRange(m.SandBot, 16.0 - well - 0.35, 16.0 - well + 0.35);
            Assert.InRange(m.HSand, 0.18, 0.22);
            Assert.Equal(36.0, m.SCapGross, 3);
            Assert.InRange(m.SWellCap, 0.55, 1.05);
            Assert.InRange(m.SWellFloor, 0.55, 1.05);
            Assert.InRange(m.HSoilSand, 2.6, 3.0);
            Assert.InRange(m.HSoilBerm, 2.6, 3.0);
            Assert.True(m.BfTop < m.SBerm - 0.05);
            Assert.InRange(m.BfBot, m.SandTop - 0.4, m.SandTop + 0.4);
            Assert.InRange(m.HBf, 2.7, 2.9);
            Assert.Equal(4.0, WellAlbum.RoundedPrism(5.0, 3.0, 1.0), 6);
        }

        [Fact]
        public void SandSurfaceMissingDoesNotUseThePad()
        {
            var berm = Square(-4, 4);
            var floor = Square(-2, 2);
            var m = WellAlbum.Measure(
                berm, floor, null, null, null,
                delegate(double x, double y) { return 103.0; },
                null, 100.0, 0.20, 0.5);
            Assert.Equal(0.0, m.SCapGross, 6);
            Assert.Equal(0.0, m.SandTop, 6);
            Assert.Equal(0.0, m.HSand, 6);
            Assert.Equal(0.0, m.HSoilSand, 6);
        }

        static List<WellPt> Square(double a, double b)
        {
            return new List<WellPt>
            {
                new WellPt(a, a, 0), new WellPt(b, a, 0),
                new WellPt(b, b, 0), new WellPt(a, b, 0)
            };
        }
    }
}
