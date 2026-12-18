using System;
using System.Collections.Generic;
using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class WellPitGeomTests
    {
        static WellPitInput Well()
        {
            return new WellPitInput
            {
                Name = "К1",
                X = 100,
                Y = 200,
                Rim = 105,
                Sump = 100,
                Diam = 1.50,
                Height = 5.0,
                AxisX = 1,
                AxisY = 0
            };
        }

        static WellPitCfg Cfg()
        {
            return new WellPitCfg
            {
                TrenchGap = 0.50,
                SlopeM = 1.00,
                Bedding = 0.0
            };
        }

        [Fact]
        public void RadiusIsHalfDiameter()
        {
            Assert.Equal(0.75, WellPitGeom.Radius(Well()), 6);
        }

        [Fact]
        public void PitBottomIsSumpMinusBedding()
        {
            var w = Well();
            var c = Cfg();
            c.Bedding = 0.15;
            c.SlopeM = 0.0;
            var s = WellPitGeom.Build(w, c, (x, y) => 105.0);
            Assert.Equal(w.Sump - 0.15, s.Outer[0].Z, 6);
            Assert.Equal(w.Sump, s.Shaft[0].Z, 6);
            Assert.True(s.Bottoms != null && s.Bottoms.Count == 1 && s.Bottoms[0].Count >= 3);
            Assert.Equal(w.Sump - 0.15, s.Bottoms[0][0].Z, 6);
        }

        [Fact]
        public void SlopeRaysRunFromSoleToBerm()
        {
            var s = WellPitGeom.Build(Well(), Cfg(), (x, y) => 105.0);
            Assert.True(s.SlopeRays != null && s.SlopeRays.Count >= 4);
            var ray = s.SlopeRays[0];
            Assert.Equal(2, ray.Length);
            Assert.Equal(100.0, ray[0].Z, 6);
            Assert.Equal(105.0, ray[1].Z, 3);
        }

        [Fact]
        public void PipeThroughJoinsAtWellAxisFromBerm()
        {
            var w = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100 };
            var berm = SquareBerm(5);
            var pipe = new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 20, Y1 = 0, Invert0 = 99.5, Invert1 = 99.4, Diam = 0.3 };
            List<WellPt> through, toWell;
            Assert.True(WellPitGeom.PipeLines(w, pipe, berm, 0.30, 0.30, out through, out toWell));
            Assert.Equal(0.0, through[2].X, 6);
            Assert.Equal(0.0, through[2].Y, 6);
            Assert.True(through[0].X > 4.5);
            bool onCircle = false;
            for (int i = 0; i < toWell.Count; i++)
            {
                double d = Math.Sqrt(toWell[i].X * toWell[i].X + toWell[i].Y * toWell[i].Y);
                if (Math.Abs(d - 0.5) < 0.02) onCircle = true;
            }
            Assert.True(onCircle);
            bool hitsCenter = false;
            for (int i = 0; i < toWell.Count; i++)
                if (Math.Abs(toWell[i].X) < 0.02 && Math.Abs(toWell[i].Y) < 0.02) hitsCenter = true;
            Assert.False(hitsCenter);
        }

        [Fact]
        public void WideTrenchCutsWellOutOfRectangle()
        {
            var w = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100 };
            var berm = SquareBerm(5);
            var pipe = new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 20, Y1 = 0, Invert0 = 99.5, Invert1 = 99.4, Diam = 0.3 };
            List<WellPt> through, toWell;
            Assert.True(WellPitGeom.PipeLines(w, pipe, berm, 0.80, 0.80, out through, out toWell));
            bool hitsCenter = false, hasTop = false, hasBot = false, arcInTrench = false;
            for (int i = 0; i < toWell.Count; i++)
            {
                if (Math.Abs(toWell[i].X) < 0.02 && Math.Abs(toWell[i].Y) < 0.02) hitsCenter = true;
                if (Math.Abs(toWell[i].X) < 0.05 && Math.Abs(toWell[i].Y - 0.5) < 0.05) hasTop = true;
                if (Math.Abs(toWell[i].X) < 0.05 && Math.Abs(toWell[i].Y + 0.5) < 0.05) hasBot = true;
                double d = Math.Sqrt(toWell[i].X * toWell[i].X + toWell[i].Y * toWell[i].Y);
                if (Math.Abs(d - 0.5) < 0.04 && toWell[i].X > 0.2) arcInTrench = true;
            }
            Assert.False(hitsCenter);
            Assert.True(hasTop);
            Assert.True(hasBot);
            Assert.True(arcInTrench);
        }

        [Fact]
        public void OverlappingWideTrenchesUnionDropsSharedEdge()
        {
            var w = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100 };
            var berm = SquareBerm(5);
            var pipes = new List<WellPipeSeg>
            {
                new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 20, Y1 = 0, Invert0 = 99.5, Diam = 0.3 },
                new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 0, Y1 = 20, Invert0 = 99.5, Diam = 0.3 }
            };
            var hw = new List<double> { 0.80, 0.80 };
            var loops = WellPitGeom.UnionTrenches(w, berm, pipes, hw, hw);
            Assert.True(loops.Count >= 1);
            bool sharedAxis = false;
            bool hasWellArc = false;
            bool hitsCenter = false;
            int onInternal = 0;
            for (int k = 0; k < loops.Count; k++)
            {
                var pts = loops[k].Pts;
                int nSeg = loops[k].Closed ? pts.Count : pts.Count - 1;
                for (int i = 0; i < pts.Count; i++)
                {
                    var a = pts[i];
                    if (Math.Abs(a.X) < 0.02 && Math.Abs(a.Y) < 0.02) hitsCenter = true;
                    double da = Math.Sqrt(a.X * a.X + a.Y * a.Y);
                    if (Math.Abs(da - 0.5) < 0.06) hasWellArc = true;
                    if (OnXY(a, 0, 0.4, 0.08)) onInternal++;
                    if (i >= nSeg) continue;
                    var b = pts[(i + 1) % pts.Count];
                    if (CollinearThroughOrigin(a, b)) sharedAxis = true;
                }
            }
            Assert.False(hitsCenter);
            Assert.True(hasWellArc);
            Assert.False(sharedAxis);
            Assert.True(onInternal == 0);
        }

        [Fact]
        public void OppositeWideTrenchesMakeWellHoleAndLongSides()
        {
            var w = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100 };
            var berm = SquareBerm(5);
            var pipes = new List<WellPipeSeg>
            {
                new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 20, Y1 = 0, Invert0 = 99.5, Diam = 0.3 },
                new WellPipeSeg { X0 = 0, Y0 = 0, X1 = -20, Y1 = 0, Invert0 = 99.5, Diam = 0.3 }
            };
            var hw = new List<double> { 0.80, 0.80 };
            var loops = WellPitGeom.UnionTrenches(w, berm, pipes, hw, hw);
            bool hole = false, hitsCenter = false, hasTop = false, hasBot = false, span = false;
            for (int k = 0; k < loops.Count; k++)
            {
                var pts = loops[k].Pts;
                double minD = 1e9, maxD = -1e9, minX = 1e9, maxX = -1e9;
                for (int i = 0; i < pts.Count; i++)
                {
                    var p = pts[i];
                    if (Math.Abs(p.X) < 0.02 && Math.Abs(p.Y) < 0.02) hitsCenter = true;
                    double d = Math.Sqrt(p.X * p.X + p.Y * p.Y);
                    if (d < minD) minD = d;
                    if (d > maxD) maxD = d;
                    if (p.X < minX) minX = p.X;
                    if (p.X > maxX) maxX = p.X;
                    if (Math.Abs(p.Y - 0.8) < 0.12 && Math.Abs(p.X) > 4) hasTop = true;
                    if (Math.Abs(p.Y + 0.8) < 0.12 && Math.Abs(p.X) > 4) hasBot = true;
                }
                if (loops[k].Closed && pts.Count >= 20 && minD > 0.4 && maxD < 0.6) hole = true;
                if (maxX - minX > 8) span = true;
            }
            Assert.False(hitsCenter);
            Assert.True(hole);
            Assert.True(hasTop);
            Assert.True(hasBot);
            Assert.True(span);
        }

        [Fact]
        public void NarrowTrenchesDoNotInventCenterJoin()
        {
            var w = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100 };
            var berm = SquareBerm(5);
            var pipes = new List<WellPipeSeg>
            {
                new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 20, Y1 = 0, Invert0 = 99.5, Diam = 0.3 },
                new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 0, Y1 = 20, Invert0 = 99.5, Diam = 0.3 }
            };
            var hw = new List<double> { 0.30, 0.30 };
            var loops = WellPitGeom.UnionTrenches(w, berm, pipes, hw, hw);
            Assert.True(loops.Count >= 2);
            bool hitsCenter = false;
            for (int k = 0; k < loops.Count; k++)
            {
                var pts = loops[k].Pts;
                for (int i = 0; i < pts.Count; i++)
                    if (Math.Abs(pts[i].X) < 0.02 && Math.Abs(pts[i].Y) < 0.02) hitsCenter = true;
            }
            Assert.False(hitsCenter);
        }

        [Fact]
        public void TrenchRectStopsAtBerm()
        {
            var w = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100 };
            var berm = SquareBerm(5);
            var pipe = new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 20, Y1 = 0, Invert0 = 99.5, Diam = 0.3 };
            List<WellPt> rect;
            Assert.True(WellPitGeom.TrenchRect(w, pipe, berm, 0.30, 0.30, out rect));
            double maxX = -1e9;
            for (int i = 0; i < rect.Count; i++)
                if (rect[i].X > maxX) maxX = rect[i].X;
            Assert.True(maxX < 5.2);
            Assert.True(maxX > 4.5);
        }

        [Fact]
        public void RedUnionGoesThroughWellWithoutHole()
        {
            var w = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100 };
            var berm = SquareBerm(5);
            var pipes = new List<WellPipeSeg>
            {
                new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 20, Y1 = 0, Invert0 = 99.5, Diam = 0.3 },
                new WellPipeSeg { X0 = 0, Y0 = 0, X1 = -20, Y1 = 0, Invert0 = 99.5, Diam = 0.3 }
            };
            var hw = new List<double> { 0.80, 0.80 };
            var blue = WellPitGeom.UnionTrenches(w, berm, pipes, hw, hw);
            var rects = new List<List<WellPt>>();
            for (int i = 0; i < pipes.Count; i++)
            {
                List<WellPt> r;
                Assert.True(WellPitGeom.TrenchRect(w, pipes[i], berm, 0.80, 0.80, out r));
                rects.Add(r);
            }
            var red = WellPitGeom.UnionRects(rects, 99.5);
            bool blueHole = false, redHole = false;
            for (int k = 0; k < blue.Count; k++)
            {
                if (!blue[k].Closed || blue[k].Pts.Count < 20) continue;
                double minD = 1e9, maxD = -1e9;
                for (int i = 0; i < blue[k].Pts.Count; i++)
                {
                    double d = Math.Sqrt(blue[k].Pts[i].X * blue[k].Pts[i].X + blue[k].Pts[i].Y * blue[k].Pts[i].Y);
                    if (d < minD) minD = d;
                    if (d > maxD) maxD = d;
                }
                if (minD > 0.4 && maxD < 0.6) blueHole = true;
            }
            for (int k = 0; k < red.Count; k++)
            {
                if (!red[k].Closed || red[k].Pts.Count < 20) continue;
                double minD = 1e9, maxD = -1e9;
                for (int i = 0; i < red[k].Pts.Count; i++)
                {
                    double d = Math.Sqrt(red[k].Pts[i].X * red[k].Pts[i].X + red[k].Pts[i].Y * red[k].Pts[i].Y);
                    if (d < minD) minD = d;
                    if (d > maxD) maxD = d;
                }
                if (minD > 0.4 && maxD < 0.6) redHole = true;
            }
            Assert.True(blueHole);
            Assert.False(redHole);
            Assert.True(WellPitGeom.PointInPoly(rects[0], 0, 0) || red.Count >= 1);
        }

        [Fact]
        public void OverlappingPitsUnionToOneBottom()
        {
            var cfg = new WellPitCfg { TrenchGap = 0.50, SlopeM = 0.0, Bedding = 0.0 };
            var a = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            var b = new WellPitInput { X = 1.2, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            Func<double, double, double> tin = (x, y) => 105.0;
            var sa = WellPitGeom.Build(a, cfg, tin);
            var sb = WellPitGeom.Build(b, cfg, tin);
            Assert.True(WellPitGeom.PolysOverlap(sa.Outer, sb.Outer));
            var u = WellPitGeom.UnionPits(new List<WellPitShape> { sa, sb }, cfg, tin, null, 105);
            Assert.NotNull(u);
            Assert.NotNull(u.Outer);
            double minX = 1e9, maxX = -1e9;
            for (int i = 0; i < u.Outer.Count; i++)
            {
                if (u.Outer[i].X < minX) minX = u.Outer[i].X;
                if (u.Outer[i].X > maxX) maxX = u.Outer[i].X;
            }
            Assert.True(maxX - minX > 2.5);
            Assert.True(u.Bottoms != null && u.Bottoms.Count == 1);
        }

        [Fact]
        public void OverlappingPitsHaveStepAtMid()
        {
            var cfg = new WellPitCfg { TrenchGap = 0.50, SlopeM = 0.0, Bedding = 0.0 };
            var a = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            var b = new WellPitInput { X = 1.2, Y = 0, Diam = 1.0, Sump = 99, Rim = 105, AxisX = 1, AxisY = 0 };
            Func<double, double, double> tin = (x, y) => 105.0;
            var sa = WellPitGeom.Build(a, cfg, tin);
            var sb = WellPitGeom.Build(b, cfg, tin);
            var u = WellPitGeom.UnionPits(new List<WellPitShape> { sa, sb }, cfg, tin, null, 105);
            Assert.NotNull(u);
            bool hasHi = false, hasLo = false, hasVert = false;
            var bot = u.Bottoms != null && u.Bottoms.Count > 0 ? u.Bottoms[0] : u.Outer;
            for (int i = 0; i < bot.Count; i++)
            {
                if (Math.Abs(bot[i].Z - 100) < 0.02) hasHi = true;
                if (Math.Abs(bot[i].Z - 99) < 0.02) hasLo = true;
                var q = bot[(i + 1) % bot.Count];
                double dxy = Math.Sqrt((q.X - bot[i].X) * (q.X - bot[i].X) + (q.Y - bot[i].Y) * (q.Y - bot[i].Y));
                if (dxy < 0.02 && Math.Abs(q.Z - bot[i].Z) > 0.5) hasVert = true;
            }
            Assert.True(hasHi);
            Assert.True(hasLo);
            Assert.True(hasVert || (u.Steps != null && u.Steps.Count >= 1));
            if (u.Steps != null && u.Steps.Count > 0)
            {
                double mx = 0.5 * (u.Steps[0][0].X + u.Steps[0][1].X);
                Assert.True(Math.Abs(mx - 0.6) < 0.35);
            }
        }

        [Fact]
        public void NearbyDisjointKeepTwoBottoms()
        {
            var cfg = new WellPitCfg { TrenchGap = 0.50, SlopeM = 0.50, Bedding = 0.0 };
            var a = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            var b = new WellPitInput { X = 2.5, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            Func<double, double, double> tin = (x, y) => 105.0;
            var sa = WellPitGeom.Build(a, cfg, tin);
            var sb = WellPitGeom.Build(b, cfg, tin);
            Assert.False(WellPitGeom.PolysOverlap(sa.Outer, sb.Outer));
            Assert.True(WellPitGeom.PolysOverlap(sa.Berm, sb.Berm));
            var u = WellPitGeom.UnionPits(new List<WellPitShape> { sa, sb }, cfg, tin, null, 105);
            Assert.NotNull(u);
            Assert.True(u.Bottoms != null && u.Bottoms.Count == 2);
            Assert.True(u.Berm != null && u.Berm.Count >= 4);
        }

        [Fact]
        public void CorridorSharesSlopesKeepsTwoBottoms()
        {
            var cfg = new WellPitCfg { TrenchGap = 0.50, SlopeM = 0.0, Bedding = 0.0 };
            var a = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            var b = new WellPitInput { X = 4, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            Func<double, double, double> tin = (x, y) => 105.0;
            var sa = WellPitGeom.Build(a, cfg, tin);
            var sb = WellPitGeom.Build(b, cfg, tin);
            List<WellPt> corridor;
            Assert.True(WellPitGeom.TrenchCorridor(
                a, new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 4, Y1 = 0, Invert0 = 100, Diam = 0.3 },
                0.80, 0.80, out corridor));
            var u = WellPitGeom.UnionPits(
                new List<WellPitShape> { sa, sb },
                new List<List<WellPt>> { corridor },
                cfg, tin, null, 105);
            Assert.NotNull(u);
            Assert.True(u.Bottoms != null && u.Bottoms.Count == 2);
            Assert.True(u.Berm != null && u.Berm.Count >= 4);
        }

        [Fact]
        public void DisjointSlopesMeetAtValley()
        {
            var cfg = new WellPitCfg { TrenchGap = 0.50, SlopeM = 1.0, Bedding = 0.0, CornerFan = true };
            var a = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            var b = new WellPitInput { X = 2.5, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            Func<double, double, double> tin = (x, y) => 105.0;
            var sa = WellPitGeom.Build(a, cfg, tin);
            var sb = WellPitGeom.Build(b, cfg, tin);
            Assert.False(WellPitGeom.PolysOverlap(sa.Outer, sb.Outer));
            Assert.True(WellPitGeom.PolysOverlap(sa.Berm, sb.Berm));
            var u = WellPitGeom.UnionPits(new List<WellPitShape> { sa, sb }, cfg, tin, null, 105);
            Assert.NotNull(u);
            Assert.True(u.Bottoms != null && u.Bottoms.Count == 2);
            Assert.True(u.SlopeRays != null);
            bool valley = false;
            for (int i = 0; i < u.SlopeRays.Count; i++)
            {
                if (u.SlopeRays[i] == null || u.SlopeRays[i].Length < 2) continue;
                var p = u.SlopeRays[i][0];
                var g = u.SlopeRays[i][1];
                if (Math.Abs(p.X - 1.0) > 0.08 || Math.Abs(p.Y) > 0.8) continue;
                Assert.True(g.X <= 1.45, "inner slope crossed the neighbor pad");
                if (g.X > 1.05 && g.X < 1.45 && g.Z < 104.0) valley = true;
            }
            Assert.True(valley);
            double minX = 1e9, maxX = -1e9;
            var berm = u.Berm;
            for (int i = 0; i < berm.Count; i++)
            {
                if (berm[i].X < minX) minX = berm[i].X;
                if (berm[i].X > maxX) maxX = berm[i].X;
            }
            Assert.True(minX < -0.5);
            Assert.True(maxX > 3.0);
        }

        [Fact]
        public void BowtieSplitsIntoTwoSimpleRings()
        {
            var bow = new List<WellPt>
            {
                new WellPt(0, 0, 0),
                new WellPt(2, 2, 0),
                new WellPt(0, 2, 0),
                new WellPt(2, 0, 0)
            };
            Assert.True(WellPitGeom.RingCrosses(bow));
            var parts = WellPitGeom.SimpleRings(bow);
            Assert.True(parts.Count >= 2);
            for (int i = 0; i < parts.Count; i++)
                Assert.False(WellPitGeom.RingCrosses(parts[i]));
        }

        [Fact]
        public void BowtieKeepsBothLobes()
        {
            var bow = new List<WellPt>
            {
                new WellPt(0, 0, 0),
                new WellPt(2, 2, 0),
                new WellPt(0, 2, 0),
                new WellPt(2, 0, 0)
            };
            var parts = WellPitGeom.UntieBerm(bow);
            Assert.True(parts.Count >= 2);
            for (int i = 0; i < parts.Count; i++)
                Assert.False(WellPitGeom.RingCrosses(parts[i]));
        }

        [Fact]
        public void Dk46BermDropsSelfCrossingKnots()
        {
            var ring = Dk46Berm();
            Assert.True(WellPitGeom.RingCrosses(ring));
            var parts = WellPitGeom.UntieBerm(ring);
            Assert.Single(parts);
            Assert.False(WellPitGeom.RingCrosses(parts[0]));
            Assert.True(parts[0].Count >= 24 && parts[0].Count < ring.Count);
            double minX = 1e9, maxX = -1e9, minY = 1e9, maxY = -1e9, a = 0;
            var p = parts[0];
            for (int i = 0; i < p.Count; i++)
            {
                if (p[i].X < minX) minX = p[i].X;
                if (p[i].X > maxX) maxX = p[i].X;
                if (p[i].Y < minY) minY = p[i].Y;
                if (p[i].Y > maxY) maxY = p[i].Y;
                var q = p[(i + 1) % p.Count];
                a += p[i].X * q.Y - q.X * p[i].Y;
            }
            Assert.True(maxX - minX > 3.0);
            Assert.True(maxY - minY > 4.0);
            Assert.True(Math.Abs(a) * 0.5 > 10.0);
        }

        static List<WellPt> Dk46Berm()
        {
            double[,] v =
            {
                { 2338967.7970, 477269.1921, 202.489 },
                { 2338967.4427, 477269.3615, 202.498 },
                { 2338967.4427, 477269.3615, 202.498 },
                { 2338967.4021, 477269.4637, 202.500 },
                { 2338966.8095, 477270.9529, 202.534 },
                { 2338966.7744, 477271.2538, 202.539 },
                { 2338966.8952, 477271.5321, 202.541 },
                { 2338967.1394, 477271.7122, 202.540 },
                { 2338969.0024, 477272.4398, 202.519 },
                { 2338969.3015, 477272.4727, 202.514 },
                { 2338969.5763, 477272.3516, 202.508 },
                { 2338969.7533, 477272.1098, 202.501 },
                { 2338969.7652, 477272.0789, 202.500 },
                { 2338970.3795, 477270.4964, 202.464 },
                { 2338970.3795, 477270.4964, 202.464 },
                { 2338970.2299, 477270.1482, 202.461 },
                { 2338970.0578, 477269.7543, 202.458 },
                { 2338969.9100, 477269.6959, 202.460 },
                { 2338970.0833, 477270.0876, 202.463 },
                { 2338970.3041, 477269.5033, 202.450 },
                { 2338970.3721, 477269.4501, 202.672 },
                { 2338970.4414, 477269.3959, 202.899 },
                { 2338970.6666, 477268.9179, 203.097 },
                { 2338970.7065, 477268.6931, 203.181 },
                { 2338970.6232, 477268.4721, 203.254 },
                { 2338970.4312, 477268.3262, 203.282 },
                { 2338969.3683, 477267.9189, 203.285 },
                { 2338968.8440, 477267.7172, 203.290 },
                { 2338968.6028, 477267.6966, 203.267 },
                { 2338968.3911, 477267.8049, 203.202 },
                { 2338968.2694, 477268.0005, 203.117 },
                { 2338968.1230, 477268.4905, 202.925 },
                { 2338968.1306, 477268.5337, 202.812 },
                { 2338968.1534, 477268.6634, 202.474 },
                { 2338967.9275, 477269.2463, 202.487 },
                { 2338968.3290, 477269.0707, 202.478 },
                { 2338968.1979, 477269.0189, 202.479 },
                { 2338968.0395, 477269.0005, 202.482 },
                { 2338967.8928, 477269.0637, 202.485 }
            };
            var ring = new List<WellPt>(v.GetLength(0));
            for (int i = 0; i < v.GetLength(0); i++)
                ring.Add(new WellPt(v[i, 0], v[i, 1], v[i, 2]));
            return ring;
        }

        [Fact]
        public void BowtieRingCrossesSquareDoesNot()
        {
            var bow = new List<WellPt>
            {
                new WellPt(0, 0, 0),
                new WellPt(2, 2, 0),
                new WellPt(0, 2, 0),
                new WellPt(2, 0, 0)
            };
            Assert.True(WellPitGeom.RingCrosses(bow));
            var sq = new List<WellPt>
            {
                new WellPt(0, 0, 0),
                new WellPt(2, 0, 0),
                new WellPt(2, 2, 0),
                new WellPt(0, 2, 0)
            };
            Assert.False(WellPitGeom.RingCrosses(sq));
        }

        [Fact]
        public void SharedSquareAxisStaysWithItsPipe()
        {
            double k = 201.5 * Math.PI / 180.0;
            double p46 = 110.9 * Math.PI / 180.0;
            double p95 = 201.5 * Math.PI / 180.0;
            double kx = Math.Cos(k), ky = Math.Sin(k);
            bool keep46 = WellPitGeom.AcceptKeptAxis(kx, ky, Math.Cos(p46), Math.Sin(p46),
                new[] { kx }, new[] { ky },
                new[] { Math.Cos(p95) }, new[] { Math.Sin(p95) });
            bool keep95 = WellPitGeom.AcceptKeptAxis(kx, ky, Math.Cos(p95), Math.Sin(p95),
                new[] { kx }, new[] { ky },
                new[] { Math.Cos(p46) }, new[] { Math.Sin(p46) });
            Assert.False(keep46);
            Assert.True(keep95);
        }

        [Fact]
        public void LoneRotatedSquareIsKept()
        {
            Assert.True(WellPitGeom.AcceptKeptAxis(0, 1, 1, 0, null, null, null, null));
        }

        [Fact]
        public void ParallelPairKeepsASharedNudge()
        {
            double pipe = 20.0 * Math.PI / 180.0;
            double nudged = 40.0 * Math.PI / 180.0;
            double kx = Math.Cos(nudged), ky = Math.Sin(nudged);
            double px = Math.Cos(pipe), py = Math.Sin(pipe);
            bool keep = WellPitGeom.AcceptKeptAxis(kx, ky, px, py,
                new[] { kx }, new[] { ky },
                new[] { px }, new[] { py });
            Assert.True(keep);
        }

        [Fact]
        public void PerpendicularPitsDoNotWeaveBerm()
        {
            var cfg = new WellPitCfg { TrenchGap = 0.50, SlopeM = 1.0, Bedding = 0.0, CornerFan = true };
            var a = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            var b = new WellPitInput { X = 2.2, Y = 0.2, Diam = 0.7, Sump = 100, Rim = 105, AxisX = 0, AxisY = 1 };
            Func<double, double, double> tin = (x, y) => 105.0;
            var sa = WellPitGeom.Build(a, cfg, tin);
            var sb = WellPitGeom.Build(b, cfg, tin);
            var u = WellPitGeom.UnionPits(new List<WellPitShape> { sa, sb }, cfg, tin, null, 105);
            Assert.NotNull(u);
            Assert.True(u.Bottoms != null && u.Bottoms.Count == 2);
            Assert.False(BermCrosses(u));
        }

        [Fact]
        public void CrossingBermUnionFallsBackToClippedRings()
        {
            Func<double, double, double> tin = (x, y) => 105.0;
            var cfg = new WellPitCfg { TrenchGap = 0.50, SlopeM = 1.0, Bedding = 0.0 };
            var sa = new WellPitShape
            {
                Ax = 1, Ay = 0, Px = 0, Py = 1,
                Outer = Square(0, 0, 1, 100),
                Berm = new List<WellPt>
                {
                    new WellPt(-2, -2, 105),
                    new WellPt(4, 2, 105),
                    new WellPt(-2, 2, 105),
                    new WellPt(4, -2, 105)
                }
            };
            var sb = new WellPitShape
            {
                Ax = 0, Ay = 1, Px = -1, Py = 0,
                Outer = Square(4, 0, 1, 100),
                Berm = new List<WellPt>
                {
                    new WellPt(2, -2, 105),
                    new WellPt(6, 2, 105),
                    new WellPt(2, 2, 105),
                    new WellPt(6, -2, 105)
                }
            };
            Assert.True(WellPitGeom.RingCrosses(sa.Berm));
            var u = WellPitGeom.UnionPits(new List<WellPitShape> { sa, sb }, cfg, tin, null, 105);
            Assert.NotNull(u);
            Assert.False(BermCrosses(u));
            Assert.True(u.Berms != null && u.Berms.Count >= 1);
        }

        static bool BermCrosses(WellPitShape u)
        {
            if (u == null) return true;
            if (u.Berm != null && WellPitGeom.RingCrosses(u.Berm)) return true;
            if (u.Berms == null) return false;
            for (int i = 0; i < u.Berms.Count; i++)
                if (WellPitGeom.RingCrosses(u.Berms[i])) return true;
            return false;
        }

        static List<WellPt> Square(double cx, double cy, double half, double z)
        {
            return new List<WellPt>
            {
                new WellPt(cx - half, cy - half, z),
                new WellPt(cx + half, cy - half, z),
                new WellPt(cx + half, cy + half, z),
                new WellPt(cx - half, cy + half, z)
            };
        }

        [Fact]
        public void CorridorDoesNotTreatShoulderAsCorner()
        {
            Func<double, double, double> tin = (x, y) => 105.0;
            var a = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            var b = new WellPitInput { X = 4, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            List<WellPt> corridor;
            Assert.True(WellPitGeom.TrenchCorridor(
                a, new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 4, Y1 = 0, Invert0 = 100, Diam = 0.3 },
                0.80, 0.80, out corridor));
            bool fanOk = NoShoulderRays(a, b, corridor, tin, true);
            bool rectOk = NoShoulderRays(a, b, corridor, tin, false);
            Assert.True(fanOk);
            Assert.True(rectOk);
        }

        static bool NoShoulderRays(WellPitInput a, WellPitInput b, List<WellPt> corridor,
            Func<double, double, double> tin, bool fan)
        {
            var cfg = new WellPitCfg { TrenchGap = 0.50, SlopeM = 1.0, Bedding = 0.0, CornerFan = fan };
            var sa = WellPitGeom.Build(a, cfg, tin);
            var sb = WellPitGeom.Build(b, cfg, tin);
            var u = WellPitGeom.UnionPits(
                new List<WellPitShape> { sa, sb },
                new List<List<WellPt>> { corridor },
                cfg, tin, null, 105);
            if (u == null || u.SlopeRays == null) return false;
            bool hasOuter = false;
            for (int i = 0; i < u.SlopeRays.Count; i++)
            {
                if (u.SlopeRays[i] == null || u.SlopeRays[i].Length < 2) continue;
                var p = u.SlopeRays[i][0];
                var g = u.SlopeRays[i][1];
                double dx = Math.Abs(g.X - p.X);
                double dy = Math.Abs(g.Y - p.Y);
                bool diag = dx > 1.0 && dy > 1.0;
                if (!diag) continue;
                if (IsShoulder(p.X, p.Y, 1.0, 0.80) || IsShoulder(p.X, p.Y, 3.0, 0.80))
                    return false;
                if (IsShoulder(p.X, p.Y, 1.0, 1.0) || IsShoulder(p.X, p.Y, 3.0, 1.0))
                    return false;
                if (IsShoulder(p.X, p.Y, -1.0, 1.0) || IsShoulder(p.X, p.Y, 5.0, 1.0)
                    || IsShoulder(p.X, p.Y, -1.0, -1.0) || IsShoulder(p.X, p.Y, 5.0, -1.0))
                    hasOuter = true;
            }
            return hasOuter;
        }

        static bool IsShoulder(double x, double y, double sx, double sy)
        {
            return Math.Abs(x - sx) < 0.08 && Math.Abs(Math.Abs(y) - sy) < 0.08;
        }

        [Fact]
        public void TwoWellsOnPipeStayParallelNoCross()
        {
            var a = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100 };
            var b = new WellPitInput { X = 4, Y = 0, Diam = 1.0, Sump = 100 };
            var pa = new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 4, Y1 = 0, Invert0 = 99.5, Diam = 0.3, FarR = 0.5 };
            var pb = new WellPipeSeg { X0 = 4, Y0 = 0, X1 = 0, Y1 = 0, Invert0 = 99.5, Diam = 0.3, FarR = 0.5 };
            List<WellPt> ra, rb;
            Assert.True(WellPitGeom.TrenchRect(a, pa, SquareBermAt(0, 0, 3), 0.80, 0.80, out ra));
            Assert.True(WellPitGeom.TrenchRect(b, pb, SquareBermAt(4, 0, 3), 0.80, 0.80, out rb));
            var loops = WellPitGeom.UnionTrenchesAll(
                new List<List<WellPt>> { ra, rb },
                new[] { 0.0, 4.0 }, new[] { 0.0, 0.0 }, new[] { 0.5, 0.5 }, 99.5);
            Assert.True(loops.Count >= 1);
            bool arcA = false, arcB = false, longTop = false, longBot = false, cross = false, hitsCenter = false;
            double topMin = 1e9, topMax = -1e9, botMin = 1e9, botMax = -1e9;
            for (int k = 0; k < loops.Count; k++)
            {
                var pts = loops[k].Pts;
                int nSeg = loops[k].Closed ? pts.Count : pts.Count - 1;
                for (int i = 0; i < pts.Count; i++)
                {
                    var p = pts[i];
                    if (Math.Abs(p.X) < 0.02 && Math.Abs(p.Y) < 0.02) hitsCenter = true;
                    if (Math.Abs(p.X - 4) < 0.02 && Math.Abs(p.Y) < 0.02) hitsCenter = true;
                    double da = Math.Sqrt(p.X * p.X + p.Y * p.Y);
                    double db = Math.Sqrt((p.X - 4) * (p.X - 4) + p.Y * p.Y);
                    if (Math.Abs(da - 0.5) < 0.08 && p.X > 0.05) arcA = true;
                    if (Math.Abs(db - 0.5) < 0.08 && p.X < 3.95) arcB = true;
                    if (Math.Abs(p.Y - 0.8) < 0.15)
                    {
                        if (p.X < topMin) topMin = p.X;
                        if (p.X > topMax) topMax = p.X;
                    }
                    if (Math.Abs(p.Y + 0.8) < 0.15)
                    {
                        if (p.X < botMin) botMin = p.X;
                        if (p.X > botMax) botMax = p.X;
                    }
                    if (i >= nSeg) continue;
                    var q = pts[(i + 1) % pts.Count];
                    double mx = 0.5 * (p.X + q.X);
                    if (mx > 1.0 && mx < 3.0 && p.Y * q.Y < -0.2)
                        cross = true;
                }
            }
            if (topMax - topMin > 2) longTop = true;
            if (botMax - botMin > 2) longBot = true;
            Assert.False(hitsCenter);
            Assert.False(cross);
            Assert.True(arcA);
            Assert.True(arcB);
            Assert.True(longTop);
            Assert.True(longBot);
        }

        static bool OnXY(WellPt p, double x, double y, double e)
        {
            return Math.Abs(p.X - x) < e && Math.Abs(p.Y - y) < e;
        }

        static bool CollinearThroughOrigin(WellPt a, WellPt b)
        {
            if (Math.Abs(a.X) < 0.05 && Math.Abs(b.X) < 0.05
                && a.Y * b.Y < -0.05)
                return true;
            if (Math.Abs(a.Y) < 0.05 && Math.Abs(b.Y) < 0.05
                && a.X * b.X < -0.05)
                return true;
            return false;
        }

        static List<WellPt> SquareBerm(double h)
        {
            return SquareBermAt(0, 0, h);
        }

        static List<WellPt> SquareBermAt(double cx, double cy, double h)
        {
            return new List<WellPt>
            {
                new WellPt(cx - h, cy - h, 105),
                new WellPt(cx + h, cy - h, 105),
                new WellPt(cx + h, cy + h, 105),
                new WellPt(cx - h, cy + h, 105)
            };
        }

        [Fact]
        public void BottomHalfIsRadiusPlusOffset()
        {
            var w = new WellPitInput { Diam = 1.00 };
            var c = new WellPitCfg { TrenchGap = 0.30 };
            Assert.Equal(0.80, WellPitGeom.BottomHalf(w, c), 6);
        }

        [Fact]
        public void SandHalfIsRadiusPlusGap()
        {
            var w = new WellPitInput { Diam = 1.00 };
            var c = new WellPitCfg { TrenchGap = 0.50, SandGap = 0.20 };
            Assert.Equal(0.70, WellPitGeom.SandHalf(w, c), 6);
        }

        [Fact]
        public void SandHalfClampedToPit()
        {
            var w = new WellPitInput { Diam = 1.00 };
            var c = new WellPitCfg { TrenchGap = 0.15, SandGap = 0.40 };
            Assert.Equal(0.65, WellPitGeom.SandHalf(w, c), 6);
            Assert.Equal(WellPitGeom.BottomHalf(w, c), WellPitGeom.SandHalf(w, c), 6);
        }

        [Fact]
        public void SandRectSideIsDiameterPlusTwiceGap()
        {
            var w = Well();
            w.AxisX = 1;
            w.AxisY = 0;
            var c = new WellPitCfg { TrenchGap = 0.50, SandGap = 0.20 };
            var r = WellPitGeom.SandRect(w, c);
            Assert.Equal(4, r.Count);
            double half = WellPitGeom.SandHalf(w, c);
            Assert.Equal(w.Diam + 2.0 * c.SandGap, 2.0 * half, 6);
            Assert.Equal(w.Sump, r[0].Z, 6);
            double minX = r[0].X, maxX = r[0].X, minY = r[0].Y, maxY = r[0].Y;
            for (int i = 1; i < r.Count; i++)
            {
                if (r[i].X < minX) minX = r[i].X;
                if (r[i].X > maxX) maxX = r[i].X;
                if (r[i].Y < minY) minY = r[i].Y;
                if (r[i].Y > maxY) maxY = r[i].Y;
            }
            Assert.Equal(2.0 * half, maxX - minX, 6);
            Assert.Equal(2.0 * half, maxY - minY, 6);
            Assert.Equal(w.X, 0.5 * (minX + maxX), 6);
            Assert.Equal(w.Y, 0.5 * (minY + maxY), 6);
        }

        [Fact]
        public void SandRectFollowsPitAxis()
        {
            var w = Well();
            w.AxisX = 0;
            w.AxisY = 1;
            var c = new WellPitCfg { TrenchGap = 0.50, SandGap = 0.20 };
            var r = WellPitGeom.SandRect(w, c);
            double half = WellPitGeom.SandHalf(w, c);
            var pit = WellPitGeom.Build(w, c, (x, y) => w.Rim);
            Assert.Equal(4, r.Count);
            Assert.Equal(w.X - half, r[0].X, 6);
            Assert.Equal(w.Y + half, r[0].Y, 6);
            Assert.Equal(0.0, pit.Ax, 6);
            Assert.Equal(1.0, pit.Ay, 6);
        }

        [Fact]
        public void AlongHalfIsRadiusPlusTrenchGap()
        {
            Assert.Equal(1.25, WellPitGeom.AlongHalf(Well(), Cfg()), 6);
        }

        [Fact]
        public void AcrossHalfEqualsAlongHalf()
        {
            Assert.Equal(1.25, WellPitGeom.AcrossHalf(Well(), Cfg()), 6);
            Assert.Equal(
                WellPitGeom.AlongHalf(Well(), Cfg()),
                WellPitGeom.AcrossHalf(Well(), Cfg()),
                6);
        }

        [Fact]
        public void AxisUnitNormalizes()
        {
            var w = Well();
            w.AxisX = 3;
            w.AxisY = 4;
            double ax, ay;
            WellPitGeom.AxisUnit(w, out ax, out ay);
            Assert.Equal(0.6, ax, 6);
            Assert.Equal(0.8, ay, 6);
        }

        [Fact]
        public void CombineDirsFlipsOppositeThroughWell()
        {
            double ax, ay;
            WellPitGeom.CombineDirs(
                new[] { 10.0, -8.0 },
                new[] { 0.0, 0.0 },
                out ax, out ay);
            Assert.Equal(1.0, ax, 6);
            Assert.Equal(0.0, ay, 6);
        }

        [Fact]
        public void CombineDirsFollowsLongestPipe()
        {
            double ax, ay;
            WellPitGeom.CombineDirs(
                new[] { 1.0, 20.0 },
                new[] { 0.0, 20.0 },
                out ax, out ay);
            Assert.True(ax > 0.4);
            Assert.True(ay > 0.4);
        }

        [Fact]
        public void AxisFromOutgoingIgnoresTeeBranch()
        {
            double ax, ay;
            WellPitGeom.AxisFromOutgoing(
                new[] { 20.0, -18.0, 0.0 },
                new[] { 0.0, 0.0, 8.0 },
                out ax, out ay);
            Assert.True(Math.Abs(ax) > 0.98);
            Assert.True(Math.Abs(ay) < 0.15);
        }

        [Fact]
        public void AxisFromOutgoingBendFollowsLongestPipe()
        {
            double ax, ay;
            WellPitGeom.AxisFromOutgoing(
                new[] { 12.0, 0.0 },
                new[] { 0.0, 5.0 },
                out ax, out ay);
            Assert.Equal(1.0, ax, 6);
            Assert.Equal(0.0, ay, 6);
        }

        [Fact]
        public void AxisFromRectRecoversBuildAxis()
        {
            var w = Well();
            w.AxisX = 0;
            w.AxisY = 1;
            var s = WellPitGeom.Build(w, Cfg(), (x, y) => 105.0);
            var xs = new double[4];
            var ys = new double[4];
            for (int i = 0; i < 4; i++)
            {
                xs[i] = s.Outer[i].X;
                ys[i] = s.Outer[i].Y;
            }
            double ax, ay;
            WellPitGeom.AxisFromRect(xs, ys, out ax, out ay);
            Assert.True(Math.Abs(ax) < 0.05);
            Assert.True(Math.Abs(ay) > 0.98);
        }

        [Fact]
        public void AxisFromOutgoingSinglePipe()
        {
            double ax, ay;
            WellPitGeom.AxisFromOutgoing(new[] { 0.0 }, new[] { 12.0 }, out ax, out ay);
            Assert.Equal(0.0, ax, 6);
            Assert.Equal(1.0, ay, 6);
        }

        [Fact]
        public void TangentFromNormalIsPipeDirection()
        {
            double ax, ay;
            WellPitGeom.TangentFromNormal(-0.8, 0.6, out ax, out ay);
            Assert.Equal(0.6, ax, 6);
            Assert.Equal(0.8, ay, 6);
        }

        [Fact]
        public void SquareFollowsNorthAxis()
        {
            var w = Well();
            w.AxisX = 0;
            w.AxisY = 1;
            var c = Cfg();
            c.TrenchGap = 0.30;
            c.SlopeM = 0;
            var s = WellPitGeom.Build(w, c, (x, y) => 105.0);
            Assert.Equal(0.0, s.Ax, 6);
            Assert.Equal(1.0, s.Ay, 6);
            Assert.Equal(s.Outer[0].Y, s.Outer[1].Y, 6);
            Assert.True(s.Outer[0].Y > w.Y);
        }

        [Fact]
        public void PerpIsLeftOfAxis()
        {
            double px, py;
            WellPitGeom.PerpOf(1, 0, out px, out py);
            Assert.Equal(0.0, px, 6);
            Assert.Equal(1.0, py, 6);
        }

        [Fact]
        public void BermOffsetIsSlopeTimesDepth()
        {
            Assert.Equal(5.0, WellPitGeom.BermOffset(1.0, 105, 100), 6);
            Assert.Equal(0.0, WellPitGeom.BermOffset(0.0, 105, 100), 6);
            Assert.Equal(0.0, WellPitGeom.BermOffset(1.0, 99, 100), 6);
        }

        [Fact]
        public void RectRotatesWithAxis()
        {
            var pts = WellPitGeom.Rect(0, 0, 10, 0, 1, -1, 0, 2, 1);
            Assert.Equal(4, pts.Count);
            Assert.Equal(-1.0, pts[0].X, 6);
            Assert.Equal(2.0, pts[0].Y, 6);
            Assert.Equal(1.0, pts[1].X, 6);
            Assert.Equal(2.0, pts[1].Y, 6);
        }

        [Fact]
        public void SandCapRingSitsBetweenFloorAndBerm()
        {
            var w = Well();
            w.X = 0;
            w.Y = 0;
            w.Diam = 1.0;
            w.Sump = 100;
            w.Rim = 105;
            var c = new WellPitCfg { TrenchGap = 0.50, SlopeM = 1.0, Bedding = 0.20, CornerFan = false };
            var s = WellPitGeom.Build(w, c, (x, y) => 105.0);
            Assert.Null(WellPitGeom.SandCapRing(s, null, c.Bedding));
            Assert.Null(WellPitGeom.SandCapRing(s, (x, y) => double.NaN, c.Bedding));
            var ring = WellPitGeom.SandCapRing(s, (x, y) => 102.0, c.Bedding);
            Assert.NotNull(ring);
            Assert.True(ring.Count >= 3);
            for (int i = 0; i < ring.Count; i++)
                Assert.InRange(ring[i].Z, 101.7, 102.3);
            double cap = WellPitGeom.PolyArea(ring);
            double floor = WellPitGeom.PolyArea(s.Outer);
            double berm = WellPitGeom.PolyArea(s.Berm);
            Assert.True(cap > floor + 0.05);
            Assert.True(cap < berm - 0.5);
        }

        [Fact]
        public void BuildSquareHasNoInnerFrame()
        {
            var s = WellPitGeom.Build(Well(), Cfg(), (x, y) => 105.0);
            Assert.False(s.HasInner);
            Assert.Equal(4, s.Outer.Count);
            Assert.True(s.Berm.Count >= 8);
            Assert.True(s.Faces != null && s.Faces.Count >= 8);
            Assert.Equal(4, s.Section.Count);
            Assert.Equal(1.25, s.AcrossHalf, 6);
            Assert.Equal(s.AlongHalf, s.AcrossHalf, 6);
        }

        [Fact]
        public void CornerBisectorIs45ForSquare()
        {
            double bx, by, run;
            WellPitGeom.CornerBisector(0, 1, 1, 0, out bx, out by, out run);
            Assert.Equal(Math.Sqrt(0.5), bx, 6);
            Assert.Equal(Math.Sqrt(0.5), by, 6);
            Assert.Equal(Math.Sqrt(2.0), run, 6);
        }

        [Fact]
        public void CornerRaysAre120FromSides()
        {
            double r1x, r1y, r2x, r2y;
            WellPitGeom.CornerRayDirs(0, 1, 1, 0, out r1x, out r1y, out r2x, out r2y);
            Assert.Equal(0.5, r1x, 6);
            Assert.Equal(Math.Sqrt(3.0) / 2.0, r1y, 6);
            Assert.Equal(Math.Sqrt(3.0) / 2.0, r2x, 6);
            Assert.Equal(0.5, r2y, 6);
        }

        [Fact]
        public void BermCornerIsOffsetSquareNotArc()
        {
            var w = Well();
            w.X = 0;
            w.Y = 0;
            w.Diam = 1.0;
            w.Sump = 100;
            w.Rim = 105;
            var c = new WellPitCfg { TrenchGap = 0.50, SlopeM = 1.0, Bedding = 0.0, CornerFan = false };
            var s = WellPitGeom.Build(w, c, (x, y) => 105.0);
            double half = s.AlongHalf;
            bool hit45 = false, hit30 = false, hit60 = false;
            for (int i = 0; i < s.Berm.Count; i++)
            {
                double dx = s.Berm[i].X - half;
                double dy = s.Berm[i].Y - half;
                double ang = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                if (Math.Abs(s.Berm[i].X - (half + 5.0)) < 0.08
                    && Math.Abs(s.Berm[i].Y - (half + 5.0)) < 0.08)
                    hit45 = true;
                double run = Math.Sqrt(dx * dx + dy * dy);
                if (Math.Abs(run - 5.0) > 0.08) continue;
                if (Math.Abs(ang - 30.0) < 3.0) hit30 = true;
                if (Math.Abs(ang - 60.0) < 3.0) hit60 = true;
            }
            Assert.True(hit45);
            Assert.False(hit30);
            Assert.False(hit60);
        }

        [Fact]
        public void CornerRaysRoundBermOnFlatTin()
        {
            var w = Well();
            w.X = 0;
            w.Y = 0;
            w.Diam = 1.0;
            w.Sump = 100;
            w.Rim = 105;
            var c = new WellPitCfg { TrenchGap = 0.50, SlopeM = 1.0, Bedding = 0.0, CornerFan = true };
            var s = WellPitGeom.Build(w, c, (x, y) => 105.0);
            double half = s.AlongHalf;
            var corner = new WellPt(half, half, 100);
            bool hit30 = false, hit60 = false;
            for (int i = 0; i < s.Berm.Count; i++)
            {
                double dx = s.Berm[i].X - corner.X;
                double dy = s.Berm[i].Y - corner.Y;
                double ang = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                double run = Math.Sqrt(dx * dx + dy * dy);
                if (Math.Abs(run - 5.0) > 0.08) continue;
                if (Math.Abs(ang - 30.0) < 3.0) hit30 = true;
                if (Math.Abs(ang - 60.0) < 3.0) hit60 = true;
            }
            Assert.True(hit30);
            Assert.True(hit60);
        }

        [Fact]
        public void GradeAlongFlatTinHitsSlope()
        {
            var p = WellPitGeom.GradeAlong(0, 0, 100, 1, 0, 1.0, (x, y) => 105.0, 105.0, 1.0);
            Assert.Equal(5.0, p.X, 3);
            Assert.Equal(0.0, p.Y, 6);
            Assert.Equal(105.0, p.Z, 3);
        }

        [Fact]
        public void VerticalWallsKeepBermOnOuter()
        {
            var c = Cfg();
            c.SlopeM = 0.0;
            var s = WellPitGeom.Build(Well(), c, (x, y) => 105.0);
            Assert.Equal(s.AlongHalf, s.BermAlong, 6);
            Assert.Equal(s.AcrossHalf, s.BermAcross, 6);
            Assert.Equal(s.Outer[0].X, s.Berm[0].X, 6);
            Assert.Equal(s.Outer[0].Y, s.Berm[0].Y, 6);
            Assert.Equal(105.0, s.Berm[0].Z, 6);
        }

        [Fact]
        public void SlopePushesBermOut()
        {
            var s = WellPitGeom.Build(Well(), Cfg(), (x, y) => 105.0);
            Assert.Equal(s.AlongHalf + 5.0, s.BermAlong, 2);
            Assert.Equal(s.AcrossHalf + 5.0, s.BermAcross, 2);
        }

        [Fact]
        public void SectionIsPerpTrapezoid()
        {
            var w = Well();
            var s = WellPitGeom.Build(w, Cfg(), (x, y) => 105.0);
            Assert.Equal(w.Y + s.BermAcross, s.Section[0].Y, 3);
            Assert.Equal(w.X, s.Section[0].X, 3);
            Assert.Equal(105.0, s.Section[0].Z, 3);
            Assert.Equal(w.Y + s.AcrossHalf, s.Section[1].Y, 6);
            Assert.Equal(100.0, s.Section[1].Z, 6);
            Assert.Equal(w.Y - s.AcrossHalf, s.Section[2].Y, 6);
            Assert.Equal(w.Y - s.BermAcross, s.Section[3].Y, 3);
        }

        [Fact]
        public void ShaftWidthIsDiameter()
        {
            var w = Well();
            var s = WellPitGeom.Build(w, Cfg(), (x, y) => 105.0);
            double dy = s.Shaft[0].Y - s.Shaft[1].Y;
            Assert.Equal(w.Diam, dy, 6);
            Assert.Equal(w.Sump, s.Shaft[0].Z, 6);
            Assert.Equal(w.Rim, s.Shaft[2].Z, 6);
        }

        [Fact]
        public void BermOnEdgeHitsTinRidgeBreak()
        {
            var a = new WellPt(0, 0, 100);
            var b = new WellPt(10, 0, 100);
            var tris = RidgeTris();
            Func<double, double, double> tin = (x, y) =>
            {
                if (x <= 3.1) return 105.0 + x * 3.0 / 3.1;
                return 108.0 + (x - 3.1) * (-3.0) / 6.9;
            };
            var berm = WellPitGeom.BermOnEdge(a, b, 100, 1.0, tin, tris);
            Assert.True(berm.Count >= 3);
            bool hit = false;
            for (int i = 0; i < berm.Count; i++)
            {
                if (Math.Abs(berm[i].X - 3.1) < 0.05 && Math.Abs(berm[i].Y - 8.0) < 0.15)
                    hit = true;
            }
            Assert.True(hit);
        }

        [Fact]
        public void UniformSamplesMissRidgeBreak()
        {
            var a = new WellPt(0, 0, 100);
            var b = new WellPt(10, 0, 100);
            Func<double, double, double> tin = (x, y) =>
            {
                if (x <= 3.1) return 105.0 + x * 3.0 / 3.1;
                return 108.0 + (x - 3.1) * (-3.0) / 6.9;
            };
            var berm = WellPitGeom.BermOnEdge(a, b, 100, 1.0, tin, null);
            bool hit = false;
            for (int i = 0; i < berm.Count; i++)
            {
                if (Math.Abs(berm[i].X - 3.1) < 0.05) hit = true;
            }
            Assert.False(hit);
        }

        [Fact]
        public void BuildBermIncludesTinBreak()
        {
            var w = Well();
            w.X = 0;
            w.Y = 0;
            w.Sump = 100;
            w.Rim = 105;
            w.Diam = 1.0;
            w.AxisX = 1;
            w.AxisY = 0;
            var c = new WellPitCfg { TrenchGap = 0.50, SlopeM = 1.0, Bedding = 0.0 };
            var tris = new List<TinTri>
            {
                new TinTri(-2, 1, 105, 0.3, 1, 108, 0.3, 20, 108),
                new TinTri(-2, 1, 105, 0.3, 20, 108, -2, 20, 105),
                new TinTri(0.3, 1, 108, 2, 1, 105, 2, 20, 105),
                new TinTri(0.3, 1, 108, 2, 20, 105, 0.3, 20, 108)
            };
            var s = WellPitGeom.Build(w, c, (x, y) => 105.0, tris);
            bool hit = false;
            for (int i = 0; i < s.Berm.Count; i++)
            {
                if (Math.Abs(s.Berm[i].X - 0.3) < 0.08 && Math.Abs(s.Berm[i].Y - 9.0) < 0.2)
                    hit = true;
            }
            Assert.True(hit);
        }

        static List<TinTri> RidgeTris()
        {
            return new List<TinTri>
            {
                new TinTri(0, 0, 105, 3.1, 0, 108, 3.1, 20, 108),
                new TinTri(0, 0, 105, 3.1, 20, 108, 0, 20, 105),
                new TinTri(3.1, 0, 108, 10, 0, 105, 10, 20, 105),
                new TinTri(3.1, 0, 108, 10, 20, 105, 3.1, 20, 108)
            };
        }

        [Fact]
        public void SectionFlatSitsAlongAxis()
        {
            var w = Well();
            var s = WellPitGeom.Build(w, Cfg(), (x, y) => 105.0);
            var flat = WellPitGeom.SectionFlat(w, s, 1.0, 2.0);
            Assert.Equal(4, flat.Count);
            Assert.True(flat[0].X > w.X);
            Assert.Equal(0.0, flat[0].Z, 6);
        }

        [Fact]
        public void TickStepAt500IsOneAndHalfMeters()
        {
            Assert.Equal(1.5, WellPitGeom.TickStepM(500, 3.0), 6);
            Assert.Equal(0.6, WellPitGeom.TickStepM(200, 3.0), 6);
            Assert.Equal(3.0, WellPitGeom.TickStepM(1000, 3.0), 6);
        }

        [Fact]
        public void SlopeTicksStartOnBermGoInward()
        {
            var w = Well();
            w.X = 0;
            w.Y = 0;
            var c = Cfg();
            c.SlopeScaleN = 500;
            var s = WellPitGeom.Build(w, c, (x, y) => 105.0);
            Assert.True(s.SlopeTicks != null && s.SlopeTicks.Count >= 8);
            for (int i = 0; i < s.SlopeTicks.Count; i++)
            {
                var t = s.SlopeTicks[i];
                Assert.Equal(2, t.Length);
                Assert.Equal(105.0, t[0].Z, 1);
                Assert.True(t[1].Z < t[0].Z - 0.2);
                double d0 = Math.Sqrt(t[0].X * t[0].X + t[0].Y * t[0].Y);
                double d1 = Math.Sqrt(t[1].X * t[1].X + t[1].Y * t[1].Y);
                Assert.True(d1 < d0 - 0.05);
                Assert.False(WellPitGeom.PointInPoly(s.Outer, t[0].X, t[0].Y));
                Assert.False(WellPitGeom.PointInPoly(s.Outer, t[1].X, t[1].Y));
            }
        }

        [Fact]
        public void SlopeTicksAlternateLongShort()
        {
            var w = Well();
            w.X = 0;
            w.Y = 0;
            var c = Cfg();
            c.SlopeScaleN = 500;
            var s = WellPitGeom.Build(w, c, (x, y) => 105.0);
            var t = s.SlopeTicks;
            Assert.True(t != null && t.Count >= 4);
            double longL = DistXy(t[0][0], t[0][1]);
            double shortL = DistXy(t[1][0], t[1][1]);
            Assert.True(longL > shortL * 2.0);
            Assert.True(shortL > 0.2);
            double long2 = DistXy(t[2][0], t[2][1]);
            Assert.True(Math.Abs(long2 - longL) < longL * 0.35);
        }

        [Fact]
        public void FinerScaleMakesDenserTicks()
        {
            var w = Well();
            w.X = 0;
            w.Y = 0;
            var c200 = Cfg();
            c200.SlopeScaleN = 200;
            var c1000 = Cfg();
            c1000.SlopeScaleN = 1000;
            var a = WellPitGeom.Build(w, c200, (x, y) => 105.0);
            var b = WellPitGeom.Build(w, c1000, (x, y) => 105.0);
            Assert.True(a.SlopeTicks.Count > b.SlopeTicks.Count);
        }

        [Fact]
        public void VerticalSlopeHasNoTicks()
        {
            var c = Cfg();
            c.SlopeM = 0.0;
            var s = WellPitGeom.Build(Well(), c, (x, y) => 105.0);
            Assert.True(s.SlopeTicks == null || s.SlopeTicks.Count == 0);
        }

        [Fact]
        public void JoinOnBermOverlapConnectsBottomsByExtremePoints()
        {
            var cfg = new WellPitCfg { TrenchGap = 0.50, SlopeM = 0.50, Bedding = 0.0, JoinOnBermOverlap = true };
            var a = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            var b = new WellPitInput { X = 2.5, Y = 0, Diam = 1.0, Sump = 100, Rim = 105, AxisX = 1, AxisY = 0 };
            Func<double, double, double> tin = (x, y) => 105.0;
            var sa = WellPitGeom.Build(a, cfg, tin);
            var sb = WellPitGeom.Build(b, cfg, tin);
            Assert.False(WellPitGeom.PolysOverlap(sa.Outer, sb.Outer));
            Assert.True(WellPitGeom.PolysOverlap(sa.Berm, sb.Berm));
            var u = WellPitGeom.UnionPits(new List<WellPitShape> { sa, sb }, cfg, tin, null, 105);
            Assert.NotNull(u);
            Assert.True(u.Bottoms != null && u.Bottoms.Count == 1);
            double minX = 1e9, maxX = -1e9;
            var bot = u.Bottoms[0];
            for (int i = 0; i < bot.Count; i++)
            {
                if (bot[i].X < minX) minX = bot[i].X;
                if (bot[i].X > maxX) maxX = bot[i].X;
            }
            Assert.True(maxX - minX > 3.0);
        }

        [Fact]
        public void ConnectByExtremePointsIsHullOfTwoSquares()
        {
            var a = new List<WellPt>
            {
                new WellPt(-1, -1, 100), new WellPt(1, -1, 100),
                new WellPt(1, 1, 100), new WellPt(-1, 1, 100)
            };
            var b = new List<WellPt>
            {
                new WellPt(1.5, -1, 100), new WellPt(3.5, -1, 100),
                new WellPt(3.5, 1, 100), new WellPt(1.5, 1, 100)
            };
            var h = WellPitGeom.ConnectByExtremePoints(new List<List<WellPt>> { a, b });
            Assert.True(h.Count >= 4);
            double minX = 1e9, maxX = -1e9;
            for (int i = 0; i < h.Count; i++)
            {
                if (h[i].X < minX) minX = h[i].X;
                if (h[i].X > maxX) maxX = h[i].X;
            }
            Assert.True(minX < -0.9);
            Assert.True(maxX > 3.4);
        }

        [Fact]
        public void OpenFenceCutsThePitFloor()
        {
            var cfg = Cfg();
            cfg.SlopeM = 1.0;
            cfg.Fence = new List<WellPt> { new WellPt(100.4, 190.0, 0), new WellPt(100.4, 210.0, 0) };
            cfg.FenceClosed = false;
            var s = WellPitGeom.Build(Well(), cfg, (x, y) => 105.0);
            Assert.True(s.Outer != null && s.Outer.Count >= 3);
            double maxX = -1e9;
            for (int i = 0; i < s.Outer.Count; i++)
            {
                Assert.True(s.Outer[i].X <= 100.42, "floor crossed the fence");
                if (s.Outer[i].X > maxX) maxX = s.Outer[i].X;
            }
            Assert.True(maxX > 100.2);
            Assert.True(s.Berm != null);
            for (int i = 0; i < s.Berm.Count; i++)
                Assert.True(s.Berm[i].X <= 100.5, "berm crossed the fence");
        }

        [Fact]
        public void OpenFenceStopsBermAndSlope()
        {
            var cfg = Cfg();
            cfg.SlopeM = 1.0;
            cfg.Fence = new List<WellPt> { new WellPt(2.0, -20.0, 0), new WellPt(2.0, 20.0, 0) };
            cfg.FenceClosed = false;
            var w = Well();
            w.X = 0;
            w.Y = 0;
            var s = WellPitGeom.Build(w, cfg, (x, y) => 105.0);
            Assert.True(s.Berm != null && s.Berm.Count >= 4);
            for (int i = 0; i < s.Berm.Count; i++)
                Assert.True(s.Berm[i].X < 2.08, "berm crossed the fence");
            if (s.SlopeRays != null)
            {
                for (int i = 0; i < s.SlopeRays.Count; i++)
                {
                    if (s.SlopeRays[i] == null || s.SlopeRays[i].Length < 2) continue;
                    Assert.True(s.SlopeRays[i][1].X < 2.08, "slope crossed the fence");
                }
            }
        }

        [Fact]
        public void FenceCutsThePitAndDropsTheSlopeOnTheLine()
        {
            var cfg = Cfg();
            cfg.SlopeM = 1.0;
            cfg.Fence = new List<WellPt> { new WellPt(100.4, 190.0, 0), new WellPt(100.4, 210.0, 0) };
            cfg.FenceClosed = false;
            var s = WellPitGeom.Build(Well(), cfg, (x, y) => 105.0);
            double maxFloor = -1e9, minBerm = 1e9, maxBerm = -1e9;
            bool crestOnLine = false;
            for (int i = 0; i < s.Outer.Count; i++)
                if (s.Outer[i].X > maxFloor) maxFloor = s.Outer[i].X;
            Assert.InRange(maxFloor, 100.35, 100.42);
            for (int i = 0; i < s.Berm.Count; i++)
            {
                if (s.Berm[i].X < minBerm) minBerm = s.Berm[i].X;
                if (s.Berm[i].X > maxBerm) maxBerm = s.Berm[i].X;
                if (Math.Abs(s.Berm[i].X - 100.4) < 0.05) crestOnLine = true;
            }
            Assert.True(minBerm < 95.0, "far slope disappeared");
            Assert.True(maxBerm < 100.5, "slope crossed the fence");
            Assert.True(crestOnLine, "crest left the cut line");
            if (s.SlopeRays != null)
            {
                for (int i = 0; i < s.SlopeRays.Count; i++)
                {
                    var ray = s.SlopeRays[i];
                    if (ray == null || ray.Length < 2) continue;
                    Assert.True(ray[1].X < 100.5, "ray crossed the fence");
                    if (Math.Abs(ray[0].X - 100.4) < 0.05)
                        Assert.True(ray[1].X < ray[0].X + 0.05, "slope off the cut");
                }
            }
        }

        [Fact]
        public void FenceChamfersOnlyTheBermCorner()
        {
            var cfg = Cfg();
            cfg.SlopeM = 1.0;
            cfg.FenceClosed = true;
            cfg.Fence = new List<WellPt>
            {
                new WellPt(90, 202, 0), new WellPt(100, 202, 0),
                new WellPt(100, 210, 0), new WellPt(90, 210, 0)
            };
            var s = WellPitGeom.Build(Well(), cfg, (x, y) => 105.0);
            var sb = new System.Text.StringBuilder();
            sb.Append("FLOOR");
            for (int i = 0; i < s.Outer.Count; i++)
                sb.AppendFormat(" ({0:0.00},{1:0.00})", s.Outer[i].X, s.Outer[i].Y);
            sb.Append(" BERM");
            for (int i = 0; i < s.Berm.Count; i++)
                sb.AppendFormat(" ({0:0.00},{1:0.00})", s.Berm[i].X, s.Berm[i].Y);
            double minFx = 1e9, maxFx = -1e9, minFy = 1e9, maxFy = -1e9;
            for (int i = 0; i < s.Outer.Count; i++)
            {
                if (s.Outer[i].X < minFx) minFx = s.Outer[i].X;
                if (s.Outer[i].X > maxFx) maxFx = s.Outer[i].X;
                if (s.Outer[i].Y < minFy) minFy = s.Outer[i].Y;
                if (s.Outer[i].Y > maxFy) maxFy = s.Outer[i].Y;
            }
            Assert.True(minFx < 99 && maxFx > 101 && minFy < 199 && maxFy > 201, sb.ToString());
            bool ate = false, onCorner = false;
            double minBy = 1e9, maxBx = -1e9;
            for (int i = 0; i < s.Berm.Count; i++)
            {
                if (s.Berm[i].Y < minBy) minBy = s.Berm[i].Y;
                if (s.Berm[i].X > maxBx) maxBx = s.Berm[i].X;
                if (s.Berm[i].X < 99.9 && s.Berm[i].Y > 202.15) ate = true;
                double dx = s.Berm[i].X - 100.0, dy = s.Berm[i].Y - 202.0;
                if (dx * dx + dy * dy < 0.04) onCorner = true;
            }
            Assert.True(minBy < 195 && maxBx > 105 && !ate && onCorner, sb.ToString());
        }

        [Fact]
        public void SandRectangleLosesTheCornerTheFenceCovers()
        {
            var sand = WellPitGeom.Rect(100, 200, 100, 1, 0, 0, 1, 1.1, 1.1);
            var fence = new List<WellPt>
            {
                new WellPt(100.4, 200.4, 0), new WellPt(103, 200.4, 0),
                new WellPt(103, 203, 0), new WellPt(100.4, 203, 0)
            };
            var cut = WellPitGeom.ClipAgainstFence(sand, fence, true, 100, 200);
            Assert.True(cut != null && cut.Count >= 4);
            bool ate = false, onLine = false, kept = false;
            for (int i = 0; i < cut.Count; i++)
            {
                if (cut[i].X > 100.45 && cut[i].Y > 200.45) ate = true;
                if (Math.Abs(cut[i].X - 100.4) < 0.02 || Math.Abs(cut[i].Y - 200.4) < 0.02)
                    onLine = true;
                if (cut[i].X < 99.5 && cut[i].Y < 199.5) kept = true;
            }
            Assert.True(!ate && onLine && kept);
        }

        [Fact]
        public void TwoFencesNotchTwoCorners()
        {
            var cfg = Cfg();
            cfg.SlopeM = 1.0;
            cfg.Fences = new List<WellFence>
            {
                new WellFence
                {
                    Closed = true,
                    Pts = new List<WellPt>
                    {
                        new WellPt(100, 202, 0), new WellPt(110, 202, 0),
                        new WellPt(110, 210, 0), new WellPt(100, 210, 0)
                    }
                },
                new WellFence
                {
                    Closed = true,
                    Pts = new List<WellPt>
                    {
                        new WellPt(90, 190, 0), new WellPt(100, 190, 0),
                        new WellPt(100, 198, 0), new WellPt(90, 198, 0)
                    }
                }
            };
            var s = WellPitGeom.Build(Well(), cfg, (x, y) => 105.0);
            double minFx = 1e9, maxFx = -1e9, minFy = 1e9, maxFy = -1e9;
            for (int i = 0; i < s.Outer.Count; i++)
            {
                if (s.Outer[i].X < minFx) minFx = s.Outer[i].X;
                if (s.Outer[i].X > maxFx) maxFx = s.Outer[i].X;
                if (s.Outer[i].Y < minFy) minFy = s.Outer[i].Y;
                if (s.Outer[i].Y > maxFy) maxFy = s.Outer[i].Y;
            }
            Assert.True(minFx < 99 && maxFx > 101 && minFy < 199 && maxFy > 201);
            bool ateN = false, ateS = false, onN = false, onS = false;
            double minBx = 1e9, maxBx = -1e9, minBy = 1e9, maxBy = -1e9;
            for (int i = 0; i < s.Berm.Count; i++)
            {
                if (s.Berm[i].X < minBx) minBx = s.Berm[i].X;
                if (s.Berm[i].X > maxBx) maxBx = s.Berm[i].X;
                if (s.Berm[i].Y < minBy) minBy = s.Berm[i].Y;
                if (s.Berm[i].Y > maxBy) maxBy = s.Berm[i].Y;
                if (s.Berm[i].X > 100.2 && s.Berm[i].Y > 202.2) ateN = true;
                if (s.Berm[i].X < 99.8 && s.Berm[i].Y < 197.8) ateS = true;
                double dxN = s.Berm[i].X - 100.0, dyN = s.Berm[i].Y - 202.0;
                if (dxN * dxN + dyN * dyN < 0.04) onN = true;
                double dxS = s.Berm[i].X - 100.0, dyS = s.Berm[i].Y - 198.0;
                if (dxS * dxS + dyS * dyS < 0.04) onS = true;
            }
            Assert.True(!ateN && !ateS && onN && onS && maxBx > 105 && minBx < 95
                && minBy < 195 && maxBy > 205);
            if (s.SlopeRays != null)
            {
                for (int i = 0; i < s.SlopeRays.Count; i++)
                {
                    var ray = s.SlopeRays[i];
                    if (ray == null || ray.Length < 2) continue;
                    Assert.True(!(ray[1].X > 100.2 && ray[1].Y > 202.2));
                    Assert.True(!(ray[1].X < 99.8 && ray[1].Y < 197.8));
                }
            }
            var berm0 = new List<WellPt>(s.Berm);
            int held = 0;
            for (int i = 0; i < berm0.Count; i++)
                if (WellPitGeom.PointOnAnyFence(cfg, berm0[i].X, berm0[i].Y, 0.001))
                    held++;
            Assert.True(held >= 2);
            double fa, fc, ba, bc, fn, fp;
            WellPlanNote.ApplyAsBuilt(s, 100, 200, 0.15, 5, cfg, out fa, out fc, out ba, out bc, out fn, out fp);
            bool moved = false;
            for (int i = 0; i < berm0.Count; i++)
            {
                double dx = s.Berm[i].X - berm0[i].X;
                double dy = s.Berm[i].Y - berm0[i].Y;
                if (WellPitGeom.PointOnAnyFence(cfg, berm0[i].X, berm0[i].Y, 0.001))
                    Assert.True(dx * dx + dy * dy < 1e-12);
                else if (dx * dx + dy * dy > 1e-4)
                    moved = true;
            }
            Assert.True(moved);

            var sand = WellPitGeom.Rect(100, 200, 100, 1, 0, 0, 1, 1.1, 1.1);
            var sandCfg = new WellPitCfg
            {
                Fences = new List<WellFence>
                {
                    new WellFence
                    {
                        Closed = true,
                        Pts = new List<WellPt>
                        {
                            new WellPt(100.4, 200.4, 0), new WellPt(103, 200.4, 0),
                            new WellPt(103, 203, 0), new WellPt(100.4, 203, 0)
                        }
                    },
                    new WellFence
                    {
                        Closed = true,
                        Pts = new List<WellPt>
                        {
                            new WellPt(96, 196, 0), new WellPt(99.0, 196, 0),
                            new WellPt(99.0, 199.0, 0), new WellPt(96, 199.0, 0)
                        }
                    }
                }
            };
            var cut = WellPitGeom.ClipAllFences(sand, sandCfg, 100, 200);
            bool ateA = false, ateB = false, kept = false;
            for (int i = 0; i < cut.Count; i++)
            {
                if (cut[i].X > 100.45 && cut[i].Y > 200.45) ateA = true;
                if (cut[i].X < 98.95 && cut[i].Y < 198.95) ateB = true;
                if (cut[i].X > 100.5 && cut[i].Y < 199.5) kept = true;
            }
            Assert.True(cut != null && cut.Count >= 4 && !ateA && !ateB && kept);
        }

        [Fact]
        public void SizeToleranceLeavesTheFenceCutOnTheLine()
        {
            var cfg = Cfg();
            cfg.SlopeM = 1.0;
            cfg.FenceClosed = true;
            cfg.Fence = new List<WellPt>
            {
                new WellPt(90, 202, 0), new WellPt(100, 202, 0),
                new WellPt(100, 210, 0), new WellPt(90, 210, 0)
            };
            var s = WellPitGeom.Build(Well(), cfg, (x, y) => 105.0);
            var berm0 = new List<WellPt>(s.Berm);
            int held = 0;
            for (int i = 0; i < berm0.Count; i++)
                if (WellPitGeom.PointOnFence(cfg.Fence, true, berm0[i].X, berm0[i].Y, 0.001))
                    held++;
            Assert.True(held >= 2);
            double fa, fc, ba, bc, fn, fp;
            WellPlanNote.ApplyAsBuilt(s, 100, 200, 0.15, 5, cfg, out fa, out fc, out ba, out bc, out fn, out fp);
            bool moved = false;
            for (int i = 0; i < berm0.Count; i++)
            {
                double dx = s.Berm[i].X - berm0[i].X;
                double dy = s.Berm[i].Y - berm0[i].Y;
                bool on = WellPitGeom.PointOnFence(cfg.Fence, true, berm0[i].X, berm0[i].Y, 0.001);
                if (on)
                    Assert.True(dx * dx + dy * dy < 1e-12);
                else if (dx * dx + dy * dy > 1e-4)
                    moved = true;
            }
            Assert.True(moved);

            var cut = Cfg();
            cut.SlopeM = 1.0;
            cut.FenceClosed = false;
            cut.Fence = new List<WellPt> { new WellPt(100.4, 190, 0), new WellPt(100.4, 210, 0) };
            var s2 = WellPitGeom.Build(Well(), cut, (x, y) => 105.0);
            var floor0 = new List<WellPt>(s2.Outer);
            int onFloor = 0;
            WellPlanNote.ApplyAsBuilt(s2, 100, 200, 0.15, 5, cut, out fa, out fc, out ba, out bc, out fn, out fp);
            bool floorMoved = false;
            for (int i = 0; i < floor0.Count; i++)
            {
                double dx = s2.Outer[i].X - floor0[i].X;
                double dy = s2.Outer[i].Y - floor0[i].Y;
                if (WellPitGeom.PointOnFence(cut.Fence, false, floor0[i].X, floor0[i].Y, 0.001))
                {
                    onFloor++;
                    Assert.True(dx * dx + dy * dy < 1e-12);
                }
                else if (dx * dx + dy * dy > 1e-4)
                    floorMoved = true;
            }
            Assert.True(onFloor >= 1);
            Assert.True(floorMoved);
        }

        [Fact]
        public void ClosedFenceKeepsBermInside()
        {
            var cfg = Cfg();
            cfg.SlopeM = 1.0;
            cfg.Fence = new List<WellPt>
            {
                new WellPt(-3, -3, 0), new WellPt(3, -3, 0),
                new WellPt(3, 3, 0), new WellPt(-3, 3, 0)
            };
            cfg.FenceClosed = true;
            var w = Well();
            w.X = 0;
            w.Y = 0;
            var s = WellPitGeom.Build(w, cfg, (x, y) => 105.0);
            Assert.True(s.Berm != null && s.Berm.Count >= 4);
            for (int i = 0; i < s.Berm.Count; i++)
            {
                Assert.True(s.Berm[i].X > -3.08 && s.Berm[i].X < 3.08);
                Assert.True(s.Berm[i].Y > -3.08 && s.Berm[i].Y < 3.08);
            }
        }

        [Fact]
        public void DistantFenceDoesNotWarpTheOtherPit()
        {
            var local = new List<WellPt>
            {
                new WellPt(100.2, 200.8, 0), new WellPt(103, 200.8, 0),
                new WellPt(103, 203, 0), new WellPt(100.2, 203, 0)
            };
            var own = Cfg();
            own.SlopeM = 1.0;
            own.FenceClosed = true;
            own.Fence = local;
            var sOwn = WellPitGeom.Build(Well(), own, (x, y) => 105.0);
            var both = Cfg();
            both.SlopeM = 1.0;
            both.Fences = new List<WellFence>
            {
                new WellFence { Closed = true, Pts = local },
                new WellFence
                {
                    Closed = true,
                    Pts = new List<WellPt>
                    {
                        new WellPt(140, 190, 0), new WellPt(160, 190, 0),
                        new WellPt(160, 210, 0), new WellPt(140, 210, 0)
                    }
                }
            };
            var sBoth = WellPitGeom.Build(Well(), both, (x, y) => 105.0);
            Assert.Equal(sOwn.Outer.Count, sBoth.Outer.Count);
            Assert.Equal(sOwn.Berm.Count, sBoth.Berm.Count);
            for (int i = 0; i < sOwn.Outer.Count; i++)
            {
                Assert.Equal(sOwn.Outer[i].X, sBoth.Outer[i].X, 6);
                Assert.Equal(sOwn.Outer[i].Y, sBoth.Outer[i].Y, 6);
            }
            for (int i = 0; i < sOwn.Berm.Count; i++)
            {
                Assert.Equal(sOwn.Berm[i].X, sBoth.Berm[i].X, 6);
                Assert.Equal(sOwn.Berm[i].Y, sBoth.Berm[i].Y, 6);
            }
            bool notched = false;
            for (int i = 0; i < sBoth.Outer.Count; i++)
            {
                if (Math.Abs(sBoth.Outer[i].Y - 200.8) < 0.02 && sBoth.Outer[i].X > 100.3)
                    notched = true;
            }
            Assert.True(notched, "own fence still notches the floor");
        }

        [Fact]
        public void OpenStubInsideThePitDoesNotSliceTheFarSide()
        {
            var plain = Cfg();
            plain.SlopeM = 1.0;
            var s0 = WellPitGeom.Build(Well(), plain, (x, y) => 105.0);
            var cfg = Cfg();
            cfg.SlopeM = 1.0;
            cfg.FenceClosed = false;
            cfg.Fence = new List<WellPt>
            {
                new WellPt(102.0, 200.6, 0),
                new WellPt(100.6, 200.6, 0)
            };
            var s = WellPitGeom.Build(Well(), cfg, (x, y) => 105.0);
            double maxY = -1e9, minX = 1e9;
            for (int i = 0; i < s.Outer.Count; i++)
            {
                if (s.Outer[i].Y > maxY) maxY = s.Outer[i].Y;
                if (s.Outer[i].X < minX) minX = s.Outer[i].X;
            }
            Assert.True(maxY > 201.0, "stub sliced the far side of the floor");
            Assert.True(minX < 99.0, "far floor corner disappeared");
            Assert.Equal(s0.Outer.Count, s.Outer.Count);
            double bermMax = -1e9;
            for (int i = 0; i < s.Berm.Count; i++)
                if (s.Berm[i].Y > bermMax) bermMax = s.Berm[i].Y;
            Assert.True(bermMax > 205.0, "stub sliced the berm");
        }

        [Fact]
        public void BermPointBesideTheFenceSitsOnTheLine()
        {
            var cfg = Cfg();
            cfg.SlopeM = 1.0;
            cfg.FenceClosed = true;
            cfg.Fence = new List<WellPt>
            {
                new WellPt(100.2, 200.8, 0), new WellPt(103, 200.8, 0),
                new WellPt(103, 203, 0), new WellPt(100.2, 203, 0)
            };
            var s = WellPitGeom.Build(Well(), cfg, (x, y) => 105.0);
            int n = s.Berm.Count;
            for (int i = 0; i < n; i++)
            {
                var p = s.Berm[i];
                if (WellPitGeom.PointOnFence(cfg.Fence, true, p.X, p.Y, 0.02)) continue;
                var prev = s.Berm[(i + n - 1) % n];
                var next = s.Berm[(i + 1) % n];
                bool neighbor = WellPitGeom.PointOnFence(cfg.Fence, true, prev.X, prev.Y, 0.02)
                    || WellPitGeom.PointOnFence(cfg.Fence, true, next.X, next.Y, 0.02);
                if (!neighbor) continue;
                Assert.False(WellPitGeom.PointOnFence(cfg.Fence, true, p.X, p.Y, 0.12),
                    "berm kink beside the fence");
            }
        }

        [Fact]
        public void MeanDepthAveragesFloorAgainstTin()
        {
            var s = new WellPitShape
            {
                Bottoms = new List<List<WellPt>>
                {
                    new List<WellPt>
                    {
                        new WellPt(0, 0, 102),
                        new WellPt(2, 0, 102),
                        new WellPt(2, 2, 102),
                        new WellPt(0, 2, 102)
                    }
                }
            };
            Assert.Equal(3.0, WellPitGeom.MeanDepth(s, (x, y) => 105.0), 3);
            Assert.Equal("Hср=3,00", WellPitGeom.MeanDepthLabel(s, (x, y) => 105.0));
        }

        [Fact]
        public void PitStatsLabelHasMeanDepthAndAreas()
        {
            var floor = new List<WellPt>
            {
                new WellPt(0, 0, 102),
                new WellPt(2, 0, 102),
                new WellPt(2, 2, 102),
                new WellPt(0, 2, 102)
            };
            var berm = new List<WellPt>
            {
                new WellPt(-1, -1, 105),
                new WellPt(3, -1, 105),
                new WellPt(3, 3, 105),
                new WellPt(-1, 3, 105)
            };
            var s = new WellPitShape
            {
                Bottoms = new List<List<WellPt>> { floor },
                Berm = berm
            };
            Assert.Equal(4.0, WellPitGeom.FloorArea(s), 3);
            Assert.Equal(16.0, WellPitGeom.BermArea(s), 3);
            double cx, cy;
            Assert.True(WellPitGeom.PitCentroid(s, out cx, out cy));
            Assert.Equal(1.0, cx, 3);
            Assert.Equal(1.0, cy, 3);
            string t = WellPitGeom.PitStatsLabel(s, (x, y) => 105.0);
            Assert.Contains("Hср=3,00", t);
            Assert.Contains("Sдна=4,00", t);
            Assert.Contains("Sбр=16,00", t);
        }

        [Fact]
        public void TwoFloorsOnePitSumsFloorArea()
        {
            var a = new List<WellPt>
            {
                new WellPt(0, 0, 100), new WellPt(2, 0, 100),
                new WellPt(2, 2, 100), new WellPt(0, 2, 100)
            };
            var b = new List<WellPt>
            {
                new WellPt(4, 0, 100), new WellPt(6, 0, 100),
                new WellPt(6, 2, 100), new WellPt(4, 2, 100)
            };
            var berm = new List<WellPt>
            {
                new WellPt(-1, -1, 103), new WellPt(7, -1, 103),
                new WellPt(7, 3, 103), new WellPt(-1, 3, 103)
            };
            var s = new WellPitShape
            {
                Bottoms = new List<List<WellPt>> { a, b },
                Berm = berm
            };
            Assert.Equal(8.0, WellPitGeom.FloorArea(s), 3);
            Assert.Equal(32.0, WellPitGeom.BermArea(s), 3);
            string t = WellPitGeom.PitStatsLabel(s, (x, y) => 103.0);
            Assert.Contains("Hср=3,00", t);
            Assert.Contains("Sдна=8,00", t);
            Assert.Contains("Sбр=32,00", t);
        }

        static double DistXy(WellPt a, WellPt b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        [Fact]
        public void NearRightAngleBranchSnapsToSquareCorner()
        {
            double a1 = 186.4 * Math.PI / 180.0;
            double a2 = 96.6 * Math.PI / 180.0;
            var w = new WellPitInput
            {
                X = 0, Y = 0, Diam = 1.0, Sump = 100,
                AxisX = Math.Cos(a1), AxisY = Math.Sin(a1)
            };
            var berm = new List<WellPt>
            {
                new WellPt(-8, -8, 100), new WellPt(8, -8, 100),
                new WellPt(8, 8, 100), new WellPt(-8, 8, 100)
            };
            var pipes = new List<WellPipeSeg>
            {
                new WellPipeSeg { X0 = 0, Y0 = 0, X1 = Math.Cos(a1) * 20, Y1 = Math.Sin(a1) * 20, Invert0 = 99.5, Diam = 0.315, FarR = 0.5 },
                new WellPipeSeg { X0 = 0, Y0 = 0, X1 = Math.Cos(a2) * 12, Y1 = Math.Sin(a2) * 12, Invert0 = 99.5, Diam = 0.315, FarR = 0.5 }
            };
            double hw = TrenchWidth.For(0.315, JointType.Socket) * 0.5;
            var hws = new List<double> { hw, hw };
            List<WellPt> side;
            Assert.True(WellPitGeom.TrenchRect(w, pipes[1], berm, hw, hw, out side));
            double vx = side[0].X - side[1].X, vy = side[0].Y - side[1].Y;
            double vl = Math.Sqrt(vx * vx + vy * vy);
            double along = (vx * w.AxisX + vy * w.AxisY) / vl;
            Assert.True(Math.Abs(along) < 1e-6, along.ToString("0.0000"));
            Assert.Equal(Math.Cos(a2) * 12, pipes[1].X1, 6);
            var blue = WellPitGeom.UnionTrenches(w, berm, pipes, hws, hws);
            double best = 180;
            int hits = 0;
            for (int k = 0; k < blue.Count; k++)
            {
                var pts = blue[k].Pts;
                int n = pts.Count;
                int nSeg = blue[k].Closed ? n : n - 1;
                for (int i = 1; i < nSeg; i++)
                {
                    var p = pts[i];
                    var a = pts[i - 1];
                    var c = pts[(i + 1) % n];
                    double v1x = p.X - a.X, v1y = p.Y - a.Y;
                    double v2x = c.X - p.X, v2y = c.Y - p.Y;
                    double l1 = Math.Sqrt(v1x * v1x + v1y * v1y);
                    double l2 = Math.Sqrt(v2x * v2x + v2y * v2y);
                    if (l1 < 2 || l2 < 2) continue;
                    double d = Math.Sqrt(p.X * p.X + p.Y * p.Y);
                    if (d < 0.55 || d > 2.2) continue;
                    double cos = (v1x * v2x + v1y * v2y) / (l1 * l2);
                    if (cos > 1) cos = 1;
                    if (cos < -1) cos = -1;
                    double ang = Math.Acos(cos) * 180.0 / Math.PI;
                    if (ang < best) best = ang;
                    hits++;
                }
            }
            Assert.True(hits >= 1);
            Assert.True(Math.Abs(best - 90.0) < 0.15, best.ToString("0.00"));

            double off = a1 + 80.0 * Math.PI / 180.0;
            var skew = new WellPipeSeg
            {
                X0 = 0, Y0 = 0,
                X1 = Math.Cos(off) * 12, Y1 = Math.Sin(off) * 12,
                Invert0 = 99.5, Diam = 0.315
            };
            List<WellPt> skewRect;
            Assert.True(WellPitGeom.TrenchRect(w, skew, berm, hw, hw, out skewRect));
            double sx = skewRect[0].X - skewRect[1].X, sy = skewRect[0].Y - skewRect[1].Y;
            double sl = Math.Sqrt(sx * sx + sy * sy);
            double sdot = Math.Abs((sx * w.AxisX + sy * w.AxisY) / sl);
            Assert.True(sdot > 0.1, sdot.ToString("0.000"));
        }

        [Fact]
        public void RightAngleWallsContinuePastTheWell()
        {
            var w = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100, AxisX = 1, AxisY = 0 };
            var berm = new List<WellPt>
            {
                new WellPt(-8, -8, 100), new WellPt(8, -8, 100),
                new WellPt(8, 8, 100), new WellPt(-8, 8, 100)
            };
            var east = new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 20, Y1 = 0, Invert0 = 99.5, Diam = 0.3 };
            var north = new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 0, Y1 = 12, Invert0 = 99.5, Diam = 0.3 };
            var pipes = new List<WellPipeSeg> { east, north };
            double hw = 0.40;
            var reach = new List<double> { hw, hw };
            Assert.Equal(hw, WellPitGeom.ContinueBack(w, east, pipes, reach), 6);
            Assert.Equal(hw, WellPitGeom.ContinueBack(w, north, pipes, reach), 6);
            Assert.Equal(0.0, WellPitGeom.ContinueBack(w, east,
                new List<WellPipeSeg> { east }, new List<double> { hw }), 6);

            var west = new WellPipeSeg { X0 = 0, Y0 = 0, X1 = -20, Y1 = 0, Invert0 = 99.5, Diam = 0.3 };
            var opposite = new List<WellPipeSeg> { east, west };
            Assert.Equal(0.0, WellPitGeom.ContinueBack(w, east, opposite, reach), 6);

            double off = 80.0 * Math.PI / 180.0;
            var skew = new WellPipeSeg
            {
                X0 = 0, Y0 = 0,
                X1 = Math.Cos(off) * 12, Y1 = Math.Sin(off) * 12,
                Invert0 = 99.5, Diam = 0.3
            };
            var skews = new List<WellPipeSeg> { east, skew };
            Assert.Equal(0.0, WellPitGeom.ContinueBack(w, east, skews, reach), 6);
            Assert.Equal(0.0, WellPitGeom.ContinueBack(w, skew, skews, reach), 6);

            List<WellPt> plain;
            Assert.True(WellPitGeom.TrenchRect(w, east, berm, hw, hw, out plain));
            Assert.Equal(0.0, (plain[1].X + plain[2].X) * 0.5, 3);

            List<WellPt> a, b;
            Assert.True(WellPitGeom.TrenchRect(w, east, berm, hw, hw, hw, out a));
            Assert.True(WellPitGeom.TrenchRect(w, north, berm, hw, hw, hw, out b));
            Assert.Equal(-hw, (a[1].X + a[2].X) * 0.5, 3);
            Assert.Equal(0.0, (a[1].Y + a[2].Y) * 0.5, 3);
            Assert.Equal(Math.Cos(0) * 20, east.X1, 6);

            var red = WellPitGeom.UnionRects(new List<List<WellPt>> { a, b }, 99.5);
            bool spur = false;
            bool corner = false;
            for (int k = 0; k < red.Count; k++)
            {
                var pts = red[k].Pts;
                if (pts == null) continue;
                int n = pts.Count;
                for (int i = 0; i < n; i++)
                {
                    var p = pts[i];
                    if (Math.Abs(p.X) < 1.5 && Math.Abs(p.Y) < 1.5
                        && (Math.Abs(p.X) < 0.05 || Math.Abs(p.Y) < 0.05))
                        spur = true;
                    if (Math.Abs(p.X - hw) > 0.02 || Math.Abs(p.Y - hw) > 0.02) continue;
                    var prev = pts[(i - 1 + n) % n];
                    var next = pts[(i + 1) % n];
                    double e1x = p.X - prev.X, e1y = p.Y - prev.Y;
                    double e2x = next.X - p.X, e2y = next.Y - p.Y;
                    bool h1 = Math.Abs(e1y) < 0.02 && Math.Abs(e1x) > 0.2;
                    bool v1 = Math.Abs(e1x) < 0.02 && Math.Abs(e1y) > 0.2;
                    bool h2 = Math.Abs(e2y) < 0.02 && Math.Abs(e2x) > 0.2;
                    bool v2 = Math.Abs(e2x) < 0.02 && Math.Abs(e2y) > 0.2;
                    if ((h1 && v2) || (v1 && h2)) corner = true;
                }
            }
            Assert.False(spur);
            Assert.True(corner);
            Assert.True(InsideAny(red, -0.15, 0));
            Assert.True(InsideAny(red, 0.2, 0.2));
            Assert.False(InsideAny(red, -1.0, 1.0));
        }

        [Fact]
        public void SandHatchStopsAtTrenchAndWell()
        {
            var w = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100, AxisX = 1, AxisY = 0 };
            var berm = SquareBerm(5);
            var pipe = new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 20, Y1 = 0, Invert0 = 99.5, Diam = 0.3, FarR = 0.5 };
            List<WellPt> rect;
            Assert.True(WellPitGeom.TrenchRect(w, pipe, berm, 0.30, 0.30, out rect));
            var rects = new List<List<WellPt>> { rect };
            var blue = WellPitGeom.UnionTrenchesAll(rects, new[] { 0.0 }, new[] { 0.0 }, new[] { 0.5 }, 99.5, false);
            Assert.Contains(blue, l => l.Closed && l.Pts.Count >= 4);
            var holes = WellPitGeom.SandHoles(blue, new[] { 0.0 }, new[] { 0.0 }, new[] { 0.5 }, 99.5);
            Assert.True(InsideAny(holes, 0, 0));
            Assert.True(InsideAny(holes, 2, 0));
            Assert.False(InsideAny(holes, 3, 3));
        }

        [Fact]
        public void PlanHatchesSplitTrenchWellAndBackfill()
        {
            var w = new WellPitInput { X = 0, Y = 0, Diam = 1.0, Sump = 100, AxisX = 1, AxisY = 0 };
            var berm = SquareBerm(8);
            var pipe = new WellPipeSeg { X0 = 0, Y0 = 0, X1 = 20, Y1 = 0, Invert0 = 99.5, Diam = 0.3 };
            List<WellPt> rect;
            Assert.True(WellPitGeom.TrenchRect(w, pipe, berm, 0.40, 0.40, out rect));
            var rects = new List<List<WellPt>> { rect };
            var raw = WellPitGeom.UnionRects(rects, 99.5, false);
            Assert.True(MaxX(raw) > 7.99);
            var pack = WellPitGeom.PlanHatches(
                rects, new[] { 0.0 }, new[] { 0.0 }, new[] { 0.5 },
                new List<List<WellPt>> { berm }, 99.5);
            Assert.True(InOuterNotHole(pack.Solid, 2, 0));
            Assert.True(InOuterNotHole(pack.Solid, 0.2, 0));
            Assert.False(InOuterNotHole(pack.Solid, -0.2, 0.2));
            Assert.True(InHole(pack.Cut, 0.2, 0) || InHole(pack.Cut, 0, 0));
            Assert.True(InOuterNotHole(pack.Cut, 2, 0));
            Assert.False(InHole(pack.Cut, 2, 0));
            Assert.True(InOuterNotHole(pack.Fill, 3, 3));
            Assert.False(InOuterNotHole(pack.Fill, 2, 0));
            Assert.False(InHole(pack.Fill, 2, 0));
            Assert.False(InOuterNotHole(pack.Fill, 0, 0));
            Assert.False(InOuterNotHole(pack.Fill, 0, 0.45));
            Assert.True(InOuterNotHole(pack.Fill, 2, 0.55));
        }

        [Fact]
        public void BackfillNotchHoldsAtLargeCoordinates()
        {
            const double ox = 2338919.0;
            var berm = new List<WellPt>
            {
                new WellPt(ox - 8, -8, 0), new WellPt(ox + 8, -8, 0),
                new WellPt(ox + 8, 8, 0), new WellPt(ox - 8, 8, 0)
            };
            var trench = new List<WellPt>
            {
                new WellPt(ox, -0.4, 0), new WellPt(ox + 8, -0.4, 0),
                new WellPt(ox + 8, 0.4, 0), new WellPt(ox, 0.4, 0)
            };
            var pack = WellPitGeom.PlanHatches(
                new List<List<WellPt>> { trench },
                new[] { ox }, new[] { 0.0 }, new[] { 0.5 },
                new List<List<WellPt>> { berm }, 100.0);
            Assert.True(InOuterNotHole(pack.Fill, ox + 7.5, 7.5));
            Assert.False(InOuterNotHole(pack.Fill, ox + 2, 0));
            Assert.False(InOuterNotHole(pack.Fill, ox, 0.45));
            Assert.True(InOuterNotHole(pack.Fill, ox + 2, 0.55));
        }

        [Fact]
        public void BackfillVolumeStopsUnderTheCap()
        {
            var w = new WellPitInput
            {
                X = 0, Y = 0, Diam = 1.0, Sump = 100, AxisX = 1, AxisY = 0, Rim = 103
            };
            var c = new WellPitCfg
            {
                TrenchGap = 0.50, SandGap = 0.20, Bedding = 0.10, SlopeM = 0.0
            };
            var s = WellPitGeom.Build(w, c, (x, y) => 103.0);
            var holes = new List<WellBackfillHole>
            {
                new WellBackfillHole
                {
                    X = 0, Y = 0, R = 0.5, ZSeat = 100,
                    Sand = WellPitGeom.SandRect(w, c)
                }
            };
            double vCap = WellPitGeom.BackfillVolume(s, (x, y) => 103.0, (x, y) => 101.5, holes, 0.05);
            double vDay = WellPitGeom.BackfillVolume(s, (x, y) => 103.0, (x, y) => 103.0, holes, 0.05);
            double vHi = WellPitGeom.BackfillVolume(s, (x, y) => 103.0, (x, y) => 110.0, holes, 0.05);
            double sand = 1.4 * 1.4;
            double well = Math.PI * 0.25;
            double outside = 4.0 - sand;
            double beside = sand - well;
            double expect = outside * (101.5 - 99.9) + beside * (101.5 - 100.0);
            Assert.InRange(vCap, expect - 0.45, expect + 0.45);
            Assert.True(vDay > vCap + 3.0);
            Assert.InRange(vHi, vDay - 0.35, vDay + 0.35);
            Assert.True(double.IsNaN(WellPitGeom.BackfillVolume(s, (x, y) => 103.0, null, holes, 0.25)));
            Assert.Null(WellPitGeom.BackfillVolumeLabel(double.NaN));
            Assert.Contains("Vзас=", WellPitGeom.BackfillVolumeLabel(vCap));
        }

        static bool InsideAny(List<PolyLoop> loops, double x, double y)
        {
            if (loops == null) return false;
            for (int i = 0; i < loops.Count; i++)
            {
                if (loops[i] == null || loops[i].Pts == null) continue;
                if (WellPitGeom.PointInPoly(loops[i].Pts, x, y)) return true;
            }
            return false;
        }

        static double MaxX(List<PolyLoop> loops)
        {
            double m = -1e99;
            if (loops == null) return m;
            for (int i = 0; i < loops.Count; i++)
            {
                var pts = loops[i] != null ? loops[i].Pts : null;
                if (pts == null) continue;
                for (int k = 0; k < pts.Count; k++)
                    if (pts[k].X > m) m = pts[k].X;
            }
            return m;
        }

        static bool InOuterNotHole(List<HatchLoopSet> sets, double x, double y)
        {
            if (sets == null) return false;
            for (int i = 0; i < sets.Count; i++)
            {
                var g = sets[i];
                if (g == null || g.Outer == null) continue;
                if (!WellPitGeom.PointInPoly(g.Outer, x, y)) continue;
                if (!InRingList(g.Holes, x, y)) return true;
            }
            return false;
        }

        static bool InHole(List<HatchLoopSet> sets, double x, double y)
        {
            if (sets == null) return false;
            for (int i = 0; i < sets.Count; i++)
            {
                var g = sets[i];
                if (g != null && InRingList(g.Holes, x, y)) return true;
            }
            return false;
        }

        static bool InRingList(List<List<WellPt>> rings, double x, double y)
        {
            if (rings == null) return false;
            for (int i = 0; i < rings.Count; i++)
                if (rings[i] != null && WellPitGeom.PointInPoly(rings[i], x, y))
                    return true;
            return false;
        }

        static double MaxXOfHole(List<HatchLoopSet> sets, double x, double y)
        {
            double m = -1e99;
            if (sets == null) return m;
            for (int i = 0; i < sets.Count; i++)
            {
                var g = sets[i];
                if (g == null || g.Holes == null) continue;
                for (int h = 0; h < g.Holes.Count; h++)
                {
                    var ring = g.Holes[h];
                    if (ring == null || !WellPitGeom.PointInPoly(ring, x, y)) continue;
                    for (int k = 0; k < ring.Count; k++)
                        if (ring[k].X > m) m = ring[k].X;
                }
            }
            return m;
        }

        static List<WellPt> Rect(double x0, double y0, double x1, double y1, double z)
        {
            return new List<WellPt>
            {
                new WellPt(x0, y0, z),
                new WellPt(x1, y0, z),
                new WellPt(x1, y1, z),
                new WellPt(x0, y1, z)
            };
        }

        [Fact]
        public void PlanAxisRunsThroughTheWellAndPastTheBerm()
        {
            var wells = new List<WellPt> { new WellPt(0, 0, 10) };
            var feet = new List<WellPt> { new WellPt(0, 0, 10) };
            var berms = new List<IList<WellPt>> { Rect(-2, -2, 2, 2, 12) };
            WellPt a, b;
            Assert.True(WellPlanAxis.Ends(wells, feet, berms, 1, 0, out a, out b));
            Assert.Equal(-3.0, Math.Min(a.X, b.X), 6);
            Assert.Equal(3.0, Math.Max(a.X, b.X), 6);
            Assert.Equal(0.0, a.Y, 6);
            Assert.Equal(0.0, b.Y, 6);
            Assert.Equal(10.0, a.Z, 6);
        }

        [Fact]
        public void PlanAxesCrossWhenWellsSitCrosswise()
        {
            var wells = new List<WellPt>
            {
                new WellPt(0, 0, 5),
                new WellPt(4, 1, 7)
            };
            var feet = new List<WellPt>
            {
                new WellPt(0, 0, 5),
                new WellPt(4, 1, 7)
            };
            var ax = new List<double> { 1.0, 0.0 };
            var ay = new List<double> { 0.0, 1.0 };
            var berms = new List<IList<WellPt>> { Rect(-2, -2, 6, 3, 6) };
            var segs = WellPlanAxis.Each(wells, feet, ax, ay, berms);
            Assert.Equal(4, segs.Count);
            Assert.Equal(0.0, segs[0].A.Y, 6);
            Assert.Equal(0.0, segs[0].B.Y, 6);
            Assert.Equal(-3.0, Math.Min(segs[0].A.X, segs[0].B.X), 6);
            Assert.Equal(7.0, Math.Max(segs[0].A.X, segs[0].B.X), 6);
            Assert.Equal(5.0, segs[0].A.Z, 6);
            Assert.Equal(0.0, segs[1].A.X, 6);
            Assert.Equal(0.0, segs[1].B.X, 6);
            Assert.Equal(-3.0, Math.Min(segs[1].A.Y, segs[1].B.Y), 6);
            Assert.Equal(4.0, Math.Max(segs[1].A.Y, segs[1].B.Y), 6);
            Assert.Equal(4.0, segs[2].A.X, 6);
            Assert.Equal(4.0, segs[2].B.X, 6);
            Assert.Equal(-3.0, Math.Min(segs[2].A.Y, segs[2].B.Y), 6);
            Assert.Equal(4.0, Math.Max(segs[2].A.Y, segs[2].B.Y), 6);
            Assert.Equal(7.0, segs[2].A.Z, 6);
            Assert.Equal(1.0, segs[3].A.Y, 6);
            Assert.Equal(1.0, segs[3].B.Y, 6);
            Assert.Equal(-3.0, Math.Min(segs[3].A.X, segs[3].B.X), 6);
            Assert.Equal(7.0, Math.Max(segs[3].A.X, segs[3].B.X), 6);
        }

        [Fact]
        public void PlanAxisFollowsThePitAxisWhenTheFootingIsCentered()
        {
            var wells = new List<WellPt> { new WellPt(0, 0, 0) };
            var feet = new List<WellPt> { new WellPt(0, 0, 0) };
            var berms = new List<IList<WellPt>> { Rect(-2, -3, 2, 5, 0) };
            WellPt a, b;
            Assert.True(WellPlanAxis.Ends(wells, feet, berms, 0, 1, out a, out b));
            Assert.Equal(0.0, a.X, 6);
            Assert.Equal(0.0, b.X, 6);
            Assert.Equal(-4.0, Math.Min(a.Y, b.Y), 6);
            Assert.Equal(6.0, Math.Max(a.Y, b.Y), 6);
        }

        [Fact]
        public void PlanAxisGoesThroughTheWellAndTheFootingMiddle()
        {
            var wells = new List<WellPt> { new WellPt(0, 0, 10) };
            var feet = new List<WellPt> { new WellPt(0, 3, 10) };
            var berms = new List<IList<WellPt>> { Rect(-2, -1, 2, 5, 12) };
            WellPt a, b;
            Assert.True(WellPlanAxis.Ends(wells, feet, berms, 1, 0, out a, out b));
            Assert.Equal(0.0, a.X, 6);
            Assert.Equal(0.0, b.X, 6);
            Assert.Equal(-2.0, Math.Min(a.Y, b.Y), 6);
            Assert.Equal(6.0, Math.Max(a.Y, b.Y), 6);
        }

        [Fact]
        public void PlanAxisOfEachWellFollowsItsOwnFooting()
        {
            var wells = new List<WellPt>
            {
                new WellPt(0, 0, 5),
                new WellPt(10, 0, 7)
            };
            var feet = new List<WellPt>
            {
                new WellPt(0, 0, 5),
                new WellPt(10, 3, 7)
            };
            var ax = new List<double> { 1.0, 1.0 };
            var ay = new List<double> { 0.0, 0.0 };
            var berms = new List<IList<WellPt>> { Rect(-1, -2, 12, 5, 6) };
            var segs = WellPlanAxis.Each(wells, feet, ax, ay, berms);
            Assert.Equal(4, segs.Count);
            Assert.Equal(0.0, segs[0].A.Y, 6);
            Assert.Equal(0.0, segs[0].B.Y, 6);
            Assert.Equal(-2.0, Math.Min(segs[0].A.X, segs[0].B.X), 6);
            Assert.Equal(13.0, Math.Max(segs[0].A.X, segs[0].B.X), 6);
            Assert.Equal(0.0, segs[1].A.X, 6);
            Assert.Equal(0.0, segs[1].B.X, 6);
            Assert.Equal(-3.0, Math.Min(segs[1].A.Y, segs[1].B.Y), 6);
            Assert.Equal(6.0, Math.Max(segs[1].A.Y, segs[1].B.Y), 6);
            Assert.Equal(10.0, segs[2].A.X, 6);
            Assert.Equal(10.0, segs[2].B.X, 6);
            Assert.Equal(-3.0, Math.Min(segs[2].A.Y, segs[2].B.Y), 6);
            Assert.Equal(6.0, Math.Max(segs[2].A.Y, segs[2].B.Y), 6);
            Assert.Equal(0.0, segs[3].A.Y, 6);
            Assert.Equal(0.0, segs[3].B.Y, 6);
            Assert.Equal(-2.0, Math.Min(segs[3].A.X, segs[3].B.X), 6);
            Assert.Equal(13.0, Math.Max(segs[3].A.X, segs[3].B.X), 6);
        }

        [Fact]
        public void PlanAxisDrawsThePerpendicularThroughTheWell()
        {
            var wells = new List<WellPt> { new WellPt(0, 0, 10) };
            var feet = new List<WellPt> { new WellPt(0, 0, 10) };
            var ax = new List<double> { 1.0 };
            var ay = new List<double> { 0.0 };
            var berms = new List<IList<WellPt>> { Rect(-2, -3, 2, 5, 12) };
            var segs = WellPlanAxis.Each(wells, feet, ax, ay, berms);
            Assert.Equal(2, segs.Count);
            Assert.Equal(0.0, segs[0].A.Y, 6);
            Assert.Equal(0.0, segs[0].B.Y, 6);
            Assert.Equal(-3.0, Math.Min(segs[0].A.X, segs[0].B.X), 6);
            Assert.Equal(3.0, Math.Max(segs[0].A.X, segs[0].B.X), 6);
            Assert.Equal(0.0, segs[1].A.X, 6);
            Assert.Equal(0.0, segs[1].B.X, 6);
            Assert.Equal(-4.0, Math.Min(segs[1].A.Y, segs[1].B.Y), 6);
            Assert.Equal(6.0, Math.Max(segs[1].A.Y, segs[1].B.Y), 6);
            Assert.Equal(10.0, segs[1].A.Z, 6);
        }

        [Fact]
        public void DashScaleKeepsTheCenterDashReadable()
        {
            Assert.Equal(8.0 / 3.75, WellPlanAxis.DashScale(0.75, 5.0, true), 6);
            Assert.Equal(1.2 / 3.75, WellPlanAxis.DashScale(0.75, 5.0, false), 6);
        }
    }
}
