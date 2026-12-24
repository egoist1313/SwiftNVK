using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Nvk.Core;
using AcadColor = Autodesk.AutoCAD.Colors.Color;
using Exc = System.Exception;

namespace Nvk.Cad
{
    static class CsDrawer
    {
        const string LayerIns = "NVK-CS";
        const string LayerTbl = "NVK-CS-TBL";
        /// <summary>Размеры сечений колодца. У трубных сечений флаг выключен.</summary>
        static bool _wellDim;

        public static string Draw(Database db, Transaction tr, Point3d origin, double scale, double mSlope, bool asBlock)
        {
            var runs = NvkSession.AllRuns();
            int nGeom = 0;
            foreach (var r in runs)
                if (r != null && r.Geoms != null) nGeom += r.Geoms.Count;
            if (nGeom == 0)
                return "[НВК] CS-DRAW: нет домена. Сначала НВК-ДАМП.";

            EnsureLayer(db, tr, LayerIns, 1);
            EnsureLayer(db, tr, LayerTbl, 7);
            if (!NvkUiState.WantAnyLevel())
                return "[НВК] CS-DRAW: уровни не выбраны";
            if (NvkUiState.WantAllLevels())
                EraseAllCs(db, tr);
            else
                EraseCsSome(db, tr);
            NvkAnno.CaptureDim(db, tr);
            NvkAnno.LogDim();

            var last0 = NvkSession.Last;
            double hw = last0 != null && last0.Cfg != null && last0.Cfg.HalfWidth > 0.5
                ? last0.Cfg.HalfWidth : 3.0;
            var tbl = NvkSession.Tbl().ForCs();
            double th = tbl.TextH;
            if (tbl.Annotative)
                th = tbl.Scaled(th, NvkSession.Cannoscale > 0.0 ? NvkSession.Cannoscale : 1000.0);
            double labW = TableLayout.LabelColW(tbl, CsAnnot.LayoutLabels());
            double colGap = CsAnnot.ColGap(hw, scale, th, labW);
            double rowGap = Math.Max(40.0 * th, scale * 15.0 + 20.0 * th);
            if (NvkSession.CsYgap > rowGap) rowGap = NvkSession.CsYgap;
            foreach (var run in runs)
            {
                if (run == null || run.Geoms == null) continue;
                double mL0 = run.Cfg != null ? run.Cfg.SlopeLeft() : mSlope;
                double mR0 = run.Cfg != null ? run.Cfg.SlopeRight() : mSlope;
                foreach (var g in run.Geoms)
                {
                    double osh = TrenchGeom.Osh(g.Elev);
                    double need = (g.Elev.Surface - osh + 0.3) * scale
                        + CsAnnot.TableHeight(g, ProfileKind.Pesok, hw, mL0, mR0, tbl, run.Cfg)
                        + 3.5 * th;
                    if (need > rowGap) rowGap = need;
                }
            }
            if (colGap < 8.0) colGap = 8.0;
            if (rowGap < 8.0) rowGap = 8.0;
            double chainLen = 0.0;
            foreach (var r in runs)
                if (r != null && r.Chain != null && r.Chain.Total > chainLen)
                    chainLen = r.Chain.Total;
            double rowWidth = chainLen * (NvkUiState.LScale > 0.0 ? NvkUiState.LScale : 1.0);
            int maxPerRow = CsAnnot.PerRow(NvkUiState.CsCols, rowWidth, colGap);
            int nStationRows = (nGeom + maxPerRow - 1) / maxPerRow;
            if (nStationRows < 1) nStationRows = 1;
            double groupStep = nStationRows * rowGap + 5.0 * th;

            int nIns = 0;
            var kinds = new[]
            {
                ProfileKind.Razrabotka,
                ProfileKind.Pesok,
                ProfileKind.Truba,
                ProfileKind.Zashita,
                ProfileKind.Zasypka
            };

            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForWrite);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

            int mark0 = NvkSites.GeomOffset();
            int num = 0;
            foreach (var run in runs)
            {
                if (run == null || run.Geoms == null) continue;
                NvkSession.Last = run;
                double mL = run.Cfg != null ? run.Cfg.SlopeLeft() : mSlope;
                double mR = run.Cfg != null ? run.Cfg.SlopeRight() : mSlope;
                for (int i = 0; i < run.Geoms.Count; i++, num++)
                {
                    var g = run.Geoms[i];
                    int mark = mark0 + num;
                    foreach (var kind in kinds)
                    {
                        if (!NvkUiState.Want(kind))
                            continue;
                        if (!LayerStack.IsDrawn(kind, g.Elev))
                            continue;
                        int levelIdx = (int)kind - 1;
                        if (levelIdx < 0) levelIdx = 0;
                        int col, row;
                        CsAnnot.Grid(num, maxPerRow, out col, out row);
                        Point3d ins;
                        Point3d csBase;
                        if (NvkSession.TryCs(kind, out csBase))
                            ins = new Point3d(csBase.X + col * colGap, csBase.Y - row * rowGap, 0.0);
                        else
                            ins = new Point3d(origin.X + col * colGap, origin.Y - levelIdx * groupStep - row * rowGap, 0.0);
                        if (asBlock)
                        {
                            string bname = BlockName(run.SegId, kind, i);
                            ObjectId btrId = RecreateBlock(tr, bt, bname, btr => DrawLevel(btr, tr, g, kind, scale, mL, mR, mark, 0, 0, hw, false));
                            var br = new BlockReference(ins, btrId);
                            br.Layer = LayerIns;
                            ms.AppendEntity(br);
                            tr.AddNewlyCreatedDBObject(br, true);
                            NvkTag.Stamp(tr, br);
                            DrawDims(ms, tr, g, kind, scale, mL, mR, ins.X, ins.Y);
                        }
                        else
                            DrawLevel(ms, tr, g, kind, scale, mL, mR, mark, ins.X, ins.Y, hw, true);
                        nIns++;
                        double osh = TrenchGeom.Osh(g.Elev);
                        double xTop = Math.Max(TrenchGeom.XTopLeft(g, mL), TrenchGeom.XTopRight(g, mR));
                        if (xTop < hw) xTop = hw;
                        double tblH = CsAnnot.TableHeight(g, kind, hw, mL, mR, tbl, run.Cfg);
                        double x0 = ins.X - xTop * scale - labW - 2.0 * th;
                        double x1 = ins.X + xTop * scale + 5.0 * th;
                        double y0 = ins.Y - tblH - 2.0 * th;
                        double y1 = ins.Y + (g.Elev.Surface - osh + 0.5) * scale + 6.0 * th;
                        NvkSession.AddCsCell(kind, mark, x0, y0, x1, y1);
                    }
                }
            }
            if (last0 != null) NvkSession.Last = last0;

            return "[НВК] CS-DRAW: станций " + nGeom
                 + (asBlock ? "  блоков " : "  групп ") + nIns
                 + "  шагX=" + colGap.ToString("0.0")
                 + "  шагY=" + rowGap.ToString("0.0")
                 + "  в ряду " + maxPerRow.ToString()
                 + (NvkUiState.CsCols > 0 ? " (NOD)" : "");
        }

        public static string DrawWellPits(Database db, Transaction tr, IList<WellCsDraw> items,
            Point3d origin, double scale)
        {
            if (items == null || items.Count == 0)
                return "[НВК] колодцы CS: нет сечений";
            EnsureLayer(db, tr, LayerIns, 1);
            EnsureLayer(db, tr, LayerTbl, 7);
            EnsureLayer(db, tr, WellAlbum.LayerDim, 7);
            EraseWellCs(db, tr);
            NvkAnno.CaptureDim(db, tr);

            bool cut = NvkUiState.WellCsAsCut;
            int nSt = WellCutStage.Count;
            double hw = 3.0;
            foreach (var it in items)
            {
                if (it == null || it.Geom == null) continue;
                double mL0, mR0;
                WellSlopes(it, out mL0, out mR0);
                double x = Math.Max(TrenchGeom.XTopLeft(it.Geom, mL0), TrenchGeom.XTopRight(it.Geom, mR0));
                if (it.Geom.Hit != null && NvkUiState.HalfWidth > x) x = NvkUiState.HalfWidth;
                if (x > hw) hw = x;
            }
            var tbl = NvkSession.Tbl().ForCs();
            double th = tbl.TextH;
            double labW = TableLayout.LabelColW(tbl, CsAnnot.LayoutLabels());
            double colGap = CsAnnot.ColGap(hw, scale, th, labW);
            double rowGap = Math.Max(40.0 * th, scale * 15.0 + 20.0 * th);
            if (NvkSession.CsYgap > rowGap) rowGap = NvkSession.CsYgap;
            foreach (var it in items)
            {
                if (it == null || it.Geom == null) continue;
                double mL0, mR0;
                WellSlopes(it, out mL0, out mR0);
                double osh = TrenchGeom.Osh(it.Geom.Elev);
                var wellCfg = WellAnnotCfg();
                double tblH = 0.0;
                for (int s = 1; s <= nSt; s++)
                {
                    double h = CsAnnot.WellTableHeight(it.Geom, s, hw, mL0, mR0, tbl, wellCfg);
                    if (h > tblH) tblH = h;
                }
                double need = (it.Geom.Elev.Surface - osh + 0.3) * scale + tblH + 5.0 * th;
                if (need > rowGap) rowGap = need;
            }
            if (colGap < 8.0) colGap = 8.0;
            if (rowGap < 8.0) rowGap = 8.0;

            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForWrite);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            int nIns = 0;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it == null || it.Geom == null) continue;
                double mL, mR;
                WellSlopes(it, out mL, out mR);
                for (int s = 1; s <= nSt; s++)
                {
                    var ins = new Point3d(origin.X + (s - 1) * colGap, origin.Y - i * rowGap, 0.0);
                    string bname = "NVK-MH-CS-" + (it.Handle ?? i.ToString()) + "-S" + s.ToString();
                    int stage = s;
                    int wellNo = i + 1;
                    var fill = NvkUiState.WellFillFor(it.Handle);
                    ObjectId btrId = RecreateBlock(tr, bt, bname, btr =>
                    {
                        DrawWellStage(btr, tr, it, fill, stage, wellNo, cut, scale, mL, mR, hw, th, true);
                    });
                    var br = new BlockReference(ins, btrId);
                    br.Layer = LayerIns;
                    ms.AppendEntity(br);
                    tr.AddNewlyCreatedDBObject(br, true);
                    NvkTag.Stamp(tr, br);
                    _wellDim = true;
                    try
                    {
                        if (stage <= 1)
                            DrawDims(ms, tr, it.Geom, WellCutStage.KindOf(stage), scale, mL, mR, ins.X, ins.Y, null);
                        if (WellCutStage.SandBottomDim(stage))
                            DrawSandPadDims(ms, tr, it.Geom, it.SandHalf, scale, mL, mR, ins.X, ins.Y, it.SandThick);
                        else
                            DrawPitBottomDim(ms, tr, it.Geom, scale, ins.X, ins.Y);
                    }
                    finally { _wellDim = false; }
                    double oshCs = TrenchGeom.Osh(it.Geom.Elev);
                    double tblHcs = CsAnnot.WellTableHeight(it.Geom, stage, hw, mL, mR, tbl, WellAnnotCfg());
                    double x0 = ins.X - hw * scale - labW - 2.0 * th;
                    double x1 = ins.X + hw * scale + 5.0 * th;
                    double y0 = ins.Y - tblHcs - 2.0 * th;
                    double y1 = ins.Y + (it.Geom.Elev.Surface - oshCs + 0.5) * scale + 6.0 * th;
                    NvkSession.AddCsCell(WellCutStage.SheetOf(stage), i, x0, y0, x1, y1);
                    nIns++;
                }
            }
            return "[НВК] колодцы " + (cut ? "разрезов " : "сечений ") + nIns
                 + "  таблица"
                 + "  (" + items.Count + " кол. × " + nSt
                 + ")  шагX=" + colGap.ToString("0.0")
                 + "  шагY=" + rowGap.ToString("0.0");
        }

        static void WellSlopes(WellCsDraw it, out double mL, out double mR)
        {
            double fallback = it != null ? it.Slope : 0.0;
            if (fallback < 0.0) fallback = 0.0;
            if (it == null || it.Geom == null)
            {
                mL = fallback;
                mR = fallback;
                return;
            }
            mL = it.Geom.SlopeLeft(fallback);
            mR = it.Geom.SlopeRight(fallback);
        }

        static void DrawWellStage(BlockTableRecord btr, Transaction tr, WellCsDraw it,
            WellFill fill, int stage, int wellNo, bool cut, double scale, double mL, double mR, double hw, double th, bool withTable)
        {
            var kind = WellCutStage.KindOf(stage);
            string title = WellCutStage.Title(wellNo, cut);
            double sandH = it.SandHalf > 1e-6 ? it.SandHalf : 0.0;
            DrawLevel(btr, tr, it.Geom, kind, scale, mL, mR, stage - 1, 0, 0, hw, false,
                title, withTable, false, sandH, false, true, stage);
            DrawPitFloorLine(btr, tr, it.Geom, scale, 0, 0, stage);
            double osh = TrenchGeom.Osh(it.Geom.Elev);
            double zSeat = it.Geom.Elev.SandTop;
            var well = it.Well;
            double innerD = well != null && well.Diam > 0.2 ? well.Diam : it.ShaftR * 2.0;
            double height = well != null ? Math.Max(0.5, well.Height) : 2.0;
            var parts = WellCatalog.Place(fill, innerD, height);
            double wellR = 0.5;
            for (int i = 0; i < parts.Count; i++)
                if (parts[i].OuterR > wellR) wellR = parts[i].OuterR;
            if (stage >= 2)
                DrawWellFill(btr, tr, it.Geom, wellR, scale, osh, 0, 0, mL, mR,
                    WellCutStage.ShowsBackfill(stage), sandH, it.SandThick, stage);
            if (WellCutStage.ShowsWell(stage))
                DrawWellBody(btr, tr, parts, zSeat, scale, osh, 0, 0, WellCutStage.ShowsPartCallout(stage));
            if (!string.IsNullOrEmpty(it.Name))
            {
                double topY = (it.Geom.Elev.Surface + it.Geom.Pavement - osh) * scale + 5.5 * th;
                NvkText.Make(btr, tr, LayerTbl, 0.0, topY, it.Name, th,
                    AttachmentPoint.MiddleCenter, 0.0, 24.0 * th, false);
            }
        }

        static void DrawWellBody(BlockTableRecord btr, Transaction tr,
            IList<WellPartInst> parts, double zSeat, double sc, double osh, double ox, double oy, bool labels)
        {
            if (parts == null) return;
            double th = NvkSession.Tbl().ForCs().TextH;
            double zLo = 0.0, zHi = 0.0, xArrow = 0.0;
            bool any = false;
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                double z0 = zSeat + p.Z0;
                double z1 = zSeat + p.Z1;
                DrawPartSection(btr, tr, p, z0, z1, sc, osh, ox, oy);
                if (!any || z0 < zLo) zLo = z0;
                if (!any || z1 > zHi) zHi = z1;
                double edge = p.AxisX + p.OuterR;
                if (!any || edge > xArrow) xArrow = edge;
                any = true;
            }
            if (!labels || !any) return;
            string text = WellCatalog.PartCallout(parts);
            if (string.IsNullOrEmpty(text)) return;
            double midY = oy + (0.5 * (zLo + zHi) - osh) * sc;
            double ax = ox + xArrow * sc;
            double tx = ax + 1.6 * th;
            AddSeg(btr, tr, ax, midY, tx, midY, Aci(7), 0);
            NvkText.Make(btr, tr, LayerTbl, tx + 0.15 * th, midY, text, 0.75 * th,
                AttachmentPoint.MiddleLeft, 0.0, 16.0 * th, true);
        }

        static void DrawPartSection(BlockTableRecord btr, Transaction tr, WellPartInst p,
            double z0, double z1, double sc, double osh, double ox, double oy)
        {
            var loops = WellSection.LoopsOf(p, z0, z1);
            if (loops == null) return;
            for (int i = 0; i < loops.Count; i++)
            {
                var lp = loops[i];
                if (lp == null || lp.Length < 3) continue;
                var cs = new Point2d[lp.Length];
                for (int k = 0; k < lp.Length; k++)
                    cs[k] = P(lp[k].X, lp[k].Y);
                AddPline(btr, tr, ToDraw(cs, sc, osh, ox, oy), Aci(7), true, 30);
            }
        }

        static void DrawWellPipes(BlockTableRecord btr, Transaction tr, WellPitInput well,
            SectionGeom g, double sc, double osh, double ox, double oy)
        {
            var drawn = new List<double>();
            if (well != null && well.Pipes != null)
            {
                for (int i = 0; i < well.Pipes.Count; i++)
                {
                    var p = well.Pipes[i];
                    if (p == null || p.Diam < 0.04) continue;
                    AddPipeCircle(btr, tr, ox, oy + (p.Invert0 - osh) * sc, p.Diam * 0.5 * sc);
                    drawn.Add(p.Invert0);
                }
            }
            if (drawn.Count == 0 && g != null && g.Elev.Diam > 0.04)
                AddPipeCircle(btr, tr, ox, oy + (g.Elev.Invert - osh) * sc, g.Elev.Diam * 0.5 * sc);
        }

        static void AddPipeCircle(BlockTableRecord btr, Transaction tr, double cx, double cy, double r)
        {
            if (r < 0.01) return;
            var cir = new Circle(new Point3d(cx, cy, 0.0), Vector3d.ZAxis, r);
            cir.SetDatabaseDefaults();
            cir.Layer = LayerIns;
            cir.Color = Aci(5);
            cir.LineWeight = LineWeight.LineWeight030;
            btr.AppendEntity(cir);
            tr.AddNewlyCreatedDBObject(cir, true);
        }

        /// <summary>
        /// Подушка от дна котлована до верха песка с чертежа. NaN — проектная подсыпка.
        /// На засыпке песок штрихуется от этого верха до поверхности земли.
        /// </summary>
        static void DrawWellFill(BlockTableRecord btr, Transaction tr, SectionGeom g,
            double wellR, double sc, double osh, double ox, double oy, double mL, double mR, bool soil, double sandHalf, double sandThick, int wellStage)
        {
            if (g == null) return;
            if (wellR < 0.1) wellR = 0.5;
            bool poured = false;
            if (soil)
            {
                double bed = g.Elev != null ? g.Elev.Bedding : 0.0;
                if (g.Elev != null && !double.IsNaN(sandThick))
                {
                    bed = g.Elev.SandTop - g.Elev.TrenchBottom;
                    if (bed < 0.0) bed = 0.0;
                }
                var bands = TrenchGeom.WellFillBands(g, mL, mR, wellR, bed, sandHalf, sandThick);
                if (bands.Sand != null && bands.Sand.Count >= 3)
                {
                    DrawOneBand(btr, tr, bands.Sand, bands.SandHoles, sc, osh, ox, oy,
                        Aci(WellCutStage.BackfillAci), SandBedding(g), WellCutStage.BackfillLw);
                    poured = true;
                }
                var soilFill = SoilFill();
                DrawOneBand(btr, tr, bands.SoilLeft, null, sc, osh, ox, oy,
                    Aci(WellCutStage.BackfillAci), soilFill, WellCutStage.BackfillLw);
                DrawOneBand(btr, tr, bands.SoilRight, null, sc, osh, ox, oy,
                    Aci(WellCutStage.BackfillAci), soilFill, WellCutStage.BackfillLw);
            }
            DrawSandPad(btr, tr, g, sandHalf, sc, osh, ox, oy, mL, mR, !poured, sandThick, wellStage);
        }

        /// <summary>Прямоугольник подсыпки: те же полуширина и отметки, что у размера.</summary>
        static void DrawSandPad(BlockTableRecord btr, Transaction tr, SectionGeom g,
            double sandHalf, double sc, double osh, double ox, double oy, double mL, double mR, bool hatch, double sandThick, int wellStage)
        {
            var pad = TrenchGeom.SandPadOf(g, sandHalf, mL, mR, sandThick);
            if (!pad.Ok) return;
            var d = ToDraw(new[]
            {
                P(-pad.Half, pad.Z1), P(-pad.Half, pad.Z0), P(pad.Half, pad.Z0), P(pad.Half, pad.Z1)
            }, sc, osh, ox, oy);
            AddPline(btr, tr, d, Aci(WellCutStage.SandAci(wellStage)), true, WellCutStage.SandLw(wellStage));
            if (hatch) ApplyHatchPlain(btr, tr, d, SandBedding(g));
        }

        /// <summary>Размер толщины и ширины сидит на рёбрах нарисованной подушки.</summary>
        static void DrawSandPadDims(BlockTableRecord btr, Transaction tr, SectionGeom g,
            double sandHalf, double sc, double mL, double mR, double ox, double oy, double sandThick)
        {
            var pad = TrenchGeom.SandPadOf(g, sandHalf, mL, mR, sandThick);
            if (!pad.Ok || g == null || g.Elev == null) return;
            double osh = TrenchGeom.Osh(g.Elev);
            double th = NvkSession.Tbl().ForCs().TextH;
            double off = WellCutStage.BottomDimOff(NvkUiState.WellVpCs, sc);
            AddVertDim(btr, tr,
                To3(ox, oy, sc, osh, -pad.Half, pad.Z1),
                To3(ox, oy, sc, osh, -pad.Half, pad.Z0),
                ox - pad.Half * sc - th);
            AddHorzDim(btr, tr,
                To3(ox, oy, sc, osh, -pad.Half, pad.Z0),
                To3(ox, oy, sc, osh, pad.Half, pad.Z0),
                oy + (pad.Z0 - osh) * sc - off);
        }

        /// <summary>Ширина подошвы. Линия на 7 мм ниже низа при масштабе сечения.</summary>
        static void DrawPitBottomDim(BlockTableRecord btr, Transaction tr, SectionGeom g,
            double sc, double ox, double oy)
        {
            if (g == null || g.Elev == null) return;
            double osh = TrenchGeom.Osh(g.Elev);
            double bL = TrenchGeom.BottomLeft(g);
            double bR = TrenchGeom.BottomRight(g);
            double off = WellCutStage.BottomDimOff(NvkUiState.WellVpCs, sc);
            AddHorzDim(btr, tr,
                To3(ox, oy, sc, osh, -bL, g.Elev.TrenchBottom),
                To3(ox, oy, sc, osh, bR, g.Elev.TrenchBottom),
                oy + (g.Elev.TrenchBottom - osh) * sc - off);
        }

        static void DrawPitFloorLine(BlockTableRecord btr, Transaction tr, SectionGeom g,
            double sc, double ox, double oy, int wellStage)
        {
            if (g == null || g.Elev == null) return;
            double osh = TrenchGeom.Osh(g.Elev);
            double bL = TrenchGeom.BottomLeft(g);
            double bR = TrenchGeom.BottomRight(g);
            AddPline(btr, tr, ToDraw(new[]
            {
                P(-bL, g.Elev.TrenchBottom), P(bR, g.Elev.TrenchBottom)
            }, sc, osh, ox, oy), Aci(WellCutStage.FloorAci(wellStage)), false, WellCutStage.FloorLw(wellStage));
        }

        static void DrawOneBand(BlockTableRecord btr, Transaction tr, List<CsPt> band,
            List<List<CsPt>> holes, double sc, double osh, double ox, double oy, AcadColor color, FillStyle fill, int lw)
        {
            if (band == null || band.Count < 3) return;
            var d = ToDraw(band, sc, osh, ox, oy);
            AddPline(btr, tr, d, color, true, lw);
            var holeD = new List<Point2d[]>();
            if (holes != null)
            {
                for (int i = 0; i < holes.Count; i++)
                {
                    if (holes[i] == null || holes[i].Count < 3) continue;
                    holeD.Add(ToDraw(holes[i], sc, osh, ox, oy));
                }
            }
            if (holeD.Count > 0)
                ApplyHatchPlainHoles(btr, tr, d, holeD, fill);
            else
                ApplyHatchPlain(btr, tr, d, fill);
        }

        static FillStyle SoilFill()
        {
            var sh = NvkSession.Sheet(ProfileKind.Zasypka);
            if (sh != null && sh.HatchSoil != null && !string.IsNullOrEmpty(sh.HatchSoil.Pattern))
                return sh.HatchSoil;
            return FillStyle.Rgb("DOTS", 80, 50, 20, HatchPat.SoilScale);
        }

        static FillStyle SandBedding(SectionGeom g)
        {
            var sh = NvkSession.Sheet(ProfileKind.Zasypka);
            if (sh != null && sh.HatchSand != null && !string.IsNullOrEmpty(sh.HatchSand.Pattern))
                return sh.HatchSand;
            var p = HatchOf(ProfileKind.Pesok, g);
            if (p != null && !string.IsNullOrEmpty(p.Pattern)) return p;
            return FillStyle.Rgb("AR-SAND", 0, 0, 255, HatchPat.SandScale);
        }

        /// <summary>
        /// Сечения колодцев: вставки, их блоки и размеры.
        /// Старые размеры лежат на NVK-CS рядом со вставкой, новые помечены MHCS=1.
        /// </summary>
        public static int EraseWellCs(Database db, Transaction tr)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var refs = new List<ObjectId>();
            var boxes = new List<double[]>();
            foreach (ObjectId id in ms)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                var br = ent as BlockReference;
                if (br == null) continue;
                string n = null;
                try { n = br.Name; } catch (Exc) { }
                if (n == null || !n.StartsWith("NVK-MH-CS-", StringComparison.OrdinalIgnoreCase)) continue;
                refs.Add(id);
                try
                {
                    var ex = br.GeometricExtents;
                    boxes.Add(new[]
                    {
                        ex.MinPoint.X - 3.0, ex.MinPoint.Y - 3.0,
                        ex.MaxPoint.X + 3.0, ex.MaxPoint.Y + 3.0
                    });
                }
                catch (Exc) { }
            }
            var dims = new HashSet<ObjectId>();
            foreach (ObjectId id in ms)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased || !(ent is Dimension)) continue;
                if (string.Equals(NvkTag.Get1000(ent, "MHCS="), "1", StringComparison.Ordinal))
                {
                    dims.Add(id);
                    continue;
                }
                if (!string.Equals(ent.Layer, LayerIns, StringComparison.OrdinalIgnoreCase)) continue;
                double x, y;
                if (!DimAnchor(ent, out x, out y)) continue;
                for (int i = 0; i < boxes.Count; i++)
                {
                    var b = boxes[i];
                    if (x >= b[0] && x <= b[2] && y >= b[1] && y <= b[3])
                    {
                        dims.Add(id);
                        break;
                    }
                }
            }
            int nErase = 0;
            foreach (var id in dims)
            {
                var ent = tr.GetObject(id, OpenMode.ForWrite);
                if (ent.IsErased) continue;
                ent.Erase();
                nErase++;
            }
            foreach (var id in refs)
            {
                var ent = tr.GetObject(id, OpenMode.ForWrite);
                if (ent.IsErased) continue;
                ent.Erase();
                nErase++;
            }
            bt.UpgradeOpen();
            var blkErase = new List<ObjectId>();
            foreach (ObjectId id in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (btr.IsAnonymous || btr.IsLayout) continue;
                if (btr.Name != null && btr.Name.StartsWith("NVK-MH-CS-", StringComparison.OrdinalIgnoreCase)
                    && btr.GetBlockReferenceIds(true, true).Count == 0)
                    blkErase.Add(id);
            }
            foreach (var id in blkErase)
            {
                ((BlockTableRecord)tr.GetObject(id, OpenMode.ForWrite)).Erase();
                nErase++;
            }
            return nErase;
        }

        static bool DimAnchor(Entity ent, out double x, out double y)
        {
            x = 0.0;
            y = 0.0;
            var rot = ent as RotatedDimension;
            if (rot != null)
            {
                x = rot.DimLinePoint.X;
                y = rot.DimLinePoint.Y;
                return true;
            }
            var al = ent as AlignedDimension;
            if (al != null)
            {
                x = al.DimLinePoint.X;
                y = al.DimLinePoint.Y;
                return true;
            }
            try
            {
                var ex = ent.GeometricExtents;
                if (ex.MaxPoint.X - ex.MinPoint.X > 1e8) return false;
                x = 0.5 * (ex.MinPoint.X + ex.MaxPoint.X);
                y = 0.5 * (ex.MinPoint.Y + ex.MaxPoint.Y);
                return true;
            }
            catch (Exc) { return false; }
        }

        static void MarkWellDim(Transaction tr, Dimension dim)
        {
            if (!_wellDim || dim == null) return;
            try { dim.Layer = WellAlbum.LayerDim; } catch (Exc) { }
            NvkTag.Put1000(tr, dim, "MHCS=", "1");
        }

        static string BlockName(string seg, ProfileKind kind, int i)
        {
            return "NVK-CS-" + (seg ?? "X") + "-L" + ((int)kind) + "-S" + i.ToString("00");
        }

        static ObjectId RecreateBlock(Transaction tr, BlockTable bt, string name, Action<BlockTableRecord> fill)
        {
            if (bt.Has(name))
            {
                var old = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForWrite, true);
                if (!old.IsErased) old.Erase();
            }
            var btr = new BlockTableRecord();
            btr.Name = name;
            btr.Origin = Point3d.Origin;
            bt.Add(btr);
            tr.AddNewlyCreatedDBObject(btr, true);
            fill(btr);
            return btr.ObjectId;
        }

        static void DrawLevel(BlockTableRecord btr, Transaction tr, SectionGeom g, ProfileKind kind, double sc, double mL, double mR, int idx, double ox, double oy, double hw, bool withDims)
        {
            DrawLevel(btr, tr, g, kind, sc, mL, mR, idx, ox, oy, hw, withDims, null, true, true);
        }

        static void DrawLevel(BlockTableRecord btr, Transaction tr, SectionGeom g, ProfileKind kind, double sc, double mL, double mR, int idx, double ox, double oy, double hw, bool withDims, string title, bool withTable, bool withPipe, double sandHalf = 0.0, bool layerHatch = true, bool floorSpan = false, int wellStage = 0)
        {
            var e = g.Elev;
            double osh = TrenchGeom.Osh(e);
            int level = (int)kind;
            double bL = TrenchGeom.BottomLeft(g);
            double bR = TrenchGeom.BottomRight(g);
            double xInvL = TrenchGeom.XAtLeft(g, mL, e.SandTop);
            double xInvR = TrenchGeom.XAtRight(g, mR, e.SandTop);
            if (sandHalf > 1e-6)
            {
                xInvL = sandHalf;
                xInvR = sandHalf;
                if (xInvL > bL) xInvL = bL;
                if (xInvR > bR) xInvR = bR;
            }
            double zCtr = TrenchGeom.ZCenter(g);
            short cur = 5;
            short gray = 8;

            double xTopL = TrenchGeom.XTopRawLeft(g, mL);
            double xTopR = TrenchGeom.XTopRawRight(g, mR);
            double zWallL = TrenchGeom.SurfZAtRaw(g, -xTopL);
            double zWallR = TrenchGeom.SurfZAtRaw(g, xTopR);
            double zL = Math.Max(e.TrenchBottom, zWallL);
            double zR = Math.Max(e.TrenchBottom, zWallR);
            bool pitUp = zL > e.TrenchBottom + 1e-6 || zR > e.TrenchBottom + 1e-6;

            if (g.InManhole)
            {
                DrawManholeShaft(btr, tr, g, sc, osh, ox, oy);
                DrawL0L6(btr, tr, g, sc, osh, ox, oy, mL, mR, level, wellStage);
                DrawAnnot(btr, tr, g, kind, sc, mL, mR, idx, ox, oy, hw, null, true, floorSpan, wellStage);
                return;
            }

            // Стенки до L0: одежда входит в котлован. L6 ниже L1 стенки всё равно доводит до верха.
            if (Math.Abs(zWallL - e.TrenchBottom) > 1e-6 || Math.Abs(xTopL - bL) > 1e-4)
                AddSeg(btr, tr, ox + (-xTopL) * sc, oy + (zWallL - osh) * sc, ox + (-bL) * sc, oy + (e.TrenchBottom - osh) * sc, Aci(7), 0);
            if (Math.Abs(zWallR - e.TrenchBottom) > 1e-6 || Math.Abs(xTopR - bR) > 1e-4)
                AddSeg(btr, tr, ox + bR * sc, oy + (e.TrenchBottom - osh) * sc, ox + xTopR * sc, oy + (zWallR - osh) * sc, Aci(7), 0);
            if (level == 1 || level == 5)
                AddPline(btr, tr, ToDraw(new[] { P(-bL, e.TrenchBottom), P(bR, e.TrenchBottom) }, sc, osh, ox, oy), Aci(1), false, 0);

            // L1: штриховка котлована без верхней «крышки» — земли после разработки в яме нет.
            if (pitUp && level == 1)
            {
                var earth = ToDraw(TrenchGeom.EarthOutlineRaw(g, mL, mR), sc, osh, ox, oy);
                ApplyHatch(btr, tr, earth, HatchOf(ProfileKind.Razrabotka, g));
            }

            if (layerHatch && level >= 2)
            {
                double sBotL = sandHalf > 1e-6 ? xInvL : bL;
                double sBotR = sandHalf > 1e-6 ? xInvR : bR;
                var sand = ToDraw(Trap(sBotL, sBotR, e.TrenchBottom, xInvL, xInvR, e.SandTop), sc, osh, ox, oy);
                AddPline(btr, tr, sand, Aci(level == 2 ? cur : gray), closed: true, lw: level == 2 ? 30 : 0);
                ApplyHatch(btr, tr, sand, HatchOf(ProfileKind.Pesok, g));
            }

            Point3d pipeC = new Point3d(ox, oy + (zCtr - osh) * sc, 0.0);
            double pipeR = (e.Diam * 0.5) * sc;
            bool pipeInZash = e.ZashTop + 1e-6 >= e.Invert + e.Diam
                && e.SandTop - 1e-6 <= e.Invert;

            if (level >= 4)
            {
                var zashPoly = TrenchGeom.ZashOutline(g, mL, mR);
                if (zashPoly.Count >= 3)
                {
                    var zash = ToDraw(zashPoly, sc, osh, ox, oy);
                    AddPline(btr, tr, zash, Aci(level == 4 ? cur : gray), closed: true, lw: level == 4 ? 30 : 0);
                    var zashFill = HatchOf(ProfileKind.Zashita, g);
                    if (pipeInZash)
                        ApplyHatchHole(btr, tr, zash, pipeC, pipeR, zashFill);
                    else
                        ApplyHatch(btr, tr, zash, zashFill);
                }
                else if (level == 4)
                {
                    AddPline(btr, tr, ToDraw(new[] { P(-xInvL, e.SandTop), P(xInvR, e.SandTop) }, sc, osh, ox, oy),
                        Aci(cur), false, 30);
                }
            }

            if (withPipe && level >= 3)
            {
                var cir = new Circle(pipeC, Vector3d.ZAxis, pipeR);
                cir.SetDatabaseDefaults();
                cir.Layer = LayerIns;
                cir.Color = Aci(level == 3 ? cur : gray);
                if (level == 3) cir.LineWeight = LineWeight.LineWeight030;
                btr.AppendEntity(cir);
                tr.AddNewlyCreatedDBObject(cir, true);
            }

            if (layerHatch && level >= 5)
                DrawBackfillHatches(btr, tr, g, mL, mR, sc, osh, ox, oy, cur);

            DrawL0L6(btr, tr, g, sc, osh, ox, oy, mL, mR, level, wellStage);
            if (withDims)
                DrawDims(btr, tr, g, kind, sc, mL, mR, ox, oy);
            DrawLineTags(btr, tr, g, sc, osh, ox, oy, mL, mR, level, hw);
            DrawAnnot(btr, tr, g, kind, sc, mL, mR, idx, ox, oy, hw, title, withTable, floorSpan, wellStage);
        }

        static void DrawLineTags(BlockTableRecord btr, Transaction tr, SectionGeom g,
            double sc, double osh, double ox, double oy, double mL, double mR, int level, double hw)
        {
            if (!NvkUiState.ShowLineTags) return;
            var e = g.Elev;
            double th = NvkSession.Tbl().ForCs().TextH * 0.9;
            double xTop = TrenchGeom.XTopRight(g, mR);
            double z6 = TrenchGeom.SurfZAt(g, xTop);
            double z0 = TrenchGeom.SurfZAtRaw(g, xTop);
            double l0Off = Math.Abs(z0 - z6) * sc < 0.8 * th ? 0.9 * th : 0.0;
            if (g.Pavement > 1e-6)
                LabelZ(btr, tr, ox, oy, sc, osh, xTop, z0, "L0", th, l0Off);
            LabelZ(btr, tr, ox, oy, sc, osh, xTop, z6, "L6", th, 0.0);
            double xBot = TrenchGeom.BottomRight(g);
            LabelZ(btr, tr, ox, oy, sc, osh, xBot, e.TrenchBottom, "L1", th, 0.0);
            if (level >= 2)
            {
                double x2 = TrenchGeom.XAtRight(g, mR, e.SandTop);
                LabelZ(btr, tr, ox, oy, sc, osh, x2, e.SandTop, "L2", th, 0.0);
            }
            if (level >= 3)
                LabelZ(btr, tr, ox, oy, sc, osh, e.Diam * 0.5, TrenchGeom.ZCenter(g), "L3", th, 0.0);
            if (level >= 4)
            {
                double x4 = TrenchGeom.XAtRight(g, mR, e.ZashTop);
                double z4 = TrenchGeom.ZashZAt(g, x4);
                LabelZ(btr, tr, ox, oy, sc, osh, x4, z4, "L4", th, 0.0);
            }
        }

        static void LabelZ(BlockTableRecord btr, Transaction tr, double ox, double oy,
            double sc, double osh, double x, double z, string tag, double th, double yOffDraw)
        {
            if (string.IsNullOrEmpty(tag)) return;
            double px = ox + x * sc + 0.35 * th;
            double py = oy + (z - osh) * sc + yOffDraw;
            NvkText.Make(btr, tr, LayerTbl, px, py, tag, th,
                AttachmentPoint.MiddleLeft, 0.0, 8 * th, true);
        }

        static Point2d P(double x, double z) { return new Point2d(x, z); }

        static Point2d[] Trap(double xBot, double zBot, double xTop, double zTop)
        {
            return Trap(xBot, xBot, zBot, xTop, xTop, zTop);
        }

        static Point2d[] Trap(double xBotL, double xBotR, double zBot, double xTopL, double xTopR, double zTop)
        {
            return new[]
            {
                P(-xTopL, zTop), P(-xBotL, zBot), P(xBotR, zBot), P(xTopR, zTop)
            };
        }

        static Point2d[] ToDraw(Point2d[] cs, double sc, double osh, double ox, double oy)
        {
            var d = new Point2d[cs.Length];
            for (int i = 0; i < cs.Length; i++)
                d[i] = new Point2d(ox + cs[i].X * sc, oy + (cs[i].Y - osh) * sc);
            return d;
        }

        static Point2d[] ToDraw(List<CsPt> cs, double sc, double osh, double ox, double oy)
        {
            if (cs == null || cs.Count == 0) return new Point2d[0];
            var d = new Point2d[cs.Count];
            for (int i = 0; i < cs.Count; i++)
                d[i] = new Point2d(ox + cs[i].X * sc, oy + (cs[i].Z - osh) * sc);
            return d;
        }

        /// <summary>
        /// L6: песок чёрный 0.18, колодец и обратная засыпка чёрные 0.15, остальные синие 0.18.
        /// Разрыв в котловане только на L2–L4. L1 и L5 — сплошная. L0 красный пунктир без разрыва.
        /// </summary>
        static void DrawL0L6(BlockTableRecord btr, Transaction tr, SectionGeom g, double sc, double osh, double ox, double oy, double mL, double mR, int level, int wellStage)
        {
            bool gapL6 = TrenchGeom.GapSurface(level);
            var kind = (ProfileKind)level;
            bool black = WellCutStage.EarthBlack(wellStage, kind);
            DrawSurfWings(btr, tr, g, false, sc, osh, ox, oy, mL, mR, gapL6,
                Aci(black ? (short)7 : (short)5), WellCutStage.EarthWeight(wellStage, kind), null);
            if (g.Pavement > 1e-6)
                DrawSurfWings(btr, tr, g, true, sc, osh, ox, oy, mL, mR, false, Aci(1), 18, "DASHED");
        }

        static void DrawSurfWings(BlockTableRecord btr, Transaction tr, SectionGeom g, bool rawTin,
            double sc, double osh, double ox, double oy, double mL, double mR, bool gap, AcadColor col, int lw, string ltype)
        {
            if (!gap)
            {
                var all = TrenchGeom.SurfaceLine(g, rawTin);
                if (all.Count >= 2)
                    AddPline(btr, tr, ToDraw(all, sc, osh, ox, oy), col, false, lw, ltype, sc);
                return;
            }
            List<CsPt> left, right;
            TrenchGeom.SurfaceWings(g, rawTin, mL, mR, out left, out right);
            if (left.Count >= 2)
                AddPline(btr, tr, ToDraw(left, sc, osh, ox, oy), col, false, lw, ltype, sc);
            if (right.Count >= 2)
                AddPline(btr, tr, ToDraw(right, sc, osh, ox, oy), col, false, lw, ltype, sc);
        }

        static void DrawDims(BlockTableRecord btr, Transaction tr, SectionGeom g, ProfileKind kind, double sc, double mL, double mR, double ox, double oy)
        {
            DrawDims(btr, tr, g, kind, sc, mL, mR, ox, oy, null);
        }

        static void DrawDims(BlockTableRecord btr, Transaction tr, SectionGeom g, ProfileKind kind, double sc, double mL, double mR, double ox, double oy, string sandText)
        {
            var e = g.Elev;
            double osh = TrenchGeom.Osh(e);
            double th = NvkSession.Tbl().ForCs().TextH;
            double off = th;
            double bL = TrenchGeom.BottomLeft(g);
            double bR = TrenchGeom.BottomRight(g);
            double xTopL = TrenchGeom.XTopLeft(g, mL);
            double xTopR = TrenchGeom.XTopRight(g, mR);
            double xInvL = TrenchGeom.XAtLeft(g, mL, e.SandTop);
            double xZashL = TrenchGeom.XAtLeft(g, mL, e.ZashTop);
            double xZashR = TrenchGeom.XAtRight(g, mR, e.ZashTop);
            double zL = Math.Max(e.TrenchBottom, TrenchGeom.SurfZAt(g, -xTopL));
            double zR = Math.Max(e.TrenchBottom, TrenchGeom.SurfZAt(g, xTopR));
            int level = (int)kind;
            double dimXl = ox - xTopL * sc - off;
            double dimXr = ox + xTopR * sc + 2.0 * off;
            if (level == 1)
            {
                AddVertDim(btr, tr, To3(ox, oy, sc, osh, -xTopL, zL), To3(ox, oy, sc, osh, -bL, e.TrenchBottom), dimXl);
                AddVertDim(btr, tr, To3(ox, oy, sc, osh, xTopR, zR), To3(ox, oy, sc, osh, bR, e.TrenchBottom), dimXr);
            }
            else if (level == 2)
            {
                AddVertDim(btr, tr, To3(ox, oy, sc, osh, -bL, e.TrenchBottom), To3(ox, oy, sc, osh, -xInvL, e.SandTop), ox - xInvL * sc - off, sandText);
            }
            else if (level == 4)
            {
                double z4L = TrenchGeom.ZashZAt(g, -xZashL);
                AddVertDim(btr, tr, To3(ox, oy, sc, osh, -xInvL, e.SandTop), To3(ox, oy, sc, osh, -xZashL, z4L), ox - Math.Max(xInvL, xZashL) * sc - off);
            }
            else if (level == 5 && (e.HasBackfill || e.Surface + g.Pavement > e.ZashTop + 1e-6))
            {
                AddVertDim(btr, tr, To3(ox, oy, sc, osh, -xTopL, zL), To3(ox, oy, sc, osh, -xZashL, e.ZashTop), dimXl);
                AddVertDim(btr, tr, To3(ox, oy, sc, osh, xTopR, zR), To3(ox, oy, sc, osh, xZashR, e.ZashTop), dimXr);
            }
        }

        static Point3d To3(double ox, double oy, double sc, double osh, double x, double z)
        {
            return new Point3d(ox + x * sc, oy + (z - osh) * sc, 0.0);
        }

        static void AddVertDim(BlockTableRecord btr, Transaction tr, Point3d p1, Point3d p2, double dimX)
        {
            AddVertDim(btr, tr, p1, p2, dimX, null);
        }

        static void AddVertDim(BlockTableRecord btr, Transaction tr, Point3d p1, Point3d p2, double dimX, string text)
        {
            if (Math.Abs(p1.Y - p2.Y) < 1e-4) return;
            try
            {
                var dim = new RotatedDimension();
                dim.SetDatabaseDefaults();
                try { dim.DimensionStyle = btr.Database.Dimstyle; } catch (Exc) { }
                dim.Layer = LayerIns;
                dim.XLine1Point = p1;
                dim.XLine2Point = p2;
                dim.DimLinePoint = new Point3d(dimX, 0.5 * (p1.Y + p2.Y), 0.0);
                dim.Rotation = Math.PI * 0.5;
                btr.AppendEntity(dim);
                tr.AddNewlyCreatedDBObject(dim, true);
                NvkAnno.ApplyDim(dim, tr);
                if (!string.IsNullOrEmpty(text)) dim.DimensionText = text;
                NvkTag.Stamp(tr, dim);
                MarkWellDim(tr, dim);
            }
            catch (Exc) { }
        }

        static void AddHorzDim(BlockTableRecord btr, Transaction tr, Point3d p1, Point3d p2, double dimY)
        {
            if (Math.Abs(p1.X - p2.X) < 1e-4) return;
            try
            {
                var dim = new RotatedDimension();
                dim.SetDatabaseDefaults();
                try { dim.DimensionStyle = btr.Database.Dimstyle; } catch (Exc) { }
                dim.Layer = LayerIns;
                dim.XLine1Point = p1;
                dim.XLine2Point = p2;
                dim.DimLinePoint = new Point3d(0.5 * (p1.X + p2.X), dimY, 0.0);
                dim.Rotation = 0.0;
                btr.AppendEntity(dim);
                tr.AddNewlyCreatedDBObject(dim, true);
                NvkAnno.ApplyDim(dim, tr);
                NvkTag.Stamp(tr, dim);
                MarkWellDim(tr, dim);
            }
            catch (Exc) { }
        }

        static void DrawAnnot(BlockTableRecord btr, Transaction tr, SectionGeom g, ProfileKind kind,
            double sc, double mL, double mR, int idx, double ox, double oy, double hw)
        {
            DrawAnnot(btr, tr, g, kind, sc, mL, mR, idx, ox, oy, hw, null, true);
        }

        static void DrawAnnot(BlockTableRecord btr, Transaction tr, SectionGeom g, ProfileKind kind,
            double sc, double mL, double mR, int idx, double ox, double oy, double hw,
            string title, bool withTable, bool floorSpan = false, int wellStage = 0)
        {
            var e = g.Elev;
            double osh = TrenchGeom.Osh(e);
            DrawFrame(btr, tr, g, sc, osh, ox, oy, hw, wellStage > 0);
            var tbl = NvkSession.Tbl().ForCs();
            double th = tbl.TextH;
            double topY = oy + (e.Surface + g.Pavement - osh) * sc + 2.5 * th;
            string head = string.IsNullOrEmpty(title) ? CsAnnot.Header(idx, kind, e.Station) : title;
            NvkText.Make(btr, tr, LayerTbl, ox, topY + th, head,
                th, AttachmentPoint.MiddleCenter, 0.0, 28.0 * th, false);
            int lv = (int)kind;
            if (!g.InManhole && (lv == 3 || lv == 4))
                DrawPipeLabel(btr, tr, g, sc, osh, ox, oy);
            if (withTable)
                DrawTable(btr, tr, g, kind, sc, mL, mR, ox, oy, hw, floorSpan, wellStage);
        }

        static void DrawManholeShaft(BlockTableRecord btr, Transaction tr, SectionGeom g,
            double sc, double osh, double ox, double oy)
        {
            var e = g.Elev;
            double hw = g.ManholeHalfW > 0.05 ? g.ManholeHalfW : 0.5;
            double zBot = e.TrenchBottom;
            double zTop = e.Surface;
            if (zTop < zBot + 0.05) zTop = zBot + 0.05;
            var box = ToDraw(new[]
            {
                P(-hw, zBot), P(hw, zBot), P(hw, zTop), P(-hw, zTop)
            }, sc, osh, ox, oy);
            AddPline(btr, tr, box, Aci(7), closed: true, lw: 30);
        }

        static void DrawFrame(BlockTableRecord btr, Transaction tr, SectionGeom g, double sc, double osh, double ox, double oy, double hw, bool wellAxis = false)
        {
            var e = g.Elev;
            double zMax = e.Surface + g.Pavement + 0.3;
            double xL = ox - hw * sc;
            double xR = ox + hw * sc;
            double y0 = oy;
            double yTop = oy + (zMax - osh) * sc;
            double yBot = oy + (e.TrenchBottom - osh) * sc;
            AddSeg(btr, tr, xL, y0, xL, yTop, Aci(7), 0);
            AddSeg(btr, tr, xR, y0, xR, yTop, Aci(7), 0);
            if (wellAxis)
                DrawWellAxis(btr, tr, g, sc, osh, ox, oy);
            else
                TryCenter(btr, tr, ox, yBot, ox, yTop);
            double th = NvkSession.Tbl().ForCs().TextH;
            double tick = 0.25 * th;
            double z = Math.Ceiling(osh);
            while (z <= zMax + 1e-6)
            {
                double y = oy + (z - osh) * sc;
                AddSeg(btr, tr, xL - tick, y, xL + tick, y, Aci(3), 0);
                if (y > y0 + 0.6 * th)
                    NvkText.Make(btr, tr, LayerTbl, xL - 0.3 * th, y, TableLayout.Rtos(z, 2),
                        th, AttachmentPoint.MiddleRight, 0.0, 6.0 * th, false);
                z += 1.0;
            }
        }

        static void DrawPipeLabel(BlockTableRecord btr, Transaction tr, SectionGeom g, double sc, double osh, double ox, double oy)
        {
            double cx = ox;
            double cy = oy + (TrenchGeom.ZCenter(g) - osh) * sc;
            double reach = (Math.Max(TrenchGeom.BottomLeft(g), TrenchGeom.BottomRight(g)) + 0.5) * sc * 0.7071;
            double ax = cx + reach;
            double ay = cy + reach;
            AddSeg(btr, tr, cx, cy, ax, ay, Aci(5), 0);
            double th = NvkSession.Tbl().ForCs().TextH;
            NvkText.Make(btr, tr, LayerTbl, ax + 0.3 * th, ay, CsAnnot.DiamText(g.Elev.Diam),
                th, AttachmentPoint.BottomLeft, 0.0, 6.0 * th, true);
        }

        /// <summary>Галочка «Проект» на вкладке «Колодцы» делит строки сечения колодца.</summary>
        static SectionConfig WellAnnotCfg()
        {
            if (!NvkUiState.CsProject) return null;
            return new SectionConfig { ProjFact = true, SingleScatter = false };
        }

        static void DrawTable(BlockTableRecord btr, Transaction tr, SectionGeom g, ProfileKind kind,
            double sc, double mL, double mR, double ox, double oy, double hw, bool floorSpan = false, int wellStage = 0)
        {
            var tbl = NvkSession.Tbl().ForCs();
            var cfg = wellStage > 0
                ? WellAnnotCfg()
                : (NvkSession.Last != null ? NvkSession.Last.Cfg : null);
            var rows = wellStage > 0
                ? CsAnnot.WellRows(g, wellStage, hw, mL, mR, tbl, cfg)
                : CsAnnot.Rows(g, kind, hw, mL, mR, tbl, cfg);
            double[] gaps;
            double xInL, xInR;
            if (wellStage > 0)
            {
                gaps = CsAnnot.AxisGaps(g, hw);
                xInL = hw - gaps[0];
                xInR = hw - gaps[gaps.Length - 1];
            }
            else if (floorSpan)
            {
                gaps = CsAnnot.FloorGaps(g, hw);
                xInL = hw - gaps[0];
                xInR = hw - gaps[2];
            }
            else
            {
                gaps = CsAnnot.Gaps(g, kind, hw, mL, mR);
                xInL = CsAnnot.XInnerLeft(g, kind, mL);
                xInR = CsAnnot.XInnerRight(g, kind, mR);
                if (xInL > hw) xInL = hw;
                if (xInR > hw) xInR = hw;
            }
            double th = tbl.TextH;
            int zPrec = kind == ProfileKind.Truba ? 3 : tbl.RoundTo;
            var zs = new List<double>();
            var labels = new List<string>();
            foreach (var r in rows)
            {
                labels.Add(r.Label);
                if (r.C1.HasValue) zs.Add(r.C1.Value);
                if (r.C2.HasValue) zs.Add(r.C2.Value);
                if (r.C3.HasValue) zs.Add(r.C3.Value);
                if (r.C4.HasValue) zs.Add(r.C4.Value);
            }
            labels.Add("Расстояние, м");
            int maxH = TableLayout.MaxChars(zs, zPrec, 7);
            int maxL = TableLayout.MaxChars(gaps, 2, 4);
            double hH = TableLayout.RowHeight(TableRowKind.Height, th, maxH, maxL);
            double hL = TableLayout.RowHeight(TableRowKind.Length, th, maxH, maxL);
            double labW = TableLayout.LabelColW(tbl, labels);

            double dc1 = ox - hw * sc;
            double dc2 = ox - xInL * sc;
            double dc3 = ox + xInR * sc;
            double dc4 = ox + hw * sc;
            double xTopL = Math.Min(hw, TrenchGeom.XTopLeft(g, mL));
            double xTopR = Math.Min(hw, TrenchGeom.XTopRight(g, mR));
            double dc2Surf = ox - xTopL * sc;
            double dc3Surf = ox + xTopR * sc;
            double dataL = dc1 - th;
            double dataR = dc4 + th;
            double xLbl = dataL - labW;
            double y0 = oy;
            double tblH = wellStage > 0
                ? CsAnnot.WellTableHeight(g, wellStage, hw, mL, mR, tbl, cfg)
                : CsAnnot.TableHeight(g, kind, hw, mL, mR, tbl, cfg);
            double yBot = y0 - tblH;

            var by = ByLayer();
            AddSeg(btr, tr, xLbl, y0, dataR, y0, by, 0, LayerTbl);
            AddSeg(btr, tr, xLbl, yBot, dataR, yBot, by, 0, LayerTbl);
            AddSeg(btr, tr, xLbl, y0, xLbl, yBot, by, 0, LayerTbl);
            AddSeg(btr, tr, dataL, y0, dataL, yBot, by, 0, LayerTbl);
            AddSeg(btr, tr, dataR, y0, dataR, yBot, by, 0, LayerTbl);
            double paper = NvkUiState.VpScaleCs >= 1.0 ? NvkUiState.VpScaleCs
                : (NvkSession.Cannoscale > 0.0 ? NvkSession.Cannoscale : 1000.0);
            double den = TableLayout.LegendDenom(paper, sc);
            var cfgA = NvkSession.Last != null ? NvkSession.Last.Cfg : null;
            string areaLabel;
            double? areaM2;
            if (wellStage > 0)
            {
                areaLabel = CsAnnot.WellAreaLabel(wellStage);
                areaM2 = string.IsNullOrEmpty(areaLabel)
                    ? (double?)null
                    : SectionArea.For(g, WellCutStage.SheetOf(wellStage), mL, mR);
            }
            else
            {
                areaLabel = CsAnnot.AreaLabel(kind, g.Elev.Diam, g, cfgA);
                areaM2 = SectionArea.For(g, kind, mL, mR);
            }
            NvkText.Make(btr, tr, LayerTbl, xLbl, y0,
                TableLayout.ScaleLegend(den, den, TrenchGeom.Osh(g.Elev), areaM2, areaLabel),
                0.7 * th, AttachmentPoint.BottomLeft, 0.0, 20.0 * th, false);

            double y = y0;
            foreach (var row in rows)
            {
                double rh = hH;
                y -= rh;
                AddSeg(btr, tr, xLbl, y, dataR, y, by, 0, LayerTbl);
                NvkText.Make(btr, tr, LayerTbl, 0.5 * (xLbl + dataL), y + 0.5 * rh, row.Label, th, AttachmentPoint.MiddleCenter, 0.0);
                if (!string.IsNullOrEmpty(row.Center))
                    NvkText.Make(btr, tr, LayerTbl, 0.5 * (dataL + dataR), y + 0.5 * rh, row.Center, th, AttachmentPoint.MiddleCenter, 0.0);
                else
                {
                    PutZ(btr, tr, row.C1, dc1, y, rh, zPrec, th);
                    PutZ(btr, tr, row.C2, row.IsSurf ? dc2Surf : dc2, y, rh, zPrec, th);
                    PutZ(btr, tr, row.C3, row.IsSurf ? dc3Surf : dc3, y, rh, zPrec, th);
                    PutZ(btr, tr, row.C4, dc4, y, rh, zPrec, th);
                }
            }

            // Вертикали только в строке «Расстояние» — через отметки не проводим (как pc-draw-cross-table).
            AddSeg(btr, tr, dc1, y, dc1, yBot, by, 0, LayerTbl);
            AddSeg(btr, tr, dc2, y, dc2, yBot, by, 0, LayerTbl);
            if (wellStage > 0)
                AddSeg(btr, tr, ox, y, ox, yBot, by, 0, LayerTbl);
            AddSeg(btr, tr, dc3, y, dc3, yBot, by, 0, LayerTbl);
            AddSeg(btr, tr, dc4, y, dc4, yBot, by, 0, LayerTbl);
            double midL = 0.5 * (y + yBot);
            NvkText.Make(btr, tr, LayerTbl, 0.5 * (xLbl + dataL), midL, "Расстояние, м", th, AttachmentPoint.MiddleCenter, 0.0);
            int lenPrec = tbl.RoundTo > 0 ? tbl.RoundTo : 2;
            if (wellStage > 0 && gaps.Length >= 4)
            {
                PutLen(btr, tr, gaps[0], 0.5 * (dc1 + dc2), midL, gaps[0] * sc, th, lenPrec);
                PutLen(btr, tr, gaps[1], 0.5 * (dc2 + ox), midL, gaps[1] * sc, th, lenPrec);
                PutLen(btr, tr, gaps[2], 0.5 * (ox + dc3), midL, gaps[2] * sc, th, lenPrec);
                PutLen(btr, tr, gaps[3], 0.5 * (dc3 + dc4), midL, gaps[3] * sc, th, lenPrec);
            }
            else
            {
                PutLen(btr, tr, gaps[0], 0.5 * (dc1 + dc2), midL, gaps[0] * sc, th, lenPrec);
                PutLen(btr, tr, gaps[1], 0.5 * (dc2 + dc3), midL, gaps[1] * sc, th, lenPrec);
                PutLen(btr, tr, gaps[2], 0.5 * (dc3 + dc4), midL, gaps[2] * sc, th, lenPrec);
            }
        }

        static void PutZ(BlockTableRecord btr, Transaction tr, double? z, double x, double y, double rowH, int prec, double th)
        {
            if (!z.HasValue) return;
            NvkText.Make(btr, tr, LayerTbl, x, y + 0.5 * rowH, TableLayout.Rtos(z.Value, prec),
                th, AttachmentPoint.MiddleCenter, Math.PI * 0.5);
        }

        static void PutLen(BlockTableRecord btr, Transaction tr, double meters, double x, double y, double widthDraw, double th, int prec)
        {
            double ang = TableLayout.RotateLength(widthDraw, th) ? Math.PI * 0.5 : 0.0;
            NvkText.Make(btr, tr, LayerTbl, x, y, TableLayout.Rtos(meters, prec), th, AttachmentPoint.MiddleCenter, ang);
        }

        static AcadColor ByLayer()
        {
            return AcadColor.FromColorIndex(ColorMethod.ByLayer, 256);
        }

        static void AddSeg(BlockTableRecord btr, Transaction tr, double x1, double y1, double x2, double y2, AcadColor color, int lw)
        {
            AddSeg(btr, tr, x1, y1, x2, y2, color, lw, LayerIns);
        }

        static void AddSeg(BlockTableRecord btr, Transaction tr, double x1, double y1, double x2, double y2, AcadColor color, int lw, string layer)
        {
            AddPline(btr, tr, new[] { new Point2d(x1, y1), new Point2d(x2, y2) }, color, false, lw, null, 1.0, layer);
        }

        static void AddPline(BlockTableRecord btr, Transaction tr, Point2d[] pts, AcadColor color, bool closed, int lw)
        {
            AddPline(btr, tr, pts, color, closed, lw, null, 1.0);
        }

        static void AddPline(BlockTableRecord btr, Transaction tr, Point2d[] pts, AcadColor color, bool closed, int lw, string ltype, double sc)
        {
            AddPline(btr, tr, pts, color, closed, lw, ltype, sc, LayerIns);
        }

        static void AddPline(BlockTableRecord btr, Transaction tr, Point2d[] pts, AcadColor color, bool closed, int lw, string ltype, double sc, string layer)
        {
            if (pts == null || pts.Length < 2) return;
            var pl = new Polyline(pts.Length);
            pl.SetDatabaseDefaults();
            pl.Layer = string.IsNullOrEmpty(layer) ? LayerIns : layer;
            pl.Closed = closed;
            pl.Color = color;
            if (lw > 0) pl.LineWeight = (LineWeight)lw;
            pl.Plinegen = true;
            pl.LinetypeScale = 1.0;
            if (!string.IsNullOrEmpty(ltype) && !string.Equals(ltype, "Continuous", StringComparison.OrdinalIgnoreCase))
            {
                EnsureLinetype(btr.Database, tr, ltype);
                try { pl.Linetype = ltype; } catch (Exc) { }
            }
            for (int i = 0; i < pts.Length; i++)
                pl.AddVertexAt(i, pts[i], 0, 0, 0);
            btr.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
            NvkTag.Stamp(tr, pl);
        }

        static void EnsureLinetype(Database db, Transaction tr, string name)
        {
            if (db == null || string.IsNullOrEmpty(name)) return;
            var lt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            if (lt.Has(name)) return;
            try { db.LoadLineTypeFile(name, "acad.lin"); } catch (Exc) { }
            lt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            if (lt.Has(name)) return;
            try { db.LoadLineTypeFile(name, "acadiso.lin"); } catch (Exc) { }
            lt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            if (!lt.Has(name) && string.Equals(name, "DASHED", StringComparison.OrdinalIgnoreCase))
            {
                try { db.LoadLineTypeFile("ACAD_ISO02W100", "acadiso.lin"); } catch (Exc) { }
            }
        }

        static void DrawWellAxis(BlockTableRecord btr, Transaction tr, SectionGeom g, double sc, double osh, double ox, double oy)
        {
            if (g == null || g.Elev == null) return;
            var e = g.Elev;
            double z0, z1;
            CsAnnot.WellAxisZ(e.TrenchBottom, e.Surface, g.Pavement, out z0, out z1);
            double y0 = oy + (z0 - osh) * sc;
            double y1 = oy + (z1 - osh) * sc;
            try
            {
                EnsureLinetype(btr.Database, tr, "CENTER2");
                var ln = new Line(new Point3d(ox, y0, 0.0), new Point3d(ox, y1, 0.0));
                ln.SetDatabaseDefaults();
                ln.Layer = LayerIns;
                ln.Color = Aci(1);
                ln.LinetypeScale = AxisInk.Scale(btr.Database, tr);
                var lt = (LinetypeTable)tr.GetObject(btr.Database.LinetypeTableId, OpenMode.ForRead);
                if (lt.Has("CENTER2")) ln.Linetype = "CENTER2";
                btr.AppendEntity(ln);
                tr.AddNewlyCreatedDBObject(ln, true);
                NvkTag.Stamp(tr, ln);
            }
            catch (Exc)
            {
                AddSeg(btr, tr, ox, y0, ox, y1, Aci(1), 0);
            }
        }

        static void TryCenter(BlockTableRecord btr, Transaction tr, double x1, double y1, double x2, double y2)
        {
            try
            {
                var db = btr.Database;
                var lt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
                if (!lt.Has("CENTER"))
                {
                    try { db.LoadLineTypeFile("CENTER", "acad.lin"); } catch (Exc) { }
                    try { if (!lt.Has("CENTER")) db.LoadLineTypeFile("CENTER", "acadiso.lin"); } catch (Exc) { }
                }
                var ln = new Line(new Point3d(x1, y1, 0.0), new Point3d(x2, y2, 0.0));
                ln.SetDatabaseDefaults();
                ln.Layer = LayerIns;
                ln.Color = Aci(1);
                ln.LinetypeScale = 1.0;
                if (lt.Has("CENTER")) ln.Linetype = "CENTER";
                btr.AppendEntity(ln);
                tr.AddNewlyCreatedDBObject(ln, true);
            }
            catch (Exc)
            {
                AddSeg(btr, tr, x1, y1, x2, y2, Aci(1), 0);
            }
        }

        static void DrawBackfillHatches(BlockTableRecord btr, Transaction tr, SectionGeom g,
            double mL, double mR, double sc, double osh, double ox, double oy, short cur)
        {
            var e = g.Elev;
            double z0 = e.Surface + Math.Max(0.0, g.Pavement);
            if (z0 <= e.ZashTop + 1e-6) return;
            var cfg = NvkSession.Last != null ? NvkSession.Last.Cfg : null;
            var fill = BackfillMap.Of(g.ZoneType, cfg);
            bool sand = fill == BackfillKind.Sand && e.Surface > e.ZashTop + 1e-6;
            if (sand)
            {
                var zas = ToDraw(TrenchGeom.BackfillDrawPoly(g, mL, mR), sc, osh, ox, oy);
                if (zas.Length >= 3)
                {
                    AddPline(btr, tr, zas, Aci(cur), closed: true, lw: 30);
                    ApplyHatch(btr, tr, zas, BackfillStyle(BackfillKind.Sand));
                }
                if (z0 > e.Surface + 1e-6)
                {
                    var cap = ToDraw(TrenchGeom.PavementFill(g, mL, mR), sc, osh, ox, oy);
                    if (cap.Length >= 3)
                    {
                        AddPline(btr, tr, cap, Aci(cur), closed: true, lw: 30);
                        ApplyHatch(btr, tr, cap, BackfillStyle(BackfillKind.Soil));
                    }
                }
                return;
            }
            var soil = ToDraw(TrenchGeom.BackfillOutlineRaw(g, mL, mR), sc, osh, ox, oy);
            if (soil.Length < 3) return;
            AddPline(btr, tr, soil, Aci(cur), closed: true, lw: 30);
            ApplyHatch(btr, tr, soil, BackfillStyle(BackfillKind.Soil));
        }

        static FillStyle BackfillStyle(BackfillKind kind)
        {
            var sh = NvkSession.Sheet(ProfileKind.Zasypka);
            FillStyle src = null;
            if (sh != null)
                src = kind == BackfillKind.Sand ? sh.HatchSand : (sh.HatchSoil ?? sh.Hatch);
            if (src != null && !string.IsNullOrEmpty(src.Pattern))
                return src;
            return kind == BackfillKind.Sand
                ? FillStyle.Rgb("AR-SAND", 0, 0, 255, HatchPat.SandScale)
                : FillStyle.Rgb("DOTS", 0, 0, 255, HatchPat.SoilScale);
        }

        static FillStyle HatchOf(ProfileKind kind, SectionGeom g)
        {
            if (kind == ProfileKind.Zasypka)
            {
                var sh = NvkSession.Sheet(kind);
                return HatchPat.ForBackfill(
                    sh,
                    g != null ? g.ZoneType : null,
                    NvkSession.Last != null ? NvkSession.Last.Cfg : null);
            }
            if (kind == ProfileKind.Razrabotka)
                return HatchPat.ForKind(kind, NvkSession.L1, null);
            return HatchPat.ForKind(kind, NvkSession.L1, NvkSession.Sheet(kind));
        }

        static void ApplyHatch(BlockTableRecord btr, Transaction tr, Point2d[] pts, FillStyle fill)
        {
            if (fill == null || string.IsNullOrEmpty(fill.Pattern)) return;
            TryHatch(btr, tr, pts, fill.Pattern, HatchPat.Scale(fill), CadColor.Of(fill), true);
        }

        static void ApplyHatchPlain(BlockTableRecord btr, Transaction tr, Point2d[] pts, FillStyle fill)
        {
            if (fill == null || string.IsNullOrEmpty(fill.Pattern)) return;
            TryHatch(btr, tr, pts, fill.Pattern, HatchPat.Scale(fill), CadColor.Of(fill), false);
        }

        static void ApplyHatchPlainHoles(BlockTableRecord btr, Transaction tr, Point2d[] pts,
            List<Point2d[]> holes, FillStyle fill)
        {
            if (fill == null || string.IsNullOrEmpty(fill.Pattern)) return;
            if (!TryHatchHoles(btr, tr, pts, holes, fill.Pattern, HatchPat.Scale(fill), CadColor.Of(fill)))
                NvkLog.Write("[НВК] штрих засыпки с дыркой колодца не построен");
        }

        static void ApplyHatchHole(BlockTableRecord btr, Transaction tr, Point2d[] pts,
            Point3d center, double r, FillStyle fill)
        {
            if (fill == null || string.IsNullOrEmpty(fill.Pattern)) return;
            TryHatchHole(btr, tr, pts, center, r, fill.Pattern, HatchPat.Scale(fill), CadColor.Of(fill));
        }

        static void TryHatchHole(BlockTableRecord btr, Transaction tr, Point2d[] pts, Point3d center, double r, string pat, double patScale, AcadColor color)
        {
            if (pts == null || pts.Length < 3 || r < 1e-6)
            {
                TryHatch(btr, tr, pts, pat, patScale, color);
                return;
            }
            try
            {
                var pl = new Polyline(pts.Length);
                pl.SetDatabaseDefaults();
                pl.Layer = LayerIns;
                pl.Closed = true;
                pl.Visible = false;
                for (int i = 0; i < pts.Length; i++)
                    pl.AddVertexAt(i, pts[i], 0, 0, 0);
                btr.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                var cir = new Circle(center, Vector3d.ZAxis, r);
                cir.SetDatabaseDefaults();
                cir.Layer = LayerIns;
                cir.Visible = false;
                btr.AppendEntity(cir);
                tr.AddNewlyCreatedDBObject(cir, true);
                var h = new Hatch();
                h.SetDatabaseDefaults();
                h.Layer = LayerIns;
                h.Color = color;
                btr.AppendEntity(h);
                tr.AddNewlyCreatedDBObject(h, true);
                NvkAnno.HatchStart(h);
                try { h.SetHatchPattern(HatchPatternType.PreDefined, pat); }
                catch (Exc) { h.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31"); }
                h.PatternScale = patScale < 0.001 ? 0.001 : patScale;
                h.Associative = false;
                var outer = new ObjectIdCollection();
                outer.Add(pl.ObjectId);
                h.AppendLoop(HatchLoopTypes.Outermost, outer);
                var inner = new ObjectIdCollection();
                inner.Add(cir.ObjectId);
                h.AppendLoop(HatchLoopTypes.Default, inner);
                h.EvaluateHatch(true);
                NvkAnno.HatchEnd(h, patScale);
            }
            catch (Exc)
            {
                TryHatch(btr, tr, pts, pat, patScale, color);
            }
        }

        static bool TryHatchHoles(BlockTableRecord btr, Transaction tr, Point2d[] pts,
            List<Point2d[]> holes, string pat, double patScale, AcadColor color)
        {
            if (pts == null || pts.Length < 3) return false;
            var made = new List<Entity>();
            try
            {
                var pl = new Polyline(pts.Length);
                pl.SetDatabaseDefaults();
                pl.Layer = LayerIns;
                pl.Closed = true;
                pl.Visible = false;
                for (int i = 0; i < pts.Length; i++)
                    pl.AddVertexAt(i, pts[i], 0, 0, 0);
                btr.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                made.Add(pl);
                var inners = new List<Polyline>();
                if (holes != null)
                {
                    for (int h = 0; h < holes.Count; h++)
                    {
                        var hp = holes[h];
                        if (hp == null || hp.Length < 3) continue;
                        var inner = new Polyline(hp.Length);
                        inner.SetDatabaseDefaults();
                        inner.Layer = LayerIns;
                        inner.Closed = true;
                        inner.Visible = false;
                        for (int i = 0; i < hp.Length; i++)
                            inner.AddVertexAt(i, hp[i], 0, 0, 0);
                        btr.AppendEntity(inner);
                        tr.AddNewlyCreatedDBObject(inner, true);
                        made.Add(inner);
                        inners.Add(inner);
                    }
                }
                var hatch = new Hatch();
                hatch.SetDatabaseDefaults();
                hatch.Layer = LayerIns;
                hatch.Color = color;
                btr.AppendEntity(hatch);
                tr.AddNewlyCreatedDBObject(hatch, true);
                made.Add(hatch);
                NvkAnno.HatchStart(hatch);
                try { hatch.SetHatchPattern(HatchPatternType.PreDefined, pat); }
                catch (Exc) { hatch.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31"); }
                hatch.PatternScale = patScale < 0.001 ? 0.001 : patScale;
                hatch.Associative = false;
                hatch.HatchStyle = HatchStyle.Normal;
                var outer = new ObjectIdCollection();
                outer.Add(pl.ObjectId);
                hatch.AppendLoop(HatchLoopTypes.Outermost, outer);
                for (int i = 0; i < inners.Count; i++)
                {
                    var loop = new ObjectIdCollection();
                    loop.Add(inners[i].ObjectId);
                    hatch.AppendLoop(HatchLoopTypes.Default, loop);
                }
                hatch.EvaluateHatch(true);
                NvkAnno.HatchEnd(hatch, patScale);
                return true;
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] штрих с дыркой " + ex.Message);
                for (int i = made.Count - 1; i >= 0; i--)
                {
                    try { made[i].Erase(); } catch (Exc) { }
                }
                return false;
            }
        }

        static void TryHatch(BlockTableRecord btr, Transaction tr, Point2d[] pts, string pat, double patScale, AcadColor color, bool annotative = true)
        {
            if (pts == null || pts.Length < 3) return;
            if (TryHatchOnce(btr, tr, pts, pat, patScale, color, annotative)) return;
            if (string.Equals(pat, "ANSI31", StringComparison.OrdinalIgnoreCase)) return;
            double fallback = patScale < 0.05 ? 1.0 : patScale;
            TryHatchOnce(btr, tr, pts, "ANSI31", fallback, color, annotative);
        }

        static bool TryHatchOnce(BlockTableRecord btr, Transaction tr, Point2d[] pts, string pat, double patScale, AcadColor color, bool annotative)
        {
            Polyline pl = null;
            Hatch h = null;
            bool plIn = false;
            bool hIn = false;
            try
            {
                pl = new Polyline(pts.Length);
                pl.SetDatabaseDefaults();
                pl.Layer = LayerIns;
                pl.Closed = true;
                pl.Visible = false;
                for (int i = 0; i < pts.Length; i++)
                    pl.AddVertexAt(i, pts[i], 0, 0, 0);
                btr.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                plIn = true;

                h = new Hatch();
                h.SetDatabaseDefaults();
                h.Layer = LayerIns;
                h.Color = color;
                btr.AppendEntity(h);
                tr.AddNewlyCreatedDBObject(h, true);
                hIn = true;
                if (patScale < 0.001) patScale = 0.001;
                if (annotative)
                {
                    NvkAnno.HatchStart(h);
                    h.SetHatchPattern(HatchPatternType.PreDefined, pat);
                    h.PatternScale = patScale;
                    h.Associative = false;
                }
                else
                {
                    try { h.Annotative = AnnotativeStates.False; }
                    catch (Exc) { }
                    try { h.SetHatchPattern(HatchPatternType.PreDefined, pat); }
                    catch (Exc) { h.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31"); }
                    h.PatternScale = patScale;
                    h.Associative = true;
                }
                var ids = new ObjectIdCollection();
                ids.Add(pl.ObjectId);
                h.AppendLoop(HatchLoopTypes.Outermost, ids);
                h.EvaluateHatch(true);
                if (annotative)
                    NvkAnno.HatchEnd(h, patScale);
                else
                {
                    try
                    {
                        NvkLog.Write("[НВК] штрих разреза " + pat + " площадь " + h.Area.ToString("0.00"));
                    }
                    catch (Exc ex)
                    {
                        NvkLog.Write("[НВК] штрих разреза " + pat + " площадь недоступна: " + ex.Message);
                    }
                }
                return true;
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] штрих " + pat + " " + ex.Message);
                if (hIn && h != null)
                {
                    try { h.Erase(); } catch (Exc) { }
                }
                if (plIn && pl != null)
                {
                    try { pl.Erase(); } catch (Exc) { }
                }
                return false;
            }
        }

        static void AddLabel(BlockTableRecord btr, Transaction tr, string text, double x, double y, double h)
        {
            NvkText.Make(btr, tr, LayerTbl, x, y, text, h, AttachmentPoint.BottomCenter, 0.0);
        }

        static AcadColor Aci(short i)
        {
            return AcadColor.FromColorIndex(ColorMethod.ByAci, i);
        }

        static void EnsureLayer(Database db, Transaction tr, string name, short color)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(name)) return;
            lt.UpgradeOpen();
            var ltr = new LayerTableRecord();
            ltr.Name = name;
            ltr.Color = Aci(color);
            lt.Add(ltr);
            tr.AddNewlyCreatedDBObject(ltr, true);
        }

        sealed class CsAnchor
        {
            public double X, Y;
            public bool Drop;
        }

        static int CsLevelOf(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            for (int i = 0; i + 3 < name.Length; i++)
            {
                char c = name[i + 1];
                if (name[i] == '-' && (c == 'L' || c == 'l')
                    && name[i + 2] >= '1' && name[i + 2] <= '5'
                    && name[i + 3] == '-')
                    return name[i + 2] - '0';
            }
            return 0;
        }

        /// <summary>Стереть сечения только отмеченных уровней. Размеры лежат рядом со вставкой.</summary>
        static void EraseCsSome(Database db, Transaction tr)
        {
            string seg = NvkSites.CurrentId;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var anchors = new List<CsAnchor>();
            var refs = new List<ObjectId>();
            foreach (ObjectId id in ms)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                var br = ent as BlockReference;
                if (br == null) continue;
                string n = null;
                try { n = br.Name; } catch (Exc) { }
                if (n == null || !n.StartsWith("NVK-CS-", StringComparison.OrdinalIgnoreCase)) continue;
                if (!NvkTag.MatchesBlock(n, seg)) continue;
                int lv = CsLevelOf(n);
                if (lv < 1) continue;
                bool drop = NvkUiState.Want((ProfileKind)lv);
                anchors.Add(new CsAnchor { X = br.Position.X, Y = br.Position.Y, Drop = drop });
                if (drop) refs.Add(id);
            }
            if (anchors.Count == 0)
            {
                for (int i = 0; i < 5; i++)
                {
                    if (!NvkSession.CsHas[i]) continue;
                    anchors.Add(new CsAnchor
                    {
                        X = NvkSession.CsLvl[i].X,
                        Y = NvkSession.CsLvl[i].Y,
                        Drop = NvkUiState.Want((ProfileKind)(i + 1))
                    });
                }
            }
            var erase = new List<ObjectId>(refs);
            foreach (ObjectId id in ms)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (ent is BlockReference) continue;
                if (string.Equals(NvkTag.Get1000(ent, "MHCS="), "1", StringComparison.Ordinal)) continue;
                bool layer = string.Equals(ent.Layer, LayerIns, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(ent.Layer, LayerTbl, StringComparison.OrdinalIgnoreCase);
                if (!layer) continue;
                if (!NvkTag.Matches(ent, seg)) continue;
                double x, y;
                if (!DimAnchor(ent, out x, out y)) continue;
                if (NearDropped(x, y, anchors)) erase.Add(id);
            }
            foreach (var id in erase)
            {
                var ent = tr.GetObject(id, OpenMode.ForWrite);
                if (!ent.IsErased) ent.Erase();
            }
            bt.UpgradeOpen();
            var blkErase = new List<ObjectId>();
            foreach (ObjectId id in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (btr.IsAnonymous || btr.IsLayout) continue;
                if (btr.Name == null || !btr.Name.StartsWith("NVK-CS-", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!NvkTag.MatchesBlock(btr.Name, seg)) continue;
                int lv = CsLevelOf(btr.Name);
                if (lv < 1 || !NvkUiState.Want((ProfileKind)lv)) continue;
                if (btr.GetBlockReferenceIds(true, true).Count == 0)
                    blkErase.Add(id);
            }
            foreach (var id in blkErase)
            {
                var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForWrite);
                if (!btr.IsErased) btr.Erase();
            }
        }

        static bool NearDropped(double x, double y, List<CsAnchor> anchors)
        {
            if (anchors == null || anchors.Count == 0) return false;
            double dDrop = double.MaxValue, dKeep = double.MaxValue;
            bool anyDrop = false, anyKeep = false;
            for (int i = 0; i < anchors.Count; i++)
            {
                double dx = x - anchors[i].X;
                double dy = y - anchors[i].Y;
                double d = dx * dx + dy * dy;
                if (anchors[i].Drop)
                {
                    anyDrop = true;
                    if (d < dDrop) dDrop = d;
                }
                else
                {
                    anyKeep = true;
                    if (d < dKeep) dKeep = d;
                }
            }
            if (!anyDrop) return false;
            if (!anyKeep) return true;
            return dDrop + 1e-6 < dKeep;
        }

        static void EraseAllCs(Database db, Transaction tr)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var erase = new List<ObjectId>();
            foreach (ObjectId id in ms)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;
                var br = ent as BlockReference;
                string n = null;
                if (br != null)
                {
                    try { n = br.Name; } catch (Exc) { }
                }
                string seg = NvkSites.CurrentId;
                if (n != null && n.StartsWith("NVK-CS-", StringComparison.OrdinalIgnoreCase)
                    && NvkTag.MatchesBlock(n, seg))
                    erase.Add(id);
                else if (string.Equals(ent.Layer, LayerIns, StringComparison.OrdinalIgnoreCase)
                         && NvkTag.Matches(ent, seg))
                    erase.Add(id);
                else if (string.Equals(ent.Layer, LayerTbl, StringComparison.OrdinalIgnoreCase)
                         && (NvkTag.Matches(ent, seg) || string.IsNullOrEmpty(NvkTag.Get(ent))))
                    erase.Add(id);
            }
            foreach (var id in erase)
            {
                var ent = tr.GetObject(id, OpenMode.ForWrite);
                ent.Erase();
            }
            bt.UpgradeOpen();
            var blkErase = new List<ObjectId>();
            foreach (ObjectId id in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (btr.IsAnonymous || btr.IsLayout) continue;
                if (btr.Name != null && btr.Name.StartsWith("NVK-CS-", StringComparison.OrdinalIgnoreCase)
                    && NvkTag.MatchesBlock(btr.Name, NvkSites.CurrentId))
                    blkErase.Add(id);
            }
            foreach (var id in blkErase)
            {
                var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForWrite);
                if (btr.GetBlockReferenceIds(true, true).Count == 0)
                    btr.Erase();
            }
        }
    }
}
