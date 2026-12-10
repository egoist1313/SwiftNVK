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
        public void UpdateTakesEachCutsOwnAngle()
        {
            var cuts = new List<WellPlanNote.SeenCut>
            {
                new WellPlanNote.SeenCut { X = 0, Y = 0, Ang = Math.PI * 0.5, Number = "1" },
                new WellPlanNote.SeenCut { X = 10, Y = 0, Ang = 0.0, Number = "2" },
                new WellPlanNote.SeenCut { X = 100, Y = 100, Ang = 1.0, Number = "9" }
            };
            var dx = new double[2];
            var dy = new double[2];
            var num = new string[2];
            int hit = WellPlanNote.AssignCuts(
                new double[] { 0.2, 10.4 }, new double[] { -0.1, 0.3 }, cuts, dx, dy, num);
            Assert.Equal(2, hit);
            Assert.Equal("1", num[0]);
            Assert.Equal(0.0, dx[0], 6);
            Assert.Equal(1.0, dy[0], 6);
            Assert.Equal("2", num[1]);
            Assert.Equal(1.0, dx[1], 6);
            Assert.Equal(0.0, dy[1], 6);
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
        public void SplitScaleKeepsTheFullWidthAndSeparatesTheSides()
        {
            double kNeg, kPos;
            WellPlanNote.SplitScale(1.0, 1.0, 2.0, 0.0, 5, 3, out kNeg, out kPos);
            Assert.Equal(1.0, kNeg, 9);
            Assert.Equal(1.0, kPos, 9);
            WellPlanNote.SplitScale(1.0, 1.0, 2.10, 0.15, 5, 3, out kNeg, out kPos);
            double againN, againP;
            WellPlanNote.SplitScale(1.0, 1.0, 2.10, 0.15, 5, 3, out againN, out againP);
            Assert.Equal(kNeg, againN, 9);
            Assert.Equal(kPos, againP, 9);
            Assert.NotEqual(kNeg, kPos);
            Assert.Equal(2.10, 1.0 * kNeg + 1.0 * kPos, 6);
            Assert.True(Math.Abs(kNeg - kPos) >= 0.03);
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
        public void SectionCutUsesTheChordAtTheWellNotTheOtherSide()
        {
            var own = Rect(-1.01, -1.01, 1.01, 1.01);
            var other = Rect(4.0, -1.665, 8.0, 1.665);
            var floors = new List<IList<WellPt>> { own, other };
            double left, right;
            Assert.True(WellPlanNote.ChordThrough(0, 0, 0, 1, floors, out left, out right));
            Assert.Equal(2.02, left + right, 3);
            Assert.True(left + right < 2.5);
            double wideL, wideR;
            Assert.True(WellPlanNote.ChordThrough(6, 0, 0, 1, floors, out wideL, out wideR));
            Assert.Equal(3.33, wideL + wideR, 3);
            var berm = new List<IList<WellPt>> { Rect(-1.56, -1.56, 1.56, 1.56) };
            double bL, bR;
            Assert.True(WellPlanNote.ChordThrough(0, 0, 0, 5, berm, out bL, out bR));
            double fL = 0.80, fR = 0.30, sL = 0.2, sR = 0.2;
            WellPlanNote.ApplyCut(ref fL, ref fR, ref sL, ref sR, 2.0, left, right, bL, bR);
            Assert.Equal(2.02, fL + fR, 3);
            Assert.Equal(3.12, fL + fR + (sL + sR) * 2.0, 3);
            Assert.NotEqual(3.33, fL + fR);
        }

        [Fact]
        public void SectionCutKeepsEachSideWhenTheChordIsMissing()
        {
            double left = 1.01, right = 0.71, sL = 0.2, sR = 0.25;
            WellPlanNote.ApplyCut(ref left, ref right, ref sL, ref sR, 2.0,
                double.NaN, double.NaN, double.NaN, double.NaN);
            Assert.Equal(1.01, left, 9);
            Assert.Equal(0.71, right, 9);
            Assert.Equal(0.2, sL, 9);
            Assert.Equal(0.25, sR, 9);
            Assert.False(WellPlanNote.ChordThrough(0, 0, 1, 0, new List<IList<WellPt>>
            {
                Rect(3, -1, 5, 1)
            }, out left, out right));
        }

        [Fact]
        public void SectionCutSlopesFollowAnAsymmetricChord()
        {
            var floor = Rect(-0.40, -2, 1.60, 2);
            var berm = Rect(-0.80, -3, 2.40, 3);
            double fL, fR, bL, bR;
            Assert.True(WellPlanNote.Chord(0, 0, 1, 0, floor, out fL, out fR));
            Assert.True(WellPlanNote.Chord(0, 0, 1, 0, berm, out bL, out bR));
            Assert.Equal(0.40, fL, 6);
            Assert.Equal(1.60, fR, 6);
            double left = 1, right = 1, sL = 0.5, sR = 0.5;
            WellPlanNote.ApplyCut(ref left, ref right, ref sL, ref sR, 2.0, fL, fR, bL, bR);
            Assert.Equal(0.40, left, 6);
            Assert.Equal(1.60, right, 6);
            Assert.Equal(0.20, sL, 6);
            Assert.Equal(0.40, sR, 6);
            double narrowL = 1, narrowR = 1, nL = 0.5, nR = 0.5;
            WellPlanNote.ApplyCut(ref narrowL, ref narrowR, ref nL, ref nR, 2.0, 1.2, 1.2, 0.5, 0.5);
            Assert.Equal(1.2, narrowL, 6);
            Assert.Equal(1.2, narrowR, 6);
            Assert.Equal(0.0, nL, 9);
            Assert.Equal(0.0, nR, 9);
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

        [Fact]
        public void SizeToleranceMovesThePitAndTheMeasuredSideIsTheFact()
        {
            var berm = Rect(-3, -2, 3, 2);
            var floor = Rect(-1.5, -1, 1.5, 1);
            floor[0] = new WellPt(floor[0].X, floor[0].Y, 12.5);
            var bottom = Rect(-1.5, -1, 1.5, 1);
            bottom[0] = new WellPt(bottom[0].X, bottom[0].Y, 12.5);
            var before = WellPlanNote.FactsOf(berm, floor, 1, 0, 0, 1, 0.15, 5);
            var shape = new WellPitShape
            {
                Berm = berm,
                Berms = new List<List<WellPt>> { berm },
                Outer = floor,
                Inner = Rect(-0.5, -0.4, 0.5, 0.4),
                Bottoms = new List<List<WellPt>> { bottom },
                SlopeRays = new List<WellPt[]>
                {
                    new[] { new WellPt(-1.5, -1, 12.5), new WellPt(-3, -2, 4) }
                },
                Section = new List<WellPt> { new WellPt(9, 8, 7) },
                Faces = new List<WellPt[]> { new[] { new WellPt(9, 9, 9) } },
                AlongHalf = 1.5,
                AcrossHalf = 1.0,
                InnerHalf = 0.5,
                BermAlong = 3.0,
                BermAcross = 2.0,
                Ax = 1,
                Ay = 0,
                Px = 0,
                Py = 1
            };
            double bermNeg, bermPos, floorNeg, floorPos;
            WellPlanNote.SplitScale(2, 2, before.FactLeft, 0.15, 5, WellPlanNote.SlotOf("left"), out bermNeg, out bermPos);
            WellPlanNote.SplitScale(1, 1, before.FactRight, 0.15, 5, WellPlanNote.SlotOf("right"), out floorNeg, out floorPos);
            Assert.NotEqual(bermNeg, bermPos);
            Assert.NotEqual(floorNeg, floorPos);
            double fa, fc, ba, bc, fn, fp;
            WellPlanNote.ApplyAsBuilt(shape, 0, 0, 0.15, 5, null, out fa, out fc, out ba, out bc, out fn, out fp);
            Assert.Equal(floorNeg, fn, 9);
            Assert.Equal(floorPos, fp, 9);
            Assert.Equal(before.FactTop / before.Top, ba, 9);
            Assert.Equal(before.FactLeft / before.Left, bc, 9);
            Assert.Equal(before.FactBottom / before.Bottom, fa, 9);
            Assert.Equal(before.FactRight / before.Right, fc, 9);
            var after = WellPlanNote.FactsOf(berm, floor, 1, 0, 0, 1, 0, 0);
            Assert.Equal(before.FactTop, after.Top, 6);
            Assert.Equal(before.FactLeft, after.Left, 6);
            Assert.Equal(before.FactBottom, after.Bottom, 6);
            Assert.Equal(before.FactRight, after.Right, 6);
            Assert.Equal(3.0 * ba, berm[2].X, 6);
            Assert.Equal(2.0 * bermPos, berm[2].Y, 6);
            Assert.Equal(-2.0 * bermNeg, berm[0].Y, 6);
            Assert.Equal(-1.5 * fa, floor[0].X, 6);
            Assert.Equal(-1.0 * floorNeg, floor[0].Y, 6);
            Assert.Equal(12.5, floor[0].Z, 9);
            Assert.Equal(floor[0].X, bottom[0].X, 6);
            Assert.Equal(floor[0].Y, bottom[0].Y, 6);
            Assert.Equal(12.5, bottom[0].Z, 9);
            Assert.Equal(-0.5 * fa, shape.Inner[0].X, 6);
            Assert.Equal(-0.4 * floorNeg, shape.Inner[0].Y, 6);
            Assert.Equal(floor[0].X, shape.SlopeRays[0][0].X, 6);
            Assert.Equal(floor[0].Y, shape.SlopeRays[0][0].Y, 6);
            Assert.Equal(12.5, shape.SlopeRays[0][0].Z, 9);
            Assert.Equal(berm[0].X, shape.SlopeRays[0][1].X, 6);
            Assert.Equal(berm[0].Y, shape.SlopeRays[0][1].Y, 6);
            Assert.Equal(4.0, shape.SlopeRays[0][1].Z, 9);
            Assert.Equal(9, shape.Section[0].X, 9);
            Assert.Equal(8, shape.Section[0].Y, 9);
            Assert.Equal(7, shape.Section[0].Z, 9);
            Assert.Equal(9, shape.Faces[0][0].X, 9);
            Assert.Equal(1.5 * fa, shape.AlongHalf, 9);
            Assert.Equal(1.0 * fc, shape.AcrossHalf, 9);
            Assert.Equal(0.5 * fa, shape.InnerHalf, 9);
            Assert.Equal(3.0 * ba, shape.BermAlong, 9);
            Assert.Equal(2.0 * bc, shape.BermAcross, 9);
            double chordL, chordR;
            Assert.True(WellPlanNote.Chord(0, 0, 0, 1, floor, out chordL, out chordR));
            Assert.Equal(before.FactRight, chordL + chordR, 6);
            Assert.True(Math.Abs(chordL - chordR) > 0.02);
            Assert.True(Math.Abs(chordL + chordR - 3.33) > 0.5);
            var rolledAgain = WellPlanNote.FactsOf(berm, floor, 1, 0, 0, 1, 0.15, 5);
            Assert.Equal(after.Top, rolledAgain.Top, 6);
            Assert.True(Math.Abs(rolledAgain.FactTop - rolledAgain.Top) > 1e-6
                || Math.Abs(rolledAgain.FactLeft - rolledAgain.Left) > 1e-6
                || Math.Abs(rolledAgain.FactBottom - rolledAgain.Bottom) > 1e-6
                || Math.Abs(rolledAgain.FactRight - rolledAgain.Right) > 1e-6);
        }

        [Fact]
        public void ZeroSizeToleranceLeavesThePitGeometry()
        {
            var berm = Rect(10, 20, 16, 24);
            berm[0] = new WellPt(10, 20, 4);
            var floor = Rect(11, 21, 15, 23);
            var shape = new WellPitShape
            {
                Berm = berm,
                Outer = floor,
                AlongHalf = 2,
                AcrossHalf = 1,
                BermAlong = 3,
                BermAcross = 2,
                Ax = 1,
                Ay = 0,
                Px = 0,
                Py = 1
            };
            double fa, fc, ba, bc, fn, fp;
            WellPlanNote.ApplyAsBuilt(shape, 13, 22, 0, 5, null, out fa, out fc, out ba, out bc, out fn, out fp);
            Assert.Equal(1, fn, 9);
            Assert.Equal(1, fp, 9);
            Assert.Equal(1, fa, 9);
            Assert.Equal(1, fc, 9);
            Assert.Equal(1, ba, 9);
            Assert.Equal(1, bc, 9);
            Assert.Equal(10, berm[0].X, 9);
            Assert.Equal(20, berm[0].Y, 9);
            Assert.Equal(4, berm[0].Z, 9);
            Assert.Equal(15, floor[2].X, 9);
            Assert.Equal(23, floor[2].Y, 9);
            Assert.Equal(2, shape.AlongHalf, 9);
            Assert.Equal(2, shape.BermAcross, 9);
        }
    }
}
