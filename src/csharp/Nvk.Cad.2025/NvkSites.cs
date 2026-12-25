using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Nvk.Core;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Exc = System.Exception;

namespace Nvk.Cad
{
    sealed class NvkSite
    {
        public string Id = "";
        public string Name = "";
        public string Pipes = "";
        public Dictionary<string, string> State;
        public List<DomainResult> Runs;
    }

    /// <summary>Список участков чертежа. Панель показывает данные выбранного.</summary>
    static class NvkSites
    {
        public static readonly List<NvkSite> All = new List<NvkSite>();
        public static int Index;
        public static SiteLayout InsertTemplate;

        public static NvkSite Current
        {
            get
            {
                if (All.Count == 0) return null;
                if (Index < 0) Index = 0;
                if (Index >= All.Count) Index = All.Count - 1;
                return All[Index];
            }
        }

        public static string CurrentId
        {
            get
            {
                var s = Current;
                return s != null ? s.Id : "";
            }
        }

        /// <summary>Участок для прогона, если список уже пуст. Само удаление его не вызывает.</summary>
        public static void EnsureOne()
        {
            if (All.Count > 0) return;
            All.Add(Make("U1", "Участок 1"));
            Index = 0;
        }

        public static void Reset()
        {
            All.Clear();
            Index = 0;
            All.Add(Make("U1", "Участок 1"));
            InsertTemplate = null;
        }

        static NvkSite Make(string id, string name)
        {
            return new NvkSite { Id = id ?? "U1", Name = name ?? "Участок 1", Pipes = "" };
        }

        public static List<SiteRec> Recs()
        {
            var r = new List<SiteRec>(All.Count);
            for (int i = 0; i < All.Count; i++)
            {
                var s = All[i];
                r.Add(new SiteRec(s.Id, s.Name, s.Pipes));
            }
            return r;
        }

        public static void PutInto(IDictionary<string, string> map)
        {
            if (map == null) return;
            map["SITES"] = SitePack.Join(Recs());
            map["SITE"] = CurrentId ?? "";
        }

        public static void TakeFrom(Dictionary<string, string> map, Database db)
        {
            string packed = "";
            string active = "";
            bool sitesKey = map != null && map.ContainsKey("SITES");
            if (map != null)
            {
                map.TryGetValue("SITES", out packed);
                map.TryGetValue("SITE", out active);
            }
            string packedChild = "";
            List<SiteRec> stored = null;
            if (db != null)
                stored = NvkNod.ListStoredSites(db, out packedChild);
            var recs = SitePack.Prefer(
                SitePack.Split(packedChild).Count > SitePack.Split(packed).Count
                    ? packedChild
                    : packed,
                stored,
                Recs());
            if (recs.Count == 0)
            {
                if (SitePack.ExplicitEmpty(packed, stored, sitesKey)
                    && SitePack.Split(packedChild).Count == 0)
                {
                    All.Clear();
                    Index = 0;
                    return;
                }
                if (All.Count > 1) return;
                string seg = Get(map, "SEG");
                string pipes = Get(map, "PIPES");
                string id = string.IsNullOrEmpty(seg) ? "U1" : seg;
                var one = Make(id, "Участок 1");
                one.Pipes = pipes ?? "";
                one.State = Clone(map);
                All.Clear();
                All.Add(one);
                Index = 0;
                return;
            }
            if (SitePack.Same(recs, Recs()))
            {
                int keep = IndexOfId(recs, active);
                if (keep >= 0) Index = keep;
                BindPipes(db);
                return;
            }

            var prev = new Dictionary<string, NvkSite>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < All.Count; i++)
            {
                var old = All[i];
                if (old != null && !string.IsNullOrEmpty(old.Id) && !prev.ContainsKey(old.Id))
                    prev[old.Id] = old;
            }
            string prevId = All.Count > 0 ? CurrentId : "";

            All.Clear();
            int want = 0;
            for (int i = 0; i < recs.Count; i++)
            {
                var rec = recs[i];
                var s = Make(rec.Id, rec.Name);
                s.Pipes = rec.Pipes ?? "";
                var storedMap = db != null
                    ? NvkNod.ReadKey(db, "S_" + NvkNod.SegKeyPublic(rec.Id))
                    : null;
                if (storedMap != null && storedMap.Count > 0) s.State = storedMap;
                else if (string.Equals(rec.Id, active, StringComparison.OrdinalIgnoreCase))
                    s.State = Clone(map);
                NvkSite old;
                if (prev.TryGetValue(s.Id, out old) && old != null)
                {
                    s.Runs = old.Runs;
                    if ((s.State == null || s.State.Count == 0) && old.State != null)
                        s.State = old.State;
                    if (string.IsNullOrEmpty(s.Pipes)) s.Pipes = old.Pipes ?? "";
                    if (!string.IsNullOrEmpty(old.Name)
                        && (string.IsNullOrEmpty(s.Name) || s.Name == s.Id))
                        s.Name = old.Name;
                }
                All.Add(s);
                if (!string.IsNullOrEmpty(active)
                    && string.Equals(rec.Id, active, StringComparison.OrdinalIgnoreCase))
                    want = i;
            }
            Index = want;
            var cur = Current;
            if (cur != null && cur.Runs != null && cur.Runs.Count > 0)
                NvkSession.SetRuns(cur.Runs);
            else if (!string.Equals(cur != null ? cur.Id : "", prevId, StringComparison.OrdinalIgnoreCase))
            {
                NvkSession.Last = null;
                NvkSession.Runs = new List<DomainResult>();
            }
            BindPipes(db);
            try
            {
                NvkLog.Write("[НВК] участки из NOD " + All.Count.ToString()
                    + "  активный «" + (cur != null ? cur.Name : "") + "»");
            }
            catch { }
        }

        public static void PersistOthers(Database db)
        {
            if (db == null) return;
            for (int i = 0; i < All.Count; i++)
            {
                if (i == Index) continue;
                var s = All[i];
                if (s == null || string.IsNullOrEmpty(s.Id)) continue;
                var m = Clone(s.State);
                m["SEG"] = s.Id;
                m["PIPES"] = s.Pipes ?? "";
                m["NAME"] = s.Name ?? "";
                PutInto(m);
                NvkNod.WriteSite(db, s.Id, m);
            }
        }

        static void BindPipes(Database db)
        {
            var cur = Current;
            if (db != null && cur != null && !string.IsNullOrEmpty(cur.Pipes))
                NvkSession.LastPipes = NvkNod.PipesFromHandles(db, cur.Pipes);
            else if (cur != null && string.IsNullOrEmpty(cur.Pipes))
                NvkSession.LastPipes = new List<ObjectId>();
        }

        static int IndexOfId(IList<SiteRec> recs, string id)
        {
            if (recs == null || string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < recs.Count; i++)
            {
                if (recs[i] != null
                    && string.Equals(recs[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        public static void Capture()
        {
            if (All.Count == 0) return;
            var s = Current;
            if (s == null) return;
            var map = NvkUiState.Serialize();
            NvkNod.CaptureLayout(map);
            PutInto(map);
            s.State = map;
            s.Pipes = NvkNod.HandlesOf(NvkSession.LastPipes);
            map["PIPES"] = s.Pipes ?? "";
            map["SEG"] = s.Id ?? "";
            map["NAME"] = s.Name ?? "";
            s.Runs = CopyRuns(NvkSession.AllRuns());
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc != null) NvkNod.WriteSite(doc.Database, s.Id, map);
        }

        public static NvkSite ById(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i < All.Count; i++)
            {
                var s = All[i];
                if (s != null && string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase))
                    return s;
            }
            return null;
        }

        /// <summary>Домены всех участков по порядку списка. Не подменяет Current.Runs.</summary>
        public static List<DomainResult> JoinedRuns()
        {
            var r = new List<DomainResult>();
            for (int i = 0; i < All.Count; i++)
            {
                var s = All[i];
                if (s == null || s.Runs == null) continue;
                for (int j = 0; j < s.Runs.Count; j++)
                    if (s.Runs[j] != null) r.Add(s.Runs[j]);
            }
            return r;
        }

        /// <summary>Сколько сечений у участков перед текущим (сквозная нумерация).</summary>
        public static int GeomOffset()
        {
            if (!NvkUiState.VolJoinSites) return 0;
            int n = 0;
            int cur = Index;
            for (int i = 0; i < cur && i < All.Count; i++)
                n += GeomCount(All[i]);
            return n;
        }

        /// <summary>Сколько точек отбора у участков перед текущим (сквозные Тn).</summary>
        public static int SampleOffset()
        {
            if (!NvkUiState.VolJoinSites) return 0;
            int n = 0;
            int cur = Index;
            for (int i = 0; i < cur && i < All.Count; i++)
            {
                var s = All[i];
                if (s == null || s.Runs == null) continue;
                foreach (var run in s.Runs)
                {
                    if (run == null || run.Chain == null) continue;
                    var cfg = run.Cfg ?? new SectionConfig();
                    if (!cfg.PlanEn) continue;
                    n += PlanPoints.Samples(run.Chain, cfg, run.PlanTargets, run.PlanLatOffs, 1).Count;
                }
            }
            return n;
        }

        static int GeomCount(NvkSite s)
        {
            int n = 0;
            if (s == null || s.Runs == null) return 0;
            foreach (var r in s.Runs)
                if (r != null && r.Geoms != null) n += r.Geoms.Count;
            return n;
        }

        public static void Apply(NvkSite s, Database db)
        {
            if (s == null) return;
            bool join = NvkUiState.VolJoinSites;
            if (s.State != null && s.State.Count > 0)
            {
                NvkUiState.FromMap(s.State);
                NvkUiState.VolJoinSites = join;
                if (db != null) NvkNod.ApplyLayout(db, s.State);
            }
            if (db != null && !string.IsNullOrEmpty(s.Pipes))
                NvkSession.LastPipes = NvkNod.PipesFromHandles(db, s.Pipes);
            else if (string.IsNullOrEmpty(s.Pipes))
                NvkSession.LastPipes = new List<ObjectId>();
            if (s.Runs != null && s.Runs.Count > 0)
                NvkSession.SetRuns(s.Runs);
            else
            {
                NvkSession.Last = null;
                NvkSession.Runs = new List<DomainResult>();
            }
        }

        public static void RememberPipes()
        {
            if (All.Count == 0 || Current == null) return;
            Current.Pipes = NvkNod.HandlesOf(NvkSession.LastPipes);
        }

        public static void AttachRuns(List<DomainResult> runs)
        {
            EnsureOne();
            Current.Runs = CopyRuns(runs);
            Current.Pipes = NvkNod.HandlesOf(NvkSession.LastPipes);
            ApplyNameFromRuns(Current);
        }

        public static void RefreshNameFromPipes(Database db)
        {
            if (All.Count == 0 || Current == null) return;
            if (db == null) return;
            var pipes = NvkSession.LastPipes;
            if (pipes == null || pipes.Count == 0) return;
            try
            {
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var segs = new List<PipeSeg>();
                    foreach (var id in pipes)
                    {
                        if (id.IsNull || !id.IsValid || id.IsErased) continue;
                        var pipe = tr.GetObject(id, OpenMode.ForRead) as Autodesk.Civil.DatabaseServices.Pipe;
                        if (pipe != null) segs.Add(PipeReader.Read(tr, pipe));
                    }
                    tr.Commit();
                    string name = SiteTitle.FromChains(Chain.Components(segs), false);
                    if (!string.IsNullOrEmpty(name))
                        Current.Name = name;
                }
            }
            catch (Exc) { }
        }

        static void ApplyNameFromRuns(NvkSite s)
        {
            if (s == null || s.Runs == null) return;
            var chains = new List<Chain>();
            for (int i = 0; i < s.Runs.Count; i++)
            {
                var r = s.Runs[i];
                if (r != null && r.Chain != null) chains.Add(r.Chain);
            }
            string name = SiteTitle.FromChains(chains, false);
            if (!string.IsNullOrEmpty(name))
                s.Name = name;
        }

        public static void Select(int i)
        {
            if (All.Count == 0) return;
            if (i < 0 || i >= All.Count || i == Index) return;
            NvkPalette.Flush();
            Capture();
            Index = i;
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            Apply(Current, doc != null ? doc.Database : null);
            NvkPipeline.SaveNod();
            NvkPalette.Reload();
        }

        public static void RememberInsertTemplate()
        {
            var t = FromSession();
            if (t != null && t.Any)
                InsertTemplate = t;
        }

        public static void ClearInsertTemplate()
        {
            InsertTemplate = null;
        }

        public static SiteLayout FromSession()
        {
            var t = new SiteLayout();
            if (NvkSession.CsInsHas) t.SetCs(NvkSession.CsIns.X, NvkSession.CsIns.Y);
            if (NvkSession.EpInsHas) t.SetEp(NvkSession.EpIns.X, NvkSession.EpIns.Y);
            if (NvkSession.VolInsHas) t.SetVol(NvkSession.VolIns.X, NvkSession.VolIns.Y);
            for (int i = 0; i < 5; i++)
            {
                if (NvkSession.CsHas != null && NvkSession.CsHas[i])
                    t.SetCsLvl(i, NvkSession.CsLvl[i].X, NvkSession.CsLvl[i].Y);
                if (NvkSession.EpHas != null && NvkSession.EpHas[i])
                    t.SetEpLvl(i, NvkSession.EpLvl[i].X, NvkSession.EpLvl[i].Y);
            }
            t.Cols = NvkUiState.CsCols;
            t.ResolveOrigin();
            return t;
        }

        public static void ToSession(SiteLayout t)
        {
            if (t == null) return;
            if (t.HasCs)
            {
                NvkSession.CsIns = new Autodesk.AutoCAD.Geometry.Point3d(t.CsX, t.CsY, 0.0);
                NvkSession.CsInsHas = true;
            }
            if (t.HasEp)
            {
                NvkSession.EpIns = new Autodesk.AutoCAD.Geometry.Point3d(t.EpX, t.EpY, 0.0);
                NvkSession.EpInsHas = true;
            }
            if (t.HasVol)
            {
                NvkSession.VolIns = new Autodesk.AutoCAD.Geometry.Point3d(t.VolX, t.VolY, 0.0);
                NvkSession.VolInsHas = true;
            }
            for (int i = 0; i < 5; i++)
            {
                if (t.CsL[i])
                {
                    NvkSession.CsLvl[i] = new Autodesk.AutoCAD.Geometry.Point3d(t.CsLx[i], t.CsLy[i], 0.0);
                    NvkSession.CsHas[i] = true;
                }
                if (t.EpL[i])
                {
                    NvkSession.EpLvl[i] = new Autodesk.AutoCAD.Geometry.Point3d(t.EpLx[i], t.EpLy[i], 0.0);
                    NvkSession.EpHas[i] = true;
                }
            }
            if (t.Cols > 0)
            {
                NvkUiState.CsCols = t.Cols;
                NvkSession.CsCols = t.Cols;
            }
        }

        /// <summary>Вставка по точке: раскладка шаблона или NOD 43-44-46 по умолчанию.</summary>
        public static bool PlaceInsertsAt(double x, double y)
        {
            var src = InsertTemplate;
            if (src == null || !src.Any) src = SiteLayout.NodDefault();
            var at = src.At(x, y);
            ToSession(at);
            return at.Any;
        }

        public static void AddFromCommand()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            NvkPalette.Flush();
            if (All.Count > 0) Capture();
            RememberInsertTemplate();
            var recs = Recs();
            var n = Make(SitePack.NextId(recs), SitePack.NextName(recs));
            Dictionary<string, string> src = null;
            if (All.Count > 0 && Current != null) src = Current.State;
            else
            {
                src = NvkUiState.Serialize();
                NvkNod.CaptureLayout(src);
            }
            n.State = FreshClone(src);
            n.State["SEG"] = n.Id;
            All.Add(n);
            Index = All.Count - 1;
            Apply(n, doc.Database);
            NvkPalette.Reload();
            ed.WriteMessage("\n[НВК] участок «" + n.Name + "». Выбери трубы.");
            NvkPipeline.StageInput(true);
            RememberPipes();
            NvkPipeline.SaveNod();
            NvkPalette.Reload();
        }

        public static void RemoveFromCommand()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            NvkPalette.Flush();
            if (All.Count == 0 || Current == null)
            {
                NvkPalette.SetStatus("Участков нет");
                return;
            }
            var gone = Current;
            string id = gone.Id;
            string name = gone.Name;
            bool last = All.Count <= 1;
            try
            {
                using (doc.LockDocument())
                using (var tr = doc.TransactionManager.StartTransaction())
                {
                    NvkClean.EraseSeg(doc.Database, tr, id);
                    tr.Commit();
                }
            }
            catch (Exc ex)
            {
                doc.Editor.WriteMessage("\n[НВК] очистка участка: " + ex.Message);
            }
            if (last)
                NvkNod.DeleteSiteKeys(doc.Database);
            else
                NvkNod.DeleteKey(doc.Database, "S_" + NvkNod.SegKeyPublic(id));
            All.RemoveAt(Index);
            if (All.Count == 0)
            {
                Index = 0;
                ClearWork();
            }
            else
            {
                if (Index >= All.Count) Index = All.Count - 1;
                Apply(Current, doc.Database);
            }
            NvkPipeline.SaveNod();
            NvkPalette.Reload();
            doc.Editor.WriteMessage("\n[НВК] удалён «" + name + "»");
            NvkPalette.SetStatus(All.Count == 0 ? "Участков нет" : "Удалён " + name);
        }

        static void ClearWork()
        {
            NvkSession.LastPipes = new List<ObjectId>();
            NvkSession.Last = null;
            NvkSession.Runs = new List<DomainResult>();
            NvkSession.CacheScatter = null;
            NvkSession.CacheScatter2 = null;
            NvkSession.CacheScatter3 = null;
            NvkSession.CacheScatter4 = null;
            NvkSession.CacheScatter5 = null;
            NvkSession.CacheLatOff = null;
            NvkSession.CachePlanTgt = null;
            NvkSession.CachePlanLat = null;
            NvkSession.CachePlanLdr = "";
            NvkUiState.Zones = "";
        }

        static Dictionary<string, string> FreshClone(Dictionary<string, string> src)
        {
            var d = Clone(src);
            if (d == null) d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            d["PIPES"] = "";
            d["SEG"] = "";
            d["ZONES"] = "";
            d["SCATTER"] = "";
            d["SCATTER2"] = "";
            d["SCATTER3"] = "";
            d["SCATTER4"] = "";
            d["SCATTER5"] = "";
            d["LATOFF"] = "";
            d["PLAN_TGT"] = "";
            d["PLAN_LAT"] = "";
            d["PLAN_LDR"] = "";
            d["CS_X"] = "";
            d["CS_Y"] = "";
            d["EP_X"] = "";
            d["EP_Y"] = "";
            d["VOL_X"] = "";
            d["VOL_Y"] = "";
            d["EP_LVLS"] = "";
            d["CS_LVLS"] = "";
            return d;
        }

        static Dictionary<string, string> Clone(Dictionary<string, string> src)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (src == null) return d;
            foreach (var kv in src) d[kv.Key] = kv.Value;
            return d;
        }

        static List<DomainResult> CopyRuns(List<DomainResult> src)
        {
            var r = new List<DomainResult>();
            if (src == null) return r;
            for (int i = 0; i < src.Count; i++)
                if (src[i] != null) r.Add(src[i]);
            return r;
        }

        static string Get(Dictionary<string, string> map, string key)
        {
            if (map == null) return "";
            string v;
            return map.TryGetValue(key, out v) ? v : "";
        }
    }
}
