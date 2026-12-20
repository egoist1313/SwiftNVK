using System.Collections.Generic;
using Nvk.Core;
using Xunit;

namespace Nvk.Core.Tests
{
    public class WellFillTests
    {
        [Fact]
        public void FourStagesAreNamed()
        {
            Assert.Equal(4, WellCutStage.Count);
            Assert.Equal("Разработка котлована", WellCutStage.Name(1));
            Assert.Equal("Песчаная подготовка", WellCutStage.Name(2));
            Assert.Equal("Колодец", WellCutStage.Name(3));
            Assert.Equal("Обратная засыпка", WellCutStage.Name(4));
            Assert.Equal("Сечение 1-1", WellCutStage.Title(1, false));
            Assert.Equal("Разрез 2-2", WellCutStage.Title(2, true));
            Assert.DoesNotContain("Песок", WellCutStage.Title(2, false));
            Assert.DoesNotContain("Колодец", WellCutStage.Title(3, true));
            Assert.True(WellCutStage.ShowsWell(3));
            Assert.False(WellCutStage.ShowsWell(2));
            Assert.False(WellCutStage.ShowsPipes(2));
            Assert.False(WellCutStage.ShowsPipes(3));
            Assert.False(WellCutStage.ShowsPipes(4));
            Assert.True(WellCutStage.ShowsPartCallout(3));
            Assert.False(WellCutStage.ShowsPartCallout(4));
            Assert.True(WellCutStage.ShowsBackfill(4));
            Assert.False(WellCutStage.ShowsBackfill(3));
            Assert.True(WellCutStage.SandBottomDim(2));
            Assert.False(WellCutStage.SandBottomDim(1));
            Assert.False(WellCutStage.SandBottomDim(3));
            Assert.False(WellCutStage.SandBottomDim(4));
            Assert.Equal(1.4, WellCutStage.BottomDimOff(200, 1.0), 6);
            Assert.Equal(0.7, WellCutStage.BottomDimOff(100, 1.0), 6);
            Assert.Equal(ProfileKind.Razrabotka, WellCutStage.SheetOf(1));
            Assert.Equal(ProfileKind.Pesok, WellCutStage.SheetOf(2));
            Assert.Equal(ProfileKind.Truba, WellCutStage.SheetOf(3));
            Assert.Equal(ProfileKind.Zasypka, WellCutStage.SheetOf(4));
            Assert.True(WellCutStage.PlanLayerOn(ProfileKind.Razrabotka, "NVK-MH-РАЗРАБОТКА"));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Razrabotka, "NVK-MH-HATCH-TR"));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Razrabotka, "NVK-MH-ЗАСЫПКА"));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Razrabotka, "NVK-MH-HATCH-BF"));
            Assert.True(WellCutStage.PlanLayerOn(ProfileKind.Pesok, "NVK-MH-SAND"));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Pesok, "NVK-MH-HATCH-WELL"));
            Assert.True(WellCutStage.PlanLayerOn(ProfileKind.Truba, "NVK-MH-HATCH-WELL"));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Zasypka, "NVK-MH-HATCH-WELL"));
            Assert.True(WellCutStage.PlanLayerOn(ProfileKind.Zasypka, "NVK-MH-ЗАСЫПКА"));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Zasypka, "NVK-MH-HATCH-BF"));
            Assert.True(WellCutStage.PlanLayerOn(ProfileKind.Zashita, "NVK-MH-HATCH-TR"));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Zashita, "NVK-MH-РАЗРАБОТКА"));
            Assert.True(WellCutStage.PlanLayerOn(ProfileKind.Razrabotka, "NVK-MH-TXT"));
            Assert.True(WellCutStage.PlanLayerOn(ProfileKind.Razrabotka, WellAlbum.LayerWellDash));
            Assert.True(WellCutStage.PlanLayerOn(ProfileKind.Pesok, WellAlbum.LayerWellDash));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Truba, WellAlbum.LayerWellDash));
            Assert.True(WellCutStage.PlanLayerOn(ProfileKind.Truba, WellAlbum.LayerWellSolid));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Pesok, WellAlbum.LayerWellSolid));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Zasypka, WellAlbum.LayerWellDash));
            Assert.True(WellCutStage.PlanLayerOn(ProfileKind.Pesok, WellAlbum.LayerSampSand));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Razrabotka, WellAlbum.LayerSampSand));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Truba, WellAlbum.LayerSampSand));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Zasypka, WellAlbum.LayerSampSand));
            Assert.True(WellCutStage.PlanLayerOn(ProfileKind.Razrabotka, WellAlbum.LayerSampPit));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Pesok, WellAlbum.LayerSampPit));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Truba, WellAlbum.LayerSampPit));
            Assert.False(WellCutStage.PlanLayerOn(ProfileKind.Zasypka, WellAlbum.LayerSampPit));
        }

        [Fact]
        public void EarthOnWellAndBackfillIsBlackThin()
        {
            Assert.True(WellCutStage.EarthBlack(2, ProfileKind.Pesok));
            Assert.Equal(18, WellCutStage.EarthWeight(2, ProfileKind.Pesok));
            Assert.True(WellCutStage.EarthBlack(3, ProfileKind.Pesok));
            Assert.Equal(15, WellCutStage.EarthWeight(3, ProfileKind.Pesok));
            Assert.True(WellCutStage.EarthBlack(4, ProfileKind.Pesok));
            Assert.Equal(15, WellCutStage.EarthWeight(4, ProfileKind.Pesok));
            Assert.False(WellCutStage.EarthBlack(1, ProfileKind.Razrabotka));
            Assert.Equal(18, WellCutStage.EarthWeight(1, ProfileKind.Razrabotka));
            Assert.True(WellCutStage.EarthBlack(0, ProfileKind.Pesok));
            Assert.Equal(18, WellCutStage.EarthWeight(0, ProfileKind.Pesok));
            Assert.False(WellCutStage.EarthBlack(0, ProfileKind.Zasypka));
            Assert.Equal(18, WellCutStage.EarthWeight(0, ProfileKind.Zasypka));
            Assert.False(WellCutStage.EarthBlack(0, ProfileKind.Truba));
            Assert.Equal((short)5, WellCutStage.BackfillAci);
            Assert.Equal(30, WellCutStage.BackfillLw);
            Assert.Equal((short)2, WellCutStage.SandAci(2));
            Assert.Equal(30, WellCutStage.SandLw(2));
            Assert.Equal((short)7, WellCutStage.SandAci(3));
            Assert.Equal(15, WellCutStage.SandLw(3));
            Assert.Equal((short)7, WellCutStage.SandAci(4));
            Assert.Equal(15, WellCutStage.SandLw(4));
            Assert.Equal((short)2, WellCutStage.SandAci(1));
            Assert.Equal(30, WellCutStage.SandLw(0));
            Assert.Equal((short)1, WellCutStage.FloorAci(1));
            Assert.Equal(0, WellCutStage.FloorLw(1));
            Assert.Equal((short)7, WellCutStage.FloorAci(2));
            Assert.Equal(15, WellCutStage.FloorLw(2));
            Assert.Equal((short)7, WellCutStage.FloorAci(3));
            Assert.Equal(15, WellCutStage.FloorLw(3));
            Assert.Equal((short)7, WellCutStage.FloorAci(4));
            Assert.Equal(15, WellCutStage.FloorLw(4));
        }

        [Fact]
        public void PartCalloutIsOneLeader()
        {
            var parts = new List<WellPartInst>
            {
                new WellPartInst { Code = "ПН-10" },
                new WellPartInst { Code = "КС-10.9" },
                new WellPartInst { Code = "" },
                new WellPartInst { Code = "ПП-10" }
            };
            Assert.Equal("ПН-10\\PКС-10.9\\PПП-10", WellCatalog.PartCallout(parts));
            Assert.Equal("", WellCatalog.PartCallout(null));
        }

        [Fact]
        public void AutoStackFillsHeightWithGostRings()
        {
            var p = WellCatalog.AutoStack(1.00, 3.00);
            Assert.True(p.Count >= 4);
            Assert.Equal(WellPartKind.Bottom, p[0].Kind);
            Assert.Equal("ПН-10", p[0].Code);
            double h = p[p.Count - 1].Z1;
            Assert.True(h >= 2.85 && h <= 3.50);
            bool ring = false;
            for (int i = 0; i < p.Count; i++)
                if (p[i].Kind == WellPartKind.Ring && p[i].Code.StartsWith("КС-10"))
                    ring = true;
            Assert.True(ring);
            Assert.Equal(WellPartKind.Hatch, p[p.Count - 1].Kind);
        }

        [Fact]
        public void AutoStackPicksSeries15ForWideWell()
        {
            var p = WellCatalog.AutoStack(1.50, 2.50);
            Assert.Equal("ПН-15", p[0].Code);
        }

        [Fact]
        public void ExactPartsKeepQty()
        {
            var fill = new WellFill
            {
                Auto = false,
                Parts = WellCatalog.ParseParts("ПН-10:1;КС-10.9:2;ПП-10:1")
            };
            var p = WellCatalog.Place(fill, 1.0, 5.0);
            Assert.Equal(4, p.Count);
            Assert.Equal("КС-10.9", p[1].Code);
            Assert.Equal("КС-10.9", p[2].Code);
            Assert.Equal("ПП-10", p[3].Code);
        }

        [Fact]
        public void ParseRoundtrip()
        {
            var a = WellCatalog.ParseParts("КС-10.9:2;ПН-10:1");
            string s = WellCatalog.FormatParts(a);
            var b = WellCatalog.ParseParts(s);
            Assert.Equal(2, b.Count);
            Assert.Equal("КС-10.9", b[0].Code);
            Assert.Equal(2, b[0].Qty);
        }

        [Fact]
        public void PlasticNeckShiftsLeft()
        {
            var fill = new WellFill
            {
                Body = WellBodyKind.Plastic,
                Neck = WellNeckSide.Left,
                BaseCode = "Прямопроходная",
                ShaftCode = "Тридэвелл DN1000",
                NeckCode = "Конус"
            };
            var p = WellCatalog.Place(fill, 1.0, 3.0);
            Assert.Equal(WellPartKind.Base, p[0].Kind);
            Assert.Contains("DN1000", p[0].Code);
            bool shaft = false, cone = false, neck = false, form = false;
            for (int i = 0; i < p.Count; i++)
            {
                if (p[i].Kind == WellPartKind.Shaft)
                {
                    shaft = true;
                    Assert.Equal(0.0, p[i].AxisX, 6);
                }
                if (p[i].Kind == WellPartKind.Cone)
                {
                    cone = true;
                    Assert.True(p[i].TopInnerR < p[i].InnerR - 0.05);
                    Assert.True(p[i].TopAxisX < -0.05);
                    Assert.Equal(0.0, p[i].AxisX, 6);
                }
                if (p[i].Kind == WellPartKind.Neck)
                {
                    neck = true;
                    Assert.True(p[i].AxisX < -0.05);
                }
                if (p[i].Kind == WellPartKind.Form) form = true;
            }
            Assert.True(shaft);
            Assert.True(cone);
            Assert.True(neck);
            Assert.True(form);
            Assert.True(p[p.Count - 1].Z1 >= 2.9);
        }

        [Fact]
        public void PlasticNeckCenterIsZero()
        {
            var fill = new WellFill
            {
                Body = WellBodyKind.Plastic,
                Neck = WellNeckSide.Center,
                BaseCode = "Прямопроходная",
                ShaftCode = "Тридэвелл DN1000",
                NeckCode = "Конус"
            };
            var p = WellCatalog.Place(fill, 1.0, 2.5);
            for (int i = 0; i < p.Count; i++)
            {
                Assert.Equal(0.0, p[i].AxisX, 6);
                Assert.Equal(0.0, p[i].TopAxisX, 6);
            }
        }

        [Fact]
        public void PlasticAutoPicksDn1000FromMeterWell()
        {
            var fill = new WellFill
            {
                Body = WellBodyKind.Plastic,
                ShaftCode = "Авто",
                BaseCode = "Прямопроходная",
                NeckCode = "Конус"
            };
            var p = WellCatalog.Place(fill, 1.0, 3.0);
            Assert.Contains("DN1000", p[0].Code);
            Assert.Equal(1000, WellCatalog.PlasticSeriesMm("Авто", 1.0));
            Assert.Equal(1500, WellCatalog.PlasticSeriesMm("Авто", 1.5));
        }

        [Fact]
        public void PlasticAutoPicksDn1500FromWideWell()
        {
            var fill = new WellFill
            {
                Body = WellBodyKind.Plastic,
                ShaftCode = "Авто",
                BaseCode = "Прямопроходная",
                NeckCode = "Конус"
            };
            var p = WellCatalog.Place(fill, 1.50, 4.0);
            Assert.Contains("DN1500", p[0].Code);
            bool cone = false;
            for (int i = 0; i < p.Count; i++)
            {
                if (p[i].Kind != WellPartKind.Cone) continue;
                cone = true;
                Assert.True(p[i].Z1 - p[i].Z0 > 0.50);
                Assert.True(p[i].OuterR > 0.70);
            }
            Assert.True(cone);
        }

        [Fact]
        public void PlasticRectangleTopHasNoCone()
        {
            var fill = new WellFill
            {
                Body = WellBodyKind.Plastic,
                ShaftCode = "Тридэвелл DN1000",
                NeckCode = "Прямоугольник"
            };
            var p = WellCatalog.Place(fill, 1.0, 2.5);
            bool shaft = false;
            for (int i = 0; i < p.Count; i++)
            {
                Assert.NotEqual(WellPartKind.Cone, p[i].Kind);
                Assert.NotEqual(WellPartKind.Neck, p[i].Kind);
                if (p[i].Kind == WellPartKind.Shaft) shaft = true;
            }
            Assert.True(shaft);
            Assert.Equal("Прямоугольник", WellCatalog.PlasticConeUiOf("Прямоугольник"));
            Assert.Equal("Конус", WellCatalog.PlasticConeUiOf("Дождеприемный"));
            Assert.Equal("Конус", WellCatalog.PlasticConeUiOf("Конус со ступенями"));
        }

        [Fact]
        public void PlasticOldDnCodesStillMeanSeries1000()
        {
            var fill = new WellFill
            {
                Body = WellBodyKind.Plastic,
                BaseCode = "DN1000",
                ShaftCode = "DN1000",
                NeckCode = "DN600"
            };
            var p = WellCatalog.Place(fill, 1.0, 3.0);
            Assert.Contains("DN1000", p[0].Code);
            Assert.Equal("Тридэвелл DN1000", WellCatalog.PlasticSeriesUiOf("DN1000"));
            Assert.Equal("Прямопроходная", WellCatalog.PlasticBaseUiOf("DN1000"));
            Assert.Equal("Конус", WellCatalog.PlasticConeUiOf("DN600"));
        }

        [Fact]
        public void ConcreteCatalogHasAllSeries()
        {
            var codes = WellCatalog.ConcreteCodes();
            Assert.Contains("ПН-7", codes);
            Assert.Contains("КС-7.3", codes);
            Assert.Contains("КС-10.12", codes);
            Assert.Contains("КС-15.3", codes);
            Assert.Contains("КС-20.12", codes);
            Assert.Contains("ПП-20", codes);
            var p = WellCatalog.AutoParts(1.50, 3.0);
            Assert.Equal("ПН-15", p[0].Code);
            Assert.Equal(0.70, WellCatalog.SeriesDiamM(0), 2);
            Assert.Equal(1.00, WellCatalog.SeriesDiamM(1), 2);
            Assert.Equal(1.50, WellCatalog.SeriesDiamM(2), 2);
            Assert.Equal(2.00, WellCatalog.SeriesDiamM(3), 2);
        }

        [Fact]
        public void PlasticShaftCodeKeepsDnAndHeightApart()
        {
            var a = WellCatalog.Find("Шахта DN1000×250");
            Assert.NotNull(a);
            Assert.Equal(WellPartKind.Shaft, a.Kind);
            Assert.Equal(1.00, a.InnerD, 3);
            Assert.Equal(1.090, a.OuterD, 3);
            Assert.Equal(0.25, a.Height, 3);
            var b = WellCatalog.Find("Шахта DN1500×250");
            Assert.Equal(1.50, b.InnerD, 3);
            Assert.Equal(1.590, b.OuterD, 3);
            Assert.Equal(0.25, b.Height, 3);
            var zero = WellCatalog.ParseParts("Шахта DN1000×250:0");
            Assert.Equal(1, zero.Count);
            Assert.Equal(0, zero[0].Qty);
        }

        [Fact]
        public void PlasticSeriesKeeps600And2000AndCustom()
        {
            Assert.Equal(600, WellCatalog.PlasticSeriesMm("DN600", 1.0));
            Assert.Equal(2000, WellCatalog.PlasticSeriesMm("DN2000", 1.5));
            Assert.Equal(800, WellCatalog.PlasticSeriesMm("DN800", 1.0));
            Assert.Equal(1000, WellCatalog.PlasticSeriesMm("Авто", 1.0));
            Assert.Equal(1500, WellCatalog.PlasticSeriesMm("Авто", 1.5));
            Assert.Equal(2000, WellCatalog.PlasticSeriesMm("Авто", 2.0));
            Assert.Equal(600, WellCatalog.PlasticSeriesMm("Авто", 0.6));
            Assert.Equal("DN600", WellCatalog.PlasticSeriesUiOf("DN600"));
            Assert.Equal("DN2000", WellCatalog.PlasticSeriesUiOf("DN2000"));
            Assert.Equal("Свой", WellCatalog.PlasticSeriesUiOf("DN800"));
            Assert.Equal("Тридэвелл DN1000", WellCatalog.PlasticSeriesUiOf("DN1000"));
            Assert.Equal("Тридэвелл DN1500", WellCatalog.PlasticSeriesUiOf("Тридэвелл DN1500"));
            Assert.Equal("DN600", WellCatalog.PlasticUiForMm(600));
            Assert.Equal(800, WellCatalog.PlasticMmOf("DN800"));
            Assert.Equal(0, WellCatalog.PlasticMmOf("Авто"));

            var narrow = WellCatalog.Place(new WellFill
            {
                Body = WellBodyKind.Plastic,
                ShaftCode = "DN600",
                BaseCode = "Прямопроходная",
                NeckCode = "Конус"
            }, 1.0, 3.0);
            Assert.Contains("DN600", narrow[0].Code);
            Assert.Equal(0.30, narrow[0].InnerR, 3);
            var wideAuto = WellCatalog.Place(new WellFill
            {
                Body = WellBodyKind.Plastic,
                ShaftCode = "Авто",
                BaseCode = "Прямопроходная",
                NeckCode = "Конус"
            }, 2.0, 3.0);
            Assert.Contains("DN2000", wideAuto[0].Code);
            bool nShaft = false;
            for (int i = 0; i < narrow.Count; i++)
            {
                if (narrow[i].Kind != WellPartKind.Shaft) continue;
                nShaft = true;
                Assert.Equal(0.30, narrow[i].InnerR, 3);
                Assert.Equal(0.345, narrow[i].OuterR, 3);
            }
            Assert.True(nShaft);

            var wide = WellCatalog.Place(new WellFill
            {
                Body = WellBodyKind.Plastic,
                ShaftCode = "DN2000",
                BaseCode = "Прямопроходная",
                NeckCode = "Конус"
            }, 1.0, 5.0);
            Assert.Contains("DN2000", wide[0].Code);
            bool wShaft = false;
            for (int i = 0; i < wide.Count; i++)
            {
                if (wide[i].Kind != WellPartKind.Shaft) continue;
                wShaft = true;
                Assert.Equal(1.00, wide[i].InnerR, 3);
                Assert.Equal(1.045, wide[i].OuterR, 3);
            }
            Assert.True(wShaft);

            var own = WellCatalog.Find("Шахта DN600×500");
            Assert.NotNull(own);
            Assert.Equal(0.60, own.InnerD, 3);
            Assert.Equal(0.690, own.OuterD, 3);
            Assert.Equal(0.50, own.Height, 3);
            var custom = WellCatalog.PlasticShaftParts(800, 3.0, "Прямопроходная", "Конус");
            Assert.Contains("DN800", custom[0].Code);
        }

        [Fact]
        public void PlasticBothSeriesUseQuarterMeterRing()
        {
            var narrow = WellCatalog.PlasticShaftParts(1000, 2.04, "Прямопроходная", "Конус");
            Assert.Equal(1, narrow.Count);
            Assert.Contains("×250", narrow[0].Code);
            var wide = WellCatalog.PlasticShaftParts(1500, 2.74, "Прямопроходная", "Конус");
            Assert.Equal(1, wide.Count);
            Assert.Contains("DN1500×250", wide[0].Code);
            var full = WellCatalog.PlasticShaftParts(1500, 4.24, "Прямопроходная", "Конус");
            Assert.Equal(3, full.Count);
            Assert.Equal(1.00, full[0].Height, 2);
            Assert.Equal(0.50, full[1].Height, 2);
            Assert.Equal(0.25, full[2].Height, 2);
        }

        [Fact]
        public void PlasticManualQuarterRingsReplaceAuto()
        {
            var fill = new WellFill
            {
                Body = WellBodyKind.Plastic,
                Auto = false,
                ShaftCode = "Тридэвелл DN1000",
                Parts = WellCatalog.ParseParts("Шахта DN1000×250:3")
            };
            var p = WellCatalog.Place(fill, 1.0, 4.0);
            int n = 0;
            for (int i = 0; i < p.Count; i++)
            {
                if (p[i].Kind != WellPartKind.Shaft) continue;
                Assert.Equal(0.25, p[i].Z1 - p[i].Z0, 3);
                n++;
            }
            Assert.Equal(3, n);
        }

        [Fact]
        public void OwnSetIsPerWellAndPerBody()
        {
            string packed = WellCatalog.FormatOwn(new[]
            {
                new WellOwnSet { Handle = "AB12", Plastic = false, Parts = "ПН-10:1;КС-10.9:2" },
                new WellOwnSet { Handle = "AB12", Plastic = true, Parts = "Шахта DN1000×250:3" }
            });
            var plas = WellCatalog.WithOwn(new WellFill
            {
                Body = WellBodyKind.Plastic,
                Auto = true
            }, "AB12", packed);
            Assert.False(plas.Auto);
            var drawn = WellCatalog.Place(plas, 1.0, 5.0);
            int n = 0;
            for (int i = 0; i < drawn.Count; i++)
                if (drawn[i].Kind == WellPartKind.Shaft) n++;
            Assert.Equal(3, n);

            var conc = WellCatalog.WithOwn(new WellFill { Auto = true }, "AB12", packed);
            Assert.False(conc.Auto);
            Assert.Equal("ПН-10", conc.Parts[0].Code);

            var other = WellCatalog.WithOwn(new WellFill { Auto = true }, "ZZ", packed);
            Assert.True(other.Auto);

            string next = WellCatalog.ReplaceOwn(packed, true, new[] { "AB12" }, new[]
            {
                new WellOwnSet { Handle = "AB12", Parts = "Шахта DN1500×1000:1" }
            });
            Assert.Contains("ПН-10", WellCatalog.OwnOf(next, "AB12", false).Parts);
            Assert.Contains("DN1500", WellCatalog.OwnOf(next, "AB12", true).Parts);
        }

        [Fact]
        public void OwnSetCarriesBodyAndNeck()
        {
            var old = WellCatalog.ParseOwn("AB12*C*ПН-10:1;КС-10.9:2");
            Assert.Single(old);
            Assert.True(string.IsNullOrEmpty(old[0].Neck));
            Assert.Equal("ПН-10:1;КС-10.9:2", old[0].Parts);

            string packed = WellCatalog.FormatOwn(new[]
            {
                new WellOwnSet
                {
                    Handle = "K1",
                    Plastic = true,
                    Neck = "Прямоугольник",
                    Parts = "Шахта DN1000×250:3"
                }
            });
            var back = WellCatalog.ParseOwn(packed);
            Assert.True(back[0].Plastic);
            Assert.Equal("Прямоугольник", back[0].Neck);
            Assert.Contains("DN1000", back[0].Parts);

            var fill = WellCatalog.WithOwn(new WellFill
            {
                Body = WellBodyKind.Concrete,
                NeckCode = "Конус",
                Auto = true
            }, "K1", packed);
            Assert.Equal(WellBodyKind.Plastic, fill.Body);
            Assert.Equal("Прямоугольник", fill.NeckCode);
            Assert.False(fill.Auto);
            var drawn = WellCatalog.Place(fill, 1.0, 5.0);
            int shafts = 0;
            for (int i = 0; i < drawn.Count; i++)
                if (drawn[i].Kind == WellPartKind.Shaft) shafts++;
            Assert.Equal(3, shafts);

            string both = WellCatalog.FormatOwn(new[]
            {
                new WellOwnSet { Handle = "AB12", Plastic = false, Parts = "ПН-10:1" },
                new WellOwnSet { Handle = "AB12", Plastic = true, Parts = "Шахта DN1000×250:1" },
                new WellOwnSet { Handle = "ZZ", Plastic = false, Parts = "ПН-15:1" }
            });
            string replaced = WellCatalog.ReplaceWell(both, new[] { "AB12" }, new[]
            {
                new WellOwnSet
                {
                    Handle = "AB12",
                    Plastic = true,
                    Neck = "Конус",
                    Parts = "Шахта DN1000×1000:2"
                }
            });
            Assert.Null(WellCatalog.OwnOf(replaced, "AB12", false));
            Assert.Equal("Конус", WellCatalog.OwnOf(replaced, "AB12", true).Neck);
            Assert.Contains("DN1000", WellCatalog.OwnOf(replaced, "AB12", true).Parts);
            Assert.Contains("ПН-15", WellCatalog.OwnOf(replaced, "ZZ", false).Parts);

            var kept = WellCatalog.WithOwn(new WellFill
            {
                Body = WellBodyKind.Plastic,
                NeckCode = "Прямоугольник",
                Auto = true
            }, "AB12", "AB12*P*Шахта DN1000×250:1");
            Assert.Equal("Прямоугольник", kept.NeckCode);

            string typed = WellCatalog.FormatOwn(new[]
            {
                new WellOwnSet
                {
                    Handle = "K9",
                    Plastic = true,
                    TypeSet = true,
                    Neck = "Прямоугольник"
                }
            });
            var typedBack = WellCatalog.ParseOwn(typed);
            Assert.True(typedBack[0].TypeSet);
            Assert.True(string.IsNullOrEmpty(typedBack[0].Parts));
            var typedFill = WellCatalog.WithOwn(new WellFill
            {
                Body = WellBodyKind.Concrete,
                NeckCode = "Конус",
                Auto = true
            }, "K9", typed);
            Assert.Equal(WellBodyKind.Plastic, typedFill.Body);
            Assert.Equal("Прямоугольник", typedFill.NeckCode);
            Assert.True(typedFill.Auto);
        }

        [Fact]
        public void RingSectionHasSpanningJointLines()
        {
            var p = new WellPartInst
            {
                Kind = WellPartKind.Ring,
                OuterR = 0.58,
                InnerR = 0.50,
                AxisX = 0
            };
            var loops = WellSection.LoopsOf(p, 0.0, 0.90);
            Assert.Equal(2, loops.Count);
            Assert.Equal(-0.58, loops[0][0].X, 3);
            Assert.Equal(0.58, loops[0][1].X, 3);
            Assert.Equal(0.0, loops[0][0].Y, 3);
            Assert.Equal(0.90, loops[0][2].Y, 3);
            Assert.Equal(-0.50, loops[1][0].X, 3);
            Assert.Equal(0.50, loops[1][1].X, 3);
        }

        [Fact]
        public void CoverAndShaftSectionsSpanDiameter()
        {
            var cover = new WellPartInst
            {
                Kind = WellPartKind.Cover,
                OuterR = 0.80,
                InnerR = 0.70,
                HoleR = 0.35,
                AxisX = 0
            };
            var c = WellSection.LoopsOf(cover, 2.0, 2.16);
            Assert.Equal(2, c.Count);
            Assert.Equal(-0.80, c[0][0].X, 3);
            Assert.Equal(0.80, c[0][1].X, 3);
            Assert.Equal(-0.35, c[1][0].X, 3);
            Assert.Equal(0.35, c[1][1].X, 3);

            var shaft = new WellPartInst
            {
                Kind = WellPartKind.Shaft,
                OuterR = 0.60,
                InnerR = 0.50,
                AxisX = 0
            };
            var s = WellSection.LoopsOf(shaft, 0.5, 1.5);
            Assert.Equal(2, s.Count);
            Assert.Equal(-0.60, s[0][0].X, 3);
            Assert.Equal(0.60, s[0][1].X, 3);
        }

        [Fact]
        public void ConeSectionIsNestedTrapezoids()
        {
            var p = new WellPartInst
            {
                Kind = WellPartKind.Cone,
                OuterR = 0.60,
                InnerR = 0.50,
                TopOuterR = 0.40,
                TopInnerR = 0.30,
                AxisX = 0,
                TopAxisX = 0.10
            };
            var loops = WellSection.LoopsOf(p, 1.0, 1.6);
            Assert.Equal(2, loops.Count);
            Assert.Equal(-0.60, loops[0][0].X, 3);
            Assert.Equal(0.60, loops[0][1].X, 3);
            Assert.Equal(0.50, loops[0][2].X, 3);
            Assert.Equal(-0.30, loops[0][3].X, 3);
            Assert.Equal(-0.50, loops[1][0].X, 3);
            Assert.Equal(0.40, loops[1][2].X, 3);
        }

        [Fact]
        public void BottomSectionIsSolidAndBaseHasInnerFromFloor()
        {
            var bot = new WellPartInst { Kind = WellPartKind.Bottom, OuterR = 0.58, AxisX = 0 };
            var b = WellSection.LoopsOf(bot, 0.0, 0.12);
            Assert.Single(b);
            Assert.Equal(-0.58, b[0][0].X, 3);
            Assert.Equal(0.58, b[0][1].X, 3);

            var bas = new WellPartInst
            {
                Kind = WellPartKind.Base,
                OuterR = 0.60,
                InnerR = 0.50,
                AxisX = 0
            };
            var loops = WellSection.LoopsOf(bas, 0.0, 0.50);
            Assert.Equal(2, loops.Count);
            Assert.Equal(0.0, loops[0][0].Y, 3);
            Assert.Equal(0.50, loops[0][2].Y, 3);
            Assert.True(loops[1][0].Y > 0.05);
            Assert.Equal(0.50, loops[1][2].Y, 3);
            Assert.Equal(-0.50, loops[1][0].X, 3);
        }

        [Fact]
        public void AutoStackCanOmitCoverAndHatch()
        {
            var fill = new WellFill { ShowCover = false, ShowHatch = false };
            var p = WellCatalog.AutoStack(1.00, 3.00, fill);
            Assert.True(p.Count >= 2);
            Assert.Equal(WellPartKind.Bottom, p[0].Kind);
            for (int i = 0; i < p.Count; i++)
            {
                Assert.NotEqual(WellPartKind.Cover, p[i].Kind);
                Assert.NotEqual(WellPartKind.Hatch, p[i].Kind);
                Assert.NotEqual(WellPartKind.Support, p[i].Kind);
            }
            Assert.Equal(WellPartKind.Ring, p[p.Count - 1].Kind);
            var full = WellCatalog.AutoStack(1.00, 3.00, new WellFill());
            Assert.Equal(WellPartKind.Hatch, full[full.Count - 1].Kind);
            Assert.True(p[p.Count - 1].Z1 < full[full.Count - 1].Z1 - 0.20);
        }

        [Fact]
        public void PlaceExactHonorsCoverFlag()
        {
            var fill = new WellFill
            {
                Auto = false,
                ShowCover = false,
                ShowHatch = true,
                Parts = WellCatalog.ParseParts("ПН-10:1;КС-10.9:1;ПП-10:1;Люк-Т:1")
            };
            var p = WellCatalog.Place(fill, 1.0, 5.0);
            bool cover = false, hatch = false, ring = false;
            for (int i = 0; i < p.Count; i++)
            {
                if (p[i].Kind == WellPartKind.Cover) cover = true;
                if (p[i].Kind == WellPartKind.Hatch) hatch = true;
                if (p[i].Kind == WellPartKind.Ring) ring = true;
            }
            Assert.False(cover);
            Assert.True(hatch);
            Assert.True(ring);
        }

        [Fact]
        public void PlasticCanOmitHatchAndForm()
        {
            var fill = new WellFill
            {
                Body = WellBodyKind.Plastic,
                ShowCover = false,
                ShowHatch = false,
                ShaftCode = "Тридэвелл DN1000",
                NeckCode = "Конус"
            };
            var p = WellCatalog.Place(fill, 1.0, 3.0);
            bool cone = false, form = false, hatch = false, shaft = false;
            for (int i = 0; i < p.Count; i++)
            {
                if (p[i].Kind == WellPartKind.Cone) cone = true;
                if (p[i].Kind == WellPartKind.Form) form = true;
                if (p[i].Kind == WellPartKind.Hatch) hatch = true;
                if (p[i].Kind == WellPartKind.Shaft) shaft = true;
            }
            Assert.True(cone);
            Assert.True(shaft);
            Assert.False(form);
            Assert.False(hatch);
            var shown = WellCatalog.Place(new WellFill
            {
                Body = WellBodyKind.Plastic,
                ShowCover = true,
                ShowHatch = true,
                ShaftCode = "Тридэвелл DN1000",
                NeckCode = "Конус"
            }, 1.0, 3.0);
            Assert.True(p[p.Count - 1].Z1 < shown[shown.Count - 1].Z1 - 0.05);
        }
    }
}
