using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Nvk.Core;

namespace Nvk.Cad
{
    /// <summary>
    /// Знак разреза — динамический блок !Разрез из шаблона.
    /// Масштаб вставки равен масштабу плана и не меняет ширину.
    /// Ширина — длина знака в метрах, по центру вставки.
    /// «Поворот разреза» — направление разреза. «Поворот текста» — ось плана.
    /// Вставка блока остаётся с поворотом 0.
    /// </summary>
    static class WellSectionBlock
    {
        public const string Name = "!Разрез";

        /// <summary>Уже стоящие знаки разреза: точка, «Поворот разреза», номер.</summary>
        public static List<WellPlanNote.SeenCut> Read(Database db, Transaction tr)
        {
            var list = new List<WellPlanNote.SeenCut>();
            if (db == null || tr == null) return list;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                var br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                if (br == null || br.IsErased) continue;
                if (!string.Equals(BlockName(tr, br), Name, StringComparison.OrdinalIgnoreCase))
                    continue;
                double ang;
                if (!TryAngle(br, out ang)) continue;
                list.Add(new WellPlanNote.SeenCut
                {
                    X = br.Position.X,
                    Y = br.Position.Y,
                    Ang = ang,
                    Number = FirstNumber(tr, br)
                });
            }
            return list;
        }

        static string BlockName(Transaction tr, BlockReference br)
        {
            try
            {
                if (br.IsDynamicBlock)
                {
                    var btr = tr.GetObject(br.DynamicBlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
                    if (btr != null && !string.IsNullOrEmpty(btr.Name)) return btr.Name;
                }
            }
            catch (System.Exception) { }
            try { return br.Name ?? ""; }
            catch (System.Exception) { return ""; }
        }

        static bool TryAngle(BlockReference br, out double ang)
        {
            ang = 0.0;
            if (br != null && br.IsDynamicBlock)
            {
                foreach (DynamicBlockReferenceProperty p in br.DynamicBlockReferencePropertyCollection)
                {
                    if (p == null) continue;
                    string n = p.PropertyName ?? "";
                    if (n.IndexOf("разреза", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    ang = ReadAngle(p);
                    return true;
                }
            }
            if (br != null && !br.IsDynamicBlock)
            {
                ang = br.Rotation;
                return true;
            }
            return false;
        }

        static double ReadAngle(DynamicBlockReferenceProperty p)
        {
            double v = 0.0;
            try { v = Convert.ToDouble(p.Value); }
            catch (System.Exception) { return 0.0; }
            bool angular = true;
            try { angular = p.UnitsType == DynamicBlockReferencePropertyUnitsType.Angular; }
            catch (System.Exception) { }
            if (!angular) v = v * Math.PI / 180.0;
            return v;
        }

        static string FirstNumber(Transaction tr, BlockReference br)
        {
            if (br == null) return "";
            foreach (ObjectId id in br.AttributeCollection)
            {
                var ar = tr.GetObject(id, OpenMode.ForRead) as AttributeReference;
                if (ar == null) continue;
                string t = (ar.TextString ?? "").Trim();
                if (t.Length > 0) return t;
            }
            return "";
        }

        public static bool Place(Database db, Transaction tr, BlockTableRecord ms,
            double x1, double y1, double x2, double y2, string number, string layer)
        {
            if (db == null || tr == null || ms == null) return false;
            ObjectId id = Ensure(db, tr);
            if (id.IsNull) return false;
            double dx = x2 - x1, dy = y2 - y1;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-4) return false;
            double ang = Math.Atan2(dy, dx);
            double scale = WellPlanNote.SectionPaperScale(NvkUiState.WellVpPlan);
            if (scale < 1e-6) scale = 0.2;
            double mx = (x1 + x2) * 0.5;
            double my = (y1 + y2) * 0.5;
            var br = new BlockReference(new Point3d(mx, my, 0.0), id);
            br.ScaleFactors = new Scale3d(scale, scale, scale);
            br.Rotation = 0.0;
            try { br.Layer = layer; } catch (System.Exception) { }
            br.ColorIndex = 7;
            ms.AppendEntity(br);
            tr.AddNewlyCreatedDBObject(br, true);
            bool stretched = false;
            try
            {
                if (br.IsDynamicBlock)
                    stretched = ApplyGrips(br, len, scale, ang);
            }
            catch (System.Exception) { }
            if (stretched)
            {
                double shift = WellPlanNote.SectionInsertShift(len, scale);
                double ux = dx / len, uy = dy / len;
                br.Position = new Point3d(mx + ux * shift, my + uy * shift, 0.0);
            }
            try { PutNumbers(tr, br, string.IsNullOrEmpty(number) ? "1" : number); }
            catch (System.Exception) { }
            return true;
        }

        static bool ApplyGrips(BlockReference br, double cutLen, double scale, double ang)
        {
            bool stretched = false;
            bool turned = false;
            double arrow = WellPlanNote.SectionArrowModel(scale);
            foreach (DynamicBlockReferenceProperty p in br.DynamicBlockReferencePropertyCollection)
            {
                if (p == null || p.ReadOnly) continue;
                string n = p.PropertyName ?? "";
                try
                {
                    if (n.IndexOf("разреза", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        turned = true;
                        WriteAngle(p, ang);
                    }
                    else if (n.IndexOf("текста", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        WriteAngle(p, WellPitDrawer.PlanTextRot());
                    }
                    else if (n.IndexOf("оворот", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        WriteAngle(p, 0.0);
                    }
                    else if (n.IndexOf("-->>", StringComparison.Ordinal) >= 0)
                    {
                        p.Value = cutLen;
                        stretched = true;
                    }
                    else if (n.IndexOf("<-", StringComparison.Ordinal) >= 0
                        && n.IndexOf("->", StringComparison.Ordinal) >= 0)
                    {
                        p.Value = arrow;
                    }
                }
                catch (System.Exception) { }
            }
            if (!turned)
                NvkLog.Write("[НВК] блок разреза: нет свойства «Поворот разреза»");
            return stretched;
        }

        /// <summary>Угловое свойство блока ждёт радианы. Линейное — градусы.</summary>
        static void WriteAngle(DynamicBlockReferenceProperty p, double radians)
        {
            bool angular = true;
            try
            {
                angular = p.UnitsType == DynamicBlockReferencePropertyUnitsType.Angular;
            }
            catch (System.Exception) { }
            double turn = angular ? Math.PI * 2.0 : 360.0;
            double v = angular ? radians : radians * 180.0 / Math.PI;
            v %= turn;
            if (v < 0.0) v += turn;
            p.Value = v;
        }

        static void PutNumbers(Transaction tr, BlockReference br, string number)
        {
            var btr = tr.GetObject(br.BlockTableRecord, OpenMode.ForRead) as BlockTableRecord;
            if (btr == null || !btr.HasAttributeDefinitions) return;
            foreach (ObjectId eid in btr)
            {
                var ad = tr.GetObject(eid, OpenMode.ForRead) as AttributeDefinition;
                if (ad == null || ad.Constant) continue;
                var ar = new AttributeReference();
                ar.SetAttributeFromBlock(ad, br.BlockTransform);
                ar.TextString = number;
                br.AttributeCollection.AppendAttribute(ar);
                tr.AddNewlyCreatedDBObject(ar, true);
            }
        }

        static ObjectId Ensure(Database db, Transaction tr)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (bt.Has(Name)) return bt[Name];
            if (!Import(db)) return ObjectId.Null;
            bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            return bt.Has(Name) ? bt[Name] : ObjectId.Null;
        }

        static bool Import(Database dest)
        {
            string path = Path.Combine(Path.GetTempPath(), "nvk-razrez.dwg");
            try
            {
                Assembly asm = typeof(WellSectionBlock).Assembly;
                string res = null;
                foreach (string n in asm.GetManifestResourceNames())
                {
                    if (n.EndsWith("razrez.dwg", StringComparison.OrdinalIgnoreCase))
                    {
                        res = n;
                        break;
                    }
                }
                if (res == null)
                {
                    NvkLog.Write("[НВК] блок разреза: нет ресурса");
                    return false;
                }
                using (Stream s = asm.GetManifestResourceStream(res))
                {
                    if (s == null) return false;
                    using (var fs = File.Create(path))
                        s.CopyTo(fs);
                }
                using (var src = new Database(false, true))
                {
                    src.ReadDwgFile(path, FileShare.Read, true, "");
                    src.CloseInput(true);
                    var ids = new ObjectIdCollection();
                    using (var str = src.TransactionManager.StartTransaction())
                    {
                        var bt = (BlockTable)str.GetObject(src.BlockTableId, OpenMode.ForRead);
                        if (!bt.Has(Name))
                        {
                            NvkLog.Write("[НВК] блок разреза: в dwg нет " + Name);
                            return false;
                        }
                        ids.Add(bt[Name]);
                        str.Commit();
                    }
                    var map = new IdMapping();
                    dest.WblockCloneObjects(ids, dest.BlockTableId, map,
                        DuplicateRecordCloning.Ignore, false);
                }
                return true;
            }
            catch (System.Exception ex)
            {
                NvkLog.Write("[НВК] блок разреза: " + ex.Message);
                return false;
            }
        }
    }
}
