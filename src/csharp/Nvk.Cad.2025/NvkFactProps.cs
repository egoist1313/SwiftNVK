using System;
using System.Collections.Specialized;
using System.Globalization;
using Autodesk.Aec.PropertyData;
using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using Nvk.Core;
using Exc = System.Exception;

namespace Nvk.Cad
{
    /// <summary>
    /// Отметки факта в наборах свойств «НВК колодец» и «НВК труба».
    /// Пустое свойство заполняется расчётом. «Пересчитать рандом» перезаписывает.
    /// Ручная правка остаётся до следующего пересчёта.
    /// </summary>
    static class NvkFactProps
    {
        public const string WellSet = "НВК колодец";
        public const string PipeSet = "НВК труба";

        public const string Rim = "Люк, м";
        public const string WellBot = "Низ колодца, м";
        public const string BermL = "Бровка слева, м";
        public const string BermR = "Бровка справа, м";
        public const string Pit = "Дно котлована, м";
        public const string Sand = "Верх песка, м";

        static readonly string[] Pipe0 =
        {
            "Дно начало, м", "Песок начало, м", "Лоток начало, м", "Защита начало, м", "Засыпка начало, м"
        };
        static readonly string[] Pipe1 =
        {
            "Дно конец, м", "Песок конец, м", "Лоток конец, м", "Защита конец, м", "Засыпка конец, м"
        };

        static Database _db;
        static ObjectId _wellDef = ObjectId.Null;
        static ObjectId _pipeDef = ObjectId.Null;

        public static void ApplyPitSand(Transaction tr, Database db, string handle, bool rewrite,
            ref double pit, ref double sand)
        {
            if (tr == null || db == null || string.IsNullOrEmpty(handle)) return;
            try
            {
                var obj = Open(tr, db, handle);
                if (obj == null) return;
                var def = Ensure(tr, db, WellSet, WellNames(), false);
                if (def.IsNull) return;
                Take(tr, obj, def, Pit, rewrite, ref pit);
                Take(tr, obj, def, Sand, rewrite, ref sand);
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] свойства колодца " + handle + ": " + ex.Message);
            }
        }

        public static void ApplyWell(Transaction tr, Database db, string handle, bool rewrite,
            ref double bermL, ref double bermR, ref double pit, ref double sand,
            ref double rim, ref double bot)
        {
            if (tr == null || db == null || string.IsNullOrEmpty(handle)) return;
            try
            {
                var obj = Open(tr, db, handle);
                if (obj == null) return;
                var def = Ensure(tr, db, WellSet, WellNames(), false);
                if (def.IsNull) return;
                Take(tr, obj, def, BermL, rewrite, ref bermL);
                Take(tr, obj, def, BermR, rewrite, ref bermR);
                Take(tr, obj, def, Pit, rewrite, ref pit);
                Take(tr, obj, def, Sand, rewrite, ref sand);
                Take(tr, obj, def, Rim, rewrite, ref rim);
                Take(tr, obj, def, WellBot, rewrite, ref bot);
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] свойства колодца " + handle + ": " + ex.Message);
            }
        }

        /// <summary>
        /// Концы трубы. Возвращает поправки к ряду. Недостающее или новый набор записывается.
        /// </summary>
        public static void ApplyPipe(Transaction tr, Database db, string handle, bool[] rewrite,
            double[] rolled0, double[] rolled1, double[] d0, double[] d1)
        {
            if (d0 == null || d1 == null) return;
            for (int i = 0; i < 5; i++)
            {
                d0[i] = 0.0;
                d1[i] = 0.0;
            }
            if (tr == null || db == null || string.IsNullOrEmpty(handle)) return;
            if (rolled0 == null || rolled1 == null || rolled0.Length < 5 || rolled1.Length < 5) return;
            try
            {
                var obj = Open(tr, db, handle);
                if (obj == null) return;
                var def = Ensure(tr, db, PipeSet, PipeNames(), true);
                if (def.IsNull) return;
                for (int i = 0; i < 5; i++)
                {
                    bool fresh = rewrite != null && i < rewrite.Length && rewrite[i];
                    d0[i] = End(tr, obj, def, Pipe0[i], rolled0[i], fresh);
                    d1[i] = End(tr, obj, def, Pipe1[i], rolled1[i], fresh);
                }
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] свойства трубы " + handle + ": " + ex.Message);
            }
        }

        static double End(Transaction tr, DBObject obj, ObjectId def, string name, double rolled, bool rewrite)
        {
            double stored;
            if (!rewrite && TryGet(tr, obj, def, name, out stored))
                return FactShift.Delta(stored, rolled);
            Set(tr, obj, def, name, rolled);
            return 0.0;
        }

        static void Take(Transaction tr, DBObject obj, ObjectId def, string name, bool rewrite, ref double rolled)
        {
            double stored;
            if (!rewrite && TryGet(tr, obj, def, name, out stored))
            {
                rolled = stored;
                return;
            }
            Set(tr, obj, def, name, rolled);
        }

        static string[] WellNames()
        {
            return new[] { Rim, WellBot, BermL, BermR, Pit, Sand };
        }

        static string[] PipeNames()
        {
            var n = new string[10];
            for (int i = 0; i < 5; i++)
            {
                n[i] = Pipe0[i];
                n[i + 5] = Pipe1[i];
            }
            return n;
        }

        static ObjectId Ensure(Transaction tr, Database db, string setName, string[] names, bool pipe)
        {
            if (_db != db)
            {
                _db = db;
                _wellDef = ObjectId.Null;
                _pipeDef = ObjectId.Null;
            }
            ObjectId cached = pipe ? _pipeDef : _wellDef;
            if (!cached.IsNull && !cached.IsErased)
            {
                EnsureNames(tr, cached, names);
                return cached;
            }
            var dict = new DictionaryPropertySetDefinitions(db);
            ObjectId id = ObjectId.Null;
            if (dict.Has(setName, tr))
                id = dict.GetAt(setName);
            if (id.IsNull)
            {
                var def = new PropertySetDefinition();
                def.SetToStandard(db);
                def.SubSetDatabaseDefaults(db);
                def.Description = "Отметки факта. Построение читает их, пересчёт рандома записывает новый набор.";
                def.IsVisible = true;
                def.IsWriteable = true;
                var filter = new StringCollection();
                string cls = pipe ? Rx(typeof(Autodesk.Civil.DatabaseServices.Pipe))
                    : Rx(typeof(Autodesk.Civil.DatabaseServices.Structure));
                if (!string.IsNullOrEmpty(cls))
                {
                    filter.Add(cls);
                    def.SetAppliesToFilter(filter, false);
                    def.AppliesToAll = false;
                }
                else
                    def.AppliesToAll = true;
                for (int i = 0; i < names.Length; i++)
                    def.Definitions.Add(Make(names[i]));
                dict.AddNewRecord(setName, def);
                tr.AddNewlyCreatedDBObject(def, true);
                id = def.ObjectId;
                NvkLog.Write("[НВК] набор «" + setName + "»  класс " + (cls ?? "все"));
            }
            else
                EnsureNames(tr, id, names);
            if (pipe) _pipeDef = id;
            else _wellDef = id;
            return id;
        }

        static void EnsureNames(Transaction tr, ObjectId id, string[] names)
        {
            if (id.IsNull || names == null) return;
            var def = tr.GetObject(id, OpenMode.ForRead) as PropertySetDefinition;
            if (def == null) return;
            bool miss = false;
            for (int i = 0; i < names.Length; i++)
            {
                if (def.Definitions.IndexOf(names[i]) < 0)
                {
                    miss = true;
                    break;
                }
            }
            if (!miss) return;
            if (!def.IsWriteEnabled) def.UpgradeOpen();
            for (int i = 0; i < names.Length; i++)
            {
                if (def.Definitions.IndexOf(names[i]) >= 0) continue;
                def.Definitions.Add(Make(names[i]));
            }
        }

        static PropertyDefinition Make(string name)
        {
            var p = new PropertyDefinition();
            p.Name = name;
            p.DataType = Autodesk.Aec.PropertyData.DataType.Real;
            p.IsVisible = true;
            p.DefaultIsUnspecified = true;
            return p;
        }

        static string Rx(Type t)
        {
            try
            {
                var c = RXObject.GetClass(t);
                return c != null ? c.Name : null;
            }
            catch (Exc) { return null; }
        }

        static DBObject Open(Transaction tr, Database db, string handle)
        {
            long h;
            if (!long.TryParse(handle, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out h))
                return null;
            ObjectId id;
            if (!db.TryGetObjectId(new Handle(h), out id) || id.IsNull || !id.IsValid)
                return null;
            try { return tr.GetObject(id, OpenMode.ForRead, false); }
            catch (Exc) { return null; }
        }

        static PropertySet SetOf(Transaction tr, DBObject obj, ObjectId def, bool write)
        {
            if (obj == null || def.IsNull) return null;
            ObjectId psId = PropertyDataServices.GetPropertySet(obj, def);
            if (psId.IsNull)
            {
                if (!obj.IsWriteEnabled) obj.UpgradeOpen();
                PropertyDataServices.AddPropertySet(obj, def);
                psId = PropertyDataServices.GetPropertySet(obj, def);
            }
            if (psId.IsNull) return null;
            var ps = tr.GetObject(psId, write ? OpenMode.ForWrite : OpenMode.ForRead) as PropertySet;
            if (ps != null && write && !ps.IsWriteEnabled) ps.UpgradeOpen();
            return ps;
        }

        static bool TryGet(Transaction tr, DBObject obj, ObjectId def, string name, out double z)
        {
            z = 0.0;
            var ps = SetOf(tr, obj, def, false);
            if (ps == null) return false;
            int id;
            try { id = ps.PropertyNameToId(name); }
            catch (Exc) { return false; }
            object v;
            try { v = ps.GetAt(id); }
            catch (Exc) { return false; }
            if (v is double d)
            {
                if (double.IsNaN(d) || double.IsInfinity(d)) return false;
                z = d;
                return true;
            }
            if (v is float f)
            {
                z = f;
                return true;
            }
            return false;
        }

        static void Set(Transaction tr, DBObject obj, ObjectId def, string name, double z)
        {
            var ps = SetOf(tr, obj, def, true);
            if (ps == null) return;
            int id;
            try { id = ps.PropertyNameToId(name); }
            catch (Exc) { return; }
            ps.SetAt(id, z);
        }
    }
}
