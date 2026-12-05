using System.Collections.Generic;
using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class WellNotchTests
    {
        static Chain Pipe(double startR, double endR)
        {
            return Chain.Sort(new List<PipeSeg>
            {
                new PipeSeg
                {
                    X0 = 0, Y0 = 0, X1 = 10, Y1 = 0,
                    InvertStart = 100, InvertEnd = 100, Diam = 0.3,
                    StartR = startR, EndR = endR
                }
            });
        }

        static List<AxisPt> Surf(double z)
        {
            return new List<AxisPt>
            {
                new AxisPt { Ch = 0, X = 0, Y = 0, Invert = 100, Diam = 0.3, Surface = z },
                new AxisPt { Ch = 10, X = 10, Y = 0, Invert = 100, Diam = 0.3, Surface = z }
            };
        }

        [Fact]
        public void VerticalPitCutsOffsetAndShoulder()
        {
            var site = new WellNotch.Site { Center = 0, Radius = 0.5, Gap = 0.5, Slope = 0.5, ZToe = 100 };
            Assert.Equal(100.0, WellNotch.CutZ(0.9, site), 6);
            Assert.Equal(102.0, WellNotch.CutZ(2.0, site), 6);
            var top = new List<ChZ> { new ChZ(0, 102), new ChZ(10, 102) };
            var bot = new List<ChZ> { new ChZ(0, 100), new ChZ(10, 100) };
            double free = WellNotch.FreeArea(top, bot, 0.5, 10, new List<WellNotch.Site> { site });
            Assert.Equal(17.0, free, 4);
        }

        [Fact]
        public void SandIgnoresWellGap()
        {
            var cfg = new SectionConfig { Bedding = 0.10, ThkZash = 0.30, Joint = JointType.Socket, WellGap = 0.50, WellSlope = 0.20 };
            var plain = new SectionConfig { Bedding = 0.10, ThkZash = 0.30, Joint = JointType.Socket };
            var chain = Pipe(0.5, 0);
            var sand = VolumeCalc.ForLevel(chain, Surf(102), ProfileKind.Pesok, cfg);
            var sand0 = VolumeCalc.ForLevel(chain, Surf(102), ProfileKind.Pesok, plain);
            Assert.Equal(sand0[0].Area, sand[0].Area, 6);
            Assert.Equal(0.10 * 9.5, sand[0].Area, 6);
            var dig = VolumeCalc.ForLevel(chain, Surf(102), ProfileKind.Razrabotka, cfg);
            var dig0 = VolumeCalc.ForLevel(chain, Surf(102), ProfileKind.Razrabotka, plain);
            Assert.True(dig[0].Area < dig0[0].Area - 0.5);
        }

        [Fact]
        public void ExcavationDropsWellWhenSymbolsAreHidden()
        {
            var cfg = new SectionConfig { Bedding = 0.10, ThkZash = 0.30, Joint = JointType.Socket, WellGap = 0.50, WellSlope = 0.20 };
            var open = new SectionConfig { Bedding = 0.10, ThkZash = 0.30, Joint = JointType.Socket };
            var chain = Pipe(0.5, 0.5);
            var opts = new BandOpts { GapMhRazr = false };
            var rows = VolumeCalc.ForLevel(chain, Surf(102), ProfileKind.Razrabotka, cfg, null, opts);
            var plain = VolumeCalc.ForLevel(chain, Surf(102), ProfileKind.Razrabotka, open, null, opts);
            Assert.Equal(9.0, rows[0].Length, 6);
            Assert.Equal(9.0, plain[0].Length, 6);
            Assert.True(rows[0].Area < plain[0].Area - 0.5);
            var legend = ProfileBand.AreasByDiam(chain, Surf(102), cfg, ProfileKind.Razrabotka, opts);
            Assert.Equal(legend[300], rows[0].Area, 5);
        }

        [Fact]
        public void SandZonePutsLocalSoilAbovePavement()
        {
            var cfg = new SectionConfig
            {
                Bedding = 0.10, ThkZash = 0.30, Joint = JointType.Socket,
                Zones = new List<RoadZone> { new RoadZone { Type = "ASPH", Ch0 = 0, Ch1 = 10 } }
            };
            var rows = VolumeCalc.ForLevel(Pipe(0, 0), Surf(102), ProfileKind.Zasypka, cfg);
            Assert.Equal(2, rows.Count);
            Assert.Equal(BackfillKind.Sand, rows[0].Fill);
            Assert.Equal(BackfillKind.Soil, rows[1].Fill);
            Assert.Equal(10.0, rows[0].Length, 6);
            Assert.Equal(10.0, rows[1].Length, 6);
            Assert.Equal(1.4 * 10.0, rows[0].Area, 4);
            Assert.Equal(1.02 * 10.0, rows[1].Area, 4);
        }

        [Fact]
        public void SoilZoneFillsToRoadTop()
        {
            var cfg = new SectionConfig
            {
                Bedding = 0.10, ThkZash = 0.30, Joint = JointType.Socket,
                Zones = new List<RoadZone> { new RoadZone { Type = "GAZN", Ch0 = 0, Ch1 = 10 } }
            };
            var rows = VolumeCalc.ForLevel(Pipe(0, 0), Surf(102), ProfileKind.Zasypka, cfg);
            Assert.Single(rows);
            Assert.Equal(BackfillKind.Soil, rows[0].Fill);
            Assert.Equal(10.0, rows[0].Length, 6);
            Assert.Equal(1.55 * 10.0, rows[0].Area, 4);
        }
    }
}
