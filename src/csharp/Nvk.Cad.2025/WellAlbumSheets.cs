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
        static readonly string[] ExtentLayers =
        {
            "NVK-MH-PIT", "NVK-MH-SAND", "NVK-MH-BERM", "NVK-MH-SLOPE",
            "NVK-MH-TXT", "NVK-MH-PIPE-C", "NVK-MH-PIPE-R",
            "NVK-MH-КОЛ-ПЕСОК", "NVK-MH-КОЛ-ЗАС", "NVK-MH-ЗАСЫПКА", "NVK-MH-КОЛ-S", "NVK-MH-КОЛ-Z",
            "NVK-MH-В-РАЗР", "NVK-MH-В-ПЕСОК", "NVK-MH-В-ЗАС",
            "NVK-MH-HATCH-WELL"
        };

        public static string Build(Document doc)
        {
            if (doc == null) return "[НВК] альбом: нет документа";
            if (WellAlbumSession.Rows.Count == 0) return "[НВК] альбом: нет колодцев";
            int salt = NvkUiState.WellFactSalt;
            if (NvkSession.WellFactFresh || NvkSession.FreshRandom)
            {
                salt = Environment.TickCount;
                if (salt == 0) salt = 1;
                NvkSession.WellFactFresh = false;
                NvkSession.FreshRandom = false;
                NvkSession.FreshRandomKind = 0;
                NvkUiState.WellFactSalt = salt;
            }
            if (salt == 0) salt = 1;
            WellAlbumSession.Salt = salt;
            var db = doc.Database;
            var lm = LayoutManager.Current;
            object[] quiet = null;
            int n = 0;
            try
            {
                quiet = NvkQuiet.Push();
                ToModel(lm);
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
            bool cut = NvkUiState.WellCsAsCut;
            var facts = Facts(sheet);
            var plan = PlanWin(db);
            double twistDeg = PlanView.WellSheetTwistDeg(
                NvkUiState.PlanRotDeg, NvkSession.WellPlanDegHas, NvkSession.WellPlanDeg);
            var csWins = cut ? CutWins(sheet) : new List<SheetWin>();

            var snapLay = SheetSnapStore.LayoutOf(kind);
            int kn = (int)kind;
            double planCx, planCy, planW, planH;
            if (!Slot(snapLay, "PLAN:" + kn.ToString(), dx, dy, fw, fh, out planCx, out planCy, out planW, out planH))
            {
                planW = 72.0;
                planH = 74.0;
                planCx = fw - 8.0 - planW * 0.5;
                planCy = fh - 8.0 - planH * 0.5;
            }
            double sitCx, sitCy, sitW, sitH;
            bool sit = Slot(snapLay, "SIT:" + kn.ToString(), dx, dy, fw, fh, out sitCx, out sitCy, out sitW, out sitH);
            double noteCx, noteCy, noteW, noteH;
            bool noteBox = Slot(snapLay, "EP:" + kn.ToString(), dx, dy, fw, fh, out noteCx, out noteCy, out noteW, out noteH);
            double volCx, volCy, volW, volH;
            bool volBox = Slot(snapLay, "VOL:" + kn.ToString(), dx, dy, fw, fh, out volCx, out volCy, out volW, out volH);
            double coCx, coCy, coW, coH;
            bool coBox = Slot(snapLay, "COORD", dx, dy, fw, fh, out coCx, out coCy, out coW, out coH);
            double saCx, saCy, saW, saH;
            bool saBox = Slot(snapLay, "SAMP", dx, dy, fw, fh, out saCx, out saCy, out saW, out saH);
            double csCx, csCy, csW, csH;
            if (!Slot(snapLay, "CS:" + kn.ToString() + ":0", dx, dy, fw, fh, out csCx, out csCy, out csW, out csH))
            {
                csW = 117.0;
                csH = 80.0;
                csCx = 8.0 + csW * 0.5;
                csCy = 108.0 + csH * 0.5;
            }

            var keep = new Dictionary<string, ObjectId>(StringComparer.OrdinalIgnoreCase);
            using (var tr = db.TransactionManager.StartTransaction())
            {
                NvkLayers.EnsureAll(db);
                NvkLayers.EnsureVpLayer(db, tr);
                NvkLayers.EnsureOne(db, tr, AlbumLayer, 7, false, false);
                NvkLayers.EnsureOne(db, tr, TitleLayer, 7, false, false);
                var layout = (Layout)tr.GetObject(layoutId, OpenMode.ForRead);
                var ps = (BlockTableRecord)tr.GetObject(layout.BlockTableRecordId, OpenMode.ForWrite);
                EraseAlbum(tr, ps);
                ErasePaperFrame(tr, ps);
                var have = VpKeys(tr, ps);
                var want = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                if (plan.Valid) want["WELL:PLAN"] = true;
                if (plan.Valid && sit) want["WELL:SIT"] = true;
                for (int i = 0; i < csWins.Count; i++)
                    if (csWins[i] != null && csWins[i].Valid)
                        want["WELL:CS:" + i.ToString()] = true;
                DropOther(tr, have, want);
                if (plan.Valid)
                    PutVp(tr, ps, have, "WELL:PLAN", planCx, planCy, planW, planH);
                if (plan.Valid && sit)
                    PutVp(tr, ps, have, "WELL:SIT", sitCx, sitCy, sitW, sitH);
                if (cut)
                    PlaceCutVps(tr, ps, have, csWins, snapLay, kn, dx, dy, fw, fh, csCx, csCy, csW, csH);
                else
                    DrawSchemes(ps, tr, sheet, facts, csCx - csW * 0.5, csCy - csH * 0.5, csW, csH);
                WriteSlots(ps, tr, sheet, facts,
                    volBox, volCx, volCy, volW, volH,
                    coBox, coCx, coCy, coW, coH,
                    saBox, saCx, saCy, saW, saH);
                PutTitle(tr, ps, sheet, kind, dx, dy, fw, fh);
                SheetSnapStore.Spawn(db, tr, ps, kind);
                bool tolInStamp, legInStamp;
                FillStamp(tr, ps, sheet, out tolInStamp, out legInStamp);
                WriteLooseNotes(ps, tr, sheet, facts, volBox,
                    noteBox, noteCx, noteCy, noteW, noteH, tolInStamp, legInStamp);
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
                        Aim(vp, plan, nPlan, "WELL:PLAN", twistDeg);
                        FreezePlan(tr, vp, sheet);
                    }
                }
                ObjectId sitId;
                if (plan.Valid && sit && keep.TryGetValue("WELL:SIT", out sitId) && !sitId.IsNull)
                {
                    var vp = tr.GetObject(sitId, OpenMode.ForWrite) as Viewport;
                    if (vp != null && !vp.IsErased)
                    {
                        Aim(vp, plan, 5000, "WELL:SIT", 0.0);
                        FreezePlan(tr, vp, sheet);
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
                    Aim(vp, csWins[i], nCs, key, 0.0);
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
                + (cut ? "  разрезы" : "  сечения"));
            return true;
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
            if (ampS < 0.0) ampS = 0.0;
            if (ampZ < 0.0) ampZ = 0.0;
            int salt = WellAlbumSession.Salt;
            var list = new List<FactWell>();
            var rows = WellAlbumSession.Rows;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r == null) continue;
                int seed = WellAlbum.SeedOf(r.Handle);
                if (salt != 0) seed ^= salt;
                if (seed == 0) seed = 1;
                if (seed < 0) seed = -seed;
                var f = new FactWell();
                f.Name = string.IsNullOrWhiteSpace(r.Name) ? (i + 1).ToString() : r.Name.Trim();
                f.X = r.X;
                f.Y = r.Y;
                f.Diam = r.Diam;
                f.Thick = r.Thick;
                f.ThickFact = WellAlbum.Fact(r.Thick, ampS, seed, 6);
                if (f.ThickFact < 0.0) f.ThickFact = 0.0;
                f.SandW0 = r.SandW;
                f.SandW = WellAlbum.Fact(r.SandW, ampS, seed, 0);
                var sandBox = WellAlbum.SandBox(f.SandW, f.ThickFact);
                f.SideL = sandBox.Left;
                f.SideR = sandBox.Right;
                f.SandArea = WellAlbum.SandAreaFact(r.SandArea, r.SandW, f.SandW);
                f.SandBot = WellAlbum.Fact(r.BottomZ, ampZ, seed, 12);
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
                f.FloorW = WellAlbum.Fact(r.FloorW, ampS, seed, 3);
                f.BermW0 = r.BermW;
                f.BermL = WellAlbum.Fact(r.BermL, ampZ, seed, 10);
                f.BermR = WellAlbum.Fact(r.BermR, ampZ, seed, 11);
                f.PitBot = WellAlbum.Fact(r.BottomZ, ampZ, seed, 16);
                f.DepthL = f.BermL - f.PitBot;
                f.DepthR = f.BermR - f.PitBot;
                if (f.DepthL < 0.0) f.DepthL = 0.0;
                if (f.DepthR < 0.0) f.DepthR = 0.0;
                f.Trench = r.TrenchArea;
                f.Rim = WellAlbum.Fact(r.Rim, ampZ, seed, 13);
                f.WellBot = WellAlbum.Fact(r.Rim - r.Height, ampZ, seed, 14);
                f.Height = f.Rim - f.WellBot;
                if (f.Height < 0.0) f.Height = 0.0;
                f.HalfL = WellAlbum.Fact(r.OuterR, ampS, seed, 4);
                f.HalfR = WellAlbum.Fact(r.OuterR, ampS, seed, 5);
                f.Ex = WellAlbum.RoundedBermMinusTrench(r.SBermGross, r.TrenchArea, r.SFloor, r.HExc);
                f.SandV = WellAlbum.RoundedPrism(r.SandTop, r.SandBot, r.HSand);
                f.BfV = WellAlbum.RoundedPrism(r.BfTop, r.BfBot, r.HBf);
                int sampleSeed = seed + (sheet == 0 ? 101 : 307);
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
                        Extents3d ext;
                        try { ext = ent.GeometricExtents; }
                        catch (Exc) { continue; }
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
            return win;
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

        static bool Slot(SheetSnapLayout lay, string key, double dx, double dy, double fw, double fh,
            out double cx, out double cy, out double w, out double h)
        {
            cx = 0.0;
            cy = 0.0;
            w = 0.0;
            h = 0.0;
            if (lay == null || !SheetSnap.TryVp(lay, key, out cx, out cy, out w, out h))
                return false;
            cx += dx;
            cy += dy;
            if (fw < 50.0) fw = 420.0;
            if (fh < 50.0) fh = 297.0;
            SheetSnap.ClampVp(ref cx, ref cy, w, h, 4.0, 4.0, fw - 4.0, fh - 4.0);
            return w > 8.0 && h > 8.0;
        }

        static void PutVp(Transaction tr, BlockTableRecord ps, Dictionary<string, ObjectId> have,
            string key, double cx, double cy, double w, double h)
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
            try { old.CenterPoint = new Point3d(cx, cy, 0.0); } catch (Exc) { }
            try { old.Width = w; } catch (Exc) { }
            try { old.Height = h; } catch (Exc) { }
            Style(old);
        }

        static void PlaceCutVps(Transaction tr, BlockTableRecord ps,
            Dictionary<string, ObjectId> have, List<SheetWin> wins,
            SheetSnapLayout lay, int kindN, double dx, double dy, double fw, double fh,
            double baseCx, double baseCy, double baseW, double baseH)
        {
            int n = wins == null ? 0 : wins.Count;
            if (n < 1) return;
            for (int i = 0; i < n; i++)
            {
                if (wins[i] == null || !wins[i].Valid) continue;
                string key = "WELL:CS:" + i.ToString();
                double cx, cy, w, h;
                bool hit = Slot(lay, "CS:" + kindN.ToString() + ":" + i.ToString(),
                    dx, dy, fw, fh, out cx, out cy, out w, out h);
                if (!hit)
                {
                    cx = baseCx;
                    cy = baseCy;
                    w = baseW;
                    h = baseH;
                    SheetSnap.OffsetCsCopy(i, h, 6.0, ref cy);
                    if (fw < 50.0) fw = 420.0;
                    if (fh < 50.0) fh = 297.0;
                    SheetSnap.ClampVp(ref cx, ref cy, w, h, 4.0, 4.0, fw - 4.0, fh - 4.0);
                }
                PutVp(tr, ps, have, key, cx, cy, w, h);
            }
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
            if (vp == null || win == null || !win.Valid) return;
            double cx = (win.MinX + win.MaxX) * 0.5;
            double cy = (win.MinY + win.MaxY) * 0.5;
            double twist = PlanView.TwistRad(twistDeg);
            double viewH = SheetSnap.ViewHeightAtScale(vp.Height, scaleN);
            try { vp.Locked = false; } catch (Exc) { }
            try { vp.On = true; } catch (Exc) { }
            try { vp.PerspectiveOn = false; } catch (Exc) { }
            try { vp.ViewDirection = new Vector3d(0.0, 0.0, 1.0); } catch (Exc) { }
            try { vp.ViewTarget = new Point3d(cx, cy, 0.0); } catch (Exc) { }
            try { vp.ViewCenter = new Point2d(0.0, 0.0); } catch (Exc) { }
            try { vp.TwistAngle = twist; } catch (Exc) { }
            try { vp.ViewHeight = viewH; } catch (Exc) { }
            NvkAnno.ApplyToViewport(vp, scaleN);
            try { vp.ViewHeight = viewH; } catch (Exc) { }
            try { vp.ViewTarget = new Point3d(cx, cy, 0.0); } catch (Exc) { }
            try { vp.ViewCenter = new Point2d(0.0, 0.0); } catch (Exc) { }
            try { vp.TwistAngle = twist; } catch (Exc) { }
            try { vp.On = true; } catch (Exc) { }
            NvkLog.Write("[НВК] альбом VP " + key + " 1:" + scaleN.ToString());
        }

        static void FreezePlan(Transaction tr, Viewport vp, int sheet)
        {
            if (vp == null || tr == null) return;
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
                    if (nm.StartsWith("NVK-MH-", StringComparison.OrdinalIgnoreCase))
                    {
                        if (WellAlbum.PlanLayerOn(sheet, nm)) thaw.Add(id);
                        else freeze.Add(id);
                        continue;
                    }
                    if (nm.StartsWith("NVK-", StringComparison.OrdinalIgnoreCase))
                    {
                        freeze.Add(id);
                        continue;
                    }
                    thaw.Add(id);
                }
                if (thaw.Count > 0)
                {
                    try { vp.ThawLayersInViewport(thaw.GetEnumerator()); } catch (Exc) { }
                }
                if (freeze.Count > 0)
                {
                    try { vp.FreezeLayersInViewport(freeze.GetEnumerator()); } catch (Exc) { }
                }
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
                kill.Add(id);
            }
            EraseIds(tr, kill);
        }

        static void EraseIds(Transaction tr, List<ObjectId> kill)
        {
            if (kill == null) return;
            for (int i = 0; i < kill.Count; i++)
            {
                var ent = tr.GetObject(kill[i], OpenMode.ForWrite) as Entity;
                if (ent != null && !ent.IsErased)
                {
                    try { ent.Erase(); } catch (Exc) { }
                }
            }
        }

        static void PutTitle(Transaction tr, BlockTableRecord ps, int sheet,
            ProfileKind kind, double dx, double dy, double fw, double fh)
        {
            string text = WellAlbum.TitleOf(sheet, WellNames(), WellAlbumSession.Net);
            MText title = null;
            foreach (ObjectId id in ps)
            {
                var mt = tr.GetObject(id, OpenMode.ForRead) as MText;
                if (mt == null || mt.IsErased) continue;
                if (!string.Equals(mt.Layer, TitleLayer, StringComparison.OrdinalIgnoreCase)) continue;
                title = mt;
                break;
            }
            var slot = SheetSnap.TitleEnt(SheetSnapStore.LayoutOf(kind));
            double x = slot == null ? -1000.0 : slot.X + dx;
            double y = slot == null ? -1000.0 : slot.Y + dy;
            bool inside = x >= -2.0 && y >= -2.0 && x <= fw + 2.0 && y <= fh + 2.0;
            if (title == null)
            {
                if (!inside) return;
                title = new MText();
                title.SetDatabaseDefaults();
                title.Layer = TitleLayer;
                title.TextHeight = slot != null && slot.H > 0.05 ? slot.H : 2.5;
                title.Width = slot != null && slot.W > 1.0 ? slot.W : 120.0;
                title.Attachment = AttachmentPoint.MiddleLeft;
                title.Location = new Point3d(x, y, 0.0);
                title.Contents = text;
                ps.AppendEntity(title);
                tr.AddNewlyCreatedDBObject(title, true);
                return;
            }
            if (!title.IsWriteEnabled) title.UpgradeOpen();
            title.Contents = text;
            if (inside)
            {
                try { title.Location = new Point3d(x, y, 0.0); } catch (Exc) { }
            }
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

        static void FixPlanScale(Transaction tr, BlockTableRecord ps, int nPlan)
        {
            foreach (ObjectId id in ps)
            {
                var mt = tr.GetObject(id, OpenMode.ForRead) as MText;
                if (mt != null && !mt.IsErased)
                {
                    string old = mt.Contents ?? "";
                    string neu = ScaleText.SubstPlan(old, nPlan);
                    if (!string.Equals(old, neu, StringComparison.Ordinal))
                    {
                        if (!mt.IsWriteEnabled) mt.UpgradeOpen();
                        mt.Contents = neu;
                    }
                }
                var tx = tr.GetObject(id, OpenMode.ForRead) as DBText;
                if (tx != null && !tx.IsErased)
                {
                    string old = tx.TextString ?? "";
                    string neu = ScaleText.SubstPlan(old, nPlan);
                    if (!string.Equals(old, neu, StringComparison.Ordinal))
                    {
                        if (!tx.IsWriteEnabled) tx.UpgradeOpen();
                        tx.TextString = neu;
                    }
                }
            }
        }

        static void WriteSlots(BlockTableRecord ps, Transaction tr, int sheet, List<FactWell> facts,
            bool volBox, double volCx, double volCy, double volW, double volH,
            bool coBox, double coCx, double coCy, double coW, double coH,
            bool saBox, double saCx, double saCy, double saW, double saH)
        {
            var ru = CultureInfo.GetCultureInfo("ru-RU");
            if (volBox)
                WriteBox(ps, tr, volCx, volCy, volW, volH, Volume(sheet, facts), 1.8);
            if (coBox)
                WriteBox(ps, tr, coCx, coCy, coW, coH, Catalog(facts, ru), 1.8);
            if (saBox && (sheet == 0 || sheet == 1))
                WriteBox(ps, tr, saCx, saCy, saW, saH, Samples(facts, ru), 1.8);
        }

        static void WriteLooseNotes(BlockTableRecord ps, Transaction tr, int sheet, List<FactWell> facts,
            bool volBox, bool noteBox, double cx, double cy, double w, double h,
            bool tolInStamp, bool legInStamp)
        {
            var sb = new StringBuilder();
            if (!volBox)
            {
                string vol = Volume(sheet, facts);
                if (!string.IsNullOrEmpty(vol)) sb.Append(vol).Append("\\P");
            }
            if (!legInStamp)
            {
                string leg = WellAlbum.SignLegend(sheet);
                if (!string.IsNullOrEmpty(leg)) sb.Append(leg).Append("\\P");
            }
            if (sheet == 2 && NvkUiState.WellBodyPlastic)
            {
                double diam = facts != null && facts.Count > 0 ? facts[0].Diam : 1.0;
                int n = facts == null ? 0 : facts.Count;
                string line = WellAlbum.PlasticLine(n, diam);
                if (!string.IsNullOrEmpty(line)) sb.Append(line).Append("\\P");
            }
            if (!tolInStamp)
                sb.Append(WellAlbum.Tolerance(sheet)).Append("\\P");
            sb.Append(WellAlbum.Boiler());
            if (sb.Length == 0) return;
            if (!noteBox)
            {
                cx = 230.0;
                cy = 150.0;
                w = 150.0;
                h = 90.0;
            }
            WriteBox(ps, tr, cx, cy, w, h, sb.ToString(), 1.8);
        }

        static void WriteBox(BlockTableRecord ps, Transaction tr,
            double cx, double cy, double w, double h, string text, double th)
        {
            if (string.IsNullOrEmpty(text) || w < 8.0 || h < 6.0) return;
            double x = cx - w * 0.5 + 1.2;
            double y = cy + h * 0.5 - 1.0;
            Paper(ps, tr, x, y, text, th, Math.Max(12.0, w - 2.4), AttachmentPoint.TopLeft);
        }

        static void FillStamp(Transaction tr, BlockTableRecord ps, int sheet,
            out bool tolSet, out bool legSet)
        {
            tolSet = false;
            legSet = false;
            string line = WellAlbum.StampLine(sheet, WellNames(), WellAlbumSession.Net);
            string net = WellAlbumSession.Net ?? "";
            string type = SheetCodes.TypeName(net);
            foreach (ObjectId id in ps)
            {
                var mt = tr.GetObject(id, OpenMode.ForRead) as MText;
                if (mt == null || mt.IsErased) continue;
                if (string.Equals(mt.Layer, AlbumLayer, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(mt.Layer, TitleLayer, StringComparison.OrdinalIgnoreCase)) continue;
                string body = mt.Contents ?? "";
                string tpl = "";
                try { tpl = NvkTag.Get1000(mt, NvkTag.TplKey) ?? ""; }
                catch (Exc) { }
                string probe = tpl.Length > 0 ? tpl : body;
                string neu = null;
                if (probe.IndexOf("Исполнительн", StringComparison.OrdinalIgnoreCase) >= 0
                    || body.IndexOf("Исполнительн", StringComparison.OrdinalIgnoreCase) >= 0)
                    neu = Gost(line);
                else if (probe.IndexOf("%%NET%%", StringComparison.Ordinal) >= 0
                    || probe.IndexOf("Наружные сети", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string src = tpl.Length > 0 ? tpl : body;
                    neu = SheetCodes.Subst(src, net, "", "", type);
                }
                else if (probe.IndexOf("Допустимые отклонения", StringComparison.OrdinalIgnoreCase) >= 0
                    || body.IndexOf("Допустимые отклонения", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    neu = Gost(WellAlbum.Tolerance(sheet));
                    tolSet = true;
                }
                else if (probe.IndexOf("Условные обозначения", StringComparison.OrdinalIgnoreCase) >= 0
                    || body.IndexOf("Условные обозначения", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    neu = Gost(WellAlbum.SignLegend(sheet));
                    legSet = true;
                }
                if (neu == null || string.Equals(neu, body, StringComparison.Ordinal)) continue;
                try
                {
                    if (!mt.IsWriteEnabled) mt.UpgradeOpen();
                    mt.Contents = neu;
                    NvkTag.Put1000(tr, mt, NvkTag.TplKey, neu);
                }
                catch (Exc) { }
            }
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
                    a.Add(f.SandTopA);
                    b.Add(f.SandBotA);
                    h.Add(f.HSand);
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
                sb.Append("т").Append(n.ToString()).Append("  ")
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
            if (w > 62.0) w = 62.0;
            if (w < 28.0) w = 28.0;
            for (int i = 0; i < n; i++)
            {
                double x = x0 + i * (w + gap);
                string title = (i + 1).ToString() + "-" + (i + 1).ToString();
                Paper(ps, tr, x + w * 0.5, y0 + bandH + 0.5, title + "  " + facts[i].Name,
                    2.2, w, AttachmentPoint.BottomCenter);
                if (sheet == 0) SchemeSand(ps, tr, facts[i], x, y0, w, bandH);
                else if (sheet == 1) SchemePit(ps, tr, facts[i], x, y0, w, bandH, false);
                else if (sheet == 2) SchemeWell(ps, tr, facts[i], x, y0, w, bandH);
                else SchemePit(ps, tr, facts[i], x, y0, w, bandH, true);
            }
        }

        static void SchemeSand(BlockTableRecord ps, Transaction tr, FactWell f,
            double x, double y, double w, double h)
        {
            double factW = f.SandW > 0.01 ? f.SandW : f.SandW0;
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

        sealed class FactWell
        {
            public string Name;
            public double X, Y, Diam, Thick, ThickFact;
            public double SandW0, SandW, SideL, SideR, SandArea, SandBot, SandV;
            public double SandTopA, SandBotA, HSand, BfTop, BfBot, HBf, BfV;
            public double SBerm, SBermGross, SFloor, SFloorGross, STrenchFloor, FloorW0, FloorW, BermW0, HExc;
            public double BermL, BermR, PitBot, DepthL, DepthR, Trench, Ex;
            public double Rim, WellBot, Height, HalfL, HalfR;
            public bool HasSample;
            public double Sx, Sy;
        }
    }
}
