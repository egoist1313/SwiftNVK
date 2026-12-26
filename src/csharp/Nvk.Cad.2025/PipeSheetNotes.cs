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
    /// Оформление листов труб — блок, как у колодцев.
    /// Видовые экраны, рамка видового и заголовок листа остаются на листе.
    /// Полный блок копируется на лист и сразу разбирается.
    /// Пустой блок один раз забирает оформление с листа и больше его не затирает,
    /// пока в блоке нет рамки.
    /// </summary>
    static class PipeSheetNotes
    {
        const int FurnitureCurves = 8;
        const string TitleLayer = "NVK-SHEET";
        const string VpLayer = "NVK-VP";
        public static int PendingSheet;

        public static bool Covers(Database db, Transaction tr, ProfileKind kind)
        {
            if (db == null || tr == null) return false;
            int sheet = PipeSheetBlock.KindIndex(kind);
            if (sheet < 0) return false;
            return SheetGeometry(db, tr, sheet, NvkUiState.PipeBlockVer);
        }

        public static void Place(Database db, Transaction tr, BlockTableRecord ps, ProfileKind kind)
        {
            if (db == null || tr == null || ps == null) return;
            int sheet = PipeSheetBlock.KindIndex(kind);
            if (sheet < 0) return;
            Ensure(db, tr);
            if (SheetGeometry(db, tr, sheet, NvkUiState.PipeBlockVer))
            {
                var old = LooseIds(tr, ps);
                int n = CopyFurniture(db, tr, ps, sheet, NvkUiState.PipeBlockVer);
                if (n > 0)
                {
                    EraseSaved(tr, old);
                    NvkLog.Write("[НВК] лист труб " + PipeSheetBlock.StandardName(sheet)
                        + " оформление из блока " + n.ToString());
                }
                return;
            }
            if (HasPieces(tr, ps)) return;
            TryFillFromSheet(db, tr, sheet, ps);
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
                foreach (DBDictionaryEntry ent in dict)
                {
                    var layout = tr.GetObject(ent.Value, OpenMode.ForRead) as Layout;
                    if (layout == null) continue;
                    ProfileKind kind;
                    if (!NvkSheets.TryKind(layout.LayoutName, out kind)) continue;
                    var ps = (BlockTableRecord)tr.GetObject(layout.BlockTableRecordId, OpenMode.ForWrite);
                    int sheet = PipeSheetBlock.KindIndex(kind);
                    if (sheet < 0) continue;
                    bool full = SheetGeometry(doc.Database, tr, sheet, NvkUiState.PipeBlockVer);
                    ErasePieces(tr, ps);
                    if (full) EraseLoose(tr, ps);
                    CopyFurniture(doc.Database, tr, ps, sheet, NvkUiState.PipeBlockVer);
                    n++;
                }
                tr.Commit();
            }
            string ver = PipeSheetBlock.LabelOf(NvkUiState.PipeBlockVer);
            return "На листах труб " + n.ToString() + " разобрана версия «" + ver + "».";
        }

        public static string CopyVersion(string raw, out string suffix)
        {
            suffix = PipeSheetBlock.CleanSuffix(raw);
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return "Нет чертежа.";
            if (suffix.Length == 0) return "Введите имя копии.";
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                Ensure(doc.Database, tr);
                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                for (int i = 0; i < PipeSheetBlock.Count; i++)
                {
                    if (bt.Has(PipeSheetBlock.VersionName(i, suffix)))
                        return "Имя «" + suffix + "» уже есть.";
                }
                string from = NvkUiState.PipeBlockVer ?? "";
                if (!bt.IsWriteEnabled) bt.UpgradeOpen();
                for (int i = 0; i < PipeSheetBlock.Count; i++)
                {
                    string srcName = PipeSheetBlock.VersionName(i, from);
                    if (!bt.Has(srcName)) srcName = PipeSheetBlock.StandardName(i);
                    if (!bt.Has(srcName)) continue;
                    string dstName = PipeSheetBlock.VersionName(i, suffix);
                    if (bt.Has(dstName)) continue;
                    var src = (BlockTableRecord)tr.GetObject(bt[srcName], OpenMode.ForRead);
                    var dst = new BlockTableRecord();
                    dst.Name = dstName;
                    bt.Add(dst);
                    tr.AddNewlyCreatedDBObject(dst, true);
                    foreach (ObjectId id in src)
                    {
                        var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (ent == null || ent.IsErased) continue;
                        var copy = ent.Clone() as Entity;
                        if (copy == null) continue;
                        dst.AppendEntity(copy);
                        tr.AddNewlyCreatedDBObject(copy, true);
                    }
                }
                tr.Commit();
            }
            NvkLog.Write("[НВК] копия блоков листа труб " + suffix);
            return "";
        }

        public static string DeleteVersion(string suffix)
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return "Нет чертежа.";
            suffix = suffix ?? "";
            int gone = 0;
            var held = new List<string>();
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                for (int i = 0; i < PipeSheetBlock.Count; i++)
                {
                    string name = PipeSheetBlock.VersionName(i, suffix);
                    if (!bt.Has(name)) continue;
                    var btr = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForRead);
                    if (btr.IsLayout || btr.IsErased) continue;
                    if (btr.ObjectId == doc.Database.CurrentSpaceId)
                    {
                        held.Add(name + " открыт в редакторе");
                        continue;
                    }
                    ObjectIdCollection refs = null;
                    try { refs = btr.GetBlockReferenceIds(true, true); }
                    catch (Exc) { refs = null; }
                    if (refs != null && refs.Count > 0)
                    {
                        held.Add(name + " стоит вставкой");
                        continue;
                    }
                    try
                    {
                        if (!btr.IsWriteEnabled) btr.UpgradeOpen();
                        btr.Erase();
                        gone++;
                    }
                    catch (Exc)
                    {
                        held.Add(name);
                    }
                }
                tr.Commit();
            }
            string label = PipeSheetBlock.LabelOf(suffix);
            if (gone == 0 && held.Count == 0)
                return "Набора «" + label + "» нет.";
            if (gone == 0)
                return "Набор «" + label + "» не удалён. " + string.Join(", ", held) + ".";
            string msg = "Набор «" + label + "» удалён, блоков " + gone.ToString() + ".";
            if (held.Count > 0)
                msg += " Не сняты: " + string.Join(", ", held) + ".";
            return msg;
        }

        public static List<string> Labels()
        {
            var labels = new List<string>();
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null)
            {
                labels.Add(PipeSheetBlock.StandardLabel);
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
            var suf = PipeSheetBlock.Suffixes(names);
            for (int i = 0; i < suf.Count; i++)
                labels.Add(PipeSheetBlock.LabelOf(suf[i]));
            return labels;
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

        static void Ensure(Database db, Transaction tr)
        {
            NvkLayers.EnsureOne(db, tr, PipeSheetBlock.Layer, 7, false, false);
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            for (int i = 0; i < PipeSheetBlock.Count; i++)
            {
                string name = PipeSheetBlock.StandardName(i);
                if (bt.Has(name)) continue;
                if (!bt.IsWriteEnabled) bt.UpgradeOpen();
                var btr = new BlockTableRecord();
                btr.Name = name;
                bt.Add(btr);
                tr.AddNewlyCreatedDBObject(btr, true);
            }
        }

        static bool SheetGeometry(Database db, Transaction tr, int sheet, string suffix)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            string name = PipeSheetBlock.VersionName(sheet, suffix);
            if (!bt.Has(name)) name = PipeSheetBlock.StandardName(sheet);
            if (!bt.Has(name)) return false;
            var btr = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForRead);
            if (OpenInEditor(db, btr)) return false;
            int curves = 0;
            foreach (ObjectId id in btr)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (IsCurve(ent)) curves++;
            }
            return curves >= FurnitureCurves;
        }

        static void TryFillFromSheet(Database db, Transaction tr, int sheet, BlockTableRecord ps)
        {
            if (ps == null) return;
            var ids = new ObjectIdCollection();
            int curves = 0;
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased || SkipFurniture(ent)) continue;
                ids.Add(id);
                if (IsCurve(ent)) curves++;
            }
            if (curves < FurnitureCurves) return;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            string name = PipeSheetBlock.VersionName(sheet, NvkUiState.PipeBlockVer);
            if (!bt.Has(name)) name = PipeSheetBlock.StandardName(sheet);
            if (!bt.Has(name)) return;
            var btr = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForRead);
            if (OpenInEditor(db, btr)) return;
            if (CountLive(tr, btr) > 0) return;
            try
            {
                db.DeepCloneObjects(ids, btr.ObjectId, new IdMapping(), false);
                NvkLog.Write("[НВК] блок " + btr.Name + " оформление с листа " + ids.Count.ToString());
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] блок " + btr.Name + " оформление: " + ex.Message);
            }
        }

        static int CopyFurniture(Database db, Transaction tr, BlockTableRecord ps, int sheet, string suffix)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            string name = PipeSheetBlock.VersionName(sheet, suffix);
            if (!bt.Has(name)) name = PipeSheetBlock.StandardName(sheet);
            if (!bt.Has(name)) return 0;
            var src = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForRead);
            if (OpenInEditor(db, src)) return 0;
            var ids = new ObjectIdCollection();
            int curves = 0;
            foreach (ObjectId id in src)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                ids.Add(id);
                if (IsCurve(ent)) curves++;
            }
            if (curves < FurnitureCurves || ids.Count == 0) return 0;
            try
            {
                var map = new IdMapping();
                db.DeepCloneObjects(ids, ps.ObjectId, map, false);
                int n = 0;
                foreach (IdPair pair in map)
                {
                    if (!pair.IsCloned) continue;
                    var ent = tr.GetObject(pair.Value, OpenMode.ForRead) as Entity;
                    if (ent == null || ent.IsErased) continue;
                    if (ent.OwnerId != ps.ObjectId) continue;
                    n++;
                    try
                    {
                        if (!ent.IsWriteEnabled) ent.UpgradeOpen();
                        ent.Layer = PipeSheetBlock.Layer;
                        if (ent.Annotative == AnnotativeStates.True)
                            ent.Annotative = AnnotativeStates.False;
                    }
                    catch (Exc) { }
                }
                return n;
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] блок листа труб копия: " + ex.Message);
                return 0;
            }
        }

        static bool SkipFurniture(Entity ent)
        {
            if (ent is Viewport) return true;
            string layer = ent.Layer ?? "";
            if (string.Equals(layer, TitleLayer, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(layer, VpLayer, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(layer, PipeSheetBlock.Layer, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool IsCurve(Entity ent)
        {
            return ent is Line || ent is Polyline || ent is Polyline2d
                || ent is Circle || ent is Arc || ent is Hatch
                || ent is Solid || ent is BlockReference || ent is Dimension;
        }

        static bool OpenInEditor(Database db, BlockTableRecord btr)
        {
            try { return btr != null && btr.ObjectId == db.CurrentSpaceId; }
            catch (Exc) { return false; }
        }

        static int CountLive(Transaction tr, BlockTableRecord btr)
        {
            int n = 0;
            foreach (ObjectId id in btr)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent != null && !ent.IsErased) n++;
            }
            return n;
        }

        static bool HasPieces(Transaction tr, BlockTableRecord ps)
        {
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (string.Equals(ent.Layer, PipeSheetBlock.Layer, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static List<ObjectId> LooseIds(Transaction tr, BlockTableRecord ps)
        {
            var ids = new List<ObjectId>();
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased || SkipFurniture(ent)) continue;
                ids.Add(id);
            }
            return ids;
        }

        static void ErasePieces(Transaction tr, BlockTableRecord ps)
        {
            var kill = new List<ObjectId>();
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (string.Equals(ent.Layer, PipeSheetBlock.Layer, StringComparison.OrdinalIgnoreCase))
                    kill.Add(id);
            }
            EraseSaved(tr, kill);
        }

        static void EraseLoose(Transaction tr, BlockTableRecord ps)
        {
            EraseSaved(tr, LooseIds(tr, ps));
        }

        static void EraseSaved(Transaction tr, List<ObjectId> kill)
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
            for (int i = 0; i < relock.Count; i++)
            {
                try { relock[i].IsLocked = true; }
                catch (Exc) { }
            }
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
    }
}
