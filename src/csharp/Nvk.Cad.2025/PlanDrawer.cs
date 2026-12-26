using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Nvk.Core;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcadColor = Autodesk.AutoCAD.Colors.Color;
using Exc = System.Exception;

namespace Nvk.Cad
{
    static class PlanDrawer
    {
        const string Layer = "NVK-PLAN";
        static readonly string[] LeaderLayers =
        {
            Layer, PlanView.LayerMh, PlanView.LayerSamp, PlanView.LayerSit
        };
        static readonly string[] EraseLayers =
        {
            Layer, PlanView.LayerMh, PlanView.LayerSamp, PlanView.LayerSit, PlanView.LayerDim
        };
        static readonly string[] PlanWinLayers =
        {
            Layer, PlanView.LayerMh, PlanView.LayerDim
        };

        public static string Draw(Database db, Transaction tr)
        {
            var runs = NvkSession.PlanRuns();
            bool any = false, anyPlan = false;
            foreach (var r in runs)
            {
                if (r == null || r.Chain == null) continue;
                any = true;
                if (r.Cfg == null || r.Cfg.PlanEn) anyPlan = true;
            }
            if (!any)
                return "[НВК] PLAN: нет домена.";
            var cfg0 = (NvkSession.Last != null ? NvkSession.Last.Cfg : null) ?? new SectionConfig();
            if (!anyPlan)
                return "[НВК] PLAN: выкл. (plan_en)";
            EnsureLayer(db, tr, Layer, 1);
            EnsureLayer(db, tr, PlanView.LayerMh, 7);
            EnsureLayer(db, tr, PlanView.LayerDim, 7);
            EnsureLayer(db, tr, PlanView.LayerSamp, 3);
            EnsureLayer(db, tr, PlanView.LayerSit, 5);
            NvkAnno.CaptureDim(db, tr);
            var poses = LeaderPoses.Parse(NvkSession.CachePlanLdr);
            var live = NvkLeader.Collect(db, tr, LeaderLayers);
            LeaderPoses.Overlay(poses, live);
            int nLiveArr = 0;
            foreach (var kv in live)
                if (kv.Value != null && kv.Value.HasArrow) nLiveArr++;
            NvkLog.Write("[НВК] PLAN выноски из чертежа " + live.Count.ToString(CultureInfo.InvariantCulture)
                + "  стрелок " + nLiveArr.ToString(CultureInfo.InvariantCulture));
            LoadKept(db, tr);
            LoadDims(db, tr);
            EraseLayer(db, tr, EraseLayers);
            NvkLeader.LogStyle(db, tr);
            double planDeg = NvkUiState.PlanRotDeg;

            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

            int nLead = 0, nMh = 0, nRun = 0;
            var keep = NvkSession.Last;
            foreach (var last in runs)
            {
                if (last == null || last.Chain == null) continue;
                var cfg = last.Cfg ?? cfg0;
                if (last.Cfg != null && !last.Cfg.PlanEn) continue;
                NvkSession.Last = last;
                nRun++;
                var axis = PlanGeom.Axis(last.Chain);
                AddPline(ms, tr, axis, false, 1, 0);
                var trench = TrenchByOffset(last.Chain, cfg);
                AddPline(ms, tr, trench, true, 5, 30);
                DrawSituation(ms, tr, axis, poses, nRun);

                if (cfg.PlanEn)
                {
                    var samples = PlanPoints.Samples(last.Chain, cfg, last.PlanTargets, last.PlanLatOffs, nLead + 1);
                    foreach (var p in samples)
                    {
                        nLead++;
                        PlaceLeader(ms, tr, poses, p.X, p.Y, p.Tx, p.Ty, p.Name,
                            PlanView.LayerSamp, planDeg, false, "SAMP:" + p.Name);
                    }
                }

                foreach (var s in last.Chain.Segs)
                {
                    if (s.StartR > 0.05)
                        AddCircle(ms, tr, s.X0, s.Y0, s.StartR);
                    if (!string.IsNullOrEmpty(s.StartName))
                    {
                        AddMhLeader(ms, tr, s, true, poses, planDeg);
                        nMh++;
                    }
                }
                var lastSeg = last.Chain.Segs[last.Chain.Segs.Count - 1];
                if (lastSeg.EndR > 0.05)
                    AddCircle(ms, tr, lastSeg.X1, lastSeg.Y1, lastSeg.EndR);
                if (!string.IsNullOrEmpty(lastSeg.EndName))
                {
                    AddMhLeader(ms, tr, lastSeg, false, poses, planDeg);
                    nMh++;
                }
                AddMhSpanDims(ms, tr, last.Chain);
            }
            DropSpareLeaders(tr);
            DropSpareDims(tr);
            if (keep != null) NvkSession.Last = keep;
            NvkSession.CachePlanLdr = LeaderPoses.Format(poses);
            NvkLeader.LogCounts();
            int nArr = 0;
            foreach (var kv in poses)
                if (kv.Value != null && kv.Value.HasArrow) nArr++;
            NvkLog.Write("[НВК] PLAN выноски сохранены " + poses.Count.ToString(CultureInfo.InvariantCulture)
                + "  стрелок " + nArr.ToString(CultureInfo.InvariantCulture));

            RecordPlanWin(db, tr);
            return "[НВК] PLAN: участков " + nRun
                 + "  ось + траншея + предъявляемый участок"
                 + "  колодцев " + nMh + "  проб " + nLead;
        }

        static void RecordPlanWin(Database db, Transaction tr)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            bool any = false;
            double x0 = 0, y0 = 0, x1 = 0, y1 = 0;
            foreach (ObjectId id in ms)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (!LayerIn(ent.Layer, PlanWinLayers))
                    continue;
                Extents3d ext;
                try { ext = ent.GeometricExtents; }
                catch { continue; }
                if (!any)
                {
                    x0 = ext.MinPoint.X; y0 = ext.MinPoint.Y;
                    x1 = ext.MaxPoint.X; y1 = ext.MaxPoint.Y;
                    any = true;
                }
                else
                {
                    if (ext.MinPoint.X < x0) x0 = ext.MinPoint.X;
                    if (ext.MinPoint.Y < y0) y0 = ext.MinPoint.Y;
                    if (ext.MaxPoint.X > x1) x1 = ext.MaxPoint.X;
                    if (ext.MaxPoint.Y > y1) y1 = ext.MaxPoint.Y;
                }
            }
            if (!any || x1 <= x0 || y1 <= y0) return;
            NvkSession.AddPlanWin(x0, y0, x1, y1);
            NvkLog.Write("[НВК] PLAN окно L=" + x0.ToString("0.0", CultureInfo.InvariantCulture)
                + " R=" + x1.ToString("0.0", CultureInfo.InvariantCulture)
                + " B=" + y0.ToString("0.0", CultureInfo.InvariantCulture)
                + " T=" + y1.ToString("0.0", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// Контур траншеи как AutoCAD OFFSET оси (GetOffsetCurves), иначе miter OffsetPolyVar.
        /// OFFSET не ставит треугольник через ось на изломе.
        /// </summary>
        static List<PlanPt> TrenchByOffset(Chain chain, SectionConfig cfg)
        {
            var fallback = PlanGeom.TrenchClosed(chain, cfg);
            var axis = PlanGeom.Axis(chain);
            if (axis.Count < 2 || chain == null || chain.Segs.Count == 0)
                return fallback;
            JointType joint = cfg != null ? cfg.Joint : JointType.Socket;
            double hwL = cfg != null ? cfg.BottomLeft(chain.Segs[0].Diam) : TrenchWidth.For(chain.Segs[0].Diam, joint) * 0.5;
            double hwR = cfg != null ? cfg.BottomRight(chain.Segs[0].Diam) : hwL;
            bool uniform = true;
            for (int i = 1; i < chain.Segs.Count; i++)
            {
                double l = cfg != null ? cfg.BottomLeft(chain.Segs[i].Diam) : TrenchWidth.For(chain.Segs[i].Diam, joint) * 0.5;
                double r = cfg != null ? cfg.BottomRight(chain.Segs[i].Diam) : l;
                if (Math.Abs(l - hwL) > 0.02 || Math.Abs(r - hwR) > 0.02) { uniform = false; break; }
                hwL = 0.5 * (hwL + l);
                hwR = 0.5 * (hwR + r);
            }
            if (!uniform || hwL < 1e-6 || hwR < 1e-6)
                return fallback;
            var acad = OffsetClosed(axis, hwL, hwR);
            return acad.Count >= 4 ? acad : fallback;
        }

        static List<PlanPt> OffsetClosed(List<PlanPt> axis, double hwL, double hwR)
        {
            var empty = new List<PlanPt>();
            Polyline pl = null;
            DBObjectCollection leftC = null, rightC = null;
            try
            {
                pl = new Polyline(axis.Count);
                for (int i = 0; i < axis.Count; i++)
                    pl.AddVertexAt(i, new Point2d(axis[i].X, axis[i].Y), 0, 0, 0);
                leftC = pl.GetOffsetCurves(hwL);
                rightC = pl.GetOffsetCurves(-hwR);
                var left = PtsFromCurves(leftC);
                var right = PtsFromCurves(rightC);
                if (left.Count < 2 || right.Count < 2) return empty;
                var closed = new List<PlanPt>(left.Count + right.Count);
                closed.AddRange(left);
                for (int i = right.Count - 1; i >= 0; i--)
                    closed.Add(right[i]);
                return closed;
            }
            catch
            {
                return empty;
            }
            finally
            {
                DisposeCol(leftC);
                DisposeCol(rightC);
                if (pl != null) pl.Dispose();
            }
        }

        static List<PlanPt> PtsFromCurves(DBObjectCollection col)
        {
            var pts = new List<PlanPt>();
            if (col == null) return pts;
            foreach (DBObject obj in col)
            {
                var poly = obj as Polyline;
                if (poly != null)
                {
                    AddPoly(pts, poly);
                    continue;
                }
                var arc = obj as Arc;
                if (arc != null)
                {
                    AddArc(pts, arc);
                    continue;
                }
                var c = obj as Curve;
                if (c == null) continue;
                try
                {
                    var sp = c.StartPoint;
                    AddUnique(pts, sp.X, sp.Y);
                    var ep = c.EndPoint;
                    AddUnique(pts, ep.X, ep.Y);
                }
                catch { }
            }
            return pts;
        }

        static void AddPoly(List<PlanPt> pts, Polyline poly)
        {
            int n = poly.NumberOfVertices;
            if (n < 1) return;
            int last = poly.Closed ? n : n - 1;
            for (int i = 0; i < n; i++)
            {
                var p = poly.GetPoint2dAt(i);
                AddUnique(pts, p.X, p.Y);
                if (i >= last) continue;
                double bulge = 0.0;
                try { bulge = poly.GetBulgeAt(i); } catch { }
                if (Math.Abs(bulge) < 1e-6) continue;
                int j = i + 1;
                if (j >= n) j = 0;
                var q = poly.GetPoint2dAt(j);
                AddBulge(pts, p, q, bulge);
            }
        }

        static void AddBulge(List<PlanPt> pts, Point2d p, Point2d q, double bulge)
        {
            double dx = q.X - p.X, dy = q.Y - p.Y;
            double chord = Math.Sqrt(dx * dx + dy * dy);
            if (chord < 1e-9) return;
            double ang = 4.0 * Math.Atan(bulge);
            double r = chord * (1.0 + bulge * bulge) / (4.0 * Math.Abs(bulge));
            double half = 0.5 * chord;
            double d = Math.Sqrt(Math.Max(0.0, r * r - half * half));
            if (Math.Abs(bulge) > 1.0) d = -d;
            double s = bulge > 0.0 ? 1.0 : -1.0;
            double cx = 0.5 * (p.X + q.X) + s * (-dy / chord) * d;
            double cy = 0.5 * (p.Y + q.Y) + s * (dx / chord) * d;
            r = Math.Sqrt((p.X - cx) * (p.X - cx) + (p.Y - cy) * (p.Y - cy));
            if (r < 1e-9) return;
            double a0 = Math.Atan2(p.Y - cy, p.X - cx);
            int segs = (int)Math.Ceiling(Math.Abs(ang) / (Math.PI / 12.0));
            if (segs < 2) segs = 2;
            for (int k = 1; k < segs; k++)
            {
                double a = a0 + ang * k / segs;
                AddUnique(pts, cx + r * Math.Cos(a), cy + r * Math.Sin(a));
            }
        }

        static void AddArc(List<PlanPt> pts, Arc arc)
        {
            double a0 = arc.StartAngle;
            double sweep = arc.EndAngle - a0;
            while (sweep <= 0.0) sweep += 2.0 * Math.PI;
            int segs = (int)Math.Ceiling(sweep / (Math.PI / 12.0));
            if (segs < 2) segs = 2;
            double r = arc.Radius;
            var c = arc.Center;
            AddUnique(pts, arc.StartPoint.X, arc.StartPoint.Y);
            for (int k = 1; k < segs; k++)
            {
                double a = a0 + sweep * k / segs;
                AddUnique(pts, c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
            }
            AddUnique(pts, arc.EndPoint.X, arc.EndPoint.Y);
        }

        static void DisposeCol(DBObjectCollection col)
        {
            if (col == null) return;
            foreach (DBObject obj in col)
            {
                try { obj.Dispose(); } catch { }
            }
            try { col.Dispose(); } catch { }
        }

        /// <summary>
        /// Коридор ±SitHalfM: ось за крайние колодцы, OFFSET.
        /// Вершины OFFSET как есть, потом прореживание коллинеарных.
        /// </summary>
        static List<PlanPt> SituationByOffset(List<PlanPt> axis)
        {
            var src = PlanGeom.Simplify(axis, 0.05);
            if (src == null || src.Count < 2) src = axis;
            double half = SitHalf();
            src = PlanGeom.ExtendEnds(src, half);
            var fallback = PlanGeom.SimplifyClosed(
                PlanGeom.SituationClosed(src, half), PlanGeom.SitSimplifyM);
            object oldGap = null;
            try
            {
                oldGap = AcadApp.GetSystemVariable("OFFSETGAPTYPE");
                AcadApp.SetSystemVariable("OFFSETGAPTYPE", 0);
            }
            catch { }
            try
            {
                var acad = OffsetClosed(src, half, half);
                if (acad.Count < 4) return fallback;
                var thin = PlanGeom.SimplifyClosed(acad, PlanGeom.SitSimplifyM);
                return thin.Count >= 4 ? thin : acad;
            }
            finally
            {
                if (oldGap != null)
                {
                    try { AcadApp.SetSystemVariable("OFFSETGAPTYPE", oldGap); }
                    catch { }
                }
            }
        }

        static void AddUnique(List<PlanPt> pts, double x, double y)
        {
            if (pts.Count > 0)
            {
                var last = pts[pts.Count - 1];
                double dx = last.X - x, dy = last.Y - y;
                if (dx * dx + dy * dy < 1e-8) return;
            }
            pts.Add(new PlanPt(x, y));
        }

        static void DrawSituation(BlockTableRecord ms, Transaction tr, List<PlanPt> axis,
            Dictionary<string, LeaderPose> poses, int nRun)
        {
            var sit = SituationByOffset(axis);
            if (sit.Count >= 3)
            {
                ObjectId loop = AddPline(ms, tr, sit, true, 5, 0, PlanView.LayerSit);
                HatchSituation(ms, tr, loop, sit);
            }
            PlanPt arrow, text;
            if (!PlanGeom.SituationLeader(axis, PlanGeom.SitArrowM, PlanGeom.SitTextM, out arrow, out text))
                return;
            string key = PlanView.SitLabel;
            if (nRun > 1)
                key = PlanView.SitLabel + " " + nRun.ToString(CultureInfo.InvariantCulture);
            PlaceLeader(ms, tr, poses, arrow.X, arrow.Y, text.X, text.Y, key, PlanView.LayerSit, 0.0, true,
                "SIT:" + nRun.ToString(CultureInfo.InvariantCulture));
        }

        static void HatchSituation(BlockTableRecord ms, Transaction tr, ObjectId loop, List<PlanPt> sit)
        {
            if (sit == null || sit.Count < 3) return;
            try
            {
                var h = new Hatch();
                h.SetDatabaseDefaults();
                h.Layer = PlanView.LayerSit;
                h.Color = Aci(5);
                h.HatchStyle = HatchStyle.Ignore;
                ms.AppendEntity(h);
                tr.AddNewlyCreatedDBObject(h, true);
                NvkAnno.HatchStart(h);
                h.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31");
                h.PatternScale = PlanGeom.SituationHatchScale(DimScale());
                h.Associative = false;
                var verts = new Point2dCollection();
                var bulges = new DoubleCollection();
                for (int i = 0; i < sit.Count; i++)
                {
                    verts.Add(new Point2d(sit[i].X, sit[i].Y));
                    bulges.Add(0.0);
                }
                h.AppendLoop(HatchLoopTypes.External, verts, bulges);
                h.EvaluateHatch(true);
                NvkAnno.HatchEnd(h);
                NvkTag.Stamp(tr, h);
                if (!loop.IsNull)
                {
                    var pl = tr.GetObject(loop, OpenMode.ForWrite) as Entity;
                    if (pl != null) NvkTag.Stamp(tr, pl);
                }
            }
            catch { }
        }

        static double DimScale()
        {
            try
            {
                var v = AcadApp.GetSystemVariable("DIMSCALE");
                if (v is double d) return d;
                return Convert.ToDouble(v, CultureInfo.InvariantCulture);
            }
            catch
            {
                return 1.0;
            }
        }

        static void AddCircle(BlockTableRecord ms, Transaction tr, double x, double y, double r)
        {
            var c = new Circle(new Point3d(x, y, 0.0), Vector3d.ZAxis, r);
            c.SetDatabaseDefaults();
            c.Layer = Layer;
            c.Color = Aci(7);
            ms.AppendEntity(c);
            tr.AddNewlyCreatedDBObject(c, true);
        }

        static double SitHalf()
        {
            return PlanGeom.ClampSitHalf(NvkUiState.SitHalfM);
        }

        static bool LayerIn(string layer, string[] layers)
        {
            if (string.IsNullOrEmpty(layer) || layers == null) return false;
            for (int i = 0; i < layers.Length; i++)
            {
                if (string.Equals(layer, layers[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static void AddMhLeader(BlockTableRecord ms, Transaction tr, PipeSeg s, bool atStart,
            Dictionary<string, LeaderPose> poses, double planDeg)
        {
            string raw = atStart ? s.StartName : s.EndName;
            if (string.IsNullOrEmpty(raw)) return;
            string name = SiteTitle.Label(raw, false);
            double x = atStart ? s.X0 : s.X1;
            double y = atStart ? s.Y0 : s.Y1;
            double r = atStart ? s.StartR : s.EndR;
            double off = (r > 0.05 ? r : 0.5) + 5.0;
            double tx, ty;
            PlanView.Offset(x, y, planDeg, off, out tx, out ty);
            string mark = "MH:" + (string.IsNullOrEmpty(s.Handle) ? "N:" + name : s.Handle)
                + ":" + (atStart ? "0" : "1");
            PlaceLeader(ms, tr, poses, x, y, tx, ty, name, PlanView.LayerMh, planDeg, true, mark);
        }

        static void PlaceLeader(BlockTableRecord ms, Transaction tr,
            Dictionary<string, LeaderPose> poses,
            double ax, double ay, double tx, double ty, string key, string layer, double planDeg,
            bool keepText, string mark)
        {
            if (KeepExisting(tr, mark, key, poses))
                return;
            double rot = PlanView.LeaderRotRad(planDeg);
            LeaderPose p;
            if (keepText && poses != null && poses.TryGetValue(key, out p) && p != null)
            {
                tx = p.X;
                ty = p.Y;
            }
            if (poses != null)
            {
                poses[key] = new LeaderPose
                {
                    Key = key, X = tx, Y = ty, Rot = rot,
                    Ax = ax, Ay = ay, HasArrow = true
                };
            }
            var ml = NvkLeader.Make(ms, tr, layer, ax, ay, tx, ty, key, rot);
            if (ml != null)
            {
                if (!string.IsNullOrEmpty(mark))
                    NvkTag.Put1000(tr, ml, "LDR=", mark);
                int anno = PlanView.LeaderAnnoN(layer, NvkUiState.VpScalePlan, NvkUiState.WellVpPlan);
                if (anno > 0) NvkLeader.PaperAt(ml, anno);
            }
        }

        sealed class KeptLdr
        {
            public ObjectId Id;
            public string Mark;
            public string Text;
        }

        static List<KeptLdr> _kept;

        static void LoadKept(Database db, Transaction tr)
        {
            _kept = new List<KeptLdr>();
            if (db == null || tr == null) return;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                var ml = tr.GetObject(id, OpenMode.ForRead) as MLeader;
                if (ml == null || ml.IsErased) continue;
                if (!LayerIn(ml.Layer, LeaderLayers)) continue;
                if (!NvkTag.Matches(ml, NvkSites.CurrentId)) continue;
                _kept.Add(new KeptLdr
                {
                    Id = id,
                    Mark = NvkTag.Get1000(ml, "LDR="),
                    Text = NvkLeader.PlainOf(ml)
                });
            }
            NvkLog.Write("[НВК] PLAN выноски оставляем " + _kept.Count.ToString(CultureInfo.InvariantCulture));
        }

        static bool KeepExisting(Transaction tr, string mark, string text, Dictionary<string, LeaderPose> poses)
        {
            if (_kept == null || _kept.Count == 0 || tr == null) return false;
            var marks = new string[_kept.Count];
            var texts = new string[_kept.Count];
            for (int i = 0; i < _kept.Count; i++)
            {
                if (_kept[i] == null) continue;
                marks[i] = _kept[i].Mark;
                texts[i] = _kept[i].Text;
            }
            int idx = LeaderPoses.FindKept(marks, texts, mark, text);
            if (idx < 0) idx = UniqueText(texts, text);
            if (idx < 0) return false;
            var hit = _kept[idx];
            _kept[idx] = null;
            var ml = tr.GetObject(hit.Id, OpenMode.ForWrite) as MLeader;
            if (ml == null || ml.IsErased) return false;
            NvkLeader.SetContents(ml, text);
            if (!string.IsNullOrEmpty(mark))
                NvkTag.Put1000(tr, ml, "LDR=", mark);
            var pose = NvkLeader.PoseOf(ml);
            if (poses != null && pose != null && !string.IsNullOrEmpty(text))
            {
                pose.Key = text;
                poses[text] = pose;
            }
            return true;
        }

        static int UniqueText(string[] texts, string text)
        {
            if (texts == null || string.IsNullOrEmpty(text)) return -1;
            int hit = -1;
            for (int i = 0; i < texts.Length; i++)
            {
                if (string.IsNullOrEmpty(texts[i])) continue;
                if (!string.Equals(texts[i], text, StringComparison.OrdinalIgnoreCase)) continue;
                if (hit >= 0) return -1;
                hit = i;
            }
            return hit;
        }

        static void DropSpareLeaders(Transaction tr)
        {
            if (_kept == null || tr == null) return;
            int n = 0;
            for (int i = 0; i < _kept.Count; i++)
            {
                var k = _kept[i];
                if (k == null || string.IsNullOrEmpty(k.Mark)) continue;
                try
                {
                    var ent = tr.GetObject(k.Id, OpenMode.ForWrite) as Entity;
                    if (ent == null || ent.IsErased) continue;
                    ent.Erase();
                    n++;
                }
                catch (Exc) { }
            }
            if (n > 0)
                NvkLog.Write("[НВК] PLAN лишние выноски " + n.ToString(CultureInfo.InvariantCulture));
        }

        sealed class KeptDim
        {
            public ObjectId Id;
            public string Mark;
            public double X1, Y1, X2, Y2;
            public bool Used;
        }

        static List<KeptDim> _dims;

        static void LoadDims(Database db, Transaction tr)
        {
            _dims = new List<KeptDim>();
            if (db == null || tr == null) return;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                var dim = tr.GetObject(id, OpenMode.ForRead) as AlignedDimension;
                if (dim == null || dim.IsErased) continue;
                if (!string.Equals(dim.Layer, PlanView.LayerDim, StringComparison.OrdinalIgnoreCase)) continue;
                if (!NvkTag.Matches(dim, NvkSites.CurrentId)) continue;
                _dims.Add(new KeptDim
                {
                    Id = id,
                    Mark = NvkTag.Get1000(dim, "DIM=") ?? "",
                    X1 = dim.XLine1Point.X,
                    Y1 = dim.XLine1Point.Y,
                    X2 = dim.XLine2Point.X,
                    Y2 = dim.XLine2Point.Y
                });
            }
            NvkLog.Write("[НВК] PLAN размеры оставляем " + _dims.Count.ToString(CultureInfo.InvariantCulture));
        }

        static bool TakeDim(Transaction tr, string mark, double ax, double ay, double bx, double by)
        {
            if (_dims == null || tr == null || _dims.Count == 0) return false;
            int idx = -1;
            for (int i = 0; i < _dims.Count; i++)
            {
                var d = _dims[i];
                if (d == null || d.Used) continue;
                if (!string.IsNullOrEmpty(mark)
                    && string.Equals(d.Mark, mark, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
            if (idx < 0)
            {
                int n = _dims.Count;
                var x1 = new double[n];
                var y1 = new double[n];
                var x2 = new double[n];
                var y2 = new double[n];
                var used = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    var d = _dims[i];
                    if (d == null)
                    {
                        used[i] = true;
                        continue;
                    }
                    x1[i] = d.X1;
                    y1[i] = d.Y1;
                    x2[i] = d.X2;
                    y2[i] = d.Y2;
                    used[i] = d.Used || !string.IsNullOrEmpty(d.Mark);
                }
                idx = PlanKeep.Closest(ax, ay, bx, by, x1, y1, x2, y2, used, 8.0);
            }
            if (idx < 0) return false;
            var hit = _dims[idx];
            if (hit == null) return false;
            hit.Used = true;
            var dim = tr.GetObject(hit.Id, OpenMode.ForWrite) as AlignedDimension;
            if (dim == null || dim.IsErased) return false;
            if (!EndsNear(hit.X1, hit.Y1, hit.X2, hit.Y2, ax, ay, bx, by, 0.001))
                RetargetDim(dim, ax, ay, bx, by);
            NvkTag.Stamp(tr, dim);
            if (!string.IsNullOrEmpty(mark))
                NvkTag.Put1000(tr, dim, "DIM=", mark);
            return true;
        }

        static bool EndsNear(double x1, double y1, double x2, double y2,
            double ax, double ay, double bx, double by, double tol)
        {
            double t2 = tol * tol;
            bool ab = Near2(x1, y1, ax, ay, t2) && Near2(x2, y2, bx, by, t2);
            bool ba = Near2(x1, y1, bx, by, t2) && Near2(x2, y2, ax, ay, t2);
            return ab || ba;
        }

        static bool Near2(double x, double y, double ax, double ay, double tol2)
        {
            double dx = x - ax;
            double dy = y - ay;
            return dx * dx + dy * dy <= tol2;
        }

        static void RetargetDim(AlignedDimension dim, double ax, double ay, double bx, double by)
        {
            var p1 = dim.XLine1Point;
            var p2 = dim.XLine2Point;
            var dl = dim.DimLinePoint;
            double ox = 0.5 * (p1.X + p2.X);
            double oy = 0.5 * (p1.Y + p2.Y);
            double vx = dl.X - ox;
            double vy = dl.Y - oy;
            double odx = p2.X - p1.X;
            double ody = p2.Y - p1.Y;
            double olen = Math.Sqrt(odx * odx + ody * ody);
            double along = 0.0;
            double side = 0.0;
            if (olen > 1e-9)
            {
                double ux = odx / olen;
                double uy = ody / olen;
                along = vx * ux + vy * uy;
                side = vx * (-uy) + vy * ux;
            }
            else
                side = Math.Sqrt(vx * vx + vy * vy);
            double ndx = bx - ax;
            double ndy = by - ay;
            double nlen = Math.Sqrt(ndx * ndx + ndy * ndy);
            double nx = 0.0;
            double ny = 1.0;
            if (nlen > 1e-9)
            {
                nx = ndx / nlen;
                ny = ndy / nlen;
            }
            double mx = 0.5 * (ax + bx);
            double my = 0.5 * (ay + by);
            dim.XLine1Point = new Point3d(ax, ay, 0.0);
            dim.XLine2Point = new Point3d(bx, by, 0.0);
            dim.DimLinePoint = new Point3d(
                mx + nx * along + (-ny) * side,
                my + ny * along + nx * side,
                0.0);
            try { dim.RecomputeDimensionBlock(true); } catch (Exc) { }
        }

        static void DropSpareDims(Transaction tr)
        {
            if (_dims == null || tr == null) return;
            int n = 0;
            for (int i = 0; i < _dims.Count; i++)
            {
                var d = _dims[i];
                if (d == null || d.Used || string.IsNullOrEmpty(d.Mark)) continue;
                try
                {
                    var ent = tr.GetObject(d.Id, OpenMode.ForWrite) as Entity;
                    if (ent == null || ent.IsErased) continue;
                    ent.Erase();
                    n++;
                }
                catch (Exc) { }
            }
            if (n > 0)
                NvkLog.Write("[НВК] PLAN лишние размеры " + n.ToString(CultureInfo.InvariantCulture));
        }

        static void AddMhSpanDims(BlockTableRecord ms, Transaction tr, Chain chain)
        {
            var mhs = PlanPoints.Manholes(chain, false);
            if (mhs == null || mhs.Count < 2) return;
            for (int i = 0; i < mhs.Count - 1; i++)
            {
                var a = mhs[i];
                var b = mhs[i + 1];
                double dx = b.X - a.X;
                double dy = b.Y - a.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-4) continue;
                string mark = PlanKeep.DimMark(a.Name, a.X, a.Y, b.Name, b.X, b.Y);
                if (TakeDim(tr, mark, a.X, a.Y, b.X, b.Y)) continue;
                double nx = -dy / len;
                double ny = dx / len;
                const double off = 2.0;
                try
                {
                    var dim = new AlignedDimension();
                    dim.SetDatabaseDefaults();
                    try { dim.DimensionStyle = ms.Database.Dimstyle; } catch (Exc) { }
                    dim.Layer = PlanView.LayerDim;
                    dim.XLine1Point = new Point3d(a.X, a.Y, 0.0);
                    dim.XLine2Point = new Point3d(b.X, b.Y, 0.0);
                    dim.DimLinePoint = new Point3d(
                        0.5 * (a.X + b.X) + nx * off,
                        0.5 * (a.Y + b.Y) + ny * off,
                        0.0);
                    ms.AppendEntity(dim);
                    tr.AddNewlyCreatedDBObject(dim, true);
                    NvkAnno.ApplyDim(dim, tr);
                    int planN = PlanView.DimAnnoN(dim.Layer, NvkUiState.VpScalePlan, NvkUiState.WellVpPlan);
                    if (planN > 0) NvkAnno.KeepLeaderScale(dim, planN);
                    NvkTag.Stamp(tr, dim);
                    NvkTag.Put1000(tr, dim, "DIM=", mark);
                }
                catch (Exc) { }
            }
        }

        static ObjectId AddPline(BlockTableRecord ms, Transaction tr, List<PlanPt> pts, bool closed, short color, int lw)
        {
            return AddPline(ms, tr, pts, closed, color, lw, Layer);
        }

        static ObjectId AddPline(BlockTableRecord ms, Transaction tr, List<PlanPt> pts, bool closed, short color, int lw, string layer)
        {
            if (pts == null || pts.Count < 2) return ObjectId.Null;
            var pl = new Polyline(pts.Count);
            pl.SetDatabaseDefaults();
            pl.Layer = string.IsNullOrEmpty(layer) ? Layer : layer;
            pl.Closed = closed;
            pl.Color = Aci(color);
            if (lw > 0) pl.LineWeight = (LineWeight)lw;
            pl.LinetypeScale = 1.0;
            for (int i = 0; i < pts.Count; i++)
                pl.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0, 0, 0);
            ms.AppendEntity(pl);
            tr.AddNewlyCreatedDBObject(pl, true);
            return pl.ObjectId;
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

        static void EraseLayer(Database db, Transaction tr, string[] layers)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var erase = new List<ObjectId>();
            foreach (ObjectId id in ms)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || !LayerIn(ent.Layer, layers)) continue;
                if (ent is MLeader || ent is Leader || ent is Dimension) continue;
                if (NvkTag.Matches(ent, NvkSites.CurrentId))
                    erase.Add(id);
            }
            foreach (var id in erase)
                tr.GetObject(id, OpenMode.ForWrite).Erase();
        }
    }
}
