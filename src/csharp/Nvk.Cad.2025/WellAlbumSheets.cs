using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Nvk.Core;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcadColor = Autodesk.AutoCAD.Colors.Color;
using Exc = System.Exception;

namespace Nvk.Cad
{
    sealed class WellAlbumRow
    {
        public string Name;
        public string Handle;
        public double X, Y;
        public double Rim, BottomZ, Height, Diam, OuterR;
        public double SandW, SandArea, Thick;
        public double SBerm, SBermGross, SFloor, SFloorGross, STrenchFloor, TrenchArea, FloorW, BermW;
        public double HExc, SandTop, SandBot, HSand, BfTop, BfBot, HBf;
        public double BermL, BermR;
        public List<WellPt> Sand;
        public List<WellPt> Floor;
    }

    static class WellAlbumSession
    {
        public static string Net = "";
        public static int Salt;
        /// <summary>Следующее построение перезаписывает отметки факта в свойствах.</summary>
        public static bool RewriteFacts;
        public static readonly List<WellAlbumRow> Rows = new List<WellAlbumRow>();
        public static List<List<WellPt>> Trenches = new List<List<WellPt>>();

        public static void Clear()
        {
            Rows.Clear();
            Trenches = new List<List<WellPt>>();
            Net = "";
            Salt = 0;
        }
    }

    /// <summary>
    /// Четыре листа альбома колодцев. Имена не совпадают с вкладками труб,
    /// видовые труб не создаются и не стираются.
    /// </summary>
    static class WellAlbumSheets
    {
        const string AlbumLayer = "NVK-ALBUM";
        const string TitleLayer = "NVK-SHEET";
        const string LayerChar = "NVK-MH-ТЧК";
        const string LayerProbe = "NVK-MH-ПРОБ";
        static readonly string[] ExtentLayers =
        {
            "NVK-MH-PIT", "NVK-MH-SAND", "NVK-MH-BERM", "NVK-MH-SLOPE",
            "NVK-MH-TXT",
            WellAlbum.LayerBermBlue, WellAlbum.LayerDim, WellAlbum.LayerAxis,
            WellAlbum.LayerWellDash, WellAlbum.LayerWellSolid, WellAlbum.LayerSec,
            "NVK-MH-КОЛ-ПЕСОК", "NVK-MH-КОЛ-ЗАС", "NVK-MH-ЗАСЫПКА", "NVK-MH-КОЛ-S", "NVK-MH-КОЛ-Z",
            "NVK-MH-В-РАЗР", "NVK-MH-В-ПЕСОК", "NVK-MH-В-ЗАС",
            "NVK-MH-HATCH-WELL", "NVK-MH-HATCH-TR", "NVK-MH-HATCH-BF",
            "NVK-MH-РАЗРАБОТКА",
            WellAlbum.LayerSampSand, WellAlbum.LayerSampPit
        };

        public static string Build(Document doc)
        {
            if (doc == null) return "[НВК] альбом: нет документа";
            if (WellAlbumSession.Rows.Count == 0) return "[НВК] альбом: нет колодцев";
            EnsureFactSalt();
            var db = doc.Database;
            var lm = LayoutManager.Current;
            object[] quiet = null;
            int n = 0;
            try
            {
                quiet = NvkQuiet.Push();
                ToModel(lm);
                try { DrawModel(db); }
                catch (Exc ex) { NvkLog.Write("[НВК] альбом модель " + ex.Message); }
                for (int s = 0; s < WellAlbum.LayoutNames.Length; s++)
                {
                    try
                    {
                        if (Make(db, lm, s)) n++;
                    }
                    catch (Exc ex)
                    {
                        NvkLog.Write("[НВК] альбом " + WellAlbum.LayoutNames[s] + " " + ex.Message);
                    }
                }
            }
            finally
            {
                NvkQuiet.Pop(quiet);
                ToModel(lm);
            }
            NvkSheets.Wake(db);
            return "[НВК] альбом: листов " + n.ToString()
                + "  " + string.Join(", ", WellAlbum.LayoutNames);
        }

        public static int Delete()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return 0;
            var lm = LayoutManager.Current;
            ToModel(lm);
            int n = 0;
            for (int i = 0; i < WellAlbum.LayoutNames.Length; i++)
            {
                string name = WellAlbum.LayoutNames[i];
                try
                {
                    ObjectId id = ObjectId.Null;
                    try { id = lm.GetLayoutId(name); } catch (Exc) { }
                    if (id.IsNull) continue;
                    lm.DeleteLayout(name);
                    n++;
                }
                catch (Exc ex)
                {
                    NvkLog.Write("[НВК] альбом снять " + name + " " + ex.Message);
                }
            }
            ToModel(lm);
            return n;
        }

        static void ToModel(LayoutManager lm)
        {
            if (lm == null) return;
            try
            {
                if (!string.Equals(lm.CurrentLayout, "Model", StringComparison.OrdinalIgnoreCase))
                    lm.CurrentLayout = "Model";
            }
            catch (Exc) { }
        }

        static bool Make(Database db, LayoutManager lm, int sheet)
        {
            string name = WellAlbum.LayoutNames[sheet];
            bool created = false;
            ObjectId layoutId = ObjectId.Null;
            try { layoutId = lm.GetLayoutId(name); } catch (Exc) { }
            if (layoutId.IsNull)
            {
                layoutId = lm.CreateLayout(name);
                created = true;
                try
                {
                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        var lay = (Layout)tr.GetObject(layoutId, OpenMode.ForWrite);
                        lay.Initialize();
                        tr.Commit();
                    }
                }
                catch (Exc ex)
                {
                    NvkLog.Write("[НВК] альбом " + name + " Initialize: " + ex.Message);
                }
                ToModel(lm);
            }
            ProfileKind kind = WellAlbum.SheetKind(sheet);
            double dx, dy, fw, fh;
            var page = SheetSnapStore.PageForApply(kind, out dx, out dy, out fw, out fh);
            try
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var lay = (Layout)tr.GetObject(layoutId, OpenMode.ForWrite);
                    if (!SheetSnapStore.ApplyPage(lay, page, name) && created)
                        NvkLog.Write("[НВК] альбом " + name + " плот без снимка");
                    if (Math.Abs(dx) > 0.5 || Math.Abs(dy) > 0.5)
                        SheetSnapStore.ShiftLivePaper(tr, lay, dx, dy);
                    tr.Commit();
                }
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] альбом " + name + " плот: " + ex.Message);
            }
            if (fw < 50.0) fw = 420.0;
            if (fh < 50.0) fh = 297.0;

            int nPlan = ScaleN(NvkUiState.WellVpPlan, 200);
            int nCs = ScaleN(NvkUiState.WellVpCs, 200);
            var facts = Facts(sheet);
            var plan = PlanWin(db);
            var sit = SitAim();
            var charWin = NvkSession.WellCharWin;
            var sampWin = SampWinOf(sheet);
            double twistDeg = PlanView.WellSheetTwistDeg(
                NvkUiState.PlanRotDeg, NvkSession.WellPlanDegHas, NvkSession.WellPlanDeg);
            var csWins = CutWins(sheet);

            var planBox = WellSheetLayout.Plan(sheet, fw, fh);
            if (plan.Valid)
            {
                double planW, planH;
                PaperOf(plan, nPlan, twistDeg, out planW, out planH);
                planBox = WellSheetLayout.PlaceIn(planBox, planW, planH, fw, fh);
            }
            var sitBox = WellSheetLayout.Sit(fw, fh);
            var band = WellSheetLayout.Band(sheet, fw, fh);
            var catBox = WellSheetLayout.Catalog();
            var sampBox = WellSheetLayout.Samples();
            int nSit = sit.Valid ? PlanView.SitScale : 0;

            var keep = new Dictionary<string, ObjectId>(StringComparer.OrdinalIgnoreCase);
            var lived = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var tr = db.TransactionManager.StartTransaction())
            {
                NvkLayers.EnsureAll(db);
                NvkLayers.EnsureVpLayer(db, tr);
                NvkLayers.EnsureOne(db, tr, AlbumLayer, 7, false, false);
                NvkLayers.EnsureOne(db, tr, TitleLayer, 7, false, false);
                var layout = (Layout)tr.GetObject(layoutId, OpenMode.ForRead);
                var ps = (BlockTableRecord)tr.GetObject(layout.BlockTableRecordId, OpenMode.ForWrite);
                EraseAlbum(tr, ps);
                // Полный блок сам заменит оформление. Стирать лист заранее
                // нельзя: на нём ещё лежит целая копия, а в слое блока — обрывок.
                if (!WellSheetNotes.BlockCoversSheet(db, tr, sheet))
                    ErasePaperFrame(tr, ps);
                var have = VpKeys(tr, ps);
                var want = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                if (plan.Valid) want["WELL:PLAN"] = true;
                if (sit.Valid) want["WELL:SIT"] = true;
                if (charWin != null && charWin.Valid) want["WELL:COORD"] = true;
                if (sampWin != null && sampWin.Valid) want["WELL:SAMP"] = true;
                for (int i = 0; i < csWins.Count; i++)
                    if (csWins[i] != null && csWins[i].Valid)
                        want["WELL:CS:" + i.ToString()] = true;
                DropOther(tr, have, want);
                foreach (var kv in have) lived.Add(kv.Key);
                if (plan.Valid)
                    PutVp(tr, ps, have, lived, "WELL:PLAN", planBox.Cx, planBox.Cy, planBox.W, planBox.H);
                if (sit.Valid)
                    PutVp(tr, ps, have, lived, "WELL:SIT", sitBox.Cx, sitBox.Cy, sitBox.W, sitBox.H);
                if (charWin != null && charWin.Valid)
                    PutVp(tr, ps, have, lived, "WELL:COORD", catBox.Cx, catBox.Cy, catBox.W, catBox.H);
                if (sampWin != null && sampWin.Valid)
                    PutVp(tr, ps, have, lived, "WELL:SAMP", sampBox.Cx, sampBox.Cy, sampBox.W, sampBox.H);
                PlaceCutVps(tr, ps, have, lived, csWins, band, nCs, fw, fh);
                // Блок уже держит рамку. Снимок поверх неё даёт второе оформление.
                if (!WellSheetNotes.BlockCoversSheet(db, tr, sheet)
                    && !WellSheetNotes.HasSheetPieces(tr, ps))
                    SheetSnapStore.Spawn(db, tr, ps, kind);
                DropTemplateNote(tr, ps);
                DropSheetTitle(tr, ps);
                WriteVolume(ps, tr, VolumeText(sheet, facts));
                WellSheetNotes.PlaceMissing(db, tr, ps, sheet);
                bool stampTol, stampLeg;
                FillStamp(tr, ps, sheet, out stampTol, out stampLeg);
                if (!stampTol || !stampLeg)
                    NvkLog.Write("[НВК] альбом " + name + " штамп без допуска или легенды");
                FixPlanScale(tr, ps, nPlan);
                foreach (var kv in have) keep[kv.Key] = kv.Value;
                tr.Commit();
            }

            using (var tr = db.TransactionManager.StartTransaction())
            {
                ObjectId planId;
                if (plan.Valid && keep.TryGetValue("WELL:PLAN", out planId) && !planId.IsNull)
                {
                    var vp = tr.GetObject(planId, OpenMode.ForWrite) as Viewport;
                    if (vp != null && !vp.IsErased)
                    {
                        Aim(vp, plan, nPlan, "WELL:PLAN", twistDeg, fw, fh, !KeepPaper(lived, "WELL:PLAN"));
                        FreezePlan(tr, vp, sheet, kind);
                    }
                }
                ObjectId sitId;
                if (sit.Valid && nSit > 0 && keep.TryGetValue("WELL:SIT", out sitId) && !sitId.IsNull)
                {
                    var vp = tr.GetObject(sitId, OpenMode.ForWrite) as Viewport;
                    if (vp != null && !vp.IsErased)
                    {
                        Aim(vp, sit, nSit, "WELL:SIT", 0.0, fw, fh, !KeepPaper(lived, "WELL:SIT"));
                        FreezeSit(tr, vp);
                    }
                }
                ObjectId coordId;
                if (charWin != null && charWin.Valid && keep.TryGetValue("WELL:COORD", out coordId) && !coordId.IsNull)
                {
                    var vp = tr.GetObject(coordId, OpenMode.ForWrite) as Viewport;
                    if (vp != null && !vp.IsErased)
                    {
                        Aim(vp, charWin, WellAlbum.TableScale, "WELL:COORD", 0.0, fw, fh, !KeepPaper(lived, "WELL:COORD"));
                        FreezeOnly(tr, vp, "COORD", LayerChar);
                    }
                }
                ObjectId sampId;
                if (sampWin != null && sampWin.Valid && keep.TryGetValue("WELL:SAMP", out sampId) && !sampId.IsNull)
                {
                    var vp = tr.GetObject(sampId, OpenMode.ForWrite) as Viewport;
                    if (vp != null && !vp.IsErased)
                    {
                        Aim(vp, sampWin, WellAlbum.TableScale, "WELL:SAMP", 0.0, fw, fh, !KeepPaper(lived, "WELL:SAMP"));
                        FreezeOnly(tr, vp, "SAMP", LayerProbe);
                    }
                }
                double planTwist = 0.0;
                for (int i = 0; i < csWins.Count; i++)
                {
                    if (csWins[i] == null || !csWins[i].Valid) continue;
                    ObjectId id;
                    string key = "WELL:CS:" + i.ToString();
                    if (!keep.TryGetValue(key, out id) || id.IsNull) continue;
                    var vp = tr.GetObject(id, OpenMode.ForWrite) as Viewport;
                    if (vp == null || vp.IsErased) continue;
                    Aim(vp, csWins[i], nCs, key, 0.0, fw, fh, !KeepPaper(lived, key));
                }
                if (plan.Valid && keep.TryGetValue("WELL:PLAN", out planId) && !planId.IsNull)
                {
                    var pvp = tr.GetObject(planId, OpenMode.ForRead) as Viewport;
                    if (pvp != null && !pvp.IsErased)
                    {
                        try { planTwist = pvp.TwistAngle; } catch (Exc) { }
                    }
                }
                var layoutN = (Layout)tr.GetObject(layoutId, OpenMode.ForRead);
                var psN = (BlockTableRecord)tr.GetObject(layoutN.BlockTableRecordId, OpenMode.ForWrite);
                SheetSnapStore.PlaceNorth(db, tr, psN, kind, 0.0, planTwist);
                tr.Commit();
            }
            NvkLog.Write("[НВК] альбом " + name + (created ? " новый" : " обновлён")
                + "  план 1:" + nPlan.ToString()
                + (nSit > 0 ? "  ситуация 1:" + nSit.ToString() : "")
                + "  разрезы 1:" + nCs.ToString());
            return true;
        }

        /// <summary>Одно зерно фактических размеров на построение плана и листов.</summary>
        public static int EnsureFactSalt()
        {
            int salt = NvkUiState.WellFactSalt;
            WellAlbumSession.RewriteFacts = NvkSession.WellFactFresh;
            if (NvkSession.WellFactFresh)
            {
                salt = Environment.TickCount;
                if (salt == 0) salt = 1;
                NvkSession.WellFactFresh = false;
                NvkUiState.WellFactSalt = salt;
                NvkProfile.Save();
                NvkLog.Write("[НВК] Д размеры новый набор, соль " + salt.ToString());
            }
            if (salt == 0) salt = 1;
            WellAlbumSession.Salt = salt;
            return salt;
        }

        static void ApplyFact(string handle, ref double bermL, ref double bermR,
            ref double pit, ref double sand, ref double rim, ref double bot)
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var db = doc.Database;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                NvkFactProps.ApplyWell(tr, db, handle, WellAlbumSession.RewriteFacts,
                    ref bermL, ref bermR, ref pit, ref sand, ref rim, ref bot);
                tr.Commit();
            }
        }

        static int ScaleN(double v, int fallback)
        {
            int n = (int)Math.Round(v);
            if (n < 1) n = fallback;
            return n;
        }

        static List<FactWell> Facts(int sheet)
        {
            double ampS = NvkUiState.WellDSize;
            double ampZ = NvkUiState.WellDZ;
            double ampSand = NvkUiState.WellDSand;
            double ampPit = NvkUiState.WellDPit;
            if (ampS < 0.0) ampS = 0.0;
            if (ampZ < 0.0) ampZ = 0.0;
            if (ampSand < 0.0) ampSand = 0.0;
            if (ampPit < 0.0) ampPit = 0.0;
            int salt = WellAlbumSession.Salt;
            var list = new List<FactWell>();
            var rows = WellAlbumSession.Rows;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r == null) continue;
                int seed = WellAlbum.FactSeed(r.Handle, salt);
                var f = new FactWell();
                f.Name = string.IsNullOrWhiteSpace(r.Name) ? (i + 1).ToString() : r.Name.Trim();
                f.X = r.X;
                f.Y = r.Y;
                f.Diam = r.Diam;
                f.Thick = r.Thick;
                double delta = WellAlbum.Fact(0.0, ampPit, seed, 16);
                double topDelta = WellAlbum.Fact(0.0, ampZ, seed, 15);
                double thick, botZ, topZ;
                WellAlbum.SandLayer(r.Thick, r.BottomZ, delta, topDelta, ampSand, out thick, out botZ, out topZ);
                double bermL = WellAlbum.Fact(r.BermL, ampZ, seed, 10);
                double bermR = WellAlbum.Fact(r.BermR, ampZ, seed, 11);
                double rim = WellAlbum.Fact(r.Rim, ampZ, seed, 13);
                double wellBot = WellAlbum.Fact(r.Rim - r.Height, ampZ, seed, 14);
                ApplyFact(r.Handle, ref bermL, ref bermR, ref botZ, ref topZ, ref rim, ref wellBot);
                thick = topZ - botZ;
                if (thick < 0.0) thick = 0.0;
                f.ThickFact = thick;
                f.SandW0 = r.SandW;
                f.SandW = r.SandW;
                double sa, sb;
                if (!WellAlbum.RectSides(r.Sand, out sa, out sb))
                {
                    sa = r.SandW > 0.0 ? r.SandW : 0.0;
                    sb = sa;
                }
                f.SandA = sa;
                f.SandB = sb;
                var sandBox = WellAlbum.SandBox(sa > 0.01 ? sa : f.SandW, f.ThickFact);
                f.SideL = sandBox.Left;
                f.SideR = sandBox.Right;
                f.SandArea = r.SandArea;
                f.SandBot = botZ;
                f.SBerm = r.SBerm;
                f.SBermGross = r.SBermGross;
                f.SFloor = r.SFloor;
                f.SFloorGross = r.SFloorGross;
                f.STrenchFloor = r.STrenchFloor;
                f.HExc = r.HExc;
                f.SandTopA = r.SandTop;
                f.SandBotA = r.SandBot;
                f.HSand = r.HSand;
                f.BfTop = r.BfTop;
                f.BfBot = r.BfBot;
                f.HBf = r.HBf;
                f.FloorW0 = r.FloorW;
                f.FloorW = r.FloorW;
                f.BermW0 = r.BermW;
                f.BermL = bermL;
                f.BermR = bermR;
                f.PitBot = botZ;
                f.DepthL = f.BermL - f.PitBot;
                f.DepthR = f.BermR - f.PitBot;
                if (f.DepthL < 0.0) f.DepthL = 0.0;
                if (f.DepthR < 0.0) f.DepthR = 0.0;
                f.Trench = r.TrenchArea;
                f.Rim = rim;
                f.WellBot = wellBot;
                f.Height = f.Rim - f.WellBot;
                if (f.Height < 0.0) f.Height = 0.0;
                f.HalfL = WellAlbum.Fact(r.OuterR, ampS, seed, 4);
                f.HalfR = WellAlbum.Fact(r.OuterR, ampS, seed, 5);
                f.Ex = WellAlbum.RoundedBermMinusTrench(r.SBermGross, r.TrenchArea, r.SFloor, r.HExc);
                f.SandV = WellAlbum.BoxVolume(f.SandA, f.SandB, f.ThickFact);
                f.BfV = WellAlbum.RoundedPrism(r.BfTop, r.BfBot, r.HBf);
                int sampleSeed = WellAlbum.SampleSeed(r.Handle, salt, sheet);
                double sx, sy;
                bool ok = false;
                if (sheet == 0)
                    ok = WellAlbum.SamplePoint(r.Sand, null, sampleSeed, out sx, out sy);
                else if (sheet == 1)
                    ok = WellAlbum.SamplePoint(r.Floor, WellAlbumSession.Trenches, sampleSeed, out sx, out sy);
                else
                {
                    sx = 0.0;
                    sy = 0.0;
                }
                f.HasSample = ok;
                f.Sx = sx;
                f.Sy = sy;
                list.Add(f);
            }
            return list;
        }

        static SheetWin PlanWin(Database db)
        {
            var win = new SheetWin();
            if (db == null) return win;
            double[] xs, ys;
            WellCenters(out xs, out ys);
            int skipped = 0;
            try
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId id in ms)
                    {
                        var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null || ent.IsErased) continue;
                        if (!Listed(ent.Layer)) continue;
                        // Размер сечения лежит на NVK-MH-РАЗМ рядом со вставкой разреза.
                        if (string.Equals(NvkTag.Get1000(ent, "MHCS="), "1", StringComparison.Ordinal))
                        {
                            skipped++;
                            continue;
                        }
                        Extents3d ext;
                        try { ext = ent.GeometricExtents; }
                        catch (Exc) { continue; }
                        var kind = WellAlbum.PlanExtentKindOf(ent.Layer);
                        if (!WellAlbum.PlanExtentTakes(
                            ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y,
                            kind, xs, ys))
                        {
                            skipped++;
                            continue;
                        }
                        win.Union(ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y);
                    }
                    tr.Commit();
                }
            }
            catch (Exc) { }
            if (!win.Valid)
            {
                var rows = WellAlbumSession.Rows;
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    if (r == null) continue;
                    win.Union(r.X - 8.0, r.Y - 8.0, r.X + 8.0, r.Y + 8.0);
                }
            }
            if (win.Valid)
                NvkLog.Write("[НВК] альбом PLAN окно L=" + win.MinX.ToString("0.0")
                    + " R=" + win.MaxX.ToString("0.0")
                    + " B=" + win.MinY.ToString("0.0")
                    + " T=" + win.MaxY.ToString("0.0")
                    + (skipped > 0 ? "  мимо " + skipped.ToString() : ""));
            return win;
        }

        static void WellCenters(out double[] xs, out double[] ys)
        {
            var rows = WellAlbumSession.Rows;
            var x = new List<double>();
            var y = new List<double>();
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i];
                    if (r == null) continue;
                    x.Add(r.X);
                    y.Add(r.Y);
                }
            }
            xs = x.ToArray();
            ys = y.ToArray();
        }

        static bool Listed(string layer)
        {
            if (string.IsNullOrEmpty(layer)) return false;
            for (int i = 0; i < ExtentLayers.Length; i++)
            {
                if (string.Equals(layer, ExtentLayers[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static List<SheetWin> CutWins(int sheet)
        {
            var list = new List<SheetWin>();
            if (NvkSession.CsCells == null) return list;
            ProfileKind kind = WellAlbum.SheetKind(sheet);
            List<CsCell> cells;
            if (!NvkSession.CsCells.TryGetValue(kind, out cells) || cells == null) return list;
            cells.Sort(delegate (CsCell a, CsCell b)
            {
                int ia = a == null ? 0 : a.Index;
                int ib = b == null ? 0 : b.Index;
                return ia.CompareTo(ib);
            });
            for (int i = 0; i < cells.Count; i++)
            {
                if (cells[i] == null || cells[i].Win == null || !cells[i].Win.Valid) continue;
                list.Add(cells[i].Win);
            }
            return list;
        }

        static bool KeepPaper(HashSet<string> lived, string key)
        {
            return NvkUiState.WellKeepVp && lived != null && !string.IsNullOrEmpty(key) && lived.Contains(key);
        }

        static void PutVp(Transaction tr, BlockTableRecord ps, Dictionary<string, ObjectId> have,
            HashSet<string> lived, string key, double cx, double cy, double w, double h)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (!have.ContainsKey(key))
            {
                var vp = NewVp(tr, ps, cx, cy, w, h);
                Style(vp);
                NvkTag.StampVp(tr, vp, key);
                have[key] = vp.ObjectId;
                return;
            }
            var old = tr.GetObject(have[key], OpenMode.ForWrite) as Viewport;
            if (old == null) return;
            if (KeepPaper(lived, key))
                NvkLog.Write("[НВК] альбом VP бумага как стоит " + key);
            else
            {
                try { old.CenterPoint = new Point3d(cx, cy, 0.0); } catch (Exc) { }
                try { old.Width = w; } catch (Exc) { }
                try { old.Height = h; } catch (Exc) { }
            }
            Style(old);
        }

        static void PlaceCutVps(Transaction tr, BlockTableRecord ps,
            Dictionary<string, ObjectId> have, HashSet<string> lived, List<SheetWin> wins, WellPaper band,
            int scaleN, double fw, double fh)
        {
            int total = wins == null ? 0 : wins.Count;
            var ws = new List<double>();
            var hs = new List<double>();
            var idx = new List<int>();
            for (int i = 0; i < total; i++)
            {
                if (wins[i] == null || !wins[i].Valid) continue;
                double w, h;
                PaperOf(wins[i], scaleN, 0.0, out w, out h);
                ws.Add(w);
                hs.Add(h);
                idx.Add(i);
            }
            if (idx.Count < 1 || band.W < 12.0) return;
            var boxes = WellSheetLayout.Row(band, ws.ToArray(), hs.ToArray(), 4.0, fw, fh);
            for (int k = 0; k < idx.Count; k++)
            {
                var box = boxes[k];
                PutVp(tr, ps, have, lived, "WELL:CS:" + idx[k].ToString(), box.Cx, box.Cy, box.W, box.H);
            }
        }

        static void PaperOf(SheetWin win, int scaleN, double twistDeg, out double w, out double h)
        {
            double modelW = 1.0, modelH = 1.0;
            if (win != null && win.Valid)
            {
                if (Math.Abs(twistDeg) > 1e-9)
                    PlanView.RotatedSize(win.MinX, win.MinY, win.MaxX, win.MaxY, twistDeg, out modelW, out modelH);
                else
                {
                    modelW = win.Width;
                    modelH = win.Height;
                }
            }
            SheetSnap.PaperAtScale(modelW, modelH, scaleN, out w, out h);
        }

        static Viewport NewVp(Transaction tr, BlockTableRecord ps, double cx, double cy, double w, double h)
        {
            var vp = new Viewport();
            vp.SetDatabaseDefaults();
            ps.AppendEntity(vp);
            tr.AddNewlyCreatedDBObject(vp, true);
            try { vp.CenterPoint = new Point3d(cx, cy, 0.0); } catch (Exc) { }
            try { vp.Width = w; } catch (Exc) { }
            try { vp.Height = h; } catch (Exc) { }
            return vp;
        }

        static void Style(Viewport vp)
        {
            if (vp == null || vp.IsErased) return;
            try { vp.Layer = NvkLayers.VpLayer; } catch (Exc) { }
            try { vp.Transparency = NvkLayers.Alpha(NvkLayers.VpTransPct); } catch (Exc) { }
            try { vp.On = true; } catch (Exc) { }
        }

        static void Aim(Viewport vp, SheetWin win, int scaleN, string key, double twistDeg)
        {
            Aim(vp, win, scaleN, key, twistDeg, 0.0, 0.0, true);
        }

        static void Aim(Viewport vp, SheetWin win, int scaleN, string key, double twistDeg,
            double sheetW, double sheetH, bool growFrame)
        {
            if (vp == null || win == null || !win.Valid) return;
            double cx = (win.MinX + win.MaxX) * 0.5;
            double cy = (win.MinY + win.MaxY) * 0.5;
            double twist = PlanView.TwistRad(twistDeg);
            var target = new Point3d(cx, cy, 0.0);
            try { vp.Locked = false; } catch (Exc) { }
            if (growFrame)
                NvkSheets.GrowContentFrame(vp, key, win.Width, win.Height, scaleN, 0.0, 0.0, sheetW, sheetH);
            double viewH = SheetSnap.ViewHeightAtScale(vp.Height, scaleN);
            try { vp.On = true; } catch (Exc) { }
            try { vp.PerspectiveOn = false; } catch (Exc) { }
            try { vp.ViewDirection = new Vector3d(0.0, 0.0, 1.0); } catch (Exc) { }
            ApplyScale(vp, scaleN, viewH, target, twist);
            NvkAnno.ApplyToViewport(vp, scaleN);
            ApplyScale(vp, scaleN, viewH, target, twist);
            double got = 0.0;
            try { got = vp.CustomScale; } catch (Exc) { }
            NvkLog.Write("[НВК] альбом VP " + key
                + " 1:" + scaleN.ToString()
                + "  cs=" + got.ToString("0.###")
                + "  H=" + viewH.ToString("0.00")
                + "  бумага " + vp.Width.ToString("0.0") + "x" + vp.Height.ToString("0.0"));
        }

        static void ApplyScale(Viewport vp, int scaleN, double viewH, Point3d target, double twist)
        {
            double custom = SheetSnap.CustomScaleOf(scaleN);
            try { vp.StandardScale = StandardScaleType.CustomScale; } catch (Exc) { }
            try { vp.CustomScale = custom; } catch (Exc) { }
            try { vp.ViewHeight = viewH; } catch (Exc) { }
            try { vp.ViewTarget = target; } catch (Exc) { }
            try { vp.ViewCenter = new Point2d(0.0, 0.0); } catch (Exc) { }
            try { vp.TwistAngle = twist; } catch (Exc) { }
            try { vp.On = true; } catch (Exc) { }
        }

        static void FreezePlan(Transaction tr, Viewport vp, int sheet, ProfileKind kind)
        {
            var on = PlanView.SplitLayers(NvkUiState.PlanVpOnFor(kind));
            bool custom = on != null && on.Count > 0;
            bool freezeSamp = kind == ProfileKind.Truba;
            FreezeVp(tr, vp, "PLAN", delegate (string nm)
            {
                bool? mh = null;
                if (!custom && nm.StartsWith("NVK-MH-", StringComparison.OrdinalIgnoreCase))
                    mh = WellAlbum.PlanLayerOn(sheet, nm);
                return PlanView.ThawOnWellPlan(nm, on, freezeSamp, mh);
            });
        }

        static void FreezeSit(Transaction tr, Viewport vp)
        {
            var on = new List<string> { PlanView.LayerSit, "NVK-PLAN" };
            FreezeVp(tr, vp, "SIT", delegate (string nm)
            {
                return PlanView.ThawOnPlan(nm, on, true, null);
            });
        }

        static void FreezeVp(Transaction tr, Viewport vp, string tag, System.Func<string, bool> show)
        {
            if (vp == null || tr == null || show == null) return;
            try
            {
                var db = vp.Database;
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                var freeze = new ObjectIdCollection();
                var thaw = new ObjectIdCollection();
                foreach (ObjectId id in lt)
                {
                    var rec = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (rec.IsDependent) continue;
                    string nm = rec.Name ?? "";
                    if (string.Equals(nm, NvkLayers.VpLayer, StringComparison.OrdinalIgnoreCase))
                    {
                        thaw.Add(id);
                        continue;
                    }
                    if (show(nm)) thaw.Add(id);
                    else if (!rec.IsOff && !rec.IsFrozen) freeze.Add(id);
                }
                if (thaw.Count > 0)
                {
                    try { vp.ThawLayersInViewport(thaw.GetEnumerator()); } catch (Exc) { }
                }
                if (freeze.Count > 0)
                {
                    try { vp.FreezeLayersInViewport(freeze.GetEnumerator()); } catch (Exc) { }
                }
                NvkLog.Write("[НВК] альбом " + tag + " заморозка VP " + freeze.Count.ToString());
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] альбом слои: " + ex.Message);
            }
        }

        static Dictionary<string, ObjectId> VpKeys(Transaction tr, BlockTableRecord ps)
        {
            var have = new Dictionary<string, ObjectId>(StringComparer.OrdinalIgnoreCase);
            foreach (ObjectId id in ps)
            {
                var vp = tr.GetObject(id, OpenMode.ForRead) as Viewport;
                if (vp == null || vp.IsErased) continue;
                string k = NvkTag.VpKey(vp);
                if (!string.IsNullOrEmpty(k) && k.StartsWith("WELL:", StringComparison.Ordinal))
                    have[k] = id;
            }
            return have;
        }

        static void DropOther(Transaction tr, Dictionary<string, ObjectId> have, Dictionary<string, bool> want)
        {
            var kill = new List<string>();
            foreach (var kv in have)
            {
                if (want != null && want.ContainsKey(kv.Key)) continue;
                kill.Add(kv.Key);
            }
            for (int i = 0; i < kill.Count; i++)
            {
                var vp = tr.GetObject(have[kill[i]], OpenMode.ForWrite) as Viewport;
                if (vp != null && !vp.IsErased)
                {
                    try { vp.Erase(); } catch (Exc) { }
                }
                have.Remove(kill[i]);
            }
        }

        static void EraseAlbum(Transaction tr, BlockTableRecord ps)
        {
            var kill = new List<ObjectId>();
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (string.Equals(ent.Layer, AlbumLayer, StringComparison.OrdinalIgnoreCase))
                    kill.Add(id);
            }
            EraseIds(tr, kill);
        }

        /// <summary>
        /// Снимает чужой штамп траншеи перед копией рамки этого листа.
        /// Видовые и подписи альбома не трогает.
        /// </summary>
        static void ErasePaperFrame(Transaction tr, BlockTableRecord ps)
        {
            var kill = new List<ObjectId>();
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (ent is Viewport) continue;
                string layer = ent.Layer ?? "";
                if (string.Equals(layer, AlbumLayer, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(layer, TitleLayer, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(layer, WellSheetBlock.Layer, StringComparison.OrdinalIgnoreCase)) continue;
                kill.Add(id);
            }
            EraseIds(tr, kill);
        }

        static void EraseIds(Transaction tr, List<ObjectId> kill)
        {
            if (kill == null) return;
            var relock = new List<LayerTableRecord>();
            for (int i = 0; i < kill.Count; i++)
            {
                var ent = tr.GetObject(kill[i], OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                Unlock(tr, ent, relock);
                try
                {
                    if (!ent.IsWriteEnabled) ent.UpgradeOpen();
                    ent.Erase();
                }
                catch (Exc) { }
            }
            Relock(relock);
        }

        static void Unlock(Transaction tr, Entity ent, List<LayerTableRecord> relock)
        {
            if (ent == null || tr == null) return;
            try
            {
                var db = ent.Database;
                if (db == null) return;
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                string name = ent.Layer ?? "";
                if (!lt.Has(name)) return;
                var lr = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForRead);
                if (!lr.IsLocked) return;
                if (!lr.IsWriteEnabled) lr.UpgradeOpen();
                lr.IsLocked = false;
                if (relock != null) relock.Add(lr);
            }
            catch (Exc) { }
        }

        static void Relock(List<LayerTableRecord> relock)
        {
            if (relock == null) return;
            for (int i = 0; i < relock.Count; i++)
            {
                try { relock[i].IsLocked = true; }
                catch (Exc) { }
            }
        }

        /// <summary>Чужое примечание снимка труб. Разобранный блок листа не трогает.</summary>
        static void DropTemplateNote(Transaction tr, BlockTableRecord ps)
        {
            var kill = new List<ObjectId>();
            foreach (ObjectId id in ps)
            {
                var mt = tr.GetObject(id, OpenMode.ForRead) as MText;
                if (mt == null || mt.IsErased) continue;
                if (string.Equals(mt.Layer, AlbumLayer, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(mt.Layer, TitleLayer, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(mt.Layer, WellSheetBlock.Layer, StringComparison.OrdinalIgnoreCase)) continue;
                string body = mt.Contents ?? "";
                if (body.IndexOf("Примечание", StringComparison.OrdinalIgnoreCase) < 0) continue;
                kill.Add(id);
            }
            EraseIds(tr, kill);
        }

        static void DropSheetTitle(Transaction tr, BlockTableRecord ps)
        {
            var kill = new List<ObjectId>();
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (string.Equals(ent.Layer, TitleLayer, StringComparison.OrdinalIgnoreCase))
                    kill.Add(id);
            }
            EraseIds(tr, kill);
        }

        static string WellNames()
        {
            var names = new List<string>();
            var rows = WellAlbumSession.Rows;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null) names.Add(rows[i].Name);
            }
            return WellAlbum.JoinNames(names);
        }

        static int WellCount()
        {
            int n = 0;
            var rows = WellAlbumSession.Rows;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null && !string.IsNullOrWhiteSpace(rows[i].Name)) n++;
            }
            return n;
        }

        static void FixPlanScale(Transaction tr, BlockTableRecord ps, int nPlan)
        {
            foreach (ObjectId id in ps)
            {
                var mt = tr.GetObject(id, OpenMode.ForRead) as MText;
                if (mt != null && !mt.IsErased)
                {
                    string old = mt.Contents ?? "";
                    if (ScaleText.IsPlanScaleLabel(old))
                    {
                        string neu = ScaleText.SubstPlan(old, nPlan);
                        if (!string.Equals(old, neu, StringComparison.Ordinal))
                        {
                            if (!mt.IsWriteEnabled) mt.UpgradeOpen();
                            mt.Contents = neu;
                        }
                    }
                }
                var tx = tr.GetObject(id, OpenMode.ForRead) as DBText;
                if (tx != null && !tx.IsErased)
                {
                    string old = tx.TextString ?? "";
                    if (!ScaleText.IsPlanScaleLabel(old)) continue;
                    string neu = ScaleText.SubstPlan(old, nPlan);
                    if (string.Equals(old, neu, StringComparison.Ordinal)) continue;
                    if (!tx.IsWriteEnabled) tx.UpgradeOpen();
                    tx.TextString = neu;
                }
            }
        }

        static string VolumeText(int sheet, List<FactWell> facts)
        {
            if (sheet == 2)
            {
                int n = facts == null ? 0 : facts.Count;
                double diam = n > 0 ? facts[0].Diam : 1.0;
                if (NvkUiState.WellBodyPlastic)
                {
                    string line = WellAlbum.PlasticLine(n, diam);
                    if (!string.IsNullOrEmpty(line)) return line;
                }
                return "Колодцев " + n.ToString() + " шт.";
            }
            return Volume(sheet, facts);
        }

        /// <summary>
        /// Формула объёма над штампом, низ-право, высота 2.5.
        /// Точка снята с листа разработки: 2 мм левее правого края штампа и 2.6 мм выше него.
        /// </summary>
        static void WriteVolume(BlockTableRecord ps, Transaction tr, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            double left, right, top;
            if (!TryStamp(ps, tr, out left, out right, out top))
            {
                left = 230.0;
                right = 415.0;
                top = 60.0;
                NvkLog.Write("[НВК] альбом объём: штамп 185x55 не найден");
            }
            double x, y, w, h;
            WellSheetLayout.VolumeOnStamp(left, right, top, out x, out y, out w, out h);
            Paper(ps, tr, x, y, text, h, w, AttachmentPoint.BottomRight);
        }

        /// <summary>Внешний контур основного штампа: 185×55 мм.</summary>
        static bool TryStamp(BlockTableRecord ps, Transaction tr,
            out double left, out double right, out double top)
        {
            left = 0.0;
            right = 0.0;
            top = 0.0;
            bool found = false;
            foreach (ObjectId id in ps)
            {
                var pl = tr.GetObject(id, OpenMode.ForRead) as Polyline;
                if (pl == null || pl.IsErased || pl.NumberOfVertices < 4) continue;
                double minX = double.MaxValue;
                double minY = double.MaxValue;
                double maxX = double.MinValue;
                double maxY = double.MinValue;
                int n = pl.NumberOfVertices;
                for (int i = 0; i < n; i++)
                {
                    var p = pl.GetPoint2dAt(i);
                    if (p.X < minX) minX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y > maxY) maxY = p.Y;
                }
                double w = maxX - minX;
                double h = maxY - minY;
                if (Math.Abs(w - 185.0) > 2.0 || Math.Abs(h - 55.0) > 2.0) continue;
                left = minX;
                right = maxX;
                top = maxY;
                found = true;
            }
            return found;
        }

        public static void TouchStamp(Transaction tr, BlockTableRecord ps, int sheet)
        {
            bool tol, leg;
            FillStamp(tr, ps, sheet, out tol, out leg);
        }

        static void FillStamp(Transaction tr, BlockTableRecord ps, int sheet,
            out bool tolSet, out bool legSet)
        {
            tolSet = false;
            legSet = false;
            string line = WellAlbum.StampLine(sheet, WellNames(), WellAlbumSession.Net);
            string net = WellAlbumSession.Net ?? "";
            string type = SheetCodes.TypeName(net);
            string wells = WellNames();
            int wellCount = WellCount();
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                var mt = ent as MText;
                var tx = ent as DBText;
                if (mt == null && tx == null) continue;
                if (string.Equals(ent.Layer, AlbumLayer, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(ent.Layer, TitleLayer, StringComparison.OrdinalIgnoreCase)) continue;
                bool onBlock = string.Equals(ent.Layer, WellSheetBlock.Layer, StringComparison.OrdinalIgnoreCase);
                string body = mt != null ? (mt.Contents ?? "") : (tx.TextString ?? "");
                string tpl = "";
                try { tpl = NvkTag.Get1000(ent, NvkTag.TplKey) ?? ""; }
                catch (Exc) { }
                string probe = tpl.Length > 0 ? tpl : body;
                bool title = IsStampTitle(probe) || IsStampTitle(body);
                bool netLine = probe.IndexOf("%%NET%%", StringComparison.Ordinal) >= 0
                    || body.IndexOf("%%NET%%", StringComparison.Ordinal) >= 0
                    || probe.IndexOf("Наружные сети", StringComparison.OrdinalIgnoreCase) >= 0
                    || body.IndexOf("Наружные сети", StringComparison.OrdinalIgnoreCase) >= 0;
                string markSrc = null;
                if (WellAlbum.HasWellMark(tpl)) markSrc = tpl;
                else if (WellAlbum.HasWellMark(body)) markSrc = body;
                string neu = null;
                if (markSrc != null)
                    neu = WellAlbum.ApplyWellMarks(markSrc, net, wells, wellCount);
                else if (onBlock)
                    neu = null;
                else if (title)
                {
                    bool known = !string.IsNullOrWhiteSpace(net)
                        || SheetCodes.HasCode(probe) || SheetCodes.HasCode(body);
                    if (!onBlock || known)
                        neu = mt != null ? Gost(line) : line;
                }
                else if (netLine)
                {
                    string src = tpl.Length > 0 ? tpl : body;
                    bool known = !string.IsNullOrWhiteSpace(net) || SheetCodes.HasCode(src);
                    if (!onBlock || known)
                        neu = SheetCodes.PutNet(src, net, type);
                }
                else if (probe.IndexOf("Допустимые отклонения", StringComparison.OrdinalIgnoreCase) >= 0
                    || body.IndexOf("Допустимые отклонения", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    tolSet = true;
                }
                else if (!onBlock && mt != null && (probe.IndexOf("Условные обозначения", StringComparison.OrdinalIgnoreCase) >= 0
                    || body.IndexOf("Условные обозначения", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    neu = Gost(WellAlbum.SignLegend(sheet));
                    legSet = true;
                }
                if (neu == null || string.Equals(neu, body, StringComparison.Ordinal))
                {
                    if (markSrc != null && tpl.Length == 0)
                    {
                        try { NvkTag.Put1000(tr, ent, NvkTag.TplKey, markSrc); }
                        catch (Exc) { }
                    }
                    continue;
                }
                try
                {
                    if (!ent.IsWriteEnabled) ent.UpgradeOpen();
                    if (mt != null) mt.Contents = neu;
                    else tx.TextString = neu;
                    NvkTag.Put1000(tr, ent, NvkTag.TplKey, markSrc != null ? markSrc : neu);
                }
                catch (Exc) { }
            }
        }

        static bool IsStampTitle(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            if (s.IndexOf("Примечание", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (s.IndexOf("Исполнительный чертеж", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (s.IndexOf("Исполнительная схема", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static string Gost(string body)
        {
            return "{\\fGOST Common|b0|i0|c204|p34;\\C256;" + (body ?? "") + "}";
        }

        static string Volume(int sheet, List<FactWell> facts)
        {
            if (sheet == 2) return "";
            var a = new List<double>();
            var b = new List<double>();
            var c = new List<double>();
            var h = new List<double>();
            for (int i = 0; i < facts.Count; i++)
            {
                var f = facts[i];
                if (sheet == 0)
                {
                    a.Add(f.SandA);
                    b.Add(f.SandB);
                    h.Add(f.ThickFact > 0.0 ? f.ThickFact : f.Thick);
                }
                else if (sheet == 1)
                {
                    a.Add(f.SBermGross);
                    b.Add(f.Trench);
                    c.Add(f.SFloor);
                    h.Add(f.HExc);
                }
                else
                {
                    a.Add(f.BfTop);
                    b.Add(f.BfBot);
                    h.Add(f.HBf);
                }
            }
            if (sheet == 0) return WellAlbum.SandFormula(a, b, h);
            if (sheet == 1) return WellAlbum.ExcavationFormula(a, b, c, h);
            return WellAlbum.BackfillFormula(a, b, h);
        }

        static string Catalog(List<FactWell> facts, CultureInfo ru)
        {
            var sb = new StringBuilder();
            sb.Append("Характерные точки\\P");
            sb.Append("N    X    Y\\P");
            for (int i = 0; i < facts.Count; i++)
            {
                var f = facts[i];
                sb.Append(f.Name).Append("  ")
                    .Append(f.Y.ToString("0.000", ru)).Append("  ")
                    .Append(f.X.ToString("0.000", ru)).Append("\\P");
            }
            return sb.ToString();
        }

        static string Samples(List<FactWell> facts, CultureInfo ru)
        {
            var sb = new StringBuilder();
            sb.Append("Отбор проб\\P");
            sb.Append("N    X    Y\\P");
            int n = 0;
            for (int i = 0; i < facts.Count; i++)
            {
                var f = facts[i];
                if (!f.HasSample) continue;
                n++;
                sb.Append(WellAlbum.SampleLabel(n)).Append("  ")
                    .Append(f.Sy.ToString("0.000", ru)).Append("  ")
                    .Append(f.Sx.ToString("0.000", ru)).Append("\\P");
            }
            if (n == 0) sb.Append("точек вне траншеи нет\\P");
            return sb.ToString();
        }

        static void DrawSchemes(BlockTableRecord ps, Transaction tr, int sheet,
            List<FactWell> facts, double x0, double y0, double bandW, double bandH)
        {
            int n = facts.Count;
            if (n < 1) return;
            double gap = 3.0;
            double w = (bandW - gap * (n - 1)) / n;
            if (w < 28.0) w = 28.0;
            for (int i = 0; i < n; i++)
            {
                double x = x0 + i * (w + gap);
                string title = (i + 1).ToString() + "-" + (i + 1).ToString();
                Paper(ps, tr, x + w * 0.5, y0 + bandH - 1.2, title + "  " + facts[i].Name,
                    2.2, w - 2.0, AttachmentPoint.TopCenter);
                if (sheet == 0) SchemeSand(ps, tr, facts[i], x, y0, w, bandH);
                else if (sheet == 1) SchemePit(ps, tr, facts[i], x, y0, w, bandH, false);
                else if (sheet == 2) SchemeWell(ps, tr, facts[i], x, y0, w, bandH);
                else SchemePit(ps, tr, facts[i], x, y0, w, bandH, true);
            }
        }

        static void SchemeSand(BlockTableRecord ps, Transaction tr, FactWell f,
            double x, double y, double w, double h)
        {
            double factW = f.SandA > 0.01 ? f.SandA : (f.SandW > 0.01 ? f.SandW : f.SandW0);
            double factH = f.ThickFact > 0.005 ? f.ThickFact : f.Thick;
            var box = WellAlbum.SandBox(factW, factH);
            double ox, oy, sc;
            PlaceScale(box.Width, box.Height, x, y, w, h, out ox, out oy, out sc);
            double x0 = ox;
            double x1 = ox + box.Width * sc;
            double y0 = oy;
            double y1 = oy + box.Height * sc;
            double mid = ox + box.Left * sc;
            var ring = new Point2d[]
            {
                new Point2d(x0, y0), new Point2d(x1, y0),
                new Point2d(x1, y1), new Point2d(x0, y1)
            };
            PaperPoly(ps, tr, ring, true, 2);
            PaperHatch(ps, tr, ring, "AR-SAND", 8.0, 2);
            Paper(ps, tr, (x0 + x1) * 0.5, y1 + 0.4, "Д" + WellAlbum.Num(box.Width),
                1.8, w - 4.0, AttachmentPoint.BottomCenter);
            Paper(ps, tr, x1 + 0.4, (y0 + y1) * 0.5, "Д" + WellAlbum.Num(box.Height),
                1.6, 16.0, AttachmentPoint.MiddleLeft);
            Paper(ps, tr, (x0 + mid) * 0.5, y0 - 0.4, "Д" + WellAlbum.Num(box.Left),
                1.5, Math.Max(8.0, (mid - x0) + 4.0), AttachmentPoint.TopCenter);
            Paper(ps, tr, (mid + x1) * 0.5, y0 - 0.4, "Д" + WellAlbum.Num(box.Right),
                1.5, Math.Max(8.0, (x1 - mid) + 4.0), AttachmentPoint.TopCenter);
        }

        static void SchemePit(BlockTableRecord ps, Transaction tr, FactWell f,
            double x, double y, double w, double h, bool fill)
        {
            var pit = WellAlbum.PitBoxOf(f.FloorW, f.FloorW0, f.BermW0, f.DepthL, f.DepthR);
            double modelH = pit.HeightL > pit.HeightR ? pit.HeightL : pit.HeightR;
            double modelW = pit.Top > pit.Bot ? pit.Top : pit.Bot;
            double ox, oy, sc;
            PlaceScale(modelW, modelH, x, y, w, h, out ox, out oy, out sc);
            double mid = ox + modelW * sc * 0.5;
            double bot0 = mid - pit.Bot * sc * 0.5;
            double bot1 = mid + pit.Bot * sc * 0.5;
            double top0 = mid - pit.Top * sc * 0.5;
            double top1 = mid + pit.Top * sc * 0.5;
            double yL = oy + pit.HeightL * sc;
            double yR = oy + pit.HeightR * sc;
            var ring = new Point2d[]
            {
                new Point2d(bot0, oy), new Point2d(bot1, oy),
                new Point2d(top1, yR), new Point2d(top0, yL)
            };
            double depth = 0.5 * (pit.HeightL + pit.HeightR);
            double bed = f.ThickFact > 0.005 ? f.ThickFact : f.Thick;
            double u = 0.0;
            if (bed > 0.005 && depth > 0.05)
            {
                u = bed / depth;
                if (u < 0.0) u = 0.0;
                if (u > 0.95) u = 0.95;
            }
            double ybL = oy + pit.HeightL * sc * u;
            double ybR = oy + pit.HeightR * sc * u;
            double bx0 = bot0 + (top0 - bot0) * u;
            double bx1 = bot1 + (top1 - bot1) * u;
            if (fill)
            {
                Point2d[] hatchRing = u >= 0.01
                    ? new Point2d[]
                    {
                        new Point2d(bx0, ybL), new Point2d(bx1, ybR),
                        new Point2d(top1, yR), new Point2d(top0, yL)
                    }
                    : ring;
                Point2d[] wellHole = BackfillWellHole(f, sc, bx0, bx1, ybL, ybR, yL, yR);
                PaperHatch(ps, tr, hatchRing, wellHole, "AR-SAND", 6.0, 2);
            }
            if (fill && u >= 0.01)
            {
                PaperPoly(ps, tr, new Point2d[] { new Point2d(bx0, ybL), new Point2d(bx1, ybR) }, false, 2);
                Paper(ps, tr, (bx0 + bx1) * 0.5, (ybL + ybR) * 0.5 + 0.3,
                    "Д" + WellAlbum.Num(bed), 1.4, w - 8.0, AttachmentPoint.BottomCenter);
            }
            PaperPoly(ps, tr, ring, true, fill ? (short)5 : (short)7);
            Paper(ps, tr, top0, yL + 0.3, "Д" + WellAlbum.Num(f.BermL),
                1.6, 22.0, AttachmentPoint.BottomLeft);
            Paper(ps, tr, top1, yR + 0.3, "Д" + WellAlbum.Num(f.BermR),
                1.6, 22.0, AttachmentPoint.BottomRight);
            Paper(ps, tr, top0 - 0.4, oy + pit.HeightL * sc * 0.5, "Д" + WellAlbum.Num(pit.HeightL),
                1.5, 18.0, AttachmentPoint.MiddleRight);
            Paper(ps, tr, top1 + 0.4, oy + pit.HeightR * sc * 0.5, "Д" + WellAlbum.Num(pit.HeightR),
                1.5, 18.0, AttachmentPoint.MiddleLeft);
            Paper(ps, tr, (bot0 + bot1) * 0.5, oy - 0.3, "Д" + WellAlbum.Num(pit.Bot),
                1.5, Math.Max(10.0, (bot1 - bot0) + 4.0), AttachmentPoint.TopCenter);
            Paper(ps, tr, bot0, oy - 0.3, "Д" + WellAlbum.Num(f.PitBot),
                1.4, 16.0, AttachmentPoint.TopLeft);
        }

        static void SchemeWell(BlockTableRecord ps, Transaction tr, FactWell f,
            double x, double y, double w, double h)
        {
            var box = WellAlbum.WellBoxOf(f.HalfL, f.HalfR, f.Height);
            double ox, oy, sc;
            PlaceScale(box.Width, box.Height, x, y, w, h, out ox, out oy, out sc);
            double x0 = ox;
            double x1 = ox + box.Width * sc;
            double y0 = oy;
            double y1 = oy + box.Height * sc;
            PaperPoly(ps, tr, new Point2d[]
            {
                new Point2d(x0, y0), new Point2d(x1, y0),
                new Point2d(x1, y1), new Point2d(x0, y1)
            }, true, 7);
            string note = WellAlbum.WellSchemeNote(f.Rim, f.WellBot, box.Height, box.Left, box.Right);
            PaperCallout(ps, tr, x1, (y0 + y1) * 0.5, x1 + 1.5, (y0 + y1) * 0.5, note, 1.6, 24.0);
        }

        static void PlaceScale(double modelW, double modelH, double x, double y, double w, double h,
            out double ox, out double oy, out double sc)
        {
            double mL = 8.0, mB = 8.0, mR = 12.0, mT = 6.0;
            double bw = w - mL - mR;
            double bh = h - mB - mT;
            if (bw < 6.0) bw = 6.0;
            if (bh < 6.0) bh = 6.0;
            if (modelW < 0.02) modelW = 0.02;
            if (modelH < 0.02) modelH = 0.02;
            sc = bw / modelW;
            double scY = bh / modelH;
            if (scY < sc) sc = scY;
            double dw = modelW * sc;
            double dh = modelH * sc;
            ox = x + mL + (bw - dw) * 0.5;
            oy = y + mB + (bh - dh) * 0.5;
        }

        static Point2d[] BackfillWellHole(FactWell f, double sc,
            double bx0, double bx1, double ybL, double ybR, double yL, double yR)
        {
            if (f == null) return null;
            double span = bx1 - bx0;
            if (span < 1.0) span = 1.0;
            double half = (f.HalfL + f.HalfR) * sc * 0.5;
            if (half > span * 0.45) half = span * 0.45;
            if (half < 0.4) return null;
            double y0 = (ybL + ybR) * 0.5 + 0.25;
            double y1 = y0 + f.Height * sc;
            double cap = (yL < yR ? yL : yR) - 0.35;
            if (y1 > cap) y1 = cap;
            if (y1 < y0 + 0.6) return null;
            double cx = (bx0 + bx1) * 0.5;
            return new Point2d[]
            {
                new Point2d(cx - half, y0), new Point2d(cx - half, y1),
                new Point2d(cx + half, y1), new Point2d(cx + half, y0)
            };
        }

        static void PaperCallout(BlockTableRecord ps, Transaction tr,
            double ax, double ay, double tx, double ty, string text, double h, double width)
        {
            if (string.IsNullOrEmpty(text)) return;
            PaperPoly(ps, tr, new Point2d[] { new Point2d(ax, ay), new Point2d(tx, ty) }, false, 7);
            Paper(ps, tr, tx + 0.4, ty, text, h, width, AttachmentPoint.MiddleLeft);
        }

        static void Paper(BlockTableRecord ps, Transaction tr, double x, double y,
            string text, double h, double width, AttachmentPoint att)
        {
            if (string.IsNullOrEmpty(text)) return;
            var mt = new MText();
            mt.SetDatabaseDefaults();
            mt.Layer = AlbumLayer;
            mt.Location = new Point3d(x, y, 0.0);
            mt.TextHeight = h;
            mt.Width = width > 1.0 ? width : 40.0;
            mt.Attachment = att;
            mt.Contents = text;
            ps.AppendEntity(mt);
            tr.AddNewlyCreatedDBObject(mt, true);
        }

        static void PaperPoly(BlockTableRecord ps, Transaction tr, Point2d[] pts, bool closed, short color)
        {
            if (pts == null || pts.Length < 2) return;
            var pl = new Polyline();
            pl.SetDatabaseDefaults();
            for (int i = 0; i < pts.Length; i++)
                pl.AddVertexAt(i, pts[i], 0.0, 0.0, 0.0);
            pl.Closed = closed;
            pl.Layer = AlbumLayer;
            pl.Color = AcadColor.FromColorIndex(ColorMethod.ByAci, color);
            ps.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
        }

        static void PaperHatch(BlockTableRecord ps, Transaction tr, Point2d[] pts, string pat, double scale, short color)
        {
            PaperHatch(ps, tr, pts, null, pat, scale, color);
        }

        static void PaperHatch(BlockTableRecord ps, Transaction tr, Point2d[] pts, Point2d[] hole,
            string pat, double scale, short color)
        {
            if (pts == null || pts.Length < 3) return;
            if (PaperHatchOnce(ps, tr, pts, hole, pat, scale, color)) return;
            if (string.Equals(pat, "ANSI31", StringComparison.OrdinalIgnoreCase)) return;
            PaperHatchOnce(ps, tr, pts, hole, "ANSI31", scale < 0.5 ? 1.0 : scale, color);
        }

        static bool PaperHatchOnce(BlockTableRecord ps, Transaction tr, Point2d[] pts, string pat, double scale, short color)
        {
            return PaperHatchOnce(ps, tr, pts, null, pat, scale, color);
        }

        static bool PaperHatchOnce(BlockTableRecord ps, Transaction tr, Point2d[] pts, Point2d[] hole,
            string pat, double scale, short color)
        {
            Hatch h = null;
            Polyline pl = null;
            Polyline holePl = null;
            bool hatchIn = false;
            bool lineIn = false;
            bool holeIn = false;
            try
            {
                pl = new Polyline();
                pl.SetDatabaseDefaults();
                pl.Layer = AlbumLayer;
                pl.Color = AcadColor.FromColorIndex(ColorMethod.ByAci, color);
                for (int i = 0; i < pts.Length; i++)
                    pl.AddVertexAt(i, pts[i], 0.0, 0.0, 0.0);
                pl.Closed = true;
                ps.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                lineIn = true;
                h = new Hatch();
                h.SetDatabaseDefaults();
                h.Layer = AlbumLayer;
                h.Color = AcadColor.FromColorIndex(ColorMethod.ByAci, color);
                h.Normal = Vector3d.ZAxis;
                ps.AppendEntity(h);
                tr.AddNewlyCreatedDBObject(h, true);
                hatchIn = true;
                try { h.Annotative = AnnotativeStates.False; } catch (Exc) { }
                try { h.SetHatchPattern(HatchPatternType.PreDefined, pat); }
                catch (Exc) { h.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31"); }
                h.PatternScale = scale < 0.01 ? 1.0 : scale;
                h.Associative = true;
                h.HatchStyle = HatchStyle.Normal;
                var ids = new ObjectIdCollection();
                ids.Add(pl.ObjectId);
                h.AppendLoop(HatchLoopTypes.Outermost, ids);
                if (hole != null && hole.Length >= 3)
                {
                    holePl = new Polyline();
                    holePl.SetDatabaseDefaults();
                    holePl.Layer = AlbumLayer;
                    holePl.Color = AcadColor.FromColorIndex(ColorMethod.ByAci, color);
                    holePl.Visible = false;
                    for (int i = 0; i < hole.Length; i++)
                        holePl.AddVertexAt(i, hole[i], 0.0, 0.0, 0.0);
                    holePl.Closed = true;
                    ps.AppendEntity(holePl);
                    tr.AddNewlyCreatedDBObject(holePl, true);
                    holeIn = true;
                    var inner = new ObjectIdCollection();
                    inner.Add(holePl.ObjectId);
                    h.AppendLoop(HatchLoopTypes.Default, inner);
                }
                double ox = 0.0, oy = 0.0;
                for (int i = 0; i < pts.Length; i++)
                {
                    ox += pts[i].X;
                    oy += pts[i].Y;
                }
                try { h.Origin = new Point2d(ox / pts.Length, oy / pts.Length); }
                catch (Exc) { }
                h.EvaluateHatch(true);
                try
                {
                    NvkLog.Write("[НВК] альбом штрих " + pat + " площадь " + h.Area.ToString("0.00"));
                }
                catch (Exc ex)
                {
                    NvkLog.Write("[НВК] альбом штрих площадь недоступна: " + ex.Message);
                }
                return true;
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] альбом штрих " + pat + " " + ex.Message);
                if (hatchIn && h != null)
                {
                    try { h.Erase(); } catch (Exc) { }
                }
                if (lineIn && pl != null)
                {
                    try { pl.Erase(); } catch (Exc) { }
                }
                if (holeIn && holePl != null)
                {
                    try { holePl.Erase(); } catch (Exc) { }
                }
                return false;
            }
        }

        static SheetWin SitAim()
        {
            if (NvkSession.WellSitAim != null && NvkSession.WellSitAim.Valid)
                return NvkSession.WellSitAim;
            if (NvkSession.WellSitWin != null && NvkSession.WellSitWin.Valid)
                return NvkSession.WellSitWin;
            return new SheetWin();
        }

        static SheetWin SampWinOf(int sheet)
        {
            if (sheet == 0) return NvkSession.WellSampSandWin;
            if (sheet == 1) return NvkSession.WellSampPitWin;
            return null;
        }

        static void AimFit(Viewport vp, SheetWin win, string key)
        {
            if (vp == null || win == null || !win.Valid) return;
            double paperW = vp.Width > 1.0 ? vp.Width : 1.0;
            double paperH = vp.Height > 1.0 ? vp.Height : 1.0;
            int n = SheetSnap.FitScale(win.Width, win.Height, paperW, paperH);
            Aim(vp, win, n, key, 0.0);
        }

        static void FreezeOnly(Transaction tr, Viewport vp, string tag, string layer)
        {
            FreezeVp(tr, vp, tag, delegate (string nm)
            {
                if (string.Equals(nm, layer, StringComparison.OrdinalIgnoreCase)) return true;
                if (nm == "0") return true;
                if (string.Equals(nm, "Defpoints", StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            });
        }

        static void DrawModel(Database db)
        {
            if (db == null) return;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                NvkLayers.EnsureAll(db);
                NvkLayers.EnsureOne(db, tr, PlanView.LayerSit, 5, false, false);
                NvkLayers.EnsureOne(db, tr, LayerChar, 7, false, false);
                NvkLayers.EnsureOne(db, tr, LayerProbe, 7, false, false);
                NvkLayers.EnsureOne(db, tr, WellAlbum.LayerSampSand, 7, false, false);
                NvkLayers.EnsureOne(db, tr, WellAlbum.LayerSampPit, 7, false, false);
                EraseModel(db, tr);
                DrawSituation(db, tr);
                DrawTables(db, tr);
                DrawSampleLeaders(db, tr);
                tr.Commit();
            }
        }

        public static int EraseModel(Database db, Transaction tr)
        {
            if (db == null || tr == null) return 0;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var kill = new List<ObjectId>();
            foreach (ObjectId id in ms)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                string layer = ent.Layer ?? "";
                if (string.Equals(layer, LayerChar, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(layer, LayerProbe, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(layer, WellAlbum.LayerSampSand, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(layer, WellAlbum.LayerSampPit, StringComparison.OrdinalIgnoreCase))
                {
                    kill.Add(id);
                    continue;
                }
                if (!string.Equals(layer, PlanView.LayerSit, StringComparison.OrdinalIgnoreCase))
                    continue;
                string mark = NvkTag.Get1000(ent, "WELL=");
                if (string.Equals(mark, "SIT", StringComparison.OrdinalIgnoreCase))
                    kill.Add(id);
            }
            EraseIds(tr, kill);
            return kill.Count;
        }

        static void DrawSituation(Database db, Transaction tr)
        {
            var rows = WellAlbumSession.Rows;
            if (rows == null || rows.Count == 0) return;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            double nx = rows[0].X, ny = rows[0].Y;
            bool any = false;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r == null) continue;
                var sq = WellPlanNote.Square(r.X, r.Y, WellPlanNote.SitSquare);
                var pl = new Polyline();
                pl.SetDatabaseDefaults();
                pl.Layer = PlanView.LayerSit;
                pl.Color = AcadColor.FromColorIndex(ColorMethod.ByAci, 5);
                for (int k = 0; k < sq.Count; k++)
                    pl.AddVertexAt(k, new Point2d(sq[k].X, sq[k].Y), 0.0, 0.0, 0.0);
                pl.Closed = true;
                ms.AppendEntity(pl);
                tr.AddNewlyCreatedDBObject(pl, true);
                MarkSit(tr, pl);
                HatchSituation(ms, tr, pl);
                if (!any || r.Y > ny)
                {
                    nx = r.X;
                    ny = r.Y + WellPlanNote.SitSquare * 0.5;
                    any = true;
                }
            }
            if (!any) return;
            double tx = nx;
            double ty = ny + PlanView.SitShelfM(WellPlanNote.TextMm);
            var ml = NvkLeader.Make(ms, tr, PlanView.LayerSit, nx, ny, tx, ty, PlanView.SitLabel, 0.0);
            if (ml != null)
            {
                MarkSit(tr, ml);
                SitLeader(ml);
            }
        }

        static void SitLeader(MLeader ml)
        {
            if (ml == null) return;
            NvkLeader.PaperAt(ml, PlanView.SitScale);
            ml.Color = AcadColor.FromColorIndex(ColorMethod.ByAci, 5);
        }

        static void HatchSituation(BlockTableRecord ms, Transaction tr, Polyline pl)
        {
            try
            {
                var h = new Hatch();
                h.SetDatabaseDefaults();
                h.Layer = PlanView.LayerSit;
                h.Color = AcadColor.FromColorIndex(ColorMethod.ByAci, 5);
                h.HatchStyle = HatchStyle.Ignore;
                ms.AppendEntity(h);
                tr.AddNewlyCreatedDBObject(h, true);
                NvkAnno.HatchStart(h);
                try { h.SetHatchPattern(HatchPatternType.PreDefined, "SOLID"); }
                catch (Exc) { h.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31"); }
                double sc = 1.0;
                h.Associative = false;
                var verts = new Point2dCollection();
                var bulges = new DoubleCollection();
                for (int i = 0; i < pl.NumberOfVertices; i++)
                {
                    verts.Add(pl.GetPoint2dAt(i));
                    bulges.Add(0.0);
                }
                h.AppendLoop(HatchLoopTypes.External, verts, bulges);
                h.EvaluateHatch(true);
                NvkAnno.HatchEnd(h, sc);
                MarkSit(tr, h);
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] альбом штрих ситуации " + ex.Message);
            }
        }

        static void MarkSit(Transaction tr, Entity e)
        {
            if (e == null || tr == null) return;
            NvkTag.Put1000(tr, e, "WELL=", "SIT");
        }

        static double DimScale()
        {
            try
            {
                var v = AcadApp.GetSystemVariable("DIMSCALE");
                if (v is double d) return d;
                return Convert.ToDouble(v, CultureInfo.InvariantCulture);
            }
            catch (Exc)
            {
                return 1.0;
            }
        }

        static void DrawTables(Database db, Transaction tr)
        {
            NvkSession.WellCharWin = new SheetWin();
            NvkSession.WellSampSandWin = new SheetWin();
            NvkSession.WellSampPitWin = new SheetWin();
            var rows = WellAlbumSession.Rows;
            if (rows == null || rows.Count == 0) return;
            double th = 2.5;
            try
            {
                var cfg = NvkSession.Tbl();
                if (cfg != null && cfg.TextH > 0.2) th = cfg.TextH;
            }
            catch (Exc) { }
            double ox = rows[0] != null ? rows[0].X : 0.0;
            double oy = rows[0] != null ? rows[0].Y : 0.0;
            var ring = NvkSession.WellSitRing;
            if (ring != null && ring.Count > 0)
            {
                ox = ring[0].X;
                oy = ring[0].Y;
                for (int i = 1; i < ring.Count; i++)
                {
                    if (ring[i].X < ox) ox = ring[i].X;
                    if (ring[i].Y < oy) oy = ring[i].Y;
                }
            }
            oy -= 400.0;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var body = new List<string[]>();
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r == null) continue;
                string name = string.IsNullOrWhiteSpace(r.Name) ? (i + 1).ToString() : r.Name.Trim();
                body.Add(TableLayout.CoordRow(name, r.X, r.Y));
            }
            double step = Math.Max(120.0, (body.Count + 8) * th * 5.0);
            PlaceTable(ms, tr, new Point3d(ox, oy, 0.0), th, LayerChar,
                WellAlbum.CharTableTitle, body, NvkSession.WellCharWin);
            PlaceTable(ms, tr, new Point3d(ox, oy - step, 0.0), th, LayerProbe,
                WellAlbum.SampTableTitle, SampleBody(0), NvkSession.WellSampSandWin);
            PlaceTable(ms, tr, new Point3d(ox, oy - 2.0 * step, 0.0), th, LayerProbe,
                WellAlbum.SampTableTitle, SampleBody(1), NvkSession.WellSampPitWin);
        }

        /// <summary>
        /// Стрелка в точке отбора, полка за контуром. Номер как в таблице.
        /// Песок и разработка — разные точки и разные слои.
        /// </summary>
        static void DrawSampleLeaders(Database db, Transaction tr)
        {
            var rows = WellAlbumSession.Rows;
            if (db == null || tr == null || rows == null || rows.Count == 0) return;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            int sand = PlaceSampleLeaders(ms, tr, 0, WellAlbum.LayerSampSand);
            int pit = PlaceSampleLeaders(ms, tr, 1, WellAlbum.LayerSampPit);
            if (sand + pit > 0)
                NvkLog.Write("[НВК] выноска отбора  песок " + sand.ToString()
                    + "  разработка " + pit.ToString());
        }

        static int PlaceSampleLeaders(BlockTableRecord ms, Transaction tr, int sheet, string layer)
        {
            var rows = WellAlbumSession.Rows;
            if (rows == null) return 0;
            int salt = WellAlbumSession.Salt;
            double rot = WellPitDrawer.PlanTextRot();
            int n = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r == null) continue;
                int sampleSeed = WellAlbum.SampleSeed(r.Handle, salt, sheet);
                double sx, sy;
                IList<WellPt> ring;
                bool ok;
                if (sheet == 0)
                {
                    ring = r.Sand;
                    ok = WellAlbum.SamplePoint(ring, null, sampleSeed, out sx, out sy);
                }
                else
                {
                    ring = r.Floor;
                    ok = WellAlbum.SamplePoint(ring, WellAlbumSession.Trenches, sampleSeed, out sx, out sy);
                }
                if (!ok) continue;
                n++;
                double tx, ty;
                WellAlbum.SampleShelf(r.X, r.Y, sx, sy, ring, WellAlbum.SampShelfOut, out tx, out ty);
                var ml = NvkLeader.Make(ms, tr, layer, sx, sy, tx, ty, WellAlbum.SampleLabel(n), rot);
                StyleSampleLeader(ml);
            }
            return n;
        }

        /// <summary>2,5 мм на листе плана. Аннотативная шкала — масштаб этого видового.</summary>
        static void StyleSampleLeader(MLeader ml)
        {
            if (ml == null) return;
            int n = PlanView.LeaderAnnoN(ml.Layer, NvkUiState.VpScalePlan, NvkUiState.WellVpPlan);
            if (n < 1) n = 200;
            NvkLeader.PaperAt(ml, n);
            ml.Color = AcadColor.FromColorIndex(ColorMethod.ByAci, 7);
            try
            {
                var mt = ml.MText;
                if (mt != null)
                {
                    mt.Color = AcadColor.FromColorIndex(ColorMethod.ByAci, 7);
                    mt.Rotation = WellPitDrawer.PlanTextRot();
                    ml.MText = mt;
                }
            }
            catch (Exc) { }
        }

        static List<string[]> SampleBody(int sheet)
        {
            var body = new List<string[]>();
            var facts = Facts(sheet);
            int n = 0;
            for (int i = 0; i < facts.Count; i++)
            {
                var f = facts[i];
                if (f == null || !f.HasSample) continue;
                n++;
                body.Add(TableLayout.CoordRow(WellAlbum.SampleLabel(n), f.Sx, f.Sy));
            }
            return body;
        }

        static void PlaceTable(BlockTableRecord ms, Transaction tr, Point3d origin, double th,
            string layer, string title, List<string[]> body, SheetWin win)
        {
            if (body == null || body.Count == 0 || win == null) return;
            var table = CadTable.Coord(ms, tr, origin, layer, title, body, th);
            if (table == null) return;
            try
            {
                var ext = table.GeometricExtents;
                win.Union(ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y);
            }
            catch (Exc)
            {
                double w = th * 40.0;
                double h = th * (body.Count + 3) * 2.4;
                win.Union(origin.X, origin.Y - h, origin.X + w, origin.Y);
            }
        }

        sealed class FactWell
        {
            public string Name;
            public double X, Y, Diam, Thick, ThickFact;
            public double SandW0, SandW, SandA, SandB, SideL, SideR, SandArea, SandBot, SandV;
            public double SandTopA, SandBotA, HSand, BfTop, BfBot, HBf, BfV;
            public double SBerm, SBermGross, SFloor, SFloorGross, STrenchFloor, FloorW0, FloorW, BermW0, HExc;
            public double BermL, BermR, PitBot, DepthL, DepthR, Trench, Ex;
            public double Rim, WellBot, Height, HalfL, HalfR;
            public bool HasSample;
            public double Sx, Sy;
        }
    }
}
