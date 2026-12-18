using System;
using System.Collections.Generic;
using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class TrenchGeomTests
    {
        static SectionGeom G()
        {
            var hit = new StationHit { Station = 10, Invert = 100, Diam = 0.3 };
            return SectionGeom.From(hit, new SectionConfig { Bedding = 0.1, ThkZash = 0.3, Joint = JointType.Socket }, 102.0);
        }

        [Fact]
        public void XAtBottomIsHalfWidth()
        {
            var g = G();
            Assert.Equal(g.TrenchW * 0.5, TrenchGeom.XAt(g, 0.5, g.Elev.TrenchBottom), 6);
        }

        [Fact]
        public void XGrowsWithSlope()
        {
            var g = G();
            double xBot = TrenchGeom.XAt(g, 0.5, g.Elev.TrenchBottom);
            double xTop = TrenchGeom.XTop(g, 0.5);
            Assert.True(xTop > xBot);
            Assert.Equal(xBot + 0.5 * (g.Elev.Surface - g.Elev.TrenchBottom), xTop, 6);
        }

        [Fact]
        public void OshTwoMetersBelowFloor()
        {
            var g = G();
            Assert.Equal(97.0, TrenchGeom.Osh(g.Elev), 6);
        }

        [Fact]
        public void EarthOutlineWithoutSamplesIsTrapezoid()
        {
            var g = G();
            var poly = TrenchGeom.EarthOutline(g, 0.5);
            Assert.Equal(4, poly.Count);
            Assert.Equal(-TrenchGeom.XTop(g, 0.5), poly[0].X, 6);
            Assert.Equal(g.Elev.Surface, poly[0].Z, 6);
            Assert.Equal(-TrenchGeom.HalfBottom(g), poly[1].X, 6);
            Assert.Equal(g.Elev.TrenchBottom, poly[1].Z, 6);
        }

        [Fact]
        public void EarthOutlineVerticalWhenMZero()
        {
            var g = G();
            g.SurfPts = new System.Collections.Generic.List<SurfPt>
            {
                new SurfPt(-3, 103),
                new SurfPt(0, 102),
                new SurfPt(3, 101)
            };
            var poly = TrenchGeom.EarthOutline(g, 0.0);
            double b = TrenchGeom.HalfBottom(g);
            Assert.Equal(4, poly.Count);
            Assert.Equal(-b, poly[0].X, 6);
            Assert.Equal(-b, poly[1].X, 6);
            Assert.Equal(b, poly[2].X, 6);
            Assert.Equal(b, poly[3].X, 6);
        }

        [Fact]
        public void BackfillDrawPolyInsertsTinMids()
        {
            var g = G();
            g.SurfPts = new System.Collections.Generic.List<SurfPt>
            {
                new SurfPt(-3, 103),
                new SurfPt(-0.2, 102.4),
                new SurfPt(0.2, 102.2),
                new SurfPt(3, 101)
            };
            var box = TrenchGeom.BackfillOutline(g, 0.0);
            var draw = TrenchGeom.BackfillDrawPoly(g, 0.0);
            Assert.Equal(4, box.Count);
            Assert.True(draw.Count > box.Count);
            Assert.Contains(draw, p => Math.Abs(p.X + 0.2) < 1e-9);
            Assert.Contains(draw, p => Math.Abs(p.X - 0.2) < 1e-9);
        }

        [Fact]
        public void EarthOutlineBrovkaUsesSurfAtXTop()
        {
            var g = G();
            g.SurfPts = new System.Collections.Generic.List<SurfPt>
            {
                new SurfPt(-3, 103),
                new SurfPt(0, 102),
                new SurfPt(3, 101)
            };
            var poly = TrenchGeom.EarthOutline(g, 0.5);
            double xTop = TrenchGeom.XTop(g, 0.5);
            Assert.Equal(-xTop, poly[0].X, 6);
            Assert.Equal(TrenchGeom.SurfZAt(g, -xTop), poly[0].Z, 6);
            Assert.Equal(xTop, poly[3].X, 6);
        }

        [Fact]
        public void GapSurfaceOnlyOnL2L3L4()
        {
            Assert.False(TrenchGeom.GapSurface(1));
            Assert.True(TrenchGeom.GapSurface(2));
            Assert.True(TrenchGeom.GapSurface(3));
            Assert.True(TrenchGeom.GapSurface(4));
            Assert.False(TrenchGeom.GapSurface(5));
        }

        [Fact]
        public void SurfaceWingsGapAtTrenchWall()
        {
            var g = G();
            g.SurfPts = new System.Collections.Generic.List<SurfPt>
            {
                new SurfPt(-3, 103),
                new SurfPt(0, 102),
                new SurfPt(3, 101)
            };
            List<CsPt> left, right;
            TrenchGeom.SurfaceWings(g, false, 0.5, out left, out right);
            double xTop = TrenchGeom.XTop(g, 0.5);
            Assert.True(left.Count >= 2);
            Assert.True(right.Count >= 2);
            Assert.Equal(-xTop, left[left.Count - 1].X, 6);
            Assert.Equal(xTop, right[0].X, 6);
            foreach (var p in left) Assert.True(p.X <= -xTop + 1e-9);
            foreach (var p in right) Assert.True(p.X >= xTop - 1e-9);
        }

        [Fact]
        public void SurfaceLineRawIsL6PlusPavement()
        {
            var hit = new StationHit { Station = 10, Invert = 100, Diam = 0.3 };
            var g = SectionGeom.From(hit, new SectionConfig { Bedding = 0.1, ThkZash = 0.3 }, 102.0, pav: 1.02);
            g.SurfPts = new System.Collections.Generic.List<SurfPt>
            {
                new SurfPt(-3, 102),
                new SurfPt(0, 102),
                new SurfPt(3, 102)
            };
            var l6 = TrenchGeom.SurfaceLine(g, false);
            var l0 = TrenchGeom.SurfaceLine(g, true);
            Assert.Equal(3, l6.Count);
            Assert.Equal(102.0, l6[1].Z, 6);
            Assert.Equal(103.02, l0[1].Z, 6);
            Assert.Equal(1.02, l0[1].Z - l6[1].Z, 6);
        }

        [Fact]
        public void PavementPolyEmptyWithoutThickness()
        {
            var g = G();
            Assert.Empty(TrenchGeom.PavementPoly(g));
        }

        [Fact]
        public void ZashOutlineEmptyWhenL6BelowL2()
        {
            var hit = new StationHit { Station = 10, Invert = 100, Diam = 0.3 };
            var g = SectionGeom.From(hit, new SectionConfig { Bedding = 0.1, ThkZash = 0.3 }, 99.5, pav: 1.02);
            g.SurfPts = new System.Collections.Generic.List<SurfPt>
            {
                new SurfPt(-3, 99.5),
                new SurfPt(0, 99.5),
                new SurfPt(3, 99.5)
            };
            Assert.True(g.Elev.Surface < g.Elev.SandTop);
            Assert.Equal(g.Elev.SandTop, g.Elev.ZashTop, 6);
            Assert.Empty(TrenchGeom.ZashOutline(g, 0.5));
            Assert.Equal(g.Elev.SandTop, TrenchGeom.ZashZAt(g, 0.0), 6);
        }

        [Fact]
        public void ZashOutlineTopNotAboveLocalL6()
        {
            var g = G();
            g.SurfPts = new System.Collections.Generic.List<SurfPt>
            {
                new SurfPt(-3, 100.2),
                new SurfPt(0, 102.0),
                new SurfPt(3, 100.2)
            };
            var poly = TrenchGeom.ZashOutline(g, 0.5);
            Assert.True(poly.Count >= 3);
            double sand = g.Elev.SandTop;
            foreach (var p in poly)
            {
                if (Math.Abs(p.Z - sand) < 1e-9) continue;
                double earth = TrenchGeom.SurfZAt(g, p.X);
                Assert.True(p.Z <= earth + 1e-6);
                Assert.True(p.Z >= sand - 1e-9);
            }
        }

        [Fact]
        public void AsymmetricBottomUsesLeftAndRight()
        {
            var hit = new StationHit { Station = 10, Invert = 100, Diam = 0.3 };
            var cfg = new SectionConfig
            {
                Bedding = 0.1, ThkZash = 0.3, Joint = JointType.Socket,
                TrenchLeft = 0.80, TrenchRight = 0.30
            };
            var g = SectionGeom.From(hit, cfg, 102.0);
            Assert.Equal(0.80, g.TrenchLeft, 6);
            Assert.Equal(0.30, g.TrenchRight, 6);
            Assert.Equal(1.10, g.TrenchW, 6);
            var poly = TrenchGeom.EarthOutline(g, 0.0);
            Assert.Equal(-0.80, poly[1].X, 6);
            Assert.Equal(0.30, poly[2].X, 6);
            Assert.Equal(-0.80, poly[0].X, 6);
            Assert.Equal(0.30, poly[3].X, 6);
        }

        [Fact]
        public void OneSideSlopeKeepsOtherVertical()
        {
            var g = G();
            g.TrenchLeft = 0.45;
            g.TrenchRight = 0.45;
            var poly = TrenchGeom.EarthOutline(g, 0.0, 0.5);
            double h = g.Elev.Surface - g.Elev.TrenchBottom;
            Assert.Equal(-0.45, poly[0].X, 6);
            Assert.Equal(0.45 + 0.5 * h, poly[3].X, 6);
        }

        [Fact]
        public void BackfillDaylightMeetsCapOnTheSlope()
        {
            var g = new SectionGeom
            {
                Elev = new StationElevations(0, 100, 0.2, 0.1, 0, 105, 105, 0),
                SurfPts = new List<SurfPt> { new SurfPt(-10, 105), new SurfPt(10, 105) },
                FillPts = new List<SurfPt> { new SurfPt(-10, 101), new SurfPt(10, 101) }
            };
            double x, z;
            TrenchGeom.BackfillDaylight(g, 1.0, 100.0, 6.0, 105.0, out x, out z);
            Assert.Equal(2.0, x, 2);
            Assert.Equal(101.0, z, 2);
            Assert.Equal(101.0, TrenchGeom.BackfillZ(g, 0.0), 6);
            g.FillPts = null;
            TrenchGeom.BackfillDaylight(g, 1.0, 100.0, 6.0, 105.0, out x, out z);
            Assert.Equal(6.0, x, 6);
            Assert.Equal(105.0, z, 6);
            Assert.Equal(105.0, TrenchGeom.BackfillZ(g, 0.0), 6);
        }

        [Fact]
        public void WellFillBandsReachTheSurfaceAndStayEmptyWithoutIt()
        {
            var g = new SectionGeom
            {
                Elev = new StationElevations(0, 100, 0.2, 0.1, 0, 105, 105, 0),
                TrenchLeft = 1.0,
                TrenchRight = 1.0,
                SurfPts = new List<SurfPt> { new SurfPt(-10, 105), new SurfPt(10, 105) },
                FillPts = new List<SurfPt> { new SurfPt(-10, 101), new SurfPt(10, 101) }
            };
            g.Elev.SetDrawn(100, 100.1, 100.2, 100.4, 100.4, 105);
            var b = TrenchGeom.WellFillBands(g, 1.0, 0.5);
            Assert.True(b.Sand.Count >= 4);
            double sandTop = -1e9;
            double sandBot = 1e9;
            bool berm = false;
            for (int i = 0; i < b.Sand.Count; i++)
            {
                if (b.Sand[i].Z > sandTop) sandTop = b.Sand[i].Z;
                if (b.Sand[i].Z < sandBot) sandBot = b.Sand[i].Z;
                if (b.Sand[i].X < -5.5) berm = true;
            }
            Assert.True(sandTop > 104.5);
            Assert.InRange(sandBot, 99.9, 100.1);
            Assert.True(berm);
            Assert.Empty(b.SoilLeft);
            Assert.Empty(b.SoilRight);
            g.FillPts = null;
            b = TrenchGeom.WellFillBands(g, 1.0, 0.5);
            Assert.True(b.Sand.Count >= 4);
            g.SurfPts = null;
            b = TrenchGeom.WellFillBands(g, 1.0, 0.5);
            Assert.Empty(b.Sand);
            Assert.Empty(b.SoilLeft);
            Assert.Empty(b.SoilRight);
        }

        [Fact]
        public void SandPadMatchesBeddingAndHalfWidth()
        {
            var g = new SectionGeom
            {
                Elev = new StationElevations(0, 100, 0.2, 0.15, 0, 105, 105, 0),
                TrenchLeft = 1.2,
                TrenchRight = 1.2
            };
            var pad = TrenchGeom.SandPadOf(g, 0.7, 0.0);
            Assert.True(pad.Ok);
            Assert.Equal(0.7, pad.Half, 6);
            Assert.Equal(g.Elev.TrenchBottom, pad.Z0, 6);
            Assert.Equal(0.15, pad.Z1 - pad.Z0, 6);
            var fact = TrenchGeom.SandPadOf(g, 0.7, 0.0, 0.0, 0.22);
            Assert.True(fact.Ok);
            Assert.Equal(0.22, fact.Z1 - fact.Z0, 6);
            Assert.Equal(g.Elev.TrenchBottom + 0.15, fact.Z1, 6);
            var wide = TrenchGeom.SandPadOf(g, 5.0, 0.0);
            Assert.True(wide.Ok);
            Assert.Equal(1.2, wide.Half, 6);
            double top = g.Elev.SandTop;
            TrenchGeom.SeatOnPit(g.Elev, 0.22);
            Assert.Equal(top, g.Elev.SandTop, 6);
            Assert.Equal(top - 0.22, g.Elev.TrenchBottom, 6);
            var seated = TrenchGeom.SandPadOf(g, 0.7, 0.0, 0.0, 0.22);
            Assert.True(seated.Ok);
            Assert.Equal(g.Elev.TrenchBottom, seated.Z0, 6);
            Assert.Equal(g.Elev.SandTop, seated.Z1, 6);
            double designTop = g.Elev.SandTop;
            double designBot = g.Elev.TrenchBottom;
            TrenchGeom.SeatSand(g.Elev, designBot - 0.04, designTop + 0.03);
            Assert.Equal(designTop + 0.03, g.Elev.SandTop, 6);
            Assert.Equal(designBot - 0.04, g.Elev.TrenchBottom, 6);
            var spread = TrenchGeom.SandPadOf(g, 0.7, 0.0, 0.0, g.Elev.SandTop - g.Elev.TrenchBottom);
            Assert.Equal(g.Elev.TrenchBottom, spread.Z0, 6);
            Assert.Equal(g.Elev.SandTop, spread.Z1, 6);
        }

        [Fact]
        public void WellFillBandsCanStartAboveTheBedding()
        {
            var g = new SectionGeom
            {
                Elev = new StationElevations(0, 100, 0.2, 0.1, 0, 105, 105, 0),
                TrenchLeft = 1.0,
                TrenchRight = 1.0,
                SurfPts = new List<SurfPt> { new SurfPt(-10, 105), new SurfPt(10, 105) },
                FillPts = new List<SurfPt> { new SurfPt(-10, 101), new SurfPt(10, 101) }
            };
            g.Elev.SetDrawn(100, 100.1, 100.2, 100.4, 100.4, 105);
            var b = TrenchGeom.WellFillBands(g, 1.0, 1.0, 0.5, 0.10);
            Assert.True(b.Sand.Count >= 4);
            double sandBot = 1e9;
            double sandTop = -1e9;
            for (int i = 0; i < b.Sand.Count; i++)
            {
                if (b.Sand[i].Z < sandBot) sandBot = b.Sand[i].Z;
                if (b.Sand[i].Z > sandTop) sandTop = b.Sand[i].Z;
            }
            Assert.InRange(sandBot, 100.08, 100.15);
            Assert.True(sandTop > 104.5);
            Assert.Empty(b.SoilLeft);
            Assert.Empty(b.SoilRight);
        }

        [Fact]
        public void WellBackfillSkipsThePadAndTheShaft()
        {
            var g = new SectionGeom
            {
                Elev = new StationElevations(0, 100, 0.2, 0.15, 0, 105, 105, 0),
                TrenchLeft = 1.2,
                TrenchRight = 1.2,
                SurfPts = new List<SurfPt> { new SurfPt(-10, 105), new SurfPt(10, 105) }
            };
            g.Elev.SetDrawn(100, 100.15, 100.35, 100.55, 100.55, 105);
            var b = TrenchGeom.WellFillBands(g, 0.2, 0.2, 0.55, 0.15);
            Assert.True(b.Sand.Count >= 4);
            double sandBot = 1e9;
            for (int i = 0; i < b.Sand.Count; i++)
                if (b.Sand[i].Z < sandBot) sandBot = b.Sand[i].Z;
            Assert.InRange(sandBot, 100.14, 100.20);
            Assert.Single(b.SandHoles);
            double holeBot = 1e9, holeTop = -1e9, holeHalf = 0.0;
            var hole = b.SandHoles[0];
            for (int i = 0; i < hole.Count; i++)
            {
                if (hole[i].Z < holeBot) holeBot = hole[i].Z;
                if (hole[i].Z > holeTop) holeTop = hole[i].Z;
                double ax = Math.Abs(hole[i].X);
                if (ax > holeHalf) holeHalf = ax;
            }
            Assert.True(holeBot > 100.15);
            Assert.True(holeTop > 104.5);
            Assert.InRange(holeHalf, 0.40, 0.56);
        }

        [Fact]
        public void BackfillTakesTheWedgesBesideTheSandPad()
        {
            var g = new SectionGeom
            {
                Elev = new StationElevations(0, 100, 0.2, 0.15, 0, 105, 105, 0),
                TrenchLeft = 1.2,
                TrenchRight = 1.2,
                SurfPts = new List<SurfPt> { new SurfPt(-10, 105), new SurfPt(10, 105) }
            };
            g.Elev.SetDrawn(100, 100.15, 100.35, 100.55, 100.55, 105);
            var b = TrenchGeom.WellFillBands(g, 1.0, 1.0, 0.55, 0.15, 1.2, 0.15);
            Assert.True(Inside(b.Sand, -1.22, 100.05));
            Assert.True(Inside(b.Sand, 1.22, 100.05));
            Assert.False(Inside(b.Sand, 0.0, 100.05));
            Assert.True(Inside(b.Sand, 0.0, 101.0));
            double sandBot = 1e9;
            for (int i = 0; i < b.Sand.Count; i++)
                if (b.Sand[i].Z < sandBot) sandBot = b.Sand[i].Z;
            Assert.InRange(sandBot, 99.99, 100.01);

            var upright = TrenchGeom.WellFillBands(g, 0.0, 0.0, 0.55, 0.15, 1.2, 0.15);
            double flatBot = 1e9;
            for (int i = 0; i < upright.Sand.Count; i++)
                if (upright.Sand[i].Z < flatBot) flatBot = upright.Sand[i].Z;
            Assert.InRange(flatBot, 100.14, 100.20);
        }

        static bool Inside(List<CsPt> poly, double x, double z)
        {
            if (poly == null || poly.Count < 3) return false;
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                double zi = poly[i].Z;
                double zj = poly[j].Z;
                if ((zi > z) == (zj > z)) continue;
                double xi = poly[i].X;
                double xj = poly[j].X;
                double cross = (xj - xi) * (z - zi) / (zj - zi) + xi;
                if (x < cross) inside = !inside;
            }
            return inside;
        }
    }
}
