using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Nvk.Core;
using CivilDb = Autodesk.Civil.DatabaseServices;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcadColor = Autodesk.AutoCAD.Colors.Color;
using Exc = System.Exception;

[assembly: CommandClass(typeof(Nvk.Cad.WellPitDrawer))]

namespace Nvk.Cad
{
    sealed class WellCsDraw
    {
        public SectionGeom Geom;
        public WellPitInput Well;
        public string Name;
        public string Handle;
        public double ShaftR;
        public double Slope;
        public double SandHalf;
        /// <summary>Высота подушки из V=a*b*H. NaN — проектная подсыпка.</summary>
        public double SandThick = double.NaN;
        public bool CutFromMark;
        public double CutDx;
        public double CutDy;
        public string CutNo;
    }

    public sealed class WellPitDrawer
    {
        const string LayerPit = "NVK-MH-PIT";
        const string LayerSand = "NVK-MH-SAND";
        const string LayerBerm = "NVK-MH-BERM";
        const string LayerBermBlue = "NVK-MH-BERM-С";
        const string LayerDim = "NVK-MH-РАЗМ";
        const string LayerSec = "NVK-MH-СЕЧ";
        const string LayerSlope = "NVK-MH-SLOPE";
        const string LayerPipeC = "NVK-MH-PIPE-C";
        const string LayerPipeR = "NVK-MH-PIPE-R";
        const string LayerHatchTr = "NVK-MH-HATCH-TR";
        const string LayerHatchWell = "NVK-MH-HATCH-WELL";
        const string LayerHatchBf = "NVK-MH-HATCH-BF";
        const string LayerRazrab = "NVK-MH-РАЗРАБОТКА";
        const string LayerZasyp = "NVK-MH-ЗАСЫПКА";
        const string LayerTxt = "NVK-MH-TXT";
        const string LayerAlbumSand = "NVK-MH-КОЛ-ПЕСОК";
        const string LayerAlbumFill = "NVK-MH-КОЛ-ЗАС";
        const string LayerAlbumS = "NVK-MH-КОЛ-S";
        const string LayerLeadRazr = "NVK-MH-В-РАЗР";
        const string LayerLeadSand = "NVK-MH-В-ПЕСОК";
        const string LayerLeadZas = "NVK-MH-В-ЗАС";
        const string LayerAlbumZ = "NVK-MH-КОЛ-Z";

        [CommandMethod("НВК-КОЛОДЦЫ", CommandFlags.UsePickSet)]
        public void RunRu() { Run(false); }

        [CommandMethod("NVKWELLS", CommandFlags.UsePickSet)]
        public void RunEn() { Run(false); }

        [CommandMethod("НВК-КОЛОДЦЫ-ОБНОВИТЬ")]
        public void UpdateRu() { Run(true); }

        /// <summary>Новый набор Д. Само «Обновить» его не берёт, пока кнопку не нажали.</summary>
        [CommandMethod("НВК-КОЛОДЦЫ-РАНДОМ")]
        public void FreshRu()
        {
            NvkSession.WellFactFresh = true;
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc != null)
                doc.Editor.WriteMessage("\n[НВК] новый набор Д колодцев — на следующем «Обновить».");
        }

        [CommandMethod("NVKWELLSRAND")]
        public void FreshEn() { FreshRu(); }

        [CommandMethod("NVKWELLSUPD")]
        public void UpdateEn() { Run(true); }

        [CommandMethod("НВК-КОЛОДЦЫ-ОЧИСТИТЬ")]
        public void CleanRu() { Clean(); }

        [CommandMethod("NVKWELLSCLEAN")]
        public void CleanEn() { Clean(); }

        [CommandMethod("НВК-КОЛОДЦЫ-ЗАБОР")]
        public void PickFenceRu() { PickFence(); }

        [CommandMethod("NVKWELLSFENCE")]
        public void PickFenceEn() { PickFence(); }

        [CommandMethod("NVKFENCEPARK")]
        public void ParkFenceCmd()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            ParkFence(doc.Database);
        }

        [CommandMethod("НВК-СИТУАЦИЯ")]
        public void SitRu() { PickSituation(); }

        [CommandMethod("NVKSIT")]
        public void SitEn() { PickSituation(); }

        [CommandMethod("НВК-КОЛОДЦЫ-НАБОР", CommandFlags.UsePickSet)]
        public void EditSetRu() { EditSelectedSets(); }

        [CommandMethod("NVKWELLSET", CommandFlags.UsePickSet)]
        public void EditSetEn() { EditSelectedSets(); }

        public static void Run()
        {
            Run(false);
        }

        public static void Run(bool keepRot)
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            NvkPalette.Flush();
            NvkLog.Write("[НВК] колодцы старт " + (keepRot ? "обновить" : "построить")
                + (NvkUiState.WellCsAsCut ? "  вывод разрезы" : "  вывод сечения")
                + "  люк=" + (NvkUiState.WellShowHatch ? "1" : "0")
                + "  плита=" + (NvkUiState.WellShowCover ? "1" : "0")
                + "  проект=" + (NvkUiState.CsProject ? "1" : "0"));
            WellAlbumSession.Clear();
            var ed = doc.Editor;
            var cfg = CfgFromUi();
            LoadFence(doc.Database, cfg);
            ParkFence(doc.Database);
            int nFence = cfg.Fences != null ? cfg.Fences.Count : 0;
            int nAsked = NvkUiState.FenceHandles().Count;
            if (nAsked > 0 && nFence == 0)
                ed.WriteMessage("\n[НВК] линия ограничения в этом чертеже не найдена.");
            else if (nFence == 1)
                ed.WriteMessage("\n[НВК] котлован режется линией ограничения, вершин "
                    + cfg.Fence.Count.ToString() + (cfg.FenceClosed ? ", замкнута." : "."));
            else if (nFence > 1)
                ed.WriteMessage("\n[НВК] котлован режется линиями ограничения: "
                    + nFence.ToString() + ".");
            var csItems = new List<WellCsDraw>();
            int nOk = 0, nSkip = 0, nKept = 0;
            string albumNet = "";
            List<ObjectId> ids = null;
            var kept = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            if (!keepRot)
            {
                ids = PickWells(ed);
                if (ids == null || ids.Count == 0)
                {
                    ed.WriteMessage("\n[НВК] колодцы не выбраны.");
                    return;
                }
            }
            NvkSession.ClearSheetWins();
            try
            {
                using (doc.LockDocument())
                using (var tr = doc.TransactionManager.StartTransaction())
                {
                    NvkLayers.EnsureAll(doc.Database);
                    EnsureLayers(doc.Database, tr);
                    if (keepRot)
                    {
                        kept = ReadPitAxes(doc.Database, tr);
                        ids = StructuresFromKept(doc.Database, tr, kept);
                        if (ids == null || ids.Count == 0)
                        {
                            ed.WriteMessage("\n[НВК] нет квадратов дна. Сначала Построить, потом крути и Обновить.");
                            tr.Commit();
                            return;
                        }
                    }
                    List<WellPlanNote.SeenCut> marks = null;
                    if (keepRot)
                        marks = WellSectionBlock.Read(doc.Database, tr);
                    bool keepCuts = marks != null && marks.Count > 0;
                    ErasePlan(doc.Database, tr, keepCuts);
                    ObjectId surfId = SurfaceId(doc.Database, tr);
                    ObjectId bfId = BackfillSurfaceId(doc.Database, tr);
                    Func<double, double, double> fillTin = null;
                    if (!bfId.IsNull)
                    {
                        ObjectId capId = bfId;
                        fillTin = (x, y) =>
                        {
                            var z = SurfaceSampler.ElevationAt(tr, capId, x, y);
                            return z.HasValue ? z.Value : double.NaN;
                        };
                    }
                    var ms = Ms(doc.Database, tr);
                    var pending = new List<PendingWell>();
                    foreach (var id in ids)
                    {
                        var st = tr.GetObject(id, OpenMode.ForRead) as CivilDb.Structure;
                        if (st == null)
                        {
                            nSkip++;
                            continue;
                        }
                        var well = WellReader.Read(tr, st);
                        if (well == null)
                        {
                            nSkip++;
                            continue;
                        }
                        if (albumNet.Length == 0) albumNet = NetOf(st);
                        pending.Add(new PendingWell
                        {
                            Well = well,
                            Handle = well.Handle ?? id.Handle.ToString(),
                            PipeX = well.AxisX,
                            PipeY = well.AxisY
                        });
                    }
                    ApplyKeptAxes(pending, kept, ref nKept);
                    var items = new List<WellItem>();
                    var floorVotes = new List<PlanView.FloorVote>();
                    foreach (var p in pending)
                    {
                        var well = p.Well;
                        string h = p.Handle;
                        Func<double, double, double> tin = (x, y) =>
                        {
                            if (surfId.IsNull) return well.Rim;
                            var z = SurfaceSampler.ElevationAt(tr, surfId, x, y);
                            return z.HasValue ? z.Value : well.Rim;
                        };
                        double zHint = well.Rim;
                        if (!surfId.IsNull)
                        {
                            var zc = SurfaceSampler.ElevationAt(tr, surfId, well.X, well.Y);
                            if (zc.HasValue) zHint = zc.Value;
                        }
                        double half = WellPitGeom.BottomHalf(well, cfg);
                        double pad = cfg.SlopeM < 1e-9
                            ? 1.0
                            : Math.Max(8.0, cfg.SlopeM * (Math.Max(0.0, zHint - well.Sump) + 8.0));
                        if (pad > 80.0) pad = 80.0;
                        var tris = SurfaceSampler.TrianglesInBox(tr, surfId,
                            well.X - half - pad, well.Y - half - pad,
                            well.X + half + pad, well.Y + half + pad);
                        var shape = WellPitGeom.Build(well, cfg, tin, tris);
                        items.Add(new WellItem
                        {
                            No = items.Count + 1,
                            W = well,
                            S = shape,
                            Cfg = cfg,
                            Tin = tin,
                            FillTin = fillTin,
                            ZHint = zHint,
                            Handle = h
                        });
                        var geom = MakeGeom(well, shape, cfg, tin, fillTin);
                        PeekWellFacts(doc.Database, h, geom);
                        csItems.Add(new WellCsDraw
                        {
                            Geom = geom,
                            Well = well,
                            Name = well.Name,
                            Handle = h,
                            ShaftR = WellPitGeom.Radius(well),
                            Slope = cfg.SlopeM,
                            SandHalf = WellPitGeom.SandHalf(well, cfg)
                        });
                        double az = Math.Atan2(shape.Ay, shape.Ax) * 180.0 / Math.PI;
                        if (az < 0.0) az += 360.0;
                        floorVotes.Add(new PlanView.FloorVote(az, well.X, well.Y));
                        string axisMsg = "[НВК] колодец " + (well.Name ?? "?")
                            + "  ось " + az.ToString("0.0") + "°"
                            + "  труб " + well.PipeCount
                            + (p.Foreign
                                ? "  ось трубы, квадрат был от соседнего"
                                : (p.FromSquare ? "  (с квадрата)" : ""));
                        NvkLog.Write(axisMsg
                            + "  Øтр=" + well.PipeDiam.ToString("0.000")
                            + "  Øк=" + well.Diam.ToString("0.000")
                            + "  отстойник=" + well.Sump.ToString("0.00")
                            + "  TIN тр=" + tris.Count
                            + "  бровка=" + shape.Berm.Count
                            + FillLog(fillTin, well.X, well.Y));
                        ed.WriteMessage("\n" + axisMsg);
                        nOk++;
                    }
                    if (PlanView.UseSessionPlanPick(
                        NvkSession.WellPlanPicked, NvkUiState.WellPlanRotOn))
                    {
                        NvkSession.WellPlanDeg = NvkUiState.WellPlanRotDeg;
                        NvkSession.WellPlanDegHas = true;
                        NvkLog.Write("[НВК] план по точкам  "
                            + NvkUiState.WellPlanRotDeg.ToString("0.0") + "°");
                    }
                    else
                    {
                        if (NvkUiState.WellPlanRotOn && floorVotes.Count > 0)
                            NvkLog.Write("[НВК] план: точки "
                                + NvkUiState.WellPlanRotDeg.ToString("0.0")
                                + "° из настроек этот лист не крутят");
                        var floor = PlanView.FloorPlan(floorVotes);
                        if (floor.Kind != PlanView.FloorPlanKind.None)
                        {
                            NvkSession.WellPlanDeg = floor.Deg;
                            NvkSession.WellPlanDegHas = true;
                            NvkLog.Write("[НВК] план " + FloorPlanLog(floor));
                        }
                    }
                    WellAlbumSheets.EnsureFactSalt();
                    if (keepCuts)
                    {
                        StampMarkAngles(csItems, marks);
                        NvkLog.Write("[НВК] обновить: разрезов " + marks.Count + ", сечение по их углу");
                    }
                    var groups = ClusterItems(items);
                    var batch = new PipeBatch();
                    var berms = new List<List<WellPt>>();
                    for (int g = 0; g < groups.Count; g++)
                    {
                        var grp = groups[g];
                        ApplyAsBuilt(grp);
                        var shape = ShapeOfGroup(grp, cfg, surfId, tr);
                        DrawPit(ms, tr, grp, shape);
                        ApplyCutToSections(csItems, grp, shape);
                        for (int i = 0; i < grp.Count; i++)
                        {
                            DrawSand(ms, tr, grp[i]);
                            var sandPad = SandCut(grp[i]);
                            if (sandPad != null && sandPad.Count >= 3)
                                batch.Sand.Add(new List<WellPt>(sandPad));
                            DrawName(ms, tr, grp[i].W, grp[i].S != null ? grp[i].S : shape);
                            DrawAlbumMarks(ms, tr, grp[i]);
                        }
                        if (!keepCuts)
                            DrawSections(ms, tr, grp, shape);
                        var berm = shape != null && shape.Berm != null && shape.Berm.Count >= 3
                            ? shape.Berm
                            : (shape != null ? shape.Outer : null);
                        if (berm != null && berm.Count >= 3)
                            berms.Add(new List<WellPt>(berm));
                        for (int i = 0; i < grp.Count; i++)
                            CollectPipes(batch, grp[i].W, berm);
                    }
                    DrawPipeBatch(ms, tr, batch, berms);
                    DrawAlbumHatches(ms, tr, items, batch, berms);
                    RememberAlbum(items, batch, albumNet);
                    tr.Commit();
                }
            }
            catch (Exc ex)
            {
                ed.WriteMessage("\n[НВК] колодцы: " + ex.Message);
                NvkLog.Write("[НВК] колодцы: " + ex.Message);
                return;
            }
            bool drawCs = csItems.Count > 0;
            if (drawCs && !keepRot && !AskCsPoint(ed))
            {
                ed.WriteMessage("\n[НВК] план колодцев " + nOk + " шт. Сечения отменены.");
                drawCs = false;
            }
            if (drawCs && keepRot && !NvkSession.MhCsInsHas && !AskCsPoint(ed))
            {
                ed.WriteMessage("\n[НВК] план обновлён. Сечения отменены.");
                drawCs = false;
            }
            if (drawCs)
            {
                try
                {
                    using (doc.LockDocument())
                    using (var tr = doc.TransactionManager.StartTransaction())
                    {
                        double sc = NvkUiState.CsScale > 0.0 ? NvkUiState.CsScale : 1.0;
                        string msg = CsDrawer.DrawWellPits(doc.Database, tr, csItems, NvkSession.MhCsIns, sc);
                        tr.Commit();
                        NvkLog.Write(msg);
                        ed.WriteMessage("\n" + msg);
                    }
                }
                catch (Exc ex)
                {
                    ed.WriteMessage("\n[НВК] сечения колодцев: " + ex.Message);
                    NvkLog.Write("[НВК] сечения колодцев: " + ex.Message);
                }
            }
            string surf = string.IsNullOrEmpty(NvkUiState.WellSurfName)
                ? (string.IsNullOrEmpty(NvkUiState.DesignName) ? "Rim" : NvkUiState.DesignName)
                : NvkUiState.WellSurfName;
            string bf = string.IsNullOrEmpty(NvkUiState.WellBfName) ? "нет" : NvkUiState.WellBfName;
            ed.WriteMessage("\n[НВК] колодцы: план " + nOk + " шт.  пропуск " + nSkip
                + (nKept > 0 ? "  поворот с квадрата " + nKept : "")
                + "  TIN=" + surf
                + "  засыпка=" + bf
                + "  откос m=" + cfg.SlopeM.ToString("0.###"));
            NvkPalette.SetStatus("Колодцы: " + nOk + " шт.");
            if (nOk > 0 && NvkUiState.WellDoSheets)
            {
                if (!LoadSitFrame())
                    ed.WriteMessage("\n[НВК] рамка ситуации не задана. Кнопка «Рамка ситуации…». Лист без обзорного экрана.");
                BuildWellSheets(doc, ed);
            }
        }

        static void BuildWellSheets(Document doc, Editor ed)
        {
            try
            {
                NvkPipeline.StageCodes();
                string msg = WellAlbumSheets.Build(doc);
                NvkLog.Write(msg);
                ed.WriteMessage("\n" + msg);
                NvkPipeline.SaveNod();
            }
            catch (Exc ex)
            {
                ed.WriteMessage("\n[НВК] ЛИСТЫ: " + ex.Message);
                NvkLog.Write("[НВК] ЛИСТЫ FAIL " + ex.Message);
            }
        }

        public static void Clean()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            int n = 0;
            using (doc.LockDocument())
            using (var tr = doc.TransactionManager.StartTransaction())
            {
                n = ErasePlan(doc.Database, tr);
                n += CsDrawer.EraseWellCs(doc.Database, tr);
                tr.Commit();
            }
            int nLay = WellAlbumSheets.Delete();
            int nSit = 0;
            using (doc.LockDocument())
            using (var tr = doc.TransactionManager.StartTransaction())
            {
                nSit = WellAlbumSheets.EraseModel(doc.Database, tr);
                tr.Commit();
            }
            NvkSession.WellSitWin = new SheetWin();
            NvkSession.WellSitAim = new SheetWin();
            NvkSession.WellSitRing = new List<WellPt>();
            doc.Editor.WriteMessage("\n[НВК] колодцы: снято " + n + " объектов."
                + (nSit > 0 ? "  ситуации " + nSit : "")
                + (nLay > 0 ? "  листов " + nLay : ""));
        }

        static void PickSituation()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            if (!AskSitRect(ed))
            {
                ed.WriteMessage("\n[НВК] рамка ситуации не задана.");
                return;
            }
            NvkUiState.WellSitRing = WellPlanNote.FormatRing(NvkSession.WellSitRing);
            NvkProfile.Save();
            var w = NvkSession.WellSitWin;
            ed.WriteMessage("\n[НВК] рамка ситуации сохранена"
                + (w != null && w.Valid
                    ? "  " + w.Width.ToString("0.0") + "×" + w.Height.ToString("0.0") + " м"
                    : "")
                + ". На всех чертежах.");
        }

        /// <summary>Рамка из settings.txt. Построить её не спрашивает.</summary>
        static bool LoadSitFrame()
        {
            var ring = WellPlanNote.ParseRing(NvkUiState.WellSitRing);
            if (!WellPlanNote.RingOk(ring))
            {
                NvkSession.WellSitRing = new List<WellPt>();
                NvkSession.WellSitWin = new SheetWin();
                NvkSession.WellSitAim = new SheetWin();
                return false;
            }
            return StoreSitRing(ring);
        }

        /// <summary>Выбор замкнутой полилинии или два угла.</summary>
        static bool AskSitRect(Editor ed)
        {
            var opt = new PromptEntityOptions("\n[НВК] рамка ситуации — замкнутая полилиния или [Начертить]: ");
            opt.SetRejectMessage("\nНужна замкнутая полилиния.");
            opt.AddAllowedClass(typeof(Polyline), true);
            opt.AddAllowedClass(typeof(Polyline2d), true);
            opt.Keywords.Add("Draw", "Начертить");
            opt.AppendKeywordsToMessage = true;
            opt.AllowNone = false;
            opt.AllowObjectOnLockedLayer = true;
            var res = ed.GetEntity(opt);
            if (res.Status == PromptStatus.Keyword)
                return DrawSitRect(ed);
            if (res.Status != PromptStatus.OK) return false;
            return ReadSitRing(ed, res.ObjectId);
        }

        static bool DrawSitRect(Editor ed)
        {
            var a = ed.GetPoint("\n[НВК] первый угол ситуации: ");
            if (a.Status != PromptStatus.OK) return false;
            var copt = new PromptCornerOptions("\n[НВК] противоположный угол ситуации: ", a.Value);
            var b = ed.GetCorner(copt);
            if (b.Status != PromptStatus.OK) return false;
            var ring = new List<WellPt>
            {
                new WellPt(a.Value.X, a.Value.Y, 0.0),
                new WellPt(b.Value.X, a.Value.Y, 0.0),
                new WellPt(b.Value.X, b.Value.Y, 0.0),
                new WellPt(a.Value.X, b.Value.Y, 0.0)
            };
            if (!StoreSitRing(ring))
            {
                ed.WriteMessage("\n[НВК] прямоугольник слишком мал.");
                return false;
            }
            return true;
        }

        static bool ReadSitRing(Editor ed, ObjectId id)
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return false;
            var ring = new List<WellPt>();
            bool closed = false;
            using (doc.LockDocument())
            using (var tr = doc.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                var pl = ent as Polyline;
                if (pl != null)
                {
                    closed = pl.Closed;
                    for (int i = 0; i < pl.NumberOfVertices; i++)
                    {
                        var p = pl.GetPoint2dAt(i);
                        ring.Add(new WellPt(p.X, p.Y, 0.0));
                    }
                }
                else
                {
                    var pl2 = ent as Polyline2d;
                    if (pl2 != null)
                    {
                        closed = pl2.Closed;
                        foreach (ObjectId vid in pl2)
                        {
                            var v = tr.GetObject(vid, OpenMode.ForRead) as Vertex2d;
                            if (v == null) continue;
                            ring.Add(new WellPt(v.Position.X, v.Position.Y, 0.0));
                        }
                    }
                }
                tr.Commit();
            }
            if (ring.Count >= 2)
            {
                var a = ring[0];
                var b = ring[ring.Count - 1];
                double dx = a.X - b.X, dy = a.Y - b.Y;
                if (dx * dx + dy * dy < 0.01)
                {
                    ring.RemoveAt(ring.Count - 1);
                    closed = true;
                }
            }
            if (!closed || ring.Count < 3)
            {
                ed.WriteMessage("\n[НВК] нужна замкнутая полилиния.");
                return false;
            }
            if (!StoreSitRing(ring))
            {
                ed.WriteMessage("\n[НВК] контур ситуации слишком мал.");
                return false;
            }
            return true;
        }

        static bool StoreSitRing(List<WellPt> ring)
        {
            if (ring == null || ring.Count < 3) return false;
            var win = new SheetWin();
            for (int i = 0; i < ring.Count; i++)
                win.Union(ring[i].X, ring[i].Y, ring[i].X, ring[i].Y);
            if (!win.Valid) return false;
            if (win.Width < 1.0 || win.Height < 1.0) return false;
            NvkSession.WellSitRing = ring;
            NvkSession.WellSitWin = win;
            NvkSession.WellSitAim = win.CloneWin();
            return true;
        }

        static bool AskCsPoint(Editor ed)
        {
            if (NvkSession.MhCsInsHas) return true;
            var p = ed.GetPoint("\n[НВК] точка сечений колодцев: ");
            if (p.Status != PromptStatus.OK) return false;
            NvkSession.MhCsIns = p.Value;
            NvkSession.MhCsInsHas = true;
            return true;
        }

        static WellPitCfg CfgFromUi()
        {
            return new WellPitCfg
            {
                TrenchGap = Math.Max(0.0, NvkUiState.WellTrenchGap),
                SandGap = Math.Max(0.0, NvkUiState.WellSandGap),
                SlopeM = Math.Max(0.0, NvkUiState.WellSlopeM),
                Bedding = Math.Max(0.0, NvkUiState.WellBedding),
                CornerFan = NvkUiState.WellCornerFan,
                SlopeScaleN = NvkUiState.WellSlopeScale > 0 ? NvkUiState.WellSlopeScale : 500,
                JoinOnBermOverlap = NvkUiState.WellJoinOnBerm
            };
        }

        static void LoadFence(Database db, WellPitCfg cfg)
        {
            if (cfg == null || db == null) return;
            cfg.Fence = null;
            cfg.FenceClosed = false;
            cfg.Fences = null;
            var handles = NvkUiState.FenceHandles();
            if (handles.Count == 0) return;
            var fences = new List<WellFence>();
            try
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    for (int i = 0; i < handles.Count; i++)
                    {
                        try
                        {
                            WellFence one;
                            if (!ReadFence(db, tr, handles[i], out one)) continue;
                            fences.Add(one);
                        }
                        catch (Exc) { }
                    }
                    tr.Commit();
                }
            }
            catch { }
            if (fences.Count == 0) return;
            cfg.Fences = fences;
            cfg.Fence = fences[0].Pts;
            cfg.FenceClosed = fences[0].Closed;
        }

        static bool ReadFence(Database db, Transaction tr, string h, out WellFence fence)
        {
            fence = null;
            long hex;
            if (string.IsNullOrEmpty(h)
                || !long.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hex))
                return false;
            ObjectId id;
            if (!db.TryGetObjectId(new Handle(hex), out id) || id.IsNull) return false;
            var pl = OpenFenceEnt(tr, id) as Polyline;
            if (pl == null || pl.NumberOfVertices < 2) return false;
            var pts = new List<WellPt>(pl.NumberOfVertices);
            for (int i = 0; i < pl.NumberOfVertices; i++)
            {
                var p = pl.GetPoint3dAt(i);
                pts.Add(new WellPt(p.X, p.Y, p.Z));
            }
            bool closed = pl.Closed;
            if (!closed && pts.Count >= 3)
            {
                double dx = pts[0].X - pts[pts.Count - 1].X;
                double dy = pts[0].Y - pts[pts.Count - 1].Y;
                if (dx * dx + dy * dy < 4e-4) closed = true;
            }
            fence = new WellFence { Pts = pts, Closed = closed };
            return true;
        }

        static void PickFence()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var pso = new PromptSelectionOptions();
            pso.MessageForAdding = "\n[НВК] полилинии ограничения котлована: ";
            var filter = new SelectionFilter(new[] { new TypedValue(0, "LWPOLYLINE") });
            var res = ed.GetSelection(pso, filter);
            if (res.Status != PromptStatus.OK || res.Value == null || res.Value.Count == 0)
                return;
            var handles = NvkUiState.FenceHandles();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < handles.Count; i++) seen.Add(handles[i]);
            int added = 0;
            foreach (SelectedObject so in res.Value)
            {
                if (so == null) continue;
                string h = so.ObjectId.Handle.ToString();
                if (string.IsNullOrEmpty(h) || !seen.Add(h)) continue;
                handles.Add(h);
                added++;
            }
            if (added == 0)
            {
                ed.WriteMessage("\n[НВК] эти линии уже в ограничении.");
                return;
            }
            NvkUiState.WellFenceHandle = string.Join(";", handles);
            ParkFence(doc.Database);
            NvkPalette.Reload();
            if (handles.Count == 1)
                ed.WriteMessage("\n[НВК] ограничение: " + handles[0]
                    + "  слой " + PlanView.LayerFence);
            else
                ed.WriteMessage("\n[НВК] ограничение: " + handles.Count.ToString()
                    + " линии  слой " + PlanView.LayerFence);
        }

        /// <summary>
        /// Линия ограничения лежит на NVK-MH-ОГРАН и заморожена на каждом видовом.
        /// В модели её видно.
        /// </summary>
        static void ParkFence(Database db)
        {
            if (db == null) return;
            var handles = NvkUiState.FenceHandles();
            if (handles.Count == 0) return;
            try
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    NvkLayers.EnsureOne(db, tr, PlanView.LayerFence, 1, true, false);
                    var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                    if (!lt.Has(PlanView.LayerFence))
                    {
                        tr.Commit();
                        return;
                    }
                    var layerId = lt[PlanView.LayerFence];
                    var layer = (LayerTableRecord)tr.GetObject(layerId, OpenMode.ForWrite);
                    layer.IsPlottable = false;
                    layer.IsOff = false;
                    layer.IsFrozen = false;
                    if (layer.Color == null || layer.Color.ColorIndex != 1)
                        layer.Color = AcadColor.FromColorIndex(ColorMethod.ByAci, 1);
                    for (int i = 0; i < handles.Count; i++)
                        ParkOne(db, tr, handles[i]);
                    FreezeFence(db, tr, layerId);
                    tr.Commit();
                }
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] ограничение слой: " + ex.Message);
            }
        }

        static void ParkOne(Database db, Transaction tr, string h)
        {
            long hex;
            if (string.IsNullOrEmpty(h)
                || !long.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hex))
                return;
            ObjectId id;
            if (!db.TryGetObjectId(new Handle(hex), out id) || id.IsNull) return;
            var ent = OpenFenceEnt(tr, id);
            if (ent == null) return;
            try
            {
                if (!ent.IsWriteEnabled) ent.UpgradeOpen();
                ent.Layer = PlanView.LayerFence;
                ent.Color = AcadColor.FromColorIndex(ColorMethod.ByLayer, 256);
            }
            catch (Exc) { }
        }

        /// <summary>
        /// Живая линия. Стёртую не открываем и не возвращаем.
        /// </summary>
        static Entity OpenFenceEnt(Transaction tr, ObjectId id)
        {
            if (id.IsNull) return null;
            try
            {
                if (id.IsErased) return null;
            }
            catch (Exc) { return null; }
            try
            {
                var ent = tr.GetObject(id, OpenMode.ForRead, false) as Entity;
                if (ent == null || ent.IsErased) return null;
                return ent;
            }
            catch (Exc) { return null; }
        }

        static void FreezeFence(Database db, Transaction tr, ObjectId layerId)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId btrId in bt)
            {
                var btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
                if (btr == null || !btr.IsLayout) continue;
                foreach (ObjectId eid in btr)
                {
                    Viewport vp = null;
                    try { vp = tr.GetObject(eid, OpenMode.ForRead) as Viewport; }
                    catch (Exc) { continue; }
                    if (vp == null) continue;
                    int num = 0;
                    try { num = vp.Number; } catch (Exc) { }
                    if (num == 1) continue;
                    try
                    {
                        if (!vp.IsWriteEnabled) vp.UpgradeOpen();
                        var ids = new ObjectIdCollection();
                        ids.Add(layerId);
                        vp.FreezeLayersInViewport(ids.GetEnumerator());
                    }
                    catch (Exc) { }
                }
            }
        }

        static string FloorPlanLog(PlanView.FloorPlanAxis floor)
        {
            string deg = floor.Deg.ToString("0.0") + "°";
            if (floor.Kind == PlanView.FloorPlanKind.Centers)
                return "по центрам колодцев  " + deg;
            if (floor.Kind == PlanView.FloorPlanKind.Majority)
                return "по большинству  " + deg
                    + "  " + floor.Votes.ToString() + " из " + floor.Total.ToString();
            return "по подошве  " + deg;
        }

        static string FillLog(Func<double, double, double> fillTin, double x, double y)
        {
            if (fillTin == null) return "";
            double z = fillTin(x, y);
            if (double.IsNaN(z)) return "  засыпка=нет";
            return "  засыпка=" + z.ToString("0.00");
        }

        /// <summary>Факт люка и низа из свойств, без записи. Пустого свойства нет — в таблице остаётся проект.</summary>
        static void PeekWellFacts(Database db, string handle, SectionGeom g)
        {
            if (db == null || g == null || string.IsNullOrEmpty(handle)) return;
            double z;
            if (NvkFactProps.TryPeek(db, handle, false, NvkFactProps.Rim, out z))
                g.FactWellRim = z;
            if (NvkFactProps.TryPeek(db, handle, false, NvkFactProps.WellBot, out z))
                g.FactWellBot = z;
        }

        static SectionGeom MakeGeom(WellPitInput well, WellPitShape shape, WellPitCfg cfg,
            Func<double, double, double> tin, Func<double, double, double> fill)
        {
            double diam = well.PipeDiam > 0.05 ? well.PipeDiam : 0.20;
            var hit = new StationHit
            {
                X = well.X,
                Y = well.Y,
                Invert = well.Sump,
                Diam = diam,
                Nx = shape.Px,
                Ny = shape.Py,
                Station = 0.0
            };
            var scfg = new SectionConfig
            {
                Bedding = Math.Max(0.0, cfg.Bedding),
                ThkZash = 0.0,
                SlopeM = cfg.SlopeM,
                SlopeL = cfg.SlopeM,
                SlopeR = cfg.SlopeM,
                TrenchLeft = shape.AcrossHalf,
                TrenchRight = shape.AcrossHalf,
                HalfWidth = Math.Max(shape.BermAcross + 1.0, 3.0),
                UsePipeWall = false
            };
            double zSurf = tin != null ? tin(well.X, well.Y) : well.Rim;
            if (double.IsNaN(zSurf) || zSurf < 1.0) zSurf = well.Rim;
            var g = SectionGeom.From(hit, scfg, zSurf, 0.0);
            g.ManholeHalfW = WellPitGeom.Radius(well);
            double hw = scfg.HalfWidth;
            var samples = new List<SurfPt>();
            for (double t = -hw; t <= hw + 1e-9; t += 0.2)
            {
                double sx = well.X + shape.Px * t;
                double sy = well.Y + shape.Py * t;
                double z = tin != null ? tin(sx, sy) : zSurf;
                if (double.IsNaN(z) || z < 1.0) z = zSurf;
                samples.Add(new SurfPt(t, z));
            }
            g.SurfPts = samples;
            g.WellRim = well.Rim;
            g.WellBot = well.Sump;
            if (fill != null)
            {
                var fillPts = new List<SurfPt>();
                for (double t = -hw; t <= hw + 1e-9; t += 0.2)
                {
                    double sx = well.X + shape.Px * t;
                    double sy = well.Y + shape.Py * t;
                    double z = fill(sx, sy);
                    if (double.IsNaN(z) || z < 1.0) continue;
                    fillPts.Add(new SurfPt(t, z));
                }
                if (fillPts.Count >= 2) g.FillPts = fillPts;
            }
            return g;
        }

        static void EditSelectedSets()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            NvkPalette.Flush();
            var ed = doc.Editor;
            var ids = PickWells(ed);
            if (ids == null || ids.Count == 0)
            {
                ed.WriteMessage("\n[НВК] колодцы не выбраны.");
                return;
            }
            var handles = HandlesOfIds(doc, ids);
            if (handles.Count == 0)
            {
                ed.WriteMessage("\n[НВК] колодцы не выбраны.");
                return;
            }
            using (var f = new WellSetForm(handles))
            {
                if (f.ShowDialog() == DialogResult.OK)
                    NvkUiState.WellEach = f.Packed ?? "";
            }
        }

        internal static List<string> HandlesOfIds(Autodesk.AutoCAD.ApplicationServices.Document doc,
            List<ObjectId> ids)
        {
            var handles = new List<string>();
            if (doc == null || ids == null) return handles;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (doc.LockDocument())
            using (var tr = doc.TransactionManager.StartTransaction())
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    CivilDb.Structure st = null;
                    try { st = tr.GetObject(ids[i], OpenMode.ForRead) as CivilDb.Structure; }
                    catch (Exc) { }
                    if (st == null) continue;
                    string h = st.Handle.ToString();
                    if (string.IsNullOrEmpty(h) || !seen.Add(h)) continue;
                    handles.Add(h);
                }
                tr.Commit();
            }
            return handles;
        }

        internal static List<ObjectId> PromptWells(Editor ed)
        {
            return PickWells(ed);
        }

        static List<ObjectId> PickWells(Editor ed)
        {
            var ids = Collect(ed.SelectImplied());
            if (ids.Count == 0)
            {
                var pso = new PromptSelectionOptions();
                pso.MessageForAdding = "\n[НВК] Выбери колодцы (AECC_STRUCTURE): ";
                var filter = new SelectionFilter(new[] { new TypedValue(0, "AECC_STRUCTURE") });
                ids = Collect(ed.GetSelection(pso, filter));
            }
            return ids;
        }

        static List<ObjectId> Collect(PromptSelectionResult sel)
        {
            var ids = new List<ObjectId>();
            if (sel == null || sel.Status != PromptStatus.OK || sel.Value == null)
                return ids;
            foreach (SelectedObject so in sel.Value)
            {
                if (so == null) continue;
                try
                {
                    string dxf = so.ObjectId.ObjectClass.DxfName;
                    if (dxf != null && dxf.IndexOf("STRUCTURE", StringComparison.OrdinalIgnoreCase) >= 0)
                        ids.Add(so.ObjectId);
                }
                catch (Exc) { }
            }
            return ids;
        }

        static ObjectId SurfaceId(Database db, Transaction tr)
        {
            string h = NvkUiState.WellSurfHandle;
            if (string.IsNullOrWhiteSpace(h)) h = NvkUiState.DesignHandle;
            return SurfaceSampler.ByHandle(db, h);
        }

        static ObjectId BackfillSurfaceId(Database db, Transaction tr)
        {
            string h = NvkUiState.WellBfHandle;
            if (string.IsNullOrWhiteSpace(h)) return ObjectId.Null;
            return SurfaceSampler.ByHandle(db, h);
        }

        static Dictionary<string, double[]> ReadPitAxes(Database db, Transaction tr)
        {
            var map = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;
                bool pit = string.Equals(ent.Layer, LayerPit, StringComparison.OrdinalIgnoreCase);
                bool sand = string.Equals(ent.Layer, LayerSand, StringComparison.OrdinalIgnoreCase);
                if (!pit && !sand) continue;
                string raw = NvkTag.Get1000(ent, "MH=");
                if (string.IsNullOrEmpty(raw)) continue;
                double[] rot = AxisOfTag(NvkTag.Get1000(ent, "AX="));
                if (rot == null) rot = AxisOfQuad(ent, tr);
                var parts = raw.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    string h = parts[i].Trim();
                    if (h.Length == 0) continue;
                    double[] old;
                    bool has = map.TryGetValue(h, out old);
                    if (!has || old == null || (pit && rot != null))
                        map[h] = rot;
                }
            }
            return map;
        }

        static double[] AxisOfTag(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var parts = text.Split(',');
            if (parts.Length < 2) return null;
            double ax, ay;
            if (!double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out ax))
                return null;
            if (!double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out ay))
                return null;
            double len = Math.Sqrt(ax * ax + ay * ay);
            if (len < 1e-9) return null;
            return new[] { ax / len, ay / len };
        }

        static double[] AxisOfQuad(Entity ent, Transaction tr)
        {
            var xs = new List<double>();
            var ys = new List<double>();
            var pl2 = ent as Polyline;
            if (pl2 != null && pl2.NumberOfVertices == 4)
            {
                for (int i = 0; i < 4; i++)
                {
                    var p = pl2.GetPoint2dAt(i);
                    xs.Add(p.X);
                    ys.Add(p.Y);
                }
            }
            else
            {
                var pl3 = ent as Polyline3d;
                if (pl3 == null) return null;
                foreach (ObjectId vid in pl3)
                {
                    var v = tr.GetObject(vid, OpenMode.ForRead) as PolylineVertex3d;
                    if (v == null) continue;
                    xs.Add(v.Position.X);
                    ys.Add(v.Position.Y);
                }
                if (xs.Count != 4) return null;
            }
            double ax, ay;
            WellPitGeom.AxisFromRect(xs, ys, out ax, out ay);
            return new[] { ax, ay };
        }

        static string FloorTag(List<WellItem> grp, IList<WellPt> poly)
        {
            string mh = HandlesInPoly(grp, poly);
            if (!string.IsNullOrEmpty(mh)) return mh;
            return HandlesOf(grp);
        }

        static string AxisForFloor(List<WellItem> grp, IList<WellPt> poly, string groupAxis)
        {
            if (grp == null || poly == null || poly.Count < 3) return groupAxis;
            WellItem hit = null;
            int n = 0;
            for (int i = 0; i < grp.Count; i++)
            {
                var w = grp[i] != null ? grp[i].W : null;
                if (w == null) continue;
                if (!WellPitGeom.PointInPoly(poly, w.X, w.Y)) continue;
                hit = grp[i];
                n++;
            }
            if (n != 1 || hit == null || hit.W == null) return groupAxis;
            return AxisTag(hit.W.AxisX, hit.W.AxisY);
        }

        static string AxisTag(double ax, double ay)
        {
            double len = Math.Sqrt(ax * ax + ay * ay);
            if (len < 1e-9)
            {
                ax = 1.0;
                ay = 0.0;
                len = 1.0;
            }
            return (ax / len).ToString("0.######", CultureInfo.InvariantCulture)
                + "," + (ay / len).ToString("0.######", CultureInfo.InvariantCulture);
        }

        static List<ObjectId> StructuresFromKept(Database db, Transaction tr, Dictionary<string, double[]> kept)
        {
            var ids = new List<ObjectId>();
            if (kept == null) return ids;
            foreach (var h in kept.Keys)
            {
                try
                {
                    var handle = new Handle(Convert.ToInt64(h, 16));
                    ObjectId id;
                    if (!db.TryGetObjectId(handle, out id) || id.IsNull) continue;
                    var st = tr.GetObject(id, OpenMode.ForRead) as CivilDb.Structure;
                    if (st != null) ids.Add(id);
                }
                catch (Exc) { }
            }
            return ids;
        }

        sealed class WellItem
        {
            public int No;
            public WellPitInput W;
            public WellPitShape S;
            public WellPitCfg Cfg;
            public Func<double, double, double> Tin;
            public Func<double, double, double> FillTin;
            public double ZHint;
            public string Handle;
            public double KFloorA = 1.0;
            public double KFloorC = 1.0;
            public double KFloorNeg = 1.0;
            public double KFloorPos = 1.0;
            public double KBermA = 1.0;
            public double KBermC = 1.0;
        }

        sealed class PendingWell
        {
            public WellPitInput Well;
            public string Handle;
            public double PipeX, PipeY;
            public bool FromSquare;
            public bool Foreign;
        }

        /// <summary>
        /// Квадрат одного колодца крутится как раньше. Ось общего котлована,
        /// совпавшая со створом соседа, на колодец с другой трубой не ставится:
        /// иначе ДК46 получает 201.5° от колодца 95 и бровка плетётся поперёк трубы.
        /// </summary>
        static void ApplyKeptAxes(List<PendingWell> pending, Dictionary<string, double[]> kept, ref int nKept)
        {
            if (pending == null || kept == null || kept.Count == 0) return;
            int n = pending.Count;
            var kx = new double[n];
            var ky = new double[n];
            var has = new bool[n];
            for (int i = 0; i < n; i++)
            {
                double[] rot;
                if (pending[i] == null || pending[i].Well == null) continue;
                if (!kept.TryGetValue(pending[i].Handle ?? "", out rot) || rot == null || rot.Length < 2)
                    continue;
                kx[i] = rot[0];
                ky[i] = rot[1];
                has[i] = true;
            }
            for (int i = 0; i < n; i++)
            {
                if (!has[i]) continue;
                var nkx = new List<double>();
                var nky = new List<double>();
                var npx = new List<double>();
                var npy = new List<double>();
                for (int j = 0; j < n; j++)
                {
                    if (j == i || !has[j]) continue;
                    nkx.Add(kx[j]);
                    nky.Add(ky[j]);
                    npx.Add(pending[j].PipeX);
                    npy.Add(pending[j].PipeY);
                }
                if (!WellPitGeom.AcceptKeptAxis(kx[i], ky[i], pending[i].PipeX, pending[i].PipeY,
                    nkx, nky, npx, npy))
                {
                    pending[i].Foreign = true;
                    continue;
                }
                pending[i].Well.AxisX = kx[i];
                pending[i].Well.AxisY = ky[i];
                pending[i].FromSquare = true;
                nKept++;
            }
        }

        static string HandlesOf(List<WellItem> grp)
        {
            if (grp == null || grp.Count == 0) return null;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < grp.Count; i++)
            {
                string h = grp[i] != null ? grp[i].Handle : null;
                if (string.IsNullOrEmpty(h) && grp[i] != null && grp[i].W != null)
                    h = grp[i].W.Handle;
                if (string.IsNullOrEmpty(h)) continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(h);
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        static void DrawPit(BlockTableRecord ms, Transaction tr, List<WellItem> grp, WellPitShape s)
        {
            if (s == null) return;
            if (s.Berms != null && s.Berms.Count > 0)
            {
                for (int i = 0; i < s.Berms.Count; i++)
                {
                    AddPline3(ms, tr, s.Berms[i], true, LayerBerm, 7, null);
                    AddPline3(ms, tr, s.Berms[i], true, LayerBermBlue, 5, null);
                }
            }
            else
            {
                AddPline3(ms, tr, s.Berm, true, LayerBerm, 7, null);
                AddPline3(ms, tr, s.Berm, true, LayerBermBlue, 5, null);
            }
            if (s.SlopeTicks != null)
            {
                for (int i = 0; i < s.SlopeTicks.Count; i++)
                    AddPline3(ms, tr, new List<WellPt>(s.SlopeTicks[i]), false, LayerSlope, 7, null);
            }
            bool drewFloor = false;
            string axis = AxisTag(s.Ax, s.Ay);
            if (s.Bottoms != null)
            {
                for (int i = 0; i < s.Bottoms.Count; i++)
                {
                    if (s.Bottoms[i] == null || s.Bottoms[i].Count < 3) continue;
                    AddPline3(ms, tr, s.Bottoms[i], true, LayerPit, 7, FloorTag(grp, s.Bottoms[i]),
                        AxisForFloor(grp, s.Bottoms[i], axis));
                    drewFloor = true;
                }
            }
            if (!drewFloor && s.Outer != null && s.Outer.Count >= 3)
                AddPline3(ms, tr, s.Outer, true, LayerPit, 7, FloorTag(grp, s.Outer),
                    AxisForFloor(grp, s.Outer, axis));
            if (s.Steps != null)
            {
                for (int i = 0; i < s.Steps.Count; i++)
                    AddPline3(ms, tr, s.Steps[i], false, LayerPit, 7, null);
            }
            DrawSandBerm(ms, tr, grp, s);
            DrawPitDims(ms, tr, grp, s);
            DrawPlanAxis(ms, tr, grp, s);
            DrawWellCircles(ms, tr, grp);
        }

        /// <summary>
        /// Круг шахты на плане. Разработка и песок — DASHED.
        /// Колодец — сплошная, вес 0,30. Засыпка круг не показывает.
        /// </summary>
        static void DrawWellCircles(BlockTableRecord ms, Transaction tr, List<WellItem> grp)
        {
            if (grp == null || grp.Count == 0) return;
            Ensure(ms.Database, tr, WellAlbum.LayerWellDash, 7, "Круг колодца, штрих", true);
            Ensure(ms.Database, tr, WellAlbum.LayerWellSolid, 7, "Круг колодца", true);
            EnsureLineType(ms.Database, tr, "DASHED");
            PaintLayerLine(ms.Database, tr, WellAlbum.LayerWellDash, "DASHED", LineWeight.ByLineWeightDefault);
            PaintLayerLine(ms.Database, tr, WellAlbum.LayerWellSolid, "Continuous", LineWeight.LineWeight030);
            int n = 0;
            for (int i = 0; i < grp.Count; i++)
            {
                var it = grp[i];
                if (it == null || it.W == null) continue;
                double r = WellPitGeom.Radius(it.W);
                if (r < 0.05) continue;
                AddWellCircle(ms, tr, it.W.X, it.W.Y, r, WellAlbum.LayerWellDash, "DASHED",
                    LineWeight.ByLineWeightDefault);
                AddWellCircle(ms, tr, it.W.X, it.W.Y, r, WellAlbum.LayerWellSolid, "Continuous",
                    LineWeight.LineWeight030);
                n++;
            }
            if (n > 0)
                NvkLog.Write("[НВК] круг колодца  " + n);
        }

        static void AddWellCircle(BlockTableRecord ms, Transaction tr,
            double x, double y, double r, string layer, string ltype, LineWeight lw)
        {
            var c = new Circle(new Point3d(x, y, 0.0), Vector3d.ZAxis, r);
            c.SetDatabaseDefaults();
            c.Layer = layer;
            c.Color = Aci(7);
            c.LineWeight = lw;
            c.LinetypeScale = 1.0;
            if (!string.IsNullOrEmpty(ltype))
            {
                try { c.Linetype = ltype; }
                catch (Exc) { }
            }
            ms.AppendEntity(c);
            tr.AddNewlyCreatedDBObject(c, true);
            NvkTag.Stamp(tr, c);
        }

        static void PaintLayerLine(Database db, Transaction tr, string name, string ltype, LineWeight lw)
        {
            if (db == null || string.IsNullOrEmpty(name)) return;
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (!lt.Has(name)) return;
            ObjectId ltId = ObjectId.Null;
            if (!string.IsNullOrEmpty(ltype))
            {
                var tt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
                if (tt.Has(ltype)) ltId = tt[ltype];
            }
            var rec = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForWrite);
            rec.LineWeight = lw;
            if (!ltId.IsNull)
            {
                try { rec.LinetypeObjectId = ltId; }
                catch (Exc) { }
            }
        }

        /// <summary>
        /// Две оси CENTER2 у каждого колодца: вдоль подошвы и перпендикуляр
        /// через центр. Обе на 1 м за общую бровку. Слой NVK-MH-ОСЬ снимается с планом.
        /// </summary>
        static void DrawPlanAxis(BlockTableRecord ms, Transaction tr, List<WellItem> grp, WellPitShape s)
        {
            var wells = new List<WellPt>();
            var feet = new List<WellPt>();
            var ax = new List<double>();
            var ay = new List<double>();
            if (grp != null)
            {
                for (int i = 0; i < grp.Count; i++)
                {
                    var it = grp[i];
                    if (it == null || it.W == null) continue;
                    double mx, my, mz;
                    bool mid = FootMiddle(it.S, out mx, out my, out mz);
                    double z = mid ? mz : 0.0;
                    wells.Add(new WellPt(it.W.X, it.W.Y, z));
                    feet.Add(mid ? new WellPt(mx, my, z) : new WellPt(it.W.X, it.W.Y, z));
                    double ux = 1.0;
                    double uy = 0.0;
                    if (it.S != null)
                    {
                        ux = it.S.Ax;
                        uy = it.S.Ay;
                    }
                    ax.Add(ux);
                    ay.Add(uy);
                }
            }
            var berms = new List<IList<WellPt>>();
            if (s != null && s.Berms != null)
            {
                for (int i = 0; i < s.Berms.Count; i++)
                {
                    if (s.Berms[i] != null && s.Berms[i].Count >= 3)
                        berms.Add(s.Berms[i]);
                }
            }
            if (berms.Count == 0 && s != null && s.Berm != null && s.Berm.Count >= 3)
                berms.Add(s.Berm);
            var segs = WellPlanAxis.Each(wells, feet, ax, ay, berms);
            if (segs.Count == 0) return;
            NvkLog.Write("[НВК] ось плана  колодцев " + wells.Count + "  линий " + segs.Count);
            Ensure(ms.Database, tr, WellAlbum.LayerAxis, 1, "Ось колодца", true);
            EnsureLineType(ms.Database, tr, "CENTER2");
            double scale = AxisInk.Scale(ms.Database, tr);
            bool center2 = false;
            try
            {
                var lt = (LinetypeTable)tr.GetObject(ms.Database.LinetypeTableId, OpenMode.ForRead);
                center2 = lt.Has("CENTER2");
            }
            catch (Exc) { }
            for (int i = 0; i < segs.Count; i++)
            {
                var seg = segs[i];
                var ln = new Line(
                    new Point3d(seg.A.X, seg.A.Y, seg.A.Z),
                    new Point3d(seg.B.X, seg.B.Y, seg.B.Z));
                ln.SetDatabaseDefaults();
                ln.Layer = WellAlbum.LayerAxis;
                ln.Color = Aci(1);
                ln.LinetypeScale = scale;
                if (center2) ln.Linetype = "CENTER2";
                ms.AppendEntity(ln);
                tr.AddNewlyCreatedDBObject(ln, true);
                NvkTag.Stamp(tr, ln);
            }
        }

        /// <summary>Середина подошвы этого колодца: среднее его вершин, не контур общего котлована.</summary>
        static bool FootMiddle(WellPitShape s, out double x, out double y, out double z)
        {
            x = 0.0;
            y = 0.0;
            z = 0.0;
            IList<WellPt> ring = null;
            if (s != null && s.Bottoms != null)
            {
                for (int i = 0; i < s.Bottoms.Count; i++)
                {
                    if (s.Bottoms[i] != null && s.Bottoms[i].Count >= 3)
                    {
                        ring = s.Bottoms[i];
                        break;
                    }
                }
            }
            if (ring == null && s != null && s.Outer != null && s.Outer.Count >= 3)
                ring = s.Outer;
            if (ring == null) return false;
            int n = ring.Count;
            if (n >= 4)
            {
                double dx = ring[0].X - ring[n - 1].X;
                double dy = ring[0].Y - ring[n - 1].Y;
                if (dx * dx + dy * dy < 1e-8) n--;
            }
            if (n < 1) return false;
            for (int i = 0; i < n; i++)
            {
                x += ring[i].X;
                y += ring[i].Y;
                z += ring[i].Z;
            }
            x /= n;
            y /= n;
            z /= n;
            return true;
        }

        static void EnsureLineType(Database db, Transaction tr, string name)
        {
            if (db == null || string.IsNullOrEmpty(name)) return;
            var lt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            if (lt.Has(name)) return;
            try { db.LoadLineTypeFile(name, "acad.lin"); } catch (Exc) { }
            lt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            if (lt.Has(name)) return;
            try { db.LoadLineTypeFile(name, "acadiso.lin"); } catch (Exc) { }
        }

        /// <summary>
        /// Бровка на отметке указанной поверхности песка, слой NVK-MH-ЗАСЫПКА.
        /// Нет второй TIN — контур не рисуется. Подсыпка под колодец сюда не попадает.
        /// </summary>
        static void DrawSandBerm(BlockTableRecord ms, Transaction tr, List<WellItem> grp, WellPitShape s)
        {
            if (s == null) return;
            Func<double, double, double> fill = null;
            double bed = 0.0;
            if (grp != null)
            {
                for (int i = 0; i < grp.Count; i++)
                {
                    var it = grp[i];
                    if (it == null) continue;
                    if (fill == null) fill = it.FillTin;
                    if (it.Cfg != null && it.Cfg.Bedding > bed) bed = it.Cfg.Bedding;
                }
            }
            var ring = WellPitGeom.SandCapRing(s, fill, bed);
            if (ring == null || ring.Count < 3) return;
            AddPline3(ms, tr, ring, true, LayerZasyp, 5, null);
        }

        static void DrawSand(BlockTableRecord ms, Transaction tr, WellItem it)
        {
            var w = it != null ? it.W : null;
            if (w == null) return;
            var pts = SandCut(it);
            if (pts == null || pts.Count < 3) return;
            AddPline3(ms, tr, pts, true, LayerSand, 5, w.Handle, AxisTag(w.AxisX, w.AxisY));
        }

        static string HandlesInPoly(List<WellItem> grp, IList<WellPt> poly)
        {
            if (grp == null || poly == null || poly.Count < 3) return null;
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < grp.Count; i++)
            {
                var w = grp[i] != null ? grp[i].W : null;
                if (w == null) continue;
                if (!WellPitGeom.PointInPoly(poly, w.X, w.Y)) continue;
                string h = grp[i].Handle;
                if (string.IsNullOrEmpty(h)) h = w.Handle;
                if (string.IsNullOrEmpty(h)) continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(h);
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        static void DrawName(BlockTableRecord ms, Transaction tr, WellPitInput w, WellPitShape s)
        {
            if (w == null || s == null) return;
            string name = string.IsNullOrWhiteSpace(w.Name) ? "колодец" : w.Name;
            double px = s.Px, py = s.Py;
            if (px * px + py * py < 1e-8) { px = 0.0; py = 1.0; }
            double reach = s.BermAcross > 0.2 ? s.BermAcross : 1.2;
            double gap = Math.Max(0.8, PlanText() * 2.0);
            double tx = w.X + px * (reach + gap);
            double ty = w.Y + py * (reach + gap);
            NameLeader(NvkLeader.Make(ms, tr, LayerTxt, w.X, w.Y, tx, ty, name, PlanTextRot()));
        }

        static List<List<WellItem>> ClusterItems(List<WellItem> items)
        {
            var groups = new List<List<WellItem>>();
            if (items == null || items.Count == 0) return groups;
            int n = items.Count;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    if (WellsConnect(items[i], items[j]))
                        Join(parent, i, j);
                }
            }
            var map = new Dictionary<int, List<WellItem>>();
            for (int i = 0; i < n; i++)
            {
                int r = Find(parent, i);
                List<WellItem> g;
                if (!map.TryGetValue(r, out g))
                {
                    g = new List<WellItem>();
                    map[r] = g;
                    groups.Add(g);
                }
                g.Add(items[i]);
            }
            return groups;
        }

        static int Find(int[] p, int i)
        {
            while (p[i] != i) { p[i] = p[p[i]]; i = p[i]; }
            return i;
        }

        static void Join(int[] p, int a, int b)
        {
            int ra = Find(p, a), rb = Find(p, b);
            if (ra != rb) p[rb] = ra;
        }

        static bool WellsConnect(WellItem a, WellItem b)
        {
            if (a == null || b == null || a.S == null || b.S == null) return false;
            if (WellPitGeom.PolysOverlap(a.S.Outer, b.S.Outer)) return true;
            if (WellPitGeom.PolysOverlap(a.S.Berm, b.S.Berm)) return true;
            return false;
        }

        static List<List<WellPt>> BridgesOf(List<WellItem> grp)
        {
            return new List<List<WellPt>>();
        }

        static bool FarInGroup(List<WellItem> grp, WellPipeSeg p)
        {
            if (grp == null || p == null) return false;
            for (int i = 0; i < grp.Count; i++)
            {
                var w = grp[i] != null ? grp[i].W : null;
                if (w == null) continue;
                double dx = p.X1 - w.X, dy = p.Y1 - w.Y;
                double r = Math.Max(0.5, WellPitGeom.Radius(w));
                if (dx * dx + dy * dy <= r * r + 0.05) return true;
            }
            return false;
        }

        static void CollectRects(WellItem it, SectionConfig scfg, List<List<WellPt>> dst)
        {
            if (it == null || it.W == null || it.W.Pipes == null || it.S == null) return;
            var berm = it.S.Berm != null && it.S.Berm.Count >= 3 ? it.S.Berm : it.S.Outer;
            var reach = ReachOf(it.W, scfg);
            for (int i = 0; i < it.W.Pipes.Count; i++)
            {
                var p = it.W.Pipes[i];
                if (p == null) continue;
                double back = WellPitGeom.ContinueBack(it.W, p, it.W.Pipes, reach);
                List<WellPt> rect;
                if (WellPitGeom.TrenchRect(it.W, p, berm,
                    scfg.BottomLeft(p.Diam), scfg.BottomRight(p.Diam), back, out rect))
                    dst.Add(rect);
            }
        }

        static List<double> ReachOf(WellPitInput w, SectionConfig scfg)
        {
            var reach = new List<double>();
            if (w == null || w.Pipes == null || scfg == null) return reach;
            for (int i = 0; i < w.Pipes.Count; i++)
            {
                var p = w.Pipes[i];
                if (p == null)
                {
                    reach.Add(0.0);
                    continue;
                }
                double l = scfg.BottomLeft(p.Diam);
                double r = scfg.BottomRight(p.Diam);
                reach.Add(Math.Max(l, r));
            }
            return reach;
        }

        static WellPitShape ShapeOfGroup(List<WellItem> grp, WellPitCfg cfg,
            ObjectId surfId, Transaction tr)
        {
            if (grp == null || grp.Count == 0) return null;
            if (grp.Count == 1) return grp[0].S;
            var shapes = new List<WellPitShape>();
            double zHint = grp[0].ZHint;
            double minX = 1e9, minY = 1e9, maxX = -1e9, maxY = -1e9;
            for (int i = 0; i < grp.Count; i++)
            {
                if (grp[i].S == null) continue;
                shapes.Add(grp[i].S);
                if (grp[i].ZHint > zHint) zHint = grp[i].ZHint;
                var o = grp[i].S.Outer;
                if (o == null) continue;
                for (int k = 0; k < o.Count; k++)
                {
                    if (o[k].X < minX) minX = o[k].X;
                    if (o[k].Y < minY) minY = o[k].Y;
                    if (o[k].X > maxX) maxX = o[k].X;
                    if (o[k].Y > maxY) maxY = o[k].Y;
                }
            }
            if (shapes.Count == 0) return grp[0].S;
            double pad = cfg != null && cfg.SlopeM > 1e-9 ? Math.Max(8.0, cfg.SlopeM * 20.0) : 2.0;
            if (pad > 80.0) pad = 80.0;
            var tris = SurfaceSampler.TrianglesInBox(tr, surfId,
                minX - pad, minY - pad, maxX + pad, maxY + pad);
            var tin = grp[0].Tin;
            var extra = BridgesOf(grp);
            var u = WellPitGeom.UnionPits(shapes, extra, cfg, tin, tris, zHint);
            return u != null ? u : grp[0].S;
        }

        sealed class PipeBatch
        {
            public List<List<WellPt>> Rects = new List<List<WellPt>>();
            public List<List<WellPt>> Sand = new List<List<WellPt>>();
            public List<double> Wx = new List<double>();
            public List<double> Wy = new List<double>();
            public List<double> WR = new List<double>();
            public double Z;
        }

        static SectionConfig WellPipeCfg()
        {
            return new SectionConfig
            {
                TrenchLeft = Math.Max(0.0, NvkUiState.WellTrenchLeft),
                TrenchRight = Math.Max(0.0, NvkUiState.WellTrenchRight),
                Joint = ParseJoint(NvkUiState.WellJoint)
            };
        }

        static void CollectPipes(PipeBatch batch, WellPitInput w, IList<WellPt> berm)
        {
            if (batch == null || w == null || w.Pipes == null) return;
            if (berm == null || berm.Count < 3) return;
            var scfg = WellPipeCfg();
            var reach = ReachOf(w, scfg);
            AddDisk(batch, w.X, w.Y, w.Sump, WellPitGeom.Radius(w));
            for (int i = 0; i < w.Pipes.Count; i++)
            {
                var p = w.Pipes[i];
                if (p == null) continue;
                double l = scfg.BottomLeft(p.Diam);
                double r = scfg.BottomRight(p.Diam);
                double back = WellPitGeom.ContinueBack(w, p, w.Pipes, reach);
                List<WellPt> rect;
                if (WellPitGeom.TrenchRect(w, p, berm, l, r, back, out rect))
                    batch.Rects.Add(rect);
                batch.Z = p.Invert0;
                if (p.FarR > 0.05)
                    AddDisk(batch, p.X1, p.Y1, p.Invert1, p.FarR);
            }
        }

        static void AddDisk(PipeBatch batch, double x, double y, double z, double r)
        {
            if (batch == null || r < 0.05) return;
            for (int i = 0; i < batch.Wx.Count; i++)
                if (Math.Abs(batch.Wx[i] - x) < 0.02 && Math.Abs(batch.Wy[i] - y) < 0.02)
                    return;
            batch.Wx.Add(x);
            batch.Wy.Add(y);
            batch.WR.Add(r);
            if (batch.Z == 0.0) batch.Z = z;
        }

        static void DrawPipeBatch(BlockTableRecord ms, Transaction tr, PipeBatch batch,
            List<List<WellPt>> berms)
        {
            if (batch == null) return;
            var saved = batch.Rects;
            batch.Rects = new List<List<WellPt>>();
            var under = new List<ObjectId>();
            DrawPlanHatches(ms, tr, batch, berms, under);
            SendUnder(ms, tr, under);
            batch.Rects = saved;
        }

        /// <summary>
        /// Разработка — траншея целиком. Заделка — та же траншея с дыркой колодца.
        /// Обратная засыпка — бровка минус траншея и минус колодец.
        /// Круг колодца отдельно, его лист включает только его.
        /// </summary>
        static void DrawPlanHatches(BlockTableRecord ms, Transaction tr, PipeBatch batch,
            List<List<WellPt>> berms, List<ObjectId> under)
        {
            bool noLine = batch.Rects == null || batch.Rects.Count == 0;
            bool noWell = batch.Wx == null || batch.Wx.Count == 0;
            bool noBerm = berms == null || berms.Count == 0;
            if (noLine && noWell && noBerm) return;
            var pack = WellPitGeom.PlanHatches(
                batch.Rects, batch.Wx, batch.Wy, batch.WR, berms, batch.Z);
            pack.Fill = WellPitGeom.BackfillHatches(
                berms, batch.Sand, batch.Wx, batch.Wy, batch.WR, batch.Z);
            int nSolid = DrawHatchSets(ms, tr, pack.Solid, LayerRazrab, "ANSI31", 1.0, 8, batch.Z, under);
            int nCut = DrawHatchSets(ms, tr, pack.Cut, LayerHatchTr, "ANSI31", 1.0, 8, batch.Z, under);
            int nFill = DrawHatchSets(ms, tr, pack.Fill, LayerZasyp, "AR-SAND", 0.1, 5, batch.Z, under);
            int nWell = 0;
            for (int i = 0; i < batch.Wx.Count; i++)
            {
                var disk = WellPitGeom.DiskPoly(batch.Wx[i], batch.Wy[i], batch.WR[i], batch.Z);
                if (AddHatch(ms, tr, disk, null, LayerHatchWell, "ANSI31", 1.0, 8, batch.Z, under))
                    nWell++;
            }
            NvkLog.Write("[НВК] штриховка разработка=" + nSolid
                + " траншея=" + nCut
                + " засыпка=" + nFill
                + " колодец=" + nWell);
        }

        static int DrawHatchSets(BlockTableRecord ms, Transaction tr, List<HatchLoopSet> sets,
            string layer, string pat, double scale, short color, double z, List<ObjectId> under)
        {
            int n = 0;
            if (sets == null) return 0;
            for (int i = 0; i < sets.Count; i++)
            {
                var g = sets[i];
                if (g == null) continue;
                if (AddHatch(ms, tr, g.Outer, g.Holes, layer, pat, scale, color, z, under))
                    n++;
            }
            return n;
        }

        static bool AddHatch(BlockTableRecord ms, Transaction tr,
            List<WellPt> outer, List<List<WellPt>> holes,
            string layer, string pat, double scale, short color, double z,
            List<ObjectId> under)
        {
            if (outer == null || outer.Count < 3) return false;
            string err;
            ObjectId id;
            if (TryHatch(ms, tr, outer, holes, layer, pat, scale, color, z, false, out id, out err))
            {
                if (under != null && !id.IsNull) under.Add(id);
                return true;
            }
            NvkLog.Write("[НВК] штриховка " + layer + " " + err);
            return false;
        }

        static bool TryHatch(BlockTableRecord ms, Transaction tr,
            List<WellPt> outer, List<List<WellPt>> holes,
            string layer, string pat, double scale, short color, double z,
            bool anno, out ObjectId id, out string err)
        {
            id = ObjectId.Null;
            err = "";
            Hatch h = null;
            bool added = false;
            var bounds = new List<ObjectId>();
            try
            {
                ObjectId outerId;
                if (!BoundaryPline(ms, tr, outer, layer, color, z, true, out outerId))
                {
                    err = "внешний контур короче 3 точек";
                    return false;
                }
                bounds.Add(outerId);
                var holeIds = new List<ObjectId>();
                if (holes != null)
                {
                    for (int i = 0; i < holes.Count; i++)
                    {
                        ObjectId hid;
                        if (!BoundaryPline(ms, tr, holes[i], layer, color, z, false, out hid))
                            continue;
                        bounds.Add(hid);
                        holeIds.Add(hid);
                    }
                }
                h = new Hatch();
                h.SetDatabaseDefaults();
                h.Layer = layer;
                h.Color = Aci(color);
                h.Elevation = z;
                h.Normal = Vector3d.ZAxis;
                ms.AppendEntity(h);
                tr.AddNewlyCreatedDBObject(h, true);
                added = true;
                if (anno) NvkAnno.HatchStart(h);
                else
                {
                    try { h.Annotative = AnnotativeStates.False; }
                    catch (Exc) { }
                }
                try { h.SetHatchPattern(HatchPatternType.PreDefined, pat); }
                catch (Exc) { h.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31"); }
                if (scale < 0.001) scale = 0.001;
                h.PatternScale = scale;
                h.Associative = true;
                h.HatchStyle = HatchStyle.Normal;
                var ids = new ObjectIdCollection();
                ids.Add(outerId);
                h.AppendLoop(HatchLoopTypes.Outermost, ids);
                for (int i = 0; i < holeIds.Count; i++)
                {
                    var hc = new ObjectIdCollection();
                    hc.Add(holeIds[i]);
                    h.AppendLoop(HatchLoopTypes.Default, hc);
                }
                double ox = outer[0].X, oy = outer[0].Y;
                double cx, cy;
                if (WellPitGeom.PolyCentroid(outer, out cx, out cy))
                {
                    ox = cx;
                    oy = cy;
                }
                try { h.Origin = new Point2d(ox, oy); }
                catch (Exc) { }
                h.EvaluateHatch(true);
                if (anno) NvkAnno.HatchEnd(h, scale);
                NvkTag.Stamp(tr, h);
                id = h.ObjectId;
                try
                {
                    double area = h.Area;
                    NvkLog.Write("[НВК] штриховка " + layer + " площадь "
                        + area.ToString("0.00", CultureInfo.InvariantCulture));
                }
                catch (Exc ex)
                {
                    NvkLog.Write("[НВК] штриховка " + layer + " площадь недоступна: " + ex.Message);
                }
                return true;
            }
            catch (Exc ex)
            {
                err = ex.GetType().Name + " " + ex.Message;
                if (added && h != null)
                {
                    try { h.Erase(); }
                    catch (Exc) { }
                }
                for (int i = 0; i < bounds.Count; i++)
                {
                    try
                    {
                        var ent = tr.GetObject(bounds[i], OpenMode.ForWrite, false) as Entity;
                        if (ent != null && !ent.IsErased) ent.Erase();
                    }
                    catch (Exc) { }
                }
                id = ObjectId.Null;
                return false;
            }
        }

        /// <summary>
        /// Замкнутая полилиния границы. Штриховка потом садится на неё,
        /// как после «извлечь границы» и команды ШТРИХ.
        /// Внешняя петля CCW, дырка CW.
        /// </summary>
        static bool BoundaryPline(BlockTableRecord ms, Transaction tr, List<WellPt> pts,
            string layer, short color, double z, bool outer, out ObjectId id)
        {
            id = ObjectId.Null;
            var raw = RingPts(pts, outer);
            if (raw == null || raw.Count < 3) return false;
            var pl = new Polyline();
            pl.SetDatabaseDefaults();
            pl.Layer = layer;
            pl.Color = Aci(color);
            pl.Elevation = z;
            for (int i = 0; i < raw.Count; i++)
                pl.AddVertexAt(i, raw[i], 0.0, 0.0, 0.0);
            pl.Closed = true;
            ms.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
            NvkTag.Stamp(tr, pl);
            id = pl.ObjectId;
            return true;
        }

        static List<Point2d> RingPts(List<WellPt> pts, bool outer)
        {
            if (pts == null) return null;
            var raw = new List<Point2d>();
            int n = pts.Count;
            if (n >= 2)
            {
                double dx = pts[0].X - pts[n - 1].X;
                double dy = pts[0].Y - pts[n - 1].Y;
                if (dx * dx + dy * dy < 1e-8) n--;
            }
            for (int i = 0; i < n; i++)
            {
                double x = pts[i].X, y = pts[i].Y;
                if (raw.Count > 0)
                {
                    double dx = x - raw[raw.Count - 1].X;
                    double dy = y - raw[raw.Count - 1].Y;
                    if (dx * dx + dy * dy < 1e-8) continue;
                }
                raw.Add(new Point2d(x, y));
            }
            if (raw.Count >= 2)
            {
                double dx = raw[0].X - raw[raw.Count - 1].X;
                double dy = raw[0].Y - raw[raw.Count - 1].Y;
                if (dx * dx + dy * dy < 1e-8) raw.RemoveAt(raw.Count - 1);
            }
            if (raw.Count < 3) return null;
            double a = 0.0;
            for (int i = 0; i < raw.Count; i++)
            {
                var p = raw[i];
                var q = raw[(i + 1) % raw.Count];
                a += p.X * q.Y - q.X * p.Y;
            }
            if ((a > 0.0) != outer) raw.Reverse();
            return raw;
        }

        static void SendUnder(BlockTableRecord ms, Transaction tr, List<ObjectId> ids)
        {
            if (ms == null || ids == null || ids.Count == 0) return;
            try
            {
                var dot = (DrawOrderTable)tr.GetObject(ms.DrawOrderTableId, OpenMode.ForWrite);
                for (int i = ids.Count - 1; i >= 0; i--)
                {
                    if (ids[i].IsNull) continue;
                    var col = new ObjectIdCollection();
                    col.Add(ids[i]);
                    dot.MoveToBottom(col);
                }
            }
            catch (Exc)
            {
            }
        }

        static JointType ParseJoint(string s)
        {
            if (s == null) return JointType.Socket;
            s = s.Trim().ToUpperInvariant();
            if (s == "WELD" || s == "СВАРНОЕ") return JointType.Weld;
            if (s == "COUPLING" || s == "МУФТОВОЕ") return JointType.Coupling;
            return JointType.Socket;
        }

        static void AddPline3(BlockTableRecord ms, Transaction tr, List<WellPt> pts,
            bool closed, string layer, short color, string mh, string axis = null)
        {
            if (pts == null || pts.Count < 2) return;
            var pl = new Polyline3d();
            pl.SetDatabaseDefaults();
            pl.Layer = layer;
            pl.Color = Aci(color);
            ms.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
            foreach (var p in pts)
            {
                var v = new PolylineVertex3d(new Point3d(p.X, p.Y, p.Z));
                pl.AppendVertex(v);
                tr.AddNewlyCreatedDBObject(v, true);
            }
            pl.Closed = closed;
            NvkTag.Stamp(tr, pl);
            if (!string.IsNullOrEmpty(mh))
                NvkTag.Put1000(tr, pl, "MH=", mh);
            if (!string.IsNullOrEmpty(axis))
                NvkTag.Put1000(tr, pl, "AX=", axis);
        }

        static void AddFace(BlockTableRecord ms, Transaction tr, WellPt[] q, string layer, short color)
        {
            if (q == null || q.Length < 3) return;
            var a = new Point3d(q[0].X, q[0].Y, q[0].Z);
            var b = new Point3d(q[1].X, q[1].Y, q[1].Z);
            var c = new Point3d(q[2].X, q[2].Y, q[2].Z);
            var d = q.Length > 3
                ? new Point3d(q[3].X, q[3].Y, q[3].Z)
                : c;
            var f = new Face(a, b, c, d, true, true, true, true);
            f.SetDatabaseDefaults();
            f.Layer = layer;
            f.Color = Aci(color);
            ms.AppendEntity(f);
            tr.AddNewlyCreatedDBObject(f, true);
            NvkTag.Stamp(tr, f);
        }

        static BlockTableRecord Ms(Database db, Transaction tr)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            return (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
        }

        static string NetOf(CivilDb.Structure st)
        {
            if (st == null) return "";
            try
            {
                var p = st.GetType().GetProperty("NetworkName");
                if (p == null) return "";
                var v = p.GetValue(st, null) as string;
                return v ?? "";
            }
            catch (Exc) { return ""; }
        }

        static void DrawAlbumMarks(BlockTableRecord ms, Transaction tr, WellItem it)
        {
            if (it == null || it.W == null || it.S == null) return;
            var m = Measured(it, out _);
            double reach = 2.0;
            if (it.S.BermAcross > 0.2) reach = it.S.BermAcross;
            double px = it.S.Px;
            double py = it.S.Py;
            if (px * px + py * py < 1e-6) { px = 1.0; py = 0.0; }
            double ax = it.W.X + px * reach;
            double ay = it.W.Y + py * reach;
            double rot = PlanTextRot();
            PlainLeader(NvkLeader.Make(ms, tr, LayerLeadRazr, ax, ay, ax + px * 3.5, ay + py * 2.2,
                WellAlbum.LeaderRazr(m.SBermGross, m.STrenchBerm, m.SFloorGross, m.STrenchFloor, m.HExc), rot));
            double sideA, sideB;
            if (WellAlbum.RectSides(SandOf(it), out sideA, out sideB) && sideA * sideB > 0.01)
            {
                double sx = it.W.X - px * reach;
                double sy = it.W.Y - py * reach;
                PlainLeader(NvkLeader.Make(ms, tr, LayerLeadSand, sx, sy, sx - px * 3.5, sy - py * 2.2,
                    WellAlbum.LeaderSand(sideA, sideB, SandLayerOf(it, null, out _, out _)), rot));
            }
        }

        static void DrawAlbumHatches(BlockTableRecord ms, Transaction tr,
            List<WellItem> items, PipeBatch batch, List<List<WellPt>> berms)
        {
            if (items == null) return;
            var under = new List<ObjectId>();
            double z = batch != null ? batch.Z : 0.0;
            var sands = new List<List<WellPt>>();
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it == null || it.W == null) continue;
                var sand = SandCut(it);
                if (sand == null || sand.Count < 3) continue;
                sands.Add(sand);
                AddHatch(ms, tr, sand, null, LayerAlbumSand, "AR-SAND", 0.1, 5, z, under);
            }
            if (berms != null && berms.Count > 0)
            {
                var fills = WellPitGeom.BackfillHatches(
                    berms,
                    sands,
                    batch != null ? batch.Wx : null,
                    batch != null ? batch.Wy : null,
                    batch != null ? batch.WR : null,
                    z);
                DrawHatchSets(ms, tr, fills, LayerAlbumFill, "AR-SAND", 0.1, 5, z, under);
            }
            SendUnder(ms, tr, under);
        }

        static List<List<WellPt>> CopyRects(PipeBatch batch)
        {
            var list = new List<List<WellPt>>();
            if (batch == null || batch.Rects == null) return list;
            for (int i = 0; i < batch.Rects.Count; i++)
            {
                var r = batch.Rects[i];
                if (r != null && r.Count >= 3)
                    list.Add(new List<WellPt>(r));
            }
            return list;
        }

        static void RememberAlbum(List<WellItem> items, PipeBatch batch, string net)
        {
            WellAlbumSession.Clear();
            WellAlbumSession.Net = net ?? "";
            WellAlbumSession.Trenches = new List<List<WellPt>>();
            if (items == null) return;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it == null || it.W == null || it.S == null) continue;
                var w = it.W;
                var cfg = it.Cfg ?? new WellPitCfg();
                double bed = Math.Max(0.0, cfg.Bedding);
                double bot = w.Sump - bed;
                double zL = SideZ(it, -1, w.Rim);
                double zR = SideZ(it, 1, w.Rim);
                var sand = SandCut(it);
                var floor = FirstRing(it.S.Bottoms);
                if (floor == null) floor = CopyRing(it.S.Outer);
                double sandDesign;
                var m = Measured(it, out sandDesign);
                double sandSide = SandSide(it);
                var row = new WellAlbumRow
                {
                    Name = w.Name,
                    Handle = string.IsNullOrEmpty(it.Handle) ? w.Handle : it.Handle,
                    X = w.X,
                    Y = w.Y,
                    Rim = w.Rim,
                    BottomZ = bot,
                    Height = w.Height,
                    Diam = w.Diam,
                    OuterR = WellPitGeom.Radius(w),
                    SandW = sandSide,
                    SandArea = sandDesign,
                    Thick = bed,
                    SBerm = m.SBerm,
                    SBermGross = m.SBermGross,
                    SFloor = m.SFloor,
                    SFloorGross = m.SFloorGross,
                    STrenchFloor = m.STrenchFloor,
                    HExc = m.HExc,
                    SandTop = m.SandTop,
                    SandBot = m.SandBot,
                    HSand = m.HSand,
                    BfTop = m.BfTop,
                    BfBot = m.BfBot,
                    HBf = m.HBf,
                    TrenchArea = m.STrenchBerm,
                    FloorW = PlanWidth(it, false),
                    BermW = PlanWidth(it, true),
                    BermL = zL,
                    BermR = zR,
                    Sand = CopyRing(sand),
                    Floor = floor
                };
                WellAlbumSession.Rows.Add(row);
            }
        }

        static WellSlice MeasureOf(WellItem it)
        {
            var cfg = it.Cfg ?? new WellPitCfg();
            double bed = Math.Max(0.0, cfg.Bedding);
            double floorZ = it.W.Sump - bed;
            var floor = FirstRing(it.S.Bottoms);
            if (floor == null) floor = CopyRing(it.S.Outer);
            var berm = it.S.Berm != null && it.S.Berm.Count >= 3
                ? it.S.Berm
                : FirstRing(it.S.Berms);
            if (berm == null) berm = CopyRing(it.S.Outer);
            var cap = WellPitGeom.SandCapRing(it.S, it.FillTin, bed);
            var disk = WellPitGeom.DiskPoly(it.W.X, it.W.Y, WellPitGeom.Radius(it.W), floorZ);
            var trenches = new List<List<WellPt>>();
            return WellAlbum.Measure(
                berm, floor, cap, trenches, disk, it.Tin, it.FillTin, floorZ, bed, 0.1);
        }

        static double SideZ(WellItem it, int sign, double fallback)
        {
            var w = it.W;
            var s = it.S;
            double px = s != null ? s.Px : 0.0;
            double py = s != null ? s.Py : 1.0;
            double reach = 1.0;
            if (s != null && s.BermAcross > 0.05) reach = s.BermAcross;
            else if (s != null && s.AcrossHalf > 0.05) reach = s.AcrossHalf + 0.5;
            double x = w.X + sign * px * reach;
            double y = w.Y + sign * py * reach;
            double z = it.Tin != null ? it.Tin(x, y) : fallback;
            if (double.IsNaN(z) || z < -500.0 || z > 10000.0) z = fallback;
            return z;
        }

        static List<WellPt> FirstRing(List<List<WellPt>> rings)
        {
            if (rings == null) return null;
            for (int i = 0; i < rings.Count; i++)
            {
                if (rings[i] != null && rings[i].Count >= 3)
                    return CopyRing(rings[i]);
            }
            return null;
        }

        static List<WellPt> CopyRing(IList<WellPt> pts)
        {
            if (pts == null || pts.Count < 3) return null;
            return new List<WellPt>(pts);
        }

        static void EnsureLayers(Database db, Transaction tr)
        {
            Ensure(db, tr, LayerPit, 7, null, true);
            Ensure(db, tr, LayerSand, 5, null, true);
            Ensure(db, tr, LayerBerm, 7, null, true);
            Ensure(db, tr, LayerBermBlue, 5, "Бровка на листе засыпки", true);
            Ensure(db, tr, LayerDim, 7, null, true);
            Ensure(db, tr, LayerSec, 7, null, true);
            Ensure(db, tr, LayerSlope, 7, null, true);
            Ensure(db, tr, LayerPipeC, 1);
            Ensure(db, tr, LayerPipeR, 5);
            Ensure(db, tr, LayerHatchTr, 8, null);
            Ensure(db, tr, LayerHatchWell, 8, null);
            Ensure(db, tr, LayerHatchBf, 5, null);
            Ensure(db, tr, LayerRazrab, 8, "Разработка");
            Ensure(db, tr, LayerZasyp, 5, "Обратная засыпка колодца");
            Ensure(db, tr, LayerTxt, 7, null);
            Ensure(db, tr, LayerAlbumSand, 5, "Песок под колодец", true);
            Ensure(db, tr, LayerAlbumFill, 5, "Обратная засыпка котлована колодца");
            Ensure(db, tr, LayerAlbumS, 7, null);
            Ensure(db, tr, LayerLeadRazr, 7, "Площади разработки колодца", true);
            Ensure(db, tr, LayerLeadSand, 7, "Площади песка колодца", true);
            Ensure(db, tr, LayerLeadZas, 5, "Площади засыпки колодца");
            Ensure(db, tr, LayerAlbumZ, 7, null);
            Ensure(db, tr, WellAlbum.LayerAxis, 1, "Ось колодца", true);
        }

        static double PlanText()
        {
            double n = NvkUiState.WellVpPlan;
            if (n < 1.0) n = 200.0;
            return PlanView.PaperMmToModel(WellPlanNote.TextMm, n);
        }

        /// <summary>Текст и полка вдоль оси X видового плана, радианы.</summary>
        internal static double PlanTextRot()
        {
            if (!NvkSession.WellPlanDegHas) return 0.0;
            return PlanView.LeaderRotRad(NvkSession.WellPlanDeg);
        }

        /// <summary>
        /// Номер колодца: аннотативная высота 2.5, то же число, что DIMTXT.
        /// Масштаб листа переводит её в миллиметры на бумаге. Деление на 1000
        /// писало 0.0025 и уменьшало текст в тысячу раз.
        /// </summary>
        static void NameLeader(MLeader ml)
        {
            if (ml == null) return;
            double paper = WellPlanNote.TextMm;
            try { ml.Annotative = AnnotativeStates.True; } catch (Exc) { }
            ml.Color = Aci(7);
            try
            {
                var mt = ml.MText;
                if (mt != null)
                {
                    mt.TextHeight = paper;
                    mt.Color = Aci(7);
                    ml.MText = mt;
                }
            }
            catch (Exc) { }
            try { ml.TextHeight = paper; } catch (Exc) { }
            try { ml.ArrowSize = paper; } catch (Exc) { }
            try { ml.DoglegLength = Math.Max(0.5, paper * 0.8); } catch (Exc) { }
            KeepTextRot(ml, PlanTextRot());
            int planN = PlanView.LeaderAnnoN(ml.Layer, NvkUiState.VpScalePlan, NvkUiState.WellVpPlan);
            if (planN < 1) planN = 200;
            NvkAnno.KeepLeaderScale(ml, planN);
        }

        /// <summary>Площади: 2,5 мм на листе плана, шкала видового плана.</summary>
        static void PlainLeader(MLeader ml)
        {
            if (ml == null) return;
            int planN = PlanView.LeaderAnnoN(ml.Layer, NvkUiState.VpScalePlan, NvkUiState.WellVpPlan);
            if (planN < 1) planN = 200;
            NvkLeader.PaperAt(ml, planN);
            ml.Color = Aci(7);
            try
            {
                var mt = ml.MText;
                if (mt != null)
                {
                    mt.Color = Aci(7);
                    ml.MText = mt;
                }
            }
            catch (Exc) { }
            KeepTextRot(ml, PlanTextRot());
        }

        static void KeepTextRot(MLeader ml, double rot)
        {
            if (ml == null) return;
            try
            {
                var mt = ml.MText;
                if (mt == null) return;
                mt.Rotation = rot;
                ml.MText = mt;
            }
            catch (Exc) { }
        }

        /// <summary>
        /// На одном колодце — одно сечение поперёк его оси.
        /// Два колодца в одной траншее — оба сечения поперёк общей трубы.
        /// Если общей трубы нет, второе сечение строго на 90° к первому.
        /// </summary>
        static void DrawSections(BlockTableRecord ms, Transaction tr, List<WellItem> grp, WellPitShape pit)
        {
            if (grp == null || grp.Count == 0) return;
            WellItem first = null;
            for (int i = 0; i < grp.Count; i++)
            {
                if (grp[i] != null && grp[i].W != null) { first = grp[i]; break; }
            }
            if (first == null) return;
            double trenchX, trenchY;
            if (grp.Count >= 2 && TrySharedTrench(grp, out trenchX, out trenchY))
            {
                for (int i = 0; i < grp.Count; i++)
                {
                    if (grp[i] == null || grp[i].W == null) continue;
                    double px, py;
                    CutDir(grp, grp[i], pit, out px, out py);
                    DrawSection(ms, tr, grp[i], pit, px, py);
                }
                NvkLog.Write("[НВК] котлован " + PitNames(grp) + ": сечения поперёк траншеи");
                return;
            }
            double fx, fy;
            CutDir(grp, first, pit, out fx, out fy);
            DrawSection(ms, tr, first, pit, fx, fy);
            if (grp.Count < 2) return;
            WellItem other = null;
            for (int i = 0; i < grp.Count; i++)
            {
                var it = grp[i];
                if (it == null || it == first || it.W == null) continue;
                double ox, oy;
                AcrossOf(it, pit, out ox, out oy);
                if (WellPlanNote.SectionParallel(fx, fy, ox, oy)) continue;
                other = it;
                break;
            }
            if (other == null)
            {
                NvkLog.Write("[НВК] котлован " + PitNames(grp) + ": сечение 1");
                return;
            }
            double qx, qy;
            CutDir(grp, other, pit, out qx, out qy);
            DrawSection(ms, tr, other, pit, qx, qy);
            NvkLog.Write("[НВК] котлован " + PitNames(grp) + ": сечения 2, второе +90°");
        }

        static bool TrySharedTrench(List<WellItem> grp, out double tx, out double ty)
        {
            tx = 1.0;
            ty = 0.0;
            for (int i = 0; i < grp.Count; i++)
            {
                List<double> ax, ay;
                PipeDirs(grp[i], out ax, out ay);
                for (int j = i + 1; j < grp.Count; j++)
                {
                    List<double> bx, by;
                    PipeDirs(grp[j], out bx, out by);
                    if (WellPlanNote.SharedTrench(ax, ay, bx, by, out tx, out ty))
                        return true;
                }
            }
            return false;
        }

        static void PipeDirs(WellItem it, out List<double> dx, out List<double> dy)
        {
            dx = new List<double>();
            dy = new List<double>();
            var pipes = it != null && it.W != null ? it.W.Pipes : null;
            if (pipes == null) return;
            for (int i = 0; i < pipes.Count; i++)
            {
                var p = pipes[i];
                if (p == null) continue;
                double x = p.X1 - p.X0;
                double y = p.Y1 - p.Y0;
                if (x * x + y * y < 1e-8) continue;
                dx.Add(x);
                dy.Add(y);
            }
        }

        static string PitNames(List<WellItem> grp)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < grp.Count; i++)
            {
                var w = grp[i] != null ? grp[i].W : null;
                string name = w != null && !string.IsNullOrWhiteSpace(w.Name) ? w.Name : "?";
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(name);
            }
            return sb.ToString();
        }

        static void AcrossOf(WellItem it, WellPitShape pit, out double px, out double py)
        {
            var s = it != null ? (it.S ?? pit) : pit;
            px = s != null ? s.Px : 0.0;
            py = s != null ? s.Py : 1.0;
            if (px * px + py * py < 1e-8) { px = 0.0; py = 1.0; }
        }

        static void DrawSection(BlockTableRecord ms, Transaction tr, WellItem it, WellPitShape pit,
            double px, double py)
        {
            if (it == null || it.W == null) return;
            var s = it.S ?? pit;
            if (px * px + py * py < 1e-8) { px = 0.0; py = 1.0; }
            double half = s != null && s.BermAcross > 0.2 ? s.BermAcross : 1.5;
            IList<WellPt> ring = null;
            if (pit != null && pit.Berm != null && pit.Berm.Count >= 3) ring = pit.Berm;
            else if (s != null && s.Berm != null && s.Berm.Count >= 3) ring = s.Berm;
            double x1, y1, x2, y2;
            WellPlanNote.CutSpan(it.W.X, it.W.Y, px, py, half, ring, out x1, out y1, out x2, out y2);
            double ax, ay, bx, by;
            WellPlanNote.SectionMarkEnds(x1, y1, x2, y2, out ax, out ay, out bx, out by);
            string num = (it.No < 1 ? 1 : it.No).ToString(CultureInfo.InvariantCulture);
            if (WellSectionBlock.Place(ms.Database, tr, ms, ax, ay, bx, by, num, LayerSec))
                return;
            DrawSectionLines(ms, tr, ax, ay, bx, by, num);
        }

        static void DrawSectionLines(BlockTableRecord ms, Transaction tr,
            double x1, double y1, double x2, double y2, string num)
        {
            AddPline3(ms, tr, new List<WellPt>
            {
                new WellPt(x1, y1, 0.0),
                new WellPt(x2, y2, 0.0)
            }, false, LayerSec, 7, null);
            double dx = x2 - x1, dy = y2 - y1;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-6) return;
            double ux = dx / len, uy = dy / len;
            double vx = -uy, vy = ux;
            double tick = Math.Max(0.35, PlanText());
            AddPline3(ms, tr, new List<WellPt>
            {
                new WellPt(x1, y1, 0.0),
                new WellPt(x1 + vx * tick, y1 + vy * tick, 0.0)
            }, false, LayerSec, 7, null);
            AddPline3(ms, tr, new List<WellPt>
            {
                new WellPt(x2, y2, 0.0),
                new WellPt(x2 + vx * tick, y2 + vy * tick, 0.0)
            }, false, LayerSec, 7, null);
            double h = PlanText();
            BlackText(ms, tr, x1 - ux * h * 1.4 + vx * tick, y1 - uy * h * 1.4 + vy * tick, num, h);
            BlackText(ms, tr, x2 + ux * h * 1.4 + vx * tick, y2 + uy * h * 1.4 + vy * tick, num, h);
        }

        static void BlackText(BlockTableRecord ms, Transaction tr, double x, double y, string text, double h)
        {
            var mt = NvkText.Make(ms, tr, LayerSec, x, y, text, h, AttachmentPoint.MiddleCenter, 0.0, 0.0, false);
            if (mt == null) return;
            try { mt.Annotative = AnnotativeStates.False; } catch (Exc) { }
            mt.TextHeight = h;
            mt.Color = Aci(7);
        }

        /// <summary>
        /// Та же ось, что у знака разреза на плане.
        /// Общая траншея — поперёк неё у каждого колодца.
        /// Иначе первое сечение поперёк своего котлована, второе на +90°.
        /// </summary>
        static void CutDir(List<WellItem> grp, WellItem it, WellPitShape pit, out double px, out double py)
        {
            px = 0.0;
            py = 1.0;
            if (it == null) return;
            double tx, ty;
            if (grp != null && grp.Count >= 2 && TrySharedTrench(grp, out tx, out ty))
            {
                WellPlanNote.Rotate90(tx, ty, out px, out py);
                return;
            }
            WellItem first = null;
            if (grp != null)
            {
                for (int i = 0; i < grp.Count; i++)
                {
                    if (grp[i] != null && grp[i].W != null) { first = grp[i]; break; }
                }
            }
            if (first == null) first = it;
            double fx, fy;
            AcrossOf(first, pit, out fx, out fy);
            bool same = it == first;
            if (!same)
            {
                double ox, oy;
                AcrossOf(it, pit, out ox, out oy);
                same = WellPlanNote.SectionParallel(fx, fy, ox, oy);
            }
            if (same)
            {
                px = fx;
                py = fy;
                return;
            }
            WellPlanNote.Rotate90(fx, fy, out px, out py);
        }

        /// <summary>
        /// Наполнение сечения — срез по линии разреза через этот колодец.
        /// Подошва и бровка — хорды своих колец, песок — хорда прямоугольника подсыпки.
        /// Размер с другой стороны котлована сюда не подставляется.
        /// </summary>
        static void ApplyCutToSections(List<WellCsDraw> cs, List<WellItem> grp, WellPitShape shape)
        {
            if (cs == null || grp == null || shape == null) return;
            var floors = PitRings(shape.Bottoms, shape.Outer);
            var berms = PitRings(shape.Berms, shape.Berm);
            for (int i = 0; i < grp.Count; i++)
            {
                var it = grp[i];
                var draw = FindCs(cs, it);
                if (draw == null || draw.Geom == null || it == null || it.W == null) continue;
                double px, py;
                if (draw.CutFromMark)
                {
                    px = draw.CutDx;
                    py = draw.CutDy;
                }
                else
                    CutDir(grp, it, shape, out px, out py);
                double floorL, floorR, bermL, bermR;
                if (!WellPlanNote.ChordThrough(it.W.X, it.W.Y, px, py, floors, out floorL, out floorR))
                {
                    floorL = double.NaN;
                    floorR = double.NaN;
                }
                if (!WellPlanNote.ChordThrough(it.W.X, it.W.Y, px, py, berms, out bermL, out bermR))
                {
                    bermL = double.NaN;
                    bermR = double.NaN;
                }
                double floorZ, topZ;
                draw.SandThick = SandLayerOf(it, draw.Geom, out floorZ, out topZ);
                draw.Geom.RememberDesign();
                TrenchGeom.SeatSand(draw.Geom.Elev, floorZ, topZ);
                double depth = 0.0;
                if (draw.Geom.Elev != null)
                    depth = draw.Geom.Elev.Surface + draw.Geom.Pavement - draw.Geom.Elev.TrenchBottom;
                double left = TrenchGeom.BottomLeft(draw.Geom);
                double right = TrenchGeom.BottomRight(draw.Geom);
                double slopeL = draw.Slope;
                double slopeR = draw.Slope;
                WellPlanNote.ApplyCut(ref left, ref right, ref slopeL, ref slopeR, depth,
                    floorL, floorR, bermL, bermR);
                draw.Geom.TrenchLeft = left;
                draw.Geom.TrenchRight = right;
                draw.Geom.TrenchW = left + right;
                draw.Geom.SlopeL = slopeL;
                draw.Geom.SlopeR = slopeR;
                draw.Slope = slopeL > slopeR ? slopeL : slopeR;
                double sandL, sandR;
                var sand = SandOf(it);
                if (WellPlanNote.Chord(it.W.X, it.W.Y, px, py, sand, out sandL, out sandR))
                    draw.SandHalf = (sandL + sandR) * 0.5;
                double reach = left > right ? left : right;
                if (!double.IsNaN(bermL) && bermL > reach) reach = bermL;
                if (!double.IsNaN(bermR) && bermR > reach) reach = bermR;
                ResampleCut(draw.Geom, it, px, py, reach + 1.0);
                double top = left + right;
                if (depth > 0.05) top += slopeL * depth + slopeR * depth;
                string how = "";
                if (draw.CutFromMark)
                {
                    double deg = Math.Atan2(py, px) * 180.0 / Math.PI;
                    if (deg < 0.0) deg += 360.0;
                    string no = string.IsNullOrEmpty(draw.CutNo) ? "?" : draw.CutNo;
                    how = "  разрез " + no + "-" + no + "  " + deg.ToString("0.0") + "°";
                }
                NvkLog.Write("[НВК] сечение " + (draw.Name ?? "?")
                    + how
                    + "  подошва " + (left + right).ToString("0.00")
                    + "  бровка " + top.ToString("0.00"));
            }
        }

        /// <summary>Каждое кольцо отдельно. Склейка в один список даёт ложное ребро между кольцами.</summary>
        static List<IList<WellPt>> PitRings(List<List<WellPt>> rings, List<WellPt> fallback)
        {
            var list = new List<IList<WellPt>>();
            if (rings != null)
            {
                for (int i = 0; i < rings.Count; i++)
                    if (rings[i] != null && rings[i].Count >= 3) list.Add(rings[i]);
            }
            if (list.Count == 0 && fallback != null && fallback.Count >= 3)
                list.Add(fallback);
            return list;
        }

        /// <summary>TIN по линии разреза. Пробы вдоль своей оси колодца на общем котловане смотрят не туда.</summary>
        static void ResampleCut(SectionGeom g, WellItem it, double dx, double dy, double reach)
        {
            if (g == null || it == null || it.W == null) return;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-9)
            {
                dx = 0.0;
                dy = 1.0;
                len = 1.0;
            }
            dx /= len;
            dy /= len;
            if (g.Hit != null)
            {
                g.Hit.Nx = dx;
                g.Hit.Ny = dy;
            }
            double hw = 3.0;
            if (g.SurfPts != null && g.SurfPts.Count > 0)
            {
                double span = Math.Abs(g.SurfPts[0].T);
                double last = Math.Abs(g.SurfPts[g.SurfPts.Count - 1].T);
                if (last > span) span = last;
                if (span > hw) hw = span;
            }
            if (reach > hw) hw = reach;
            double fallback = g.Elev != null ? g.Elev.Surface : it.ZHint;
            if (fallback < 1.0) fallback = it.W.Rim;
            var tin = it.Tin;
            var samples = new List<SurfPt>();
            for (double t = -hw; t <= hw + 1e-9; t += 0.2)
            {
                double z = tin != null ? tin(it.W.X + dx * t, it.W.Y + dy * t) : fallback;
                if (double.IsNaN(z) || z < 1.0) z = fallback;
                samples.Add(new SurfPt(t, z));
            }
            g.SurfPts = samples;
            var fill = it.FillTin;
            if (fill == null)
            {
                g.FillPts = null;
                return;
            }
            var fillPts = new List<SurfPt>();
            for (double t = -hw; t <= hw + 1e-9; t += 0.2)
            {
                double z = fill(it.W.X + dx * t, it.W.Y + dy * t);
                if (double.IsNaN(z) || z < 1.0) continue;
                fillPts.Add(new SurfPt(t, z));
            }
            g.FillPts = fillPts.Count >= 2 ? fillPts : null;
        }

        static WellCsDraw FindCs(List<WellCsDraw> cs, WellItem it)
        {
            if (cs == null || it == null) return null;
            string h = ItemHandle(it);
            if (string.IsNullOrEmpty(h)) return null;
            for (int i = 0; i < cs.Count; i++)
            {
                var d = cs[i];
                if (d != null && string.Equals(d.Handle, h, StringComparison.OrdinalIgnoreCase))
                    return d;
            }
            return null;
        }

        static void DrawPitDims(BlockTableRecord ms, Transaction tr, List<WellItem> grp, WellPitShape s)
        {
            if (s == null) return;
            List<WellPt> berm, floor;
            DimRings(s, out berm, out floor);
            double gap = Math.Max(0.4, PlanText() * 1.6);
            var dims = WellPlanNote.Sides(berm, floor, s.Ax, s.Ay, s.Px, s.Py, gap);
            for (int i = 0; i < dims.Count; i++)
                AddSideDim(ms, tr, dims[i]);
        }

        /// <summary>Те же кольца, по которым ставятся четыре размера плана.</summary>
        static void DimRings(WellPitShape s, out List<WellPt> berm, out List<WellPt> floor)
        {
            berm = new List<WellPt>();
            floor = new List<WellPt>();
            if (s == null) return;
            if (s.Berms != null && s.Berms.Count > 0)
            {
                for (int i = 0; i < s.Berms.Count; i++)
                    if (s.Berms[i] != null) berm.AddRange(s.Berms[i]);
            }
            else if (s.Berm != null)
                berm.AddRange(s.Berm);
            if (s.Bottoms != null)
            {
                for (int i = 0; i < s.Bottoms.Count; i++)
                    if (s.Bottoms[i] != null) floor.AddRange(s.Bottoms[i]);
            }
            if (floor.Count < 3 && s.Outer != null) floor.AddRange(s.Outer);
        }

        static double SizeAmp()
        {
            double amp = NvkUiState.WellDSize;
            return amp < 0.0 ? 0.0 : amp;
        }

        /// <summary>Зерно размера. Соль сессии, а после очистки альбома — сохранённая соль.</summary>
        static int PlanSeed(string handle)
        {
            int seed = WellAlbum.SeedOf(handle);
            int salt = WellAlbumSession.Salt;
            if (salt == 0) salt = NvkUiState.WellFactSalt;
            if (salt != 0) seed ^= salt;
            return seed;
        }

        static string ItemHandle(WellItem it)
        {
            if (it == null) return null;
            if (!string.IsNullOrEmpty(it.Handle)) return it.Handle;
            return it.W != null ? it.W.Handle : null;
        }

        /// <summary>
        /// Площади выноски и объёма с уже сдвинутого котлована.
        /// sandDesign — площадь сдвинутого прямоугольника песка.
        /// </summary>
        static WellSlice Measured(WellItem it, out double sandDesign)
        {
            var m = MeasureOf(it);
            double raw = 0.0;
            double k = 1.0;
            if (it != null)
            {
                k = it.KFloorA * it.KFloorC;
                if (k < 0.0) k = 0.0;
                if (it.W != null)
                    raw = WellPitGeom.PolyArea(WellPitGeom.SandRect(it.W, it.Cfg));
            }
            sandDesign = raw >= 0.05 ? raw * k : 0.0;
            return m;
        }

        /// <summary>
        /// Низ подушки на дне котлована, верх — проект плюс «Д отметки».
        /// Та же толщина, что в формуле альбома.
        /// </summary>
        static double SandLayerOf(WellItem it, SectionGeom g, out double floor, out double top)
        {
            double designBot = 0.0;
            double designTop = 0.0;
            if (g != null && g.Elev != null)
            {
                designBot = g.Elev.TrenchBottom;
                designTop = g.Elev.SandTop;
            }
            else if (it != null && it.Cfg != null && it.Cfg.Bedding > 0.0)
                designTop = it.Cfg.Bedding;
            double bed = designTop - designBot;
            if (bed < 0.0) bed = 0.0;
            int salt = WellAlbumSession.Salt;
            if (salt == 0) salt = NvkUiState.WellFactSalt;
            int seed = WellAlbum.FactSeed(ItemHandle(it), salt);
            double ampSand = NvkUiState.WellDSand;
            double ampPit = NvkUiState.WellDPit;
            double ampZ = NvkUiState.WellDZ;
            if (ampSand < 0.0) ampSand = 0.0;
            if (ampPit < 0.0) ampPit = 0.0;
            if (ampZ < 0.0) ampZ = 0.0;
            double delta = WellAlbum.Fact(0.0, ampPit, seed, 16);
            double topDelta = WellAlbum.Fact(0.0, ampZ, seed, 15);
            double thick;
            WellAlbum.SandLayer(bed, designBot, delta, topDelta, ampSand, out thick, out floor, out top);
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            var topTr = doc != null ? doc.Database.TransactionManager.TopTransaction : null;
            if (topTr != null)
            {
                NvkFactProps.ApplyPitSand(topTr, doc.Database, ItemHandle(it), WellAlbumSession.RewriteFacts,
                    ref floor, ref top);
                if (top < floor) top = floor;
                thick = top - floor;
            }
            return thick;
        }

        static double SandSide(WellItem it)
        {
            double side = 0.0;
            if (it != null && it.W != null)
                side = WellPitGeom.SandHalf(it.W, it.Cfg) * 2.0;
            double k = it != null ? it.KFloorA * it.KFloorC : 1.0;
            if (k < 0.0) k = 0.0;
            return side * Math.Sqrt(k);
        }

        /// <summary>Ширина поперёк уже сдвинутого котлована: бровка или подошва.</summary>
        static double PlanWidth(WellItem it, bool berm)
        {
            if (it == null || it.S == null) return 0.0;
            List<WellPt> ringB, ringF;
            DimRings(it.S, out ringB, out ringF);
            var f = WellPlanNote.FactsOf(ringB, ringF, it.S.Ax, it.S.Ay, it.S.Px, it.S.Py, 0.0, 0);
            double w = berm ? f.Left : f.Right;
            if (w >= 0.05) return w;
            if (berm) return it.S.BermAcross * 2.0;
            return it.S.AcrossHalf * 2.0;
        }

        /// <summary>«Д размеры» на геометрию колодца, до объединения котлована.</summary>
        static void ApplyAsBuilt(List<WellItem> grp)
        {
            if (grp == null) return;
            double amp = SizeAmp();
            for (int i = 0; i < grp.Count; i++)
            {
                var it = grp[i];
                if (it == null || it.S == null || it.W == null) continue;
                double fa, fc, ba, bc, fn, fp;
                WellPlanNote.ApplyAsBuilt(it.S, it.W.X, it.W.Y, amp, PlanSeed(ItemHandle(it)), it.Cfg,
                    out fa, out fc, out ba, out bc, out fn, out fp);
                it.KFloorA = fa;
                it.KFloorC = fc;
                it.KFloorNeg = fn;
                it.KFloorPos = fp;
                it.KBermA = ba;
                it.KBermC = bc;
                string sides = "";
                List<WellPt> ringB, ringF;
                DimRings(it.S, out ringB, out ringF);
                double left, right;
                if (WellPlanNote.Chord(it.W.X, it.W.Y, it.S.Px, it.S.Py, ringF, out left, out right))
                    sides = "  от оси " + left.ToString("0.00") + " / " + right.ToString("0.00");
                NvkLog.Write("[НВК] колодец " + (it.W.Name ?? "?")
                    + "  геометрия  подошва " + (it.S.AcrossHalf * 2.0).ToString("0.00")
                    + "  бровка " + (it.S.BermAcross * 2.0).ToString("0.00")
                    + sides);
            }
        }

        /// <summary>Прямоугольник песка, растянутый вместе с подошвой.</summary>
        static List<WellPt> SandOf(WellItem it)
        {
            if (it == null || it.W == null) return null;
            var pts = WellPitGeom.SandRect(it.W, it.Cfg);
            if (pts == null || pts.Count < 3 || it.S == null) return pts;
            WellPlanNote.Stretch(pts, it.W.X, it.W.Y, it.S.Ax, it.S.Ay, it.S.Px, it.S.Py,
                it.KFloorA, it.KFloorNeg, it.KFloorPos);
            return pts;
        }

        /// <summary>Тот же песок, обрезанный полилинией ограничения.</summary>
        static List<WellPt> SandCut(WellItem it)
        {
            var pts = SandOf(it);
            if (pts == null || pts.Count < 3) return pts;
            var cfg = it != null ? it.Cfg : null;
            var w = it != null ? it.W : null;
            if (cfg == null || w == null) return pts;
            var cut = WellPitGeom.ClipAllFences(pts, cfg, w.X, w.Y);
            if (cut == null || cut.Count < 3) return pts;
            return cut;
        }

        static void AddSideDim(BlockTableRecord ms, Transaction tr, PitSideDim d)
        {
            if (d == null || d.Length < 0.05) return;
            try
            {
                var dim = new RotatedDimension();
                dim.SetDatabaseDefaults();
                try { dim.DimensionStyle = ms.Database.Dimstyle; } catch (Exc) { }
                dim.Layer = LayerDim;
                dim.XLine1Point = new Point3d(d.X1, d.Y1, 0.0);
                dim.XLine2Point = new Point3d(d.X2, d.Y2, 0.0);
                dim.DimLinePoint = new Point3d(d.DimX, d.DimY, 0.0);
                dim.Rotation = d.Rotation;
                ms.AppendEntity(dim);
                tr.AddNewlyCreatedDBObject(dim, true);
                NvkAnno.ApplyDim(dim, tr);
                int planN = PlanView.DimAnnoN(dim.Layer, NvkUiState.VpScalePlan, NvkUiState.WellVpPlan);
                if (planN < 1) planN = 200;
                NvkAnno.KeepLeaderScale(dim, planN);
                dim.Color = Aci(7);
                try { dim.Dimclrd = Aci(7); } catch (Exc) { }
                try { dim.Dimclre = Aci(7); } catch (Exc) { }
                try { dim.Dimclrt = Aci(7); } catch (Exc) { }
                NvkTag.Stamp(tr, dim);
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] размер котлована: " + ex.Message);
            }
        }

        static void Ensure(Database db, Transaction tr, string name, short color)
        {
            Ensure(db, tr, name, color, null, false);
        }

        static void Ensure(Database db, Transaction tr, string name, short color, string desc)
        {
            Ensure(db, tr, name, color, desc, false);
        }

        static void Ensure(Database db, Transaction tr, string name, short color, string desc, bool paint)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(name))
            {
                var exist = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForRead);
                bool needDesc = !string.IsNullOrEmpty(desc) && string.IsNullOrEmpty(exist.Description);
                bool needColor = paint && (exist.Color == null || exist.Color.ColorIndex != color);
                if (!needDesc && !needColor) return;
                exist.UpgradeOpen();
                if (needColor) exist.Color = Aci(color);
                if (needDesc) exist.Description = desc;
                return;
            }
            lt.UpgradeOpen();
            var ltr = new LayerTableRecord();
            ltr.Name = name;
            ltr.Color = Aci(color);
            if (!string.IsNullOrEmpty(desc)) ltr.Description = desc;
            lt.Add(ltr);
            tr.AddNewlyCreatedDBObject(ltr, true);
        }

        static void StampMarkAngles(List<WellCsDraw> cs, List<WellPlanNote.SeenCut> marks)
        {
            if (cs == null || marks == null) return;
            int n = cs.Count;
            var xs = new double[n];
            var ys = new double[n];
            for (int i = 0; i < n; i++)
            {
                var w = cs[i] != null ? cs[i].Well : null;
                xs[i] = w != null ? w.X : 0.0;
                ys[i] = w != null ? w.Y : 0.0;
            }
            var dx = new double[n];
            var dy = new double[n];
            var num = new string[n];
            WellPlanNote.AssignCuts(xs, ys, marks, dx, dy, num);
            for (int i = 0; i < n; i++)
            {
                if (cs[i] == null || num[i] == null) continue;
                cs[i].CutFromMark = true;
                cs[i].CutDx = dx[i];
                cs[i].CutDy = dy[i];
                cs[i].CutNo = num[i];
            }
        }

        static int ErasePlan(Database db, Transaction tr)
        {
            return ErasePlan(db, tr, false);
        }

        static int ErasePlan(Database db, Transaction tr, bool keepCuts)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var erase = new List<ObjectId>();
            foreach (ObjectId id in ms)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;
                string layer = ent.Layer ?? "";
                if (keepCuts && string.Equals(layer, LayerSec, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (PlanView.IsFence(layer))
                    continue;
                if (layer.StartsWith("NVK-MH-", StringComparison.OrdinalIgnoreCase)
                    && !layer.StartsWith("NVK-MH-CS", StringComparison.OrdinalIgnoreCase))
                    erase.Add(id);
            }
            foreach (var id in erase)
                tr.GetObject(id, OpenMode.ForWrite).Erase();
            return erase.Count;
        }

        static AcadColor Aci(short i)
        {
            return AcadColor.FromColorIndex(ColorMethod.ByAci, i);
        }
    }

    /// <summary>Масштаб CENTER2: на листе штрих около 8 мм, не сетка.</summary>
    static class AxisInk
    {
        public static double Scale(Database db, Transaction tr)
        {
            double dash = 0.75;
            double lt = 1.0;
            bool paper = true;
            try
            {
                if (db != null)
                {
                    lt = db.Ltscale;
                    paper = db.Psltscale;
                    if (tr != null)
                    {
                        var table = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
                        if (table.Has("CENTER2"))
                        {
                            var rec = (LinetypeTableRecord)tr.GetObject(table["CENTER2"], OpenMode.ForRead);
                            for (int i = 0; i < rec.NumDashes; i++)
                            {
                                double d = rec.DashLengthAt(i);
                                if (d > dash) dash = d;
                            }
                        }
                    }
                }
            }
            catch (Exc) { }
            return WellPlanAxis.DashScale(dash, lt, paper);
        }
    }
}
