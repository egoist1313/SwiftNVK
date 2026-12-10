using System;
using System.Collections.Generic;
using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class WellPlanNoteTests
    {
        [Fact]
        public void SectionNumberIsTheWellNotTheStage()
        {
            Assert.Equal("Сечение 1-1", WellPlanNote.SectionTitle(1, false));
            Assert.Equal("Сечение 2-2", WellPlanNote.SectionTitle(2, false));
            Assert.Equal("Разрез 3-3", WellPlanNote.SectionTitle(3, true));
            Assert.DoesNotContain("Песок", WellPlanNote.SectionTitle(2, false));
            Assert.DoesNotContain("Колодец", WellPlanNote.SectionTitle(3, true));
            Assert.DoesNotContain("засыпк", WellPlanNote.SectionTitle(4, false));
        }

        [Fact]
        public void SquareIsThreeMetersOnTheWell()
        {
            var s = WellPlanNote.Square(10.0, 20.0, 3.0);
            Assert.Equal(4, s.Count);
            Assert.Equal(8.5, s[0].X, 6);
            Assert.Equal(18.5, s[0].Y, 6);
            Assert.Equal(11.5, s[2].X, 6);
            Assert.Equal(21.5, s[2].Y, 6);
        }

        [Fact]
        public void SituationRingRoundTrips()
        {
            var ring = new List<WellPt>
            {
                new WellPt(1.5, 2.25, 0),
                new WellPt(40, 2.25, 0),
                new WellPt(40, 30, 0),
                new WellPt(1.5, 30, 0)
            };
            string text = WellPlanNote.FormatRing(ring);
            var back = WellPlanNote.ParseRing(text);
            Assert.Equal(4, back.Count);
            Assert.Equal(1.5, back[0].X, 3);
            Assert.Equal(30, back[3].Y, 3);
            Assert.True(WellPlanNote.RingOk(back));
            Assert.False(WellPlanNote.RingOk(WellPlanNote.ParseRing("0,0;0.2,0;0.2,0.2")));
        }

        [Fact]
        public void TopAndLeftAreBermBottomAndRightAreFloor()
        {
            var berm = Rect(-3, -2, 3, 2);
            var floor = Rect(-1.5, -1, 1.5, 1);
            var dims = WellPlanNote.Sides(berm, floor, 1, 0, 0, 1, 1.0);
            var top = Find(dims, "top");
            var left = Find(dims, "left");
            var bottom = Find(dims, "bottom");
            var right = Find(dims, "right");
            Assert.True(top.Berm);
            Assert.True(left.Berm);
            Assert.False(bottom.Berm);
            Assert.False(right.Berm);
            Assert.Equal(6.0, top.Length, 3);
            Assert.Equal(4.0, left.Length, 3);
            Assert.Equal(3.0, bottom.Length, 3);
            Assert.Equal(2.0, right.Length, 3);
            Assert.Equal(3.0, top.DimY, 3);
            Assert.Equal(-4.0, left.DimX, 3);
            Assert.Equal(-3.0, bottom.DimY, 3);
            Assert.Equal(4.0, right.DimX, 3);
        }

        [Fact]
        public void CutLineCrossesTheBerm()
        {
            var berm = Rect(-4, -3, 4, 3);
            double x1, y1, x2, y2;
            WellPlanNote.CutSpan(1.0, 0.5, 0, 1, 9, berm, out x1, out y1, out x2, out y2);
            Assert.Equal(1.0, x1, 3);
            Assert.Equal(1.0, x2, 3);
            Assert.Equal(-3.0, y1, 3);
            Assert.Equal(3.0, y2, 3);
        }

        [Fact]
        public void SectionBlockScaleIsThePlanScale()
        {
            Assert.Equal(0.2, WellPlanNote.SectionPaperScale(200), 6);
            Assert.Equal(0.5, WellPlanNote.SectionPaperScale(500), 6);
            Assert.Equal(0.2, WellPlanNote.SectionPaperScale(0), 6);
            Assert.Equal(2.0, WellPlanNote.SectionArrowModel(0.2), 6);
            Assert.Equal(0.0, WellPlanNote.SectionInsertShift(5.6, 0.2), 6);
            Assert.Equal(0.0, WellPlanNote.SectionInsertShift(8.0, 0.2), 6);
            Assert.Equal(0.0, WellPlanNote.SectionInsertShift(2.31, 0.5), 6);
        }

        [Fact]
        public void SectionMarkIsTwoAndAHalfTheLocalWidth()
        {
            double ax, ay, bx, by;
            WellPlanNote.SectionMarkEnds(0, -3, 0, 3, out ax, out ay, out bx, out by);
            Assert.Equal(2.5, WellPlanNote.SectionWidthFactor, 6);
            Assert.Equal(0.0, ax, 6);
            Assert.Equal(0.0, bx, 6);
            Assert.Equal(-7.5, ay, 6);
            Assert.Equal(7.5, by, 6);
            Assert.Equal(0.0, (ay + by) * 0.5, 6);
        }

        [Fact]
        public void SharedTrenchCutsAcrossNotAlong()
        {
            double[] ax, ay, bx, by;
            Dirs(out ax, out ay, 201.5, 21.3, 290.9);
            Dirs(out bx, out by, 110.9);
            double tx, ty;
            Assert.True(WellPlanNote.SharedTrench(ax, ay, bx, by, out tx, out ty));
            double px, py;
            WellPlanNote.Rotate90(tx, ty, out px, out py);
            Assert.True(WellPlanNote.SectionParallel(px, py, Math.Cos(Rad(21.0)), Math.Sin(Rad(21.0))));
            Assert.False(WellPlanNote.SectionParallel(px, py, Math.Cos(Rad(291.5)), Math.Sin(Rad(291.5))));
            double nx, ny;
            Assert.False(WellPlanNote.SharedTrench(
                new[] { 1.0 }, new[] { 0.0 }, new[] { 0.0 }, new[] { 1.0 }, out nx, out ny));
        }

        static double Rad(double deg)
        {
            return deg * Math.PI / 180.0;
        }

        static void Dirs(out double[] x, out double[] y, params double[] deg)
        {
            x = new double[deg.Length];
            y = new double[deg.Length];
            for (int i = 0; i < deg.Length; i++)
            {
                x[i] = Math.Cos(Rad(deg[i]));
                y[i] = Math.Sin(Rad(deg[i]));
            }
        }

        [Fact]
        public void DoublePitSecondCutIsNinetyDegrees()
        {
            double rx, ry;
            WellPlanNote.Rotate90(0.6, 0.8, out rx, out ry);
            Assert.Equal(-0.8, rx, 6);
            Assert.Equal(0.6, ry, 6);
            Assert.True(WellPlanNote.SectionParallel(1, 0, -1, 0.1));
            Assert.True(WellPlanNote.SectionParallel(1, 0, 1, 0.3));
            Assert.False(WellPlanNote.SectionParallel(1, 0, 0, 1));
            Assert.False(WellPlanNote.SectionParallel(1, 0, 1, 1));
        }

        static PitSideDim Find(List<PitSideDim> dims, string side)
        {
            for (int i = 0; i < dims.Count; i++)
                if (dims[i].Side == side) return dims[i];
            return null;
        }

        static List<WellPt> Rect(double x0, double y0, double x1, double y1)
        {
            return new List<WellPt>
            {
                new WellPt(x0, y0, 0),
                new WellPt(x1, y0, 0),
                new WellPt(x1, y1, 0),
                new WellPt(x0, y1, 0)
            };
        }

        [Fact]
        public void FactLengthStaysInsideTheSizeTolerance()
        {
            Assert.Equal(6.0, WellPlanNote.FactLength(6.0, 0.0, 5, 21), 6);
            double a = WellPlanNote.FactLength(6.0, 0.15, 5, 21);
            double b = WellPlanNote.FactLength(6.0, 0.15, 5, 21);
            Assert.Equal(a, b, 9);
            Assert.InRange(a, 6.0 - 0.15, 6.0 + 0.15);
            Assert.NotEqual(a, WellPlanNote.FactLength(6.0, 0.15, 5, 22));
            Assert.Equal(3, WellPlanNote.SlotOf("right"));
        }

        [Fact]
        public void RectangleAreaIsTheProductOfTheFactSides()
        {
            var berm = Rect(-3, -2, 3, 2);
            var floor = Rect(-1.5, -1, 1.5, 1);
            var f = WellPlanNote.FactsOf(berm, floor, 1, 0, 0, 1, 0.15, 5);
            Assert.Equal(6.0, f.Top, 3);
            Assert.Equal(4.0, f.Left, 3);
            Assert.Equal(3.0, f.Bottom, 3);
            Assert.Equal(2.0, f.Right, 3);
            Assert.Equal(WellPlanNote.FactLength(6.0, 0.15, 5, 21), f.FactTop, 9);
            Assert.Equal(WellPlanNote.FactLength(4.0, 0.15, 5, 22), f.FactLeft, 9);
            Assert.Equal(WellPlanNote.FactLength(3.0, 0.15, 5, 23), f.FactBottom, 9);
            Assert.Equal(WellPlanNote.FactLength(2.0, 0.15, 5, 3), f.FactRight, 9);
            Assert.Equal(f.FactTop * f.FactLeft, f.Area(24.0, true), 6);
            Assert.Equal(f.FactBottom * f.FactRight, f.Area(6.0, false), 6);
        }

        [Fact]
        public void ZeroSizeToleranceKeepsTheDesignArea()
        {
            var f = WellPlanNote.FactsOf(Rect(-3, -2, 3, 2), Rect(-1.5, -1, 1.5, 1), 1, 0, 0, 1, 0, 5);
            Assert.Equal(24.0, f.Area(24.0, true), 6);
            Assert.Equal(6.0, f.Area(6.0, false), 6);
            Assert.Equal(1.0, f.BermScale, 9);
            Assert.Equal(1.0, f.FloorScale, 9);
        }

        [Fact]
        public void SectionAcrossUsesTheSameFactSidesAsThePlan()
        {
            var berm = Rect(-3, -2, 3, 2);
            var floor = Rect(-1.5, -1, 1.5, 1);
            var f = WellPlanNote.FactsOf(berm, floor, 1, 0, 0, 1, 0.15, 5);
            double left = 1.0, right = 1.0, slope = 0.5, depth = 2.0;
            WellPlanNote.FitAcross(ref left, ref right, ref slope, depth,
                PitPlanFacts.SideScale(f.FactRight, f.Right),
                PitPlanFacts.SideScale(f.FactLeft, f.Left));
            Assert.Equal(f.FactRight, left + right, 6);
            Assert.Equal(f.FactLeft, left + right + 2.0 * slope * depth, 6);
            Assert.InRange(left + right, 2.0 - 0.15, 2.0 + 0.15);
            Assert.InRange(left + right + 2.0 * slope * depth, 4.0 - 0.15, 4.0 + 0.15);
        }

        [Fact]
        public void SectionAcrossScalesItsOwnWidthByThePlanFactor()
        {
            double left = 1.25, right = 1.25, slope = 0.2, depth = 2.0;
            WellPlanNote.FitAcross(ref left, ref right, ref slope, depth, 2.10 / 2.0, 4.20 / 4.0);
            Assert.Equal(2.625, left + right, 6);
            Assert.Equal(3.465, left + right + 2.0 * slope * depth, 6);
        }

        [Fact]
        public void SectionAcrossKeepsDesignWhenTheFactorIsOne()
        {
            double left = 1.2, right = 1.3, slope = 0.2;
            WellPlanNote.FitAcross(ref left, ref right, ref slope, 3.0, 1.0, 1.0);
            Assert.Equal(1.2, left, 9);
            Assert.Equal(1.3, right, 9);
            Assert.Equal(0.2, slope, 9);
        }

        [Fact]
        public void OtherContourScalesByBothSides()
        {
            var f = WellPlanNote.FactsOf(Rect(-3, -2, 3, 2), Rect(-1.5, -1, 1.5, 1), 1, 0, 0, 1, 0.15, 9);
            double area = f.Area(10.0, true);
            double expect = 10.0 * (f.FactTop / f.Top) * (f.FactLeft / f.Left);
            Assert.Equal(expect, area, 6);
            Assert.NotEqual(f.FactTop * f.FactLeft, area);
        }
    }
}
