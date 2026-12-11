using System;
using System.Collections.Generic;
using System.Reflection;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Nvk.Core;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Exc = System.Exception;

namespace Nvk.Cad
{
    /// <summary>
    /// Заготовка листа — блок: рамка, штамп, условные и прочее оформление.
    /// Видовые экраны, заголовок листа и объём остаются на листе.
    /// На лист кладётся копия и сразу разбирается. Чужое оформление с листа снимается.
    /// Уже разобранное «Обновить» не собирает заново. Имя сети в штампе пишется заново.
    /// </summary>
    static class WellSheetNotes
    {
        const int FurnitureCurves = 8;
        const string AlbumLayer = "NVK-ALBUM";
        const string TitleLayer = "NVK-SHEET";
        public static bool BlockCoversSheet(Database db, Transaction tr, int sheet)
        {
            if (db == null || tr == null) return false;
            return SheetGeometry(db, tr, sheet, NvkUiState.WellBlockVer);
        }

        public static void PlaceMissing(Database db, Transaction tr, BlockTableRecord ps, int sheet)
        {
            if (db == null || tr == null || ps == null) return;
            Ensure(db, tr);
            if (SheetGeometry(db, tr, sheet, NvkUiState.WellBlockVer))
            {
                var old = LooseIds(tr, ps);
                int n = ExplodeOnto(db, tr, ps, sheet, NvkUiState.WellBlockVer);
                if (n > 0)
                {
                    EraseSaved(tr, old);
                    NvkLog.Write("[НВК] лист " + WellSheetBlock.StandardName(sheet)
                        + " оформление из блока " + n.ToString());
                }
                else
                    NvkLog.Write("[НВК] лист " + WellSheetBlock.StandardName(sheet) + " блок не скопирован");
                return;
            }
            if (HasPieces(tr, ps)) return;
            ExplodeOnto(db, tr, ps, sheet, NvkUiState.WellBlockVer);
            NvkLog.Write("[НВК] лист " + WellSheetBlock.StandardName(sheet) + " разложен");
        }

        public static int PendingSheet;

        public static string BlockToEdit()
        {
            int sheet = SheetFromAnyAssembly();
            if (sheet < 0 || sheet > 3) sheet = 0;
            EnsureDefs();
            string name = WellSheetBlock.VersionName(sheet, NvkUiState.WellBlockVer ?? "");
            return HasBlock(name) ? name : "";
        }

        /// <summary>
        /// Старая панель живёт в предыдущей сборке и пишет номер листа туда.
        /// Команда новой сборки читает и тот номер, иначе всегда открывается песок.
        /// </summary>
        static int SheetFromAnyAssembly()
        {
            int sheet = PendingSheet;
            try
            {
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    Type t = null;
                    try { t = asms[i].GetType("Nvk.Cad.WellSheetNotes", false); }
                    catch (Exc) { continue; }
                    if (t == null || t == typeof(WellSheetNotes)) continue;
                    var field = t.GetField("PendingSheet", BindingFlags.Public | BindingFlags.Static);
                    if (field == null) continue;
                    object raw = null;
                    try { raw = field.GetValue(null); }
                    catch (Exc) { continue; }
                    if (!(raw is int v) || v < 0 || v > 3 || v == 0) continue;
                    sheet = v;
                }
            }
            catch (Exc) { }
            return sheet;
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
                    string lay = LayoutName(dict, i);
                    if (string.IsNullOrEmpty(lay) || !dict.Contains(lay)) continue;
                    var layout = (Layout)tr.GetObject(dict.GetAt(lay), OpenMode.ForRead);
                    var ps = (BlockTableRecord)tr.GetObject(layout.BlockTableRecordId, OpenMode.ForWrite);
                    bool sheet = SheetGeometry(doc.Database, tr, i, NvkUiState.WellBlockVer);
                    ErasePieces(tr, ps);
                    if (sheet) EraseLoose(tr, ps);
                    ExplodeOnto(doc.Database, tr, ps, i, NvkUiState.WellBlockVer);
                    WellAlbumSheets.TouchStamp(tr, ps, i);
                    n++;
                }
                tr.Commit();
            }
            string ver = WellSheetBlock.LabelOf(NvkUiState.WellBlockVer);
            return "На листах " + n.ToString() + " разобрана версия «" + ver + "».";
        }

        public static string CopyVersion(string raw, out string suffix)
        {
            suffix = WellSheetBlock.CleanSuffix(raw);
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return "Нет чертежа.";
            if (suffix.Length == 0) return "Введите имя копии.";
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                Ensure(doc.Database, tr);
                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                for (int i = 0; i < 4; i++)
                {
                    if (bt.Has(WellSheetBlock.VersionName(i, suffix)))
                        return "Имя «" + suffix + "» уже есть.";
                }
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
                for (int i = 0; i < 4; i++)
                {
                    string name = WellSheetBlock.VersionName(i, suffix);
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
            string label = WellSheetBlock.LabelOf(suffix);
            NvkLog.Write("[НВК] удалён набор блоков " + label + " " + gone.ToString());
            if (gone == 0 && held.Count == 0)
                return "Набора «" + label + "» нет.";
            if (gone == 0)
                return "Набор «" + label + "» не удалён. " + string.Join(", ", held) + ".";
            string msg = "Набор «" + label + "» удалён, блоков " + gone.ToString() + ".";
            if (held.Count > 0)
                msg += " Не сняты: " + string.Join(", ", held) + ".";
            if (suffix.Length == 0)
                msg += " Кнопка листа соберёт стандарт снова с листа.";
            return msg;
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

        public static bool HasSheetPieces(Transaction tr, BlockTableRecord ps)
        {
            if (tr == null || ps == null) return false;
            int curves = 0;
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (!string.Equals(ent.Layer, WellSheetBlock.Layer, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (IsCurve(ent)) curves++;
            }
            return curves >= FurnitureCurves;
        }

        public static string SeedReport()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return "";
            var parts = new List<string>();
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(doc.Database.BlockTableId, OpenMode.ForRead);
                foreach (ObjectId id in bt)
                {
                    var rec = tr.GetObject(id, OpenMode.ForRead) as BlockTableRecord;
                    if (rec == null) continue;
                    string stem, suf;
                    if (!WellSheetBlock.Split(rec.Name, out stem, out suf)) continue;
                    int n = 0;
                    int curves = 0;
                    foreach (ObjectId eid in rec)
                    {
                        var ent = tr.GetObject(eid, OpenMode.ForRead) as Entity;
                        if (ent == null || ent.IsErased) continue;
                        n++;
                        if (IsCurve(ent)) curves++;
                    }
                    parts.Add(rec.Name + "=" + n.ToString() + "/" + curves.ToString());
                }
                tr.Commit();
            }
            return string.Join(" ", parts.ToArray());
        }

        static void Ensure(Database db, Transaction tr)
        {
            NvkLayers.EnsureOne(db, tr, WellSheetBlock.Layer, 7, false, false);
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            for (int i = 0; i < 4; i++)
            {
                string name = WellSheetBlock.StandardName(i);
                if (!bt.Has(name))
                {
                    if (!bt.IsWriteEnabled) bt.UpgradeOpen();
                    var btr = new BlockTableRecord();
                    btr.Name = name;
                    bt.Add(btr);
                    tr.AddNewlyCreatedDBObject(btr, true);
                    if (!TryFillFromSheet(db, tr, btr, i))
                        AddNote(btr, tr);
                    continue;
                }
                var have = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForRead);
                if (!IsNoteOnly(tr, have)) continue;
                if (OpenInEditor(db, have)) continue;
                TryFillFromSheet(db, tr, have, i);
            }
            FillNoteCopies(db, tr, bt);
        }

        static void FillNoteCopies(Database db, Transaction tr, BlockTable bt)
        {
            var names = new List<string>();
            foreach (ObjectId id in bt)
            {
                var rec = tr.GetObject(id, OpenMode.ForRead) as BlockTableRecord;
                if (rec == null) continue;
                string stem, suf;
                if (!WellSheetBlock.Split(rec.Name, out stem, out suf)) continue;
                if (string.IsNullOrEmpty(suf)) continue;
                if (!IsNoteOnly(tr, rec)) continue;
                names.Add(rec.Name);
            }
            for (int i = 0; i < names.Count; i++)
            {
                if (!bt.Has(names[i])) continue;
                var btr = (BlockTableRecord)tr.GetObject(bt[names[i]], OpenMode.ForRead);
                if (OpenInEditor(db, btr)) continue;
                string stem, suf;
                if (!WellSheetBlock.Split(btr.Name, out stem, out suf)) continue;
                int sheet = WellSheetBlock.SheetIndex(stem);
                if (sheet < 0) continue;
                TryFillFromSheet(db, tr, btr, sheet);
            }
        }

        static bool TryFillFromSheet(Database db, Transaction tr, BlockTableRecord btr, int sheet)
        {
            if (btr == null || OpenInEditor(db, btr)) return false;
            var ps = PaperOf(db, tr, sheet);
            if (ps == null) return false;
            var ids = new ObjectIdCollection();
            int curves = 0;
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased || SkipFurniture(ent)) continue;
                ids.Add(id);
                if (IsCurve(ent)) curves++;
            }
            if (curves < FurnitureCurves || ids.Count < FurnitureCurves) return false;
            try
            {
                if (!btr.IsWriteEnabled) btr.UpgradeOpen();
                ClearBlock(tr, btr);
                db.DeepCloneObjects(ids, btr.ObjectId, new IdMapping(), false);
                NvkLog.Write("[НВК] блок " + btr.Name + " оформление " + ids.Count.ToString());
                return true;
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] блок " + (btr.Name ?? "") + " оформление: " + ex.Message);
                if (CountLive(tr, btr) == 0) AddNote(btr, tr);
                return false;
            }
        }

        static void AddNote(BlockTableRecord btr, Transaction tr)
        {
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

        static string LayoutName(DBDictionary dict, int sheet)
        {
            if (dict == null || sheet < 0 || sheet >= WellAlbum.LayoutNames.Length) return null;
            string lay = WellAlbum.LayoutNames[sheet];
            if (dict.Contains(lay)) return lay;
            string needle;
            switch (sheet)
            {
                case 0: needle = "песок"; break;
                case 1: needle = "разработ"; break;
                case 2: needle = "колод"; break;
                default: needle = "засып"; break;
            }
            foreach (DBDictionaryEntry ent in dict)
            {
                string key = ent.Key ?? "";
                if (key.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0)
                    return key;
            }
            return null;
        }

        static BlockTableRecord PaperOf(Database db, Transaction tr, int sheet)
        {
            if (sheet < 0 || sheet >= WellAlbum.LayoutNames.Length) return null;
            var dict = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            string lay = LayoutName(dict, sheet);
            if (string.IsNullOrEmpty(lay) || !dict.Contains(lay)) return null;
            var layout = (Layout)tr.GetObject(dict.GetAt(lay), OpenMode.ForRead);
            return tr.GetObject(layout.BlockTableRecordId, OpenMode.ForRead) as BlockTableRecord;
        }

        static bool SkipFurniture(Entity ent)
        {
            if (ent is Viewport) return true;
            string layer = ent.Layer ?? "";
            if (string.Equals(layer, AlbumLayer, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(layer, TitleLayer, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool IsCurve(Entity ent)
        {
            return ent is Line || ent is Polyline || ent is Polyline2d
                || ent is Circle || ent is Arc || ent is Hatch
                || ent is Solid || ent is BlockReference || ent is Dimension;
        }

        static bool IsNoteOnly(Transaction tr, BlockTableRecord btr)
        {
            int n = 0;
            foreach (ObjectId id in btr)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                n++;
                if (ent is MText || ent is DBText) continue;
                return false;
            }
            return n > 0 && n <= 4;
        }

        static bool OpenInEditor(Database db, BlockTableRecord btr)
        {
            try
            {
                return btr != null && btr.ObjectId == db.CurrentSpaceId;
            }
            catch (Exc)
            {
                return false;
            }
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

        static void ClearBlock(Transaction tr, BlockTableRecord btr)
        {
            var kill = new List<ObjectId>();
            foreach (ObjectId id in btr) kill.Add(id);
            for (int i = 0; i < kill.Count; i++)
            {
                var ent = tr.GetObject(kill[i], OpenMode.ForWrite) as Entity;
                if (ent != null && !ent.IsErased)
                {
                    try { ent.Erase(); } catch (Exc) { }
                }
            }
        }

        static bool SheetGeometry(Database db, Transaction tr, int sheet, string suffix)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            string name = WellSheetBlock.VersionName(sheet, suffix);
            if (!bt.Has(name)) name = WellSheetBlock.StandardName(sheet);
            if (!bt.Has(name)) return false;
            var btr = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForRead);
            int curves = 0;
            foreach (ObjectId id in btr)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (IsCurve(ent)) curves++;
            }
            return curves >= FurnitureCurves;
        }

        static void EraseLoose(Transaction tr, BlockTableRecord ps)
        {
            var kill = new List<ObjectId>();
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (SkipFurniture(ent)) continue;
                kill.Add(id);
            }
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

        static List<ObjectId> LooseIds(Transaction tr, BlockTableRecord ps)
        {
            var ids = new List<ObjectId>();
            if (tr == null || ps == null) return ids;
            foreach (ObjectId id in ps)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                if (SkipFurniture(ent)) continue;
                ids.Add(id);
            }
            return ids;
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

        static int ExplodeOnto(Database db, Transaction tr, BlockTableRecord ps, int sheet, string suffix)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            string name = WellSheetBlock.VersionName(sheet, suffix);
            if (!bt.Has(name)) name = WellSheetBlock.StandardName(sheet);
            if (!bt.Has(name)) return 0;
            double x, y, w, h;
            WellSheetLayout.NoteOnSheet(out x, out y, out w, out h);
            var src = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForRead);
            int curves = 0;
            var ids = new ObjectIdCollection();
            foreach (ObjectId id in src)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null || ent.IsErased) continue;
                ids.Add(id);
                if (IsCurve(ent)) curves++;
            }
            bool full = curves >= FurnitureCurves;
            if (full)
                return CopyFurniture(db, tr, ps, ids);
            if (ids.Count == 0) return 0;
            var at = new Point3d(x, y, 0.0);
            var br = new BlockReference(at, bt[name]);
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
                return 0;
            }
            try { br.Erase(); } catch (Exc) { }
            int n = 0;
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
                n++;
            }
            return n;
        }

        static int CopyFurniture(Database db, Transaction tr, BlockTableRecord ps, ObjectIdCollection ids)
        {
            if (db == null || tr == null || ps == null || ids == null || ids.Count == 0) return 0;
            double ox, oy;
            bool shift = TryFrameShift(tr, ids, out ox, out oy);
            try
            {
                var map = new IdMapping();
                db.DeepCloneObjects(ids, ps.ObjectId, map, false);
                int n = 0;
                var placed = new ObjectIdCollection();
                var front = new ObjectIdCollection();
                foreach (IdPair pair in map)
                {
                    if (!pair.IsCloned) continue;
                    var ent = tr.GetObject(pair.Value, OpenMode.ForRead) as Entity;
                    if (ent == null || ent.IsErased) continue;
                    if (ent.OwnerId != ps.ObjectId) continue;
                    n++;
                    placed.Add(ent.ObjectId);
                    if (!(ent is Hatch) && !(ent is Solid) && !(ent is Wipeout))
                        front.Add(ent.ObjectId);
                    try
                    {
                        if (!ent.IsWriteEnabled) ent.UpgradeOpen();
                        ent.Layer = WellSheetBlock.Layer;
                        if (ent.Annotative == AnnotativeStates.True)
                            ent.Annotative = AnnotativeStates.False;
                    }
                    catch (Exc) { }
                }
                if (shift && n > 0)
                {
                    var move = Matrix3d.Displacement(new Vector3d(-ox, -oy, 0.0));
                    for (int i = 0; i < placed.Count; i++)
                    {
                        var ent = tr.GetObject(placed[i], OpenMode.ForRead) as Entity;
                        if (ent == null || ent.IsErased) continue;
                        try
                        {
                            if (!ent.IsWriteEnabled) ent.UpgradeOpen();
                            ent.TransformBy(move);
                        }
                        catch (Exc) { }
                    }
                    NvkLog.Write("[НВК] блок листа на бумагу "
                        + (-ox).ToString("0.0") + "," + (-oy).ToString("0.0"));
                }
                if (front.Count > 0)
                {
                    try
                    {
                        var order = (DrawOrderTable)tr.GetObject(ps.DrawOrderTableId, OpenMode.ForWrite);
                        order.MoveToTop(front);
                    }
                    catch (Exc) { }
                }
                return n;
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] блок листа копия: " + ex.Message);
                return 0;
            }
        }

        /// <summary>Рамка блока далеко от (0,0) — сдвинуть её в угол листа.</summary>
        static bool TryFrameShift(Transaction tr, ObjectIdCollection ids, out double ox, out double oy)
        {
            ox = 0.0;
            oy = 0.0;
            if (tr == null || ids == null) return false;
            var ax = new List<double>();
            var ay = new List<double>();
            var bx = new List<double>();
            var by = new List<double>();
            for (int i = 0; i < ids.Count; i++)
                AddFrameSegs(tr, ids[i], ax, ay, bx, by);
            if (!SheetSnap.FrameCorner(ax, ay, bx, by, out ox, out oy)) return false;
            return Math.Abs(ox) > 40.0 || Math.Abs(oy) > 40.0;
        }

        static void AddFrameSegs(Transaction tr, ObjectId id,
            List<double> ax, List<double> ay, List<double> bx, List<double> by)
        {
            var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
            if (ent == null || ent.IsErased) return;
            var ln = ent as Line;
            if (ln != null)
            {
                ax.Add(ln.StartPoint.X);
                ay.Add(ln.StartPoint.Y);
                bx.Add(ln.EndPoint.X);
                by.Add(ln.EndPoint.Y);
                return;
            }
            var pl = ent as Polyline;
            if (pl == null || pl.NumberOfVertices < 2) return;
            int n = pl.NumberOfVertices;
            int last = pl.Closed ? n : n - 1;
            for (int i = 0; i < last; i++)
            {
                var a = pl.GetPoint2dAt(i);
                var b = pl.GetPoint2dAt((i + 1) % n);
                ax.Add(a.X);
                ay.Add(a.Y);
                bx.Add(b.X);
                by.Add(b.Y);
            }
        }
    }
}
