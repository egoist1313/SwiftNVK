using System;
using System.Collections.Specialized;
using System.Globalization;
using Autodesk.Aec.PropertyData;
using Autodesk.Aec.PropertyData.DatabaseServices;
using Autodesk.AutoCAD.ApplicationServices;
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
        static Database _fmtDb;
        static ObjectId _fmt = ObjectId.Null;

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
                NvkLog.Write("[НВК] свойства колодца " + handle + ": " + Detail(ex));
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
                NvkLog.Write("[НВК] свойства колодца " + handle + ": " + Detail(ex));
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
                NvkLog.Write("[НВК] свойства трубы " + handle + ": " + Detail(ex));
            }
        }

        /// <summary>Прочитать число, не создавая набор. Палитра обновляется часто.</summary>
        public static bool TryPeek(Database db, string handle, bool pipe, string name, out double z)
        {
            z = 0.0;
            if (db == null || string.IsNullOrEmpty(handle) || string.IsNullOrEmpty(name)) return false;
            var tm = db.TransactionManager;
            Transaction tr = tm.TopTransaction;
            OpenCloseTransaction own = null;
            if (tr == null)
            {
                own = tm.StartOpenCloseTransaction();
                tr = own;
            }
            try
            {
                return Peek(tr, db, handle, pipe, name, out z);
            }
            catch (Exc)
            {
                return false;
            }
            finally
            {
                if (own != null)
                {
                    try { own.Commit(); } catch (Exc) { }
                    own.Dispose();
                }
            }
        }

        /// <summary>Записать число из палитры. Набор создаётся, если его ещё нет.</summary>
        public static void WriteValue(Database db, string handle, bool pipe, string name, double z)
        {
            if (db == null || string.IsNullOrEmpty(handle) || string.IsNullOrEmpty(name)) return;
            if (double.IsNaN(z) || double.IsInfinity(z)) return;
            Document doc = null;
            try
            {
                Document mdi = Application.DocumentManager.MdiActiveDocument;
                if (mdi != null && mdi.Database == db) doc = mdi;
            }
            catch (Exc) { }
            DocumentLock locker = null;
            try
            {
                if (doc != null) locker = doc.LockDocument();
                var tm = db.TransactionManager;
                Transaction top = tm.TopTransaction;
                Transaction tr = top ?? tm.StartTransaction();
                try
                {
                    DBObject obj = Open(tr, db, handle);
                    if (obj == null)
                    {
                        if (top == null) tr.Abort();
                        return;
                    }
                    ObjectId def = Ensure(tr, db, pipe ? PipeSet : WellSet,
                        pipe ? PipeNames() : WellNames(), pipe);
                    if (!def.IsNull) Set(tr, obj, def, name, z);
                    if (top == null) tr.Commit();
                }
                catch (Exc ex)
                {
                    NvkLog.Write("[НВК] запись «" + name + "»: " + Detail(ex));
                    if (top == null)
                    {
                        try { tr.Abort(); } catch (Exc) { }
                    }
                }
                finally
                {
                    if (top == null) tr.Dispose();
                }
            }
            finally
            {
                if (locker != null) locker.Dispose();
            }
        }

        public static string[] PipeLabels()
        {
            return PipeNames();
        }

        public static string[] WellLabels()
        {
            return WellNames();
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
            string cls = pipe ? Rx(typeof(Autodesk.Civil.DatabaseServices.Pipe))
                : Rx(typeof(Autodesk.Civil.DatabaseServices.Structure));
            Register(cls);
            ObjectId cached = pipe ? _pipeDef : _wellDef;
            if (!cached.IsNull && !cached.IsErased)
            {
                Allow(tr, cached, cls);
                EnsureNames(tr, db, cached, names);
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
                ApplyFilter(def, cls, setName);
                for (int i = 0; i < names.Length; i++)
                    def.Definitions.Add(Make(db, names[i]));
                dict.AddNewRecord(setName, def);
                tr.AddNewlyCreatedDBObject(def, true);
                id = def.ObjectId;
                NvkLog.Write("[НВК] набор «" + setName + "»  класс " + (string.IsNullOrEmpty(cls) ? "все" : cls));
            }
            else
            {
                Allow(tr, id, cls);
                EnsureNames(tr, db, id, names);
            }
            if (pipe) _pipeDef = id;
            else _wellDef = id;
            return id;
        }

        /// <summary>
        /// Труба и колодец Civil не входят в список классов AEC. Без регистрации
        /// SetAppliesToFilter и AddPropertySet дают eKeyNotFound.
        /// </summary>
        static void Register(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return;
            var filter = new StringCollection();
            filter.Add(cls);
            try { PropertyDataServices.AddExtendedClasses(filter); }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] класс " + cls + ": " + ex.Message);
            }
        }

        static void ApplyFilter(PropertySetDefinition def, string cls, string setName)
        {
            if (string.IsNullOrEmpty(cls))
            {
                def.AppliesToAll = true;
                return;
            }
            var filter = new StringCollection();
            filter.Add(cls);
            try
            {
                def.SetAppliesToFilter(filter, false);
                def.AppliesToAll = false;
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] фильтр «" + setName + "»: " + ex.Message);
                def.AppliesToAll = true;
            }
        }

        static void Allow(Transaction tr, ObjectId id, string cls)
        {
            if (id.IsNull || string.IsNullOrEmpty(cls)) return;
            var def = tr.GetObject(id, OpenMode.ForRead) as PropertySetDefinition;
            if (def == null || def.AppliesToAll) return;
            bool hit = false;
            try
            {
                var cur = def.AppliesToFilter;
                if (cur != null)
                {
                    foreach (string s in cur)
                    {
                        if (string.Equals(s, cls, StringComparison.OrdinalIgnoreCase))
                        {
                            hit = true;
                            break;
                        }
                    }
                }
            }
            catch (Exc) { }
            if (hit) return;
            if (!def.IsWriteEnabled) def.UpgradeOpen();
            ApplyFilter(def, cls, def.Name);
        }

        static void EnsureNames(Transaction tr, Database db, ObjectId id, string[] names)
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
                def.Definitions.Add(Make(db, names[i]));
            }
        }

        static PropertyDefinition Make(Database db, string name)
        {
            var p = new PropertyDefinition();
            p.Name = name;
            p.DataType = Autodesk.Aec.PropertyData.DataType.Real;
            p.IsVisible = true;
            p.DefaultIsUnspecified = true;
            var fmt = Fmt(db);
            if (!fmt.IsNull)
            {
                try { p.FormatId = fmt; }
                catch (Exc) { }
            }
            return p;
        }

        static ObjectId Fmt(Database db)
        {
            if (_fmtDb == db && !_fmt.IsNull && !_fmt.IsErased) return _fmt;
            _fmtDb = db;
            _fmt = ObjectId.Null;
            try { _fmt = DictionaryPropertyDataFormat.GetStandardFormat(db); }
            catch (Exc) { _fmt = ObjectId.Null; }
            return _fmt;
        }

        static string Detail(Exc ex)
        {
            var st = ex.StackTrace ?? "";
            int cut = st.IndexOf('\r');
            if (cut < 0) cut = st.IndexOf('\n');
            if (cut > 0) st = st.Substring(0, cut).Trim();
            return ex.GetType().Name + ": " + ex.Message + (st.Length > 0 ? " " + st : "");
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
            ObjectId psId = ObjectId.Null;
            try { psId = PropertyDataServices.GetPropertySet(obj, def); }
            catch (Autodesk.AutoCAD.Runtime.Exception) { psId = ObjectId.Null; }
            if (psId.IsNull || !psId.IsValid)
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
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] нет свойства «" + name + "»: " + ex.Message);
                return;
            }
            ps.SetAt(id, z);
        }

        static bool Peek(Transaction tr, Database db, string handle, bool pipe, string name, out double z)
        {
            z = 0.0;
            DBObject obj = Open(tr, db, handle);
            if (obj == null) return false;
            string setName = pipe ? PipeSet : WellSet;
            var dict = new DictionaryPropertySetDefinitions(db);
            if (!dict.Has(setName, tr)) return false;
            ObjectId def = dict.GetAt(setName);
            if (def.IsNull) return false;
            ObjectId psId;
            try { psId = PropertyDataServices.GetPropertySet(obj, def); }
            catch (Autodesk.AutoCAD.Runtime.Exception) { return false; }
            if (psId.IsNull || !psId.IsValid) return false;
            var ps = tr.GetObject(psId, OpenMode.ForRead, false) as PropertySet;
            if (ps == null) return false;
            int id;
            try { id = ps.PropertyNameToId(name); }
            catch (Exc) { return false; }
            object v;
            try { v = ps.GetAt(id); }
            catch (Exc) { return false; }
            return AsDouble(v, out z);
        }

        static bool AsDouble(object v, out double z)
        {
            z = 0.0;
            if (v is double d)
            {
                if (double.IsNaN(d) || double.IsInfinity(d)) return false;
                z = d;
                return true;
            }
            if (v is float f)
            {
                z = f;
                return !double.IsNaN(z) && !double.IsInfinity(z);
            }
            return false;
        }
    }
}
