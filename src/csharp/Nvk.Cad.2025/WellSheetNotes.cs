using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Nvk.Core;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Exc = System.Exception;

namespace Nvk.Cad
{
    /// <summary>
    /// Заготовка листа — блок. На лист кладётся копия и сразу разбирается,
    /// чтобы текст можно было переносить. Уже разобранное «Обновить» не трогает.
    /// </summary>
    static class WellSheetNotes
    {
        public static void PlaceMissing(Database db, Transaction tr, BlockTableRecord ps, int sheet)
        {
            if (db == null || tr == null || ps == null) return;
            Ensure(db, tr);
            if (HasPieces(tr, ps)) return;
            ExplodeOnto(db, tr, ps, sheet, NvkUiState.WellBlockVer);
            NvkLog.Write("[НВК] лист " + WellSheetBlock.StandardName(sheet) + " разложен");
        }

        public static int PendingSheet;

        public static string BlockToEdit()
        {
            int sheet = PendingSheet;
            if (sheet < 0 || sheet > 3) sheet = 0;
            EnsureDefs();
            string name = WellSheetBlock.VersionName(sheet, NvkUiState.WellBlockVer ?? "");
            return HasBlock(name) ? name : "";
        }

        public static void EnsureDefs()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                Ensure(doc.Database, tr);
                tr.Commit();
            }
        }

        public static bool HasBlock(string name)
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null || string.IsNullOrWhiteSpace(name)) return false;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                bool has = bt.Has(name);
                tr.Commit();
                return has;
            }
        }

        public static string ReplaceAll()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return "Нет чертежа.";
            int n = 0;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                Ensure(doc.Database, tr);
                var dict = (DBDictionary)tr.GetObject(doc.Database.LayoutDictionaryId, OpenMode.ForRead);
                for (int i = 0; i < WellAlbum.LayoutNames.Length; i++)
                {
                    string lay = WellAlbum.LayoutNames[i];
                    if (!dict.Contains(lay)) continue;
                    var layout = (Layout)tr.GetObject(dict.GetAt(lay), OpenMode.ForRead);
                    var ps = (BlockTableRecord)tr.GetObject(layout.BlockTableRecordId, OpenMode.ForWrite);
                    ErasePieces(tr, ps);
                    ExplodeOnto(doc.Database, tr, ps, i, NvkUiState.WellBlockVer);
                    n++;
                }
                tr.Commit();
            }
            string ver = WellSheetBlock.LabelOf(NvkUiState.WellBlockVer);
            return "На листах " + n.ToString() + " разобрана версия «" + ver + "».";
        }

        public static string CopyVersion()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return "";
            string suffix;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                Ensure(doc.Database, tr);
                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                var names = new List<string>();
                foreach (ObjectId id in bt) 
                {
                    var rec = tr.GetObject(id, OpenMode.ForRead) as BlockTableRecord;
                    if (rec != null) names.Add(rec.Name);
                }
                suffix = WellSheetBlock.NextSuffix(WellSheetBlock.Suffixes(names));
                string from = NvkUiState.WellBlockVer ?? "";
                if (!bt.IsWriteEnabled) bt.UpgradeOpen();
                for (int i = 0; i < 4; i++)
                {
                    string srcName = WellSheetBlock.VersionName(i, from);
                    if (!bt.Has(srcName)) srcName = WellSheetBlock.StandardName(i);
                    if (!bt.Has(srcName)) continue;
                    string dstName = WellSheetBlock.VersionName(i, suffix);
                    if (bt.Has(dstName)) continue;
                    var src = (BlockTableRecord)tr.GetObject(bt[srcName], OpenMode.ForRead);
                    var dst = new BlockTableRecord();
                    dst.Name = dstName;
                    bt.Add(dst);
                    tr.AddNewlyCreatedDBObject(dst, true);
                    foreach (ObjectId id in src)
                    {
                        var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;
                        var copy = ent.Clone() as Entity;
                        if (copy == null) continue;
                        dst.AppendEntity(copy);
                        tr.AddNewlyCreatedDBObject(copy, true);
                    }
                }
                tr.Commit();
            }
            NvkLog.Write("[НВК] копия блоков листа " + suffix);
            return suffix;
        }

        public static List<string> Labels()
        {
            var labels = new List<string>();
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null)
            {
                labels.Add(WellSheetBlock.StandardLabel);
                return labels;
            }
            var names = new List<string>();
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                foreach (ObjectId id in bt)
                {
                    var rec = tr.GetObject(id, OpenMode.ForRead) as BlockTableRecord;
                    if (rec != null) names.Add(rec.Name);
                }
                tr.Commit();
            }
            var suf = WellSheetBlock.Suffixes(names);
            for (int i = 0; i < suf.Count; i++)
                labels.Add(WellSheetBlock.LabelOf(suf[i]));
            return labels;
        }

        static void Ensure(Database db, Transaction tr)
        {
            NvkLayers.EnsureOne(db, tr, WellSheetBlock.Layer, 7, false, false);
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            for (int i = 0; i < 4; i++)
            {
                string name = WellSheetBlock.StandardName(i);
                if (bt.Has(name)) continue;
                if (!bt.IsWriteEnabled) bt.UpgradeOpen();
                var btr = new BlockTableRecord();
                btr.Name = name;
                bt.Add(btr);
                tr.AddNewlyCreatedDBObject(btr, true);
                var mt = new MText();
                mt.SetDatabaseDefaults();
                mt.Location = Point3d.Origin;
                mt.Attachment = AttachmentPoint.TopLeft;
                mt.TextHeight = 2.5;
                mt.Width = 175.0;
                mt.Contents = WellNotes.ToMText(WellNotes.DefaultBody);
                btr.AppendEntity(mt);
                tr.AddNewlyCreatedDBObject(mt, true);
            }
        }

        static bool HasPieces(Transaction tr, BlockTableRecord ps)
        {
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (string.Equals(ent.Layer, WellSheetBlock.Layer, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static void ErasePieces(Transaction tr, BlockTableRecord ps)
        {
            var kill = new List<ObjectId>();
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (string.Equals(ent.Layer, WellSheetBlock.Layer, StringComparison.OrdinalIgnoreCase))
                    kill.Add(id);
            }
            for (int i = 0; i < kill.Count; i++)
            {
                var ent = tr.GetObject(kill[i], OpenMode.ForWrite) as Entity;
                if (ent != null && !ent.IsErased)
                {
                    try { ent.Erase(); } catch (Exc) { }
                }
            }
        }

        static void ExplodeOnto(Database db, Transaction tr, BlockTableRecord ps, int sheet, string suffix)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            string name = WellSheetBlock.VersionName(sheet, suffix);
            if (!bt.Has(name)) name = WellSheetBlock.StandardName(sheet);
            if (!bt.Has(name)) return;
            double x, y, w, h;
            WellSheetLayout.NoteOnSheet(out x, out y, out w, out h);
            var br = new BlockReference(new Point3d(x, y, 0.0), bt[name]);
            br.SetDatabaseDefaults();
            br.Layer = WellSheetBlock.Layer;
            ps.AppendEntity(br);
            tr.AddNewlyCreatedDBObject(br, true);
            var parts = new DBObjectCollection();
            try { br.Explode(parts); }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] блок листа не разобран: " + ex.Message);
                try { br.Erase(); } catch (Exc) { }
                return;
            }
            try { br.Erase(); } catch (Exc) { }
            foreach (DBObject obj in parts)
            {
                var ent = obj as Entity;
                if (ent == null)
                {
                    obj.Dispose();
                    continue;
                }
                ent.Layer = WellSheetBlock.Layer;
                ps.AppendEntity(ent);
                tr.AddNewlyCreatedDBObject(ent, true);
            }
        }
    }
}
