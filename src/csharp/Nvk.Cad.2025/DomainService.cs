using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Nvk.Core;
using CivilDb = Autodesk.Civil.DatabaseServices;

namespace Nvk.Cad
{
    static class DomainService
    {
        public static DomainResult Build(
            Transaction tr,
            IList<ObjectId> pipeIds,
            ObjectId surfId,
            string surfName,
            SectionConfig cfg,
            string stationsStr)
        {
            var segs = new List<PipeSeg>();
            string netName = null;
            foreach (var id in pipeIds)
            {
                var pipe = tr.GetObject(id, OpenMode.ForRead) as CivilDb.Pipe;
                if (pipe != null)
                {
                    segs.Add(PipeReader.Read(tr, pipe));
                    if (string.IsNullOrEmpty(netName))
                        netName = PipeReader.NetworkName(tr, pipe);
                }
            }
            if (segs.Count == 0)
                return null;

            var comps = Chain.Components(segs);
            if (comps.Count == 0)
                return null;
            var runs = new List<DomainResult>();
            for (int ri = 0; ri < comps.Count; ri++)
            {
                var r = BuildFromChain(tr, comps[ri], netName, surfId, surfName, cfg, stationsStr,
                    pipeIds.Count > 0 ? pipeIds[0].Database : null, ri);
                if (r != null) runs.Add(r);
            }
            NvkSession.SetRuns(runs);
            return NvkSession.Last;
        }

        static DomainResult BuildFromChain(
            Transaction tr,
            Chain chain,
            string netName,
            ObjectId surfId,
            string surfName,
            SectionConfig cfgSrc,
            string stationsStr,
            Database db,
            int runIndex)
        {
            var cfg = DupCfg(cfgSrc);
            if (!string.IsNullOrEmpty(NvkUiState.Zones))
                cfg.Zones = RoadZones.Parse(NvkUiState.Zones, chain.Total, runIndex);
            else if (cfg.Zones != null && runIndex == 0)
                cfg.Zones = RoadZones.FixOverlaps(cfg.Zones, chain.Total);
            else
                cfg.Zones = null;
            if (cfg.Zones == null || cfg.Zones.Count == 0)
                cfg.ApplyPavement();
            double mSt = cfg.SlopeLeft() > cfg.SlopeRight() ? cfg.SlopeLeft() : cfg.SlopeRight();
            var stations = StationCalc.Parse(stationsStr, chain, mSt, cfg.Zones);
            bool showMh = NvkSession.L1 == null || NvkSession.L1.ShowManholes;
            if (showMh)
            {
                var keep = new List<double>();
                foreach (var s in stations)
                    if (!chain.InManhole(s)) keep.Add(s);
                stations = keep;
                if (stations.Count == 0 && chain.Total > 1e-6)
                    stations.Add(chain.Total * 0.5);
            }
            var axis = AxisBuilder.FromChain(chain, AxisBuilder.DefaultStep);
            ObjectId earthId = ObjectId.Null;
            if (cfg.UseBlackEarth && !string.IsNullOrWhiteSpace(NvkUiState.BlackEarthHandle) && db != null)
                earthId = SurfaceSampler.ByHandle(db, NvkUiState.BlackEarthHandle);
            foreach (var p in axis)
                SampleAxis(tr, p, surfId, earthId, cfg);
            if (cfg.Zones != null)
            {
                foreach (var z in cfg.Zones)
                {
                    AddZoneStepPair(tr, axis, chain, z.Ch0, surfId, earthId, cfg);
                    AddZoneStepPair(tr, axis, chain, z.Ch1, surfId, earthId, cfg);
                }
            }
            foreach (double s in stations)
                AddEdge(tr, axis, chain, s, surfId, earthId, cfg);
            AxisBuilder.SortByCh(axis);

            int seed = NvkSession.FreshRandom ? Environment.TickCount : StableSeed(chain.Segs);
            int nSc = Scatter.DenseCount(chain.Total);
            int fk = NvkSession.FreshRandomKind;
            bool freshAll = NvkSession.FreshRandom && fk == 0;
            bool FreshK(int k) => freshAll || (NvkSession.FreshRandom && fk == k);
            bool fBot = FreshK(1);
            bool fSand = FreshK(2);
            bool fInv = FreshK(3);
            bool fZash = FreshK(4);
            bool fSurf = FreshK(5);
            var scatter = ReuseOrGen(NvkSession.CacheScatter, nSc, seed + 1009, fBot);
            var sc2 = ReuseOrGen(NvkSession.CacheScatter2, nSc, seed + 2017, fSand);
            var sc3 = ReuseOrGen(NvkSession.CacheScatter3, nSc, seed + 3023, fInv);
            var sc4 = ReuseOrGen(NvkSession.CacheScatter4, nSc, seed + 4049, fZash);
            var sc5 = ReuseOrGen(NvkSession.CacheScatter5, nSc, seed + 5051, fSurf);
            double hw = cfg.HalfWidth > 0.05 ? cfg.HalfWidth : 3.0;
            var latOffs = ReuseOrLat(NvkSession.CacheLatOff, stations.Count, hw, seed, NvkSession.FreshRandom && fk == 0);
            var planTgt = ReuseOrGenPlan(NvkSession.CachePlanTgt, chain.Total, cfg.PlanInt, seed, NvkSession.FreshRandom && fk == 0);
            var planLat = ReuseOrPlanLat(NvkSession.CachePlanLat, planTgt.Count, hw, seed, NvkSession.FreshRandom && fk == 0);
            if (cfg.PlanEn && PlanPoints.CountFromTargets(chain, cfg, planTgt, planLat, 1) == 0)
            {
                var fb = PlanPoints.FallbackTargets(chain);
                if (fb.Count > 0)
                {
                    planTgt = fb;
                    planLat = ReuseOrPlanLat(null, planTgt.Count, hw, seed, true);
                }
            }
            NvkSession.FreshRandom = false;
            NvkSession.FreshRandomKind = 0;
            var shifts = PipeEnds(tr, db, chain, surfId, earthId, cfg,
                scatter, sc2, sc3, sc4, sc5,
                new[] { fBot, fSand, fInv, fZash, fSurf });

            var geoms = new List<SectionGeom>(stations.Count);
            const double step = 0.2;
            for (int si = 0; si < stations.Count; si++)
            {
                double s = stations[si];
                var hit = chain.Locate(s);
                // Сечение режется по оси трубы, как продольник. Смещение lat — только точки отбора.
                double pav = cfg.UseBlackEarth ? 0.0 : cfg.PavementAt(s);
                string zt = cfg.ZoneAt(s);
                double z = 0.0;
                bool hasZ = false;
                double sx0 = hit.X, sy0 = hit.Y;
                if (cfg.UseBlackEarth && !earthId.IsNull)
                {
                    var bz = SurfaceSampler.ElevationAt(tr, earthId, sx0, sy0);
                    if (bz.HasValue) { z = bz.Value; hasZ = true; }
                }
                if (!hasZ && !surfId.IsNull)
                {
                    var ez = SurfaceSampler.ElevationAt(tr, surfId, sx0, sy0);
                    if (ez.HasValue) { z = ez.Value - pav; hasZ = true; }
                }
                if (!hasZ)
                    z = hit.Invert + hit.Diam + cfg.ThkZash + 1.5;
                var g = SectionGeom.From(hit, cfg, z, pav);
                g.ZoneType = zt;
                g.LatOff = 0.0;
                g.InManhole = showMh && chain.InManhole(s);
                g.ManholeHalfW = chain.ManholeRAt(s, false);
                if (g.InManhole) continue;
                double fb = g.Elev.TrenchBottom + Scatter.Meters(s, chain.Total, scatter, RowScatter.Amp(HeightSrc.TrenchBottom));
                double fsa = g.Elev.SandTop + Scatter.Meters(s, chain.Total, sc2, RowScatter.Amp(HeightSrc.SandTop));
                double fi = g.Elev.Invert + Scatter.Meters(s, chain.Total, sc3, RowScatter.Amp(HeightSrc.Invert));
                double fz = g.Elev.ZashTop + Scatter.Meters(s, chain.Total, sc4, RowScatter.Amp(HeightSrc.ZashTop));
                double fs = g.Elev.Surface + Scatter.Meters(s, chain.Total, sc5, RowScatter.Amp(HeightSrc.Surface));
                var sh = ShiftOf(shifts, hit.Handle);
                if (sh != null)
                {
                    double t = hit.T;
                    fb += FactShift.Lerp(t, sh.D0Bot, sh.D1Bot);
                    fsa += FactShift.Lerp(t, sh.D0Sand, sh.D1Sand);
                    fi += FactShift.Lerp(t, sh.D0Inv, sh.D1Inv);
                    fz += FactShift.Lerp(t, sh.D0Zash, sh.D1Zash);
                    fs += FactShift.Lerp(t, sh.D0Surf, sh.D1Surf);
                }
                g.FactSand = fsa;
                g.FactBottom = LineClamp.AfterScatterTrench(fb, g.FactSand ?? g.Elev.SandTop);
                g.FactPesokBot = g.FactBottom;
                g.FactInvert = fi;
                g.FactZash = LineClamp.AfterScatterZash(fz, g.FactSand ?? g.Elev.SandTop, g.Elev.Surface);
                g.FactSurf = LineClamp.AfterScatterBackfill(fs, g.FactZash ?? g.Elev.ZashTop);
                g.ApplyDrawnScatter(cfg.SingleScatter);
                var samples = new List<SurfPt>();
                for (double t = -hw; t <= hw + 1e-9; t += step)
                {
                    double sx = hit.X + hit.Nx * t;
                    double sy = hit.Y + hit.Ny * t;
                    double ztZ = z;
                    if (cfg.UseBlackEarth && !earthId.IsNull)
                    {
                        var bz = SurfaceSampler.ElevationAt(tr, earthId, sx, sy);
                        if (bz.HasValue) ztZ = bz.Value;
                    }
                    else if (!surfId.IsNull)
                    {
                        var ez = SurfaceSampler.ElevationAt(tr, surfId, sx, sy);
                        if (ez.HasValue) ztZ = ez.Value - pav;
                    }
                    samples.Add(new SurfPt(t, ztZ));
                }
                g.SurfPts = samples;
                geoms.Add(g);
            }

            string segId = NvkSites.CurrentId;
            if (string.IsNullOrEmpty(segId)) segId = MakeSegId(chain.Segs);

            var result = new DomainResult
            {
                Chain = chain,
                Geoms = geoms,
                Cfg = cfg,
                SurfName = surfName,
                SegId = segId,
                NetName = netName,
                Axis = axis,
                ScatterVals = scatter,
                ScatterL2 = sc2,
                ScatterL3 = sc3,
                ScatterL4 = sc4,
                ScatterL5 = sc5,
                LatOffs = latOffs,
                PlanTargets = planTgt,
                PlanLatOffs = planLat,
                FactShifts = shifts,
                Dump = DomainDump.Format(chain, geoms, surfName, axis, cfg)
            };
            NvkSession.CacheScatter = scatter;
            NvkSession.CacheScatter2 = sc2;
            NvkSession.CacheScatter3 = sc3;
            NvkSession.CacheScatter4 = sc4;
            NvkSession.CacheScatter5 = sc5;
            NvkSession.CacheLatOff = latOffs;
            NvkSession.CachePlanTgt = planTgt;
            NvkSession.CachePlanLat = planLat;
            return result;
        }

        public static string BuildDump(
            Transaction tr,
            IList<ObjectId> pipeIds,
            ObjectId surfId,
            string surfName,
            SectionConfig cfg,
            string stationsStr)
        {
            Build(tr, pipeIds, surfId, surfName, cfg, stationsStr);
            var runs = NvkSession.AllRuns();
            if (runs.Count == 0) return "[НВК] трубы не прочитаны.";
            if (runs.Count == 1) return runs[0].Dump;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("[НВК] участков: " + runs.Count.ToString());
            for (int i = 0; i < runs.Count; i++)
            {
                sb.AppendLine("[НВК] --- участок " + (i + 1).ToString()
                    + "  " + (runs[i].NetName ?? "") + "  " + (runs[i].SegId ?? "") + " ---");
                sb.Append(runs[i].Dump);
            }
            return sb.ToString();
        }

        static void SampleAxis(Transaction tr, AxisPt p, ObjectId surfId, ObjectId earthId, SectionConfig cfg)
        {
            if (!surfId.IsNull)
            {
                var ez = SurfaceSampler.ElevationAt(tr, surfId, p.X, p.Y);
                if (ez.HasValue) p.DesignZ = ez.Value;
            }
            if (!earthId.IsNull)
            {
                var bz = SurfaceSampler.ElevationAt(tr, earthId, p.X, p.Y);
                if (bz.HasValue)
                {
                    p.EarthZ = bz.Value;
                    p.Surface = bz.Value;
                }
                else if (p.DesignZ.HasValue)
                    p.Surface = p.DesignZ;
            }
            else if (p.DesignZ.HasValue)
            {
                double pav = cfg.UseBlackEarth ? 0.0 : cfg.PavementAt(p.Ch);
                double earthRaw = p.DesignZ.Value - pav;
                p.EarthZ = earthRaw;
                p.Surface = earthRaw;
            }
            p.ClampToExcavation(cfg);
        }

        static void AddEdge(Transaction tr, List<AxisPt> axis, Chain chain, double ch,
            ObjectId surfId, ObjectId earthId, SectionConfig cfg)
        {
            if (ch < 1e-4 || ch > chain.Total - 1e-4) return;
            foreach (var p in axis)
                if (Math.Abs(p.Ch - ch) < 1e-3) return;
            var hit = chain.Locate(ch);
            var pt = new AxisPt
            {
                Ch = ch, X = hit.X, Y = hit.Y, Invert = hit.Invert, Diam = hit.Diam
            };
            SampleAxis(tr, pt, surfId, earthId, cfg);
            axis.Add(pt);
        }

        // Добавляет пару точек на границе зоны для ступенчатого профиля в EarthPts.
        // pavLeft  = покрытие чуть левее ch (левая зона).
        // pavRight = покрытие чуть правее ch (правая зона): используем ch+1e-4, чтобы корректно
        //            поймать конец зоны (TypeAt имеет включительную правую границу ch <= Ch1+ε,
        //            поэтому PavementAt(Ch1) = thk_left, а PavementAt(Ch1+1e-4) = 0 или thk_right).
        static void AddZoneStepPair(Transaction tr, List<AxisPt> axis, Chain chain, double ch,
            ObjectId surfId, ObjectId earthId, SectionConfig cfg)
        {
            if (ch < 1e-4 || ch > chain.Total - 1e-4) return;
            double pavLeft  = cfg.PavementAt(Math.Max(0.0, ch - 1e-4));
            double pavRight = cfg.PavementAt(Math.Min(chain.Total, ch + 1e-4));
            if (Math.Abs(pavLeft - pavRight) < 1e-6) return;
            var hit = chain.Locate(ch);
            // Граничная точка (правая зона) — добавляем только если ещё нет в пределах 1e-4
            bool hasBoundary = false;
            foreach (var p in axis)
                if (Math.Abs(p.Ch - ch) < 1e-4) { hasBoundary = true; break; }
            if (!hasBoundary)
            {
                var ptR = new AxisPt { Ch = ch, X = hit.X, Y = hit.Y, Invert = hit.Invert, Diam = hit.Diam };
                SampleAxis(tr, ptR, surfId, earthId, cfg);
                // Override EarthZ to right-side pav: TypeAt(ch) may return left zone (inclusive boundary).
                if (earthId.IsNull && ptR.DesignZ.HasValue)
                {
                    double earthRaw = ptR.DesignZ.Value - pavRight;
                    ptR.EarthZ = earthRaw;
                    ptR.Surface = earthRaw;
                    ptR.ClampToExcavation(cfg);
                }
                axis.Add(ptR);
            }
            // Точка-спутник (левая зона) на ch-1e-7 — попадает в условие condition-1 EarthPts
            bool hasCompanion = false;
            foreach (var p in axis)
                if (Math.Abs(p.Ch - (ch - 1e-7)) < 1e-8) { hasCompanion = true; break; }
            if (!hasCompanion)
            {
                var ptL = new AxisPt { Ch = ch - 1e-7, X = hit.X, Y = hit.Y, Invert = hit.Invert, Diam = hit.Diam };
                SampleAxis(tr, ptL, surfId, earthId, cfg);
                axis.Add(ptL);
            }
        }

        static SectionConfig DupCfg(SectionConfig s)
        {
            if (s == null) return new SectionConfig();
            return new SectionConfig
            {
                Bedding = s.Bedding,
                ThkZash = s.ThkZash,
                Joint = s.Joint,
                HalfWidth = s.HalfWidth,
                SlopeM = s.SlopeM,
                SlopeL = s.SlopeL,
                SlopeR = s.SlopeR,
                TrenchLeft = s.TrenchLeft,
                TrenchRight = s.TrenchRight,
                WellGap = s.WellGap,
                WellSlope = s.WellSlope,
                ThkAsph = s.ThkAsph,
                ThkGazn = s.ThkGazn,
                ThkTrot = s.ThkTrot,
                ThkOther = s.ThkOther,
                ThkPavement = s.ThkPavement,
                UseBlackEarth = s.UseBlackEarth,
                ZoneType = s.ZoneType,
                PavAll = s.PavAll,
                FillAsph = s.FillAsph,
                FillTrot = s.FillTrot,
                FillGazn = s.FillGazn,
                FillOther = s.FillOther,
                UsePipeWall = s.UsePipeWall,
                Walls = s.Walls,
                PlanEn = s.PlanEn,
                PlanInt = s.PlanInt,
                PlanMin = s.PlanMin,
                ProjFact = s.ProjFact,
                SingleScatter = s.SingleScatter,
                UseScatterRazr = s.UseScatterRazr,
                UseScatterTruba = s.UseScatterTruba,
                UseScatterZashita = s.UseScatterZashita,
                UseScatterZasypka = s.UseScatterZasypka,
                ScatterRazr = s.ScatterRazr,
                ScatterTruba = s.ScatterTruba,
                ScatterZashita = s.ScatterZashita,
                ScatterZasypka = s.ScatterZasypka
            };
        }

        static string MakeSegId(IEnumerable<PipeSeg> segs)
        {
            var hs = new List<string>();
            foreach (var s in segs)
                if (!string.IsNullOrEmpty(s.Handle)) hs.Add(s.Handle.ToUpperInvariant());
            hs.Sort(StringComparer.Ordinal);
            string join = string.Join(";", hs.ToArray());
            int h = 17;
            foreach (char c in join)
                h = h * 31 + c;
            string id = "P" + Math.Abs(h).ToString("X8");
            if (hs.Count > 0)
            {
                string a = hs[0], b = hs[hs.Count - 1];
                if (a.Length > 4) a = a.Substring(a.Length - 4);
                if (b.Length > 4) b = b.Substring(b.Length - 4);
                id = id + "_" + a + b;
            }
            return id;
        }

        static int StableSeed(IEnumerable<PipeSeg> segs)
        {
            int h = 17;
            foreach (var s in segs)
            {
                string id = s.Handle ?? "";
                for (int i = 0; i < id.Length; i++)
                    h = h * 31 + id[i];
            }
            return h;
        }

        static List<double> ReuseOrGen(List<double> cache, int n, int seed, bool fresh)
        {
            if (!fresh && cache != null && cache.Count >= 2)
                return cache;
            return Scatter.Generate(n, seed);
        }

        static List<double> ReuseOrLat(List<double> cache, int n, double hw, int seed, bool fresh)
        {
            if (!fresh && cache != null && cache.Count == n)
                return cache;
            var list = new List<double>(n);
            for (int i = 0; i < n; i++)
                list.Add(Scatter.LatOff(hw, seed, i));
            return list;
        }

        static List<double> ReuseOrGenPlan(List<double> cache, double total, double planInt, int seed, bool fresh)
        {
            if (!fresh && cache != null && cache.Count > 0)
                return cache;
            return Scatter.PlanTargets(total, planInt, seed);
        }

        static List<double> ReuseOrPlanLat(List<double> cache, int n, double hw, int seed, bool fresh)
        {
            if (!fresh && cache != null && cache.Count == n)
                return cache;
            var list = new List<double>(n);
            for (int i = 0; i < n; i++)
                list.Add(Scatter.PlanLat(hw, seed, i));
            return list;
        }

        static List<PipeFactShift> PipeEnds(
            Transaction tr, Database db, Chain chain,
            ObjectId surfId, ObjectId earthId, SectionConfig cfg,
            List<double> scatter, List<double> sc2, List<double> sc3,
            List<double> sc4, List<double> sc5, bool[] fresh)
        {
            var list = new List<PipeFactShift>();
            if (chain == null || chain.Segs == null) return list;
            double ch = 0.0;
            int nEdit = 0;
            for (int i = 0; i < chain.Segs.Count; i++)
            {
                var pd = chain.Segs[i];
                if (pd == null) continue;
                double len = pd.Length2d;
                double b0, s0, v0, z0, u0;
                double b1, s1, v1, z1, u1;
                RollShown(tr, pd, 0.0, ch, surfId, earthId, cfg, chain.Total,
                    scatter, sc2, sc3, sc4, sc5, out b0, out s0, out v0, out z0, out u0);
                RollShown(tr, pd, 1.0, ch, surfId, earthId, cfg, chain.Total,
                    scatter, sc2, sc3, sc4, sc5, out b1, out s1, out v1, out z1, out u1);
                var d0 = new double[5];
                var d1 = new double[5];
                NvkFactProps.ApplyPipe(tr, db, pd.Handle, fresh,
                    new[] { b0, s0, v0, z0, u0 },
                    new[] { b1, s1, v1, z1, u1 },
                    d0, d1);
                for (int k = 0; k < 5; k++)
                {
                    if (Math.Abs(d0[k]) > 1e-9) nEdit++;
                    if (Math.Abs(d1[k]) > 1e-9) nEdit++;
                }
                list.Add(new PipeFactShift
                {
                    Handle = pd.Handle,
                    Ch0 = ch,
                    Ch1 = ch + len,
                    D0Bot = d0[0], D1Bot = d1[0],
                    D0Sand = d0[1], D1Sand = d1[1],
                    D0Inv = d0[2], D1Inv = d1[2],
                    D0Zash = d0[3], D1Zash = d1[3],
                    D0Surf = d0[4], D1Surf = d1[4]
                });
                ch += len;
            }
            NvkLog.Write("[НВК] факт труб " + list.Count.ToString() + "  правка " + nEdit.ToString());
            return list;
        }

        static PipeFactShift ShiftOf(List<PipeFactShift> rows, string handle)
        {
            if (rows == null || string.IsNullOrEmpty(handle)) return null;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r != null && string.Equals(r.Handle, handle, StringComparison.OrdinalIgnoreCase))
                    return r;
            }
            return null;
        }

        static void RollShown(
            Transaction tr, PipeSeg pd, double t, double ch0,
            ObjectId surfId, ObjectId earthId, SectionConfig cfg, double total,
            IList<double> scatter, IList<double> sc2, IList<double> sc3,
            IList<double> sc4, IList<double> sc5,
            out double bot, out double sand, out double inv, out double zash, out double surf)
        {
            if (t < 0.0) t = 0.0;
            if (t > 1.0) t = 1.0;
            double len = pd.Length2d;
            double s = ch0 + t * len;
            var hit = new StationHit
            {
                T = t,
                Station = s,
                X = pd.X0 + t * (pd.X1 - pd.X0),
                Y = pd.Y0 + t * (pd.Y1 - pd.Y0),
                Invert = pd.InvertStart + t * (pd.InvertEnd - pd.InvertStart),
                Diam = pd.Diam,
                Handle = pd.Handle
            };
            double pav = cfg != null && cfg.UseBlackEarth ? 0.0 : (cfg != null ? cfg.PavementAt(s) : 0.0);
            double z = hit.Invert + hit.Diam + (cfg != null ? cfg.ThkZash : 0.0) + 1.5;
            bool hasZ = false;
            if (cfg != null && cfg.UseBlackEarth && !earthId.IsNull)
            {
                var bz = SurfaceSampler.ElevationAt(tr, earthId, hit.X, hit.Y);
                if (bz.HasValue) { z = bz.Value; hasZ = true; }
            }
            if (!hasZ && !surfId.IsNull)
            {
                var ez = SurfaceSampler.ElevationAt(tr, surfId, hit.X, hit.Y);
                if (ez.HasValue) z = ez.Value - pav;
            }
            var g = SectionGeom.From(hit, cfg ?? new SectionConfig(), z, pav);
            double rawBot = g.Elev.TrenchBottom + Scatter.Meters(s, total, scatter, RowScatter.Amp(HeightSrc.TrenchBottom));
            double rawSand = g.Elev.SandTop + Scatter.Meters(s, total, sc2, RowScatter.Amp(HeightSrc.SandTop));
            double rawInv = g.Elev.Invert + Scatter.Meters(s, total, sc3, RowScatter.Amp(HeightSrc.Invert));
            double rawZash = g.Elev.ZashTop + Scatter.Meters(s, total, sc4, RowScatter.Amp(HeightSrc.ZashTop));
            double rawSurf = g.Elev.Surface + Scatter.Meters(s, total, sc5, RowScatter.Amp(HeightSrc.Surface));
            sand = rawSand;
            bot = LineClamp.AfterScatterTrench(rawBot, sand);
            inv = rawInv;
            zash = LineClamp.AfterScatterZash(rawZash, sand, g.Elev.Surface);
            surf = LineClamp.AfterScatterBackfill(rawSurf, zash);
        }
    }
}
