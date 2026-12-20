using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using Nvk.Core;
using Exc = System.Exception;

namespace Nvk.Cad
{
    /// <summary>
    /// Строки «НВК факт» в обычном списке палитры «Свойства».
    /// Числа лежат в наборах «НВК колодец» и «НВК труба».
    /// Слот 7 фабрики OPM — CreateOPMObjectProtocol, слот 7 расширения — GetPropertyManager
    /// (acdb25, Civil 2025). У менеджера слот 3 — AddProperty, слот 4 — RemoveProperty.
    /// </summary>
    static class NvkFactOpm
    {
        const int E_NoInterface = unchecked((int)0x80004002);
        const int E_Pointer = unchecked((int)0x80004003);
        const int E_Fail = unchecked((int)0x80004005);
        const int SlotCreate = 7;
        const int SlotGetMgr = 7;
        const int SlotAdd = 3;
        const int SlotRemove = 4;

        static readonly Guid IidUnknown = new Guid("00000000-0000-0000-C000-000000000046");
        static readonly Guid IidDyn = new Guid("9CAF41C2-CA86-4ffb-B05A-AC43C424D076");
        static readonly Guid IidCat = new Guid("4D07FC10-F931-11CE-B001-00AA006884E5");
        static readonly Guid IidMgr = new Guid("FABC1C70-1044-4aa0-BF8D-91FFF9052715");
        static readonly Guid IidEnum = new Guid("8B384028-ACB1-11d1-A2B4-080009DC639A");

        const string BodyName = "Тип колодца";
        const string NeckName = "Тип горловины";
        static readonly string[] BodyItems = { "Бетонный", "Пластиковый" };
        static readonly string[] NeckItems = { "Конус", "Прямоугольник" };

        static IntPtr _vtDyn;
        static IntPtr _vtCat;
        static IntPtr _vtEnum;
        static IntPtr _pipeMgr;
        static IntPtr _wellMgr;
        static readonly List<IntPtr> _pipePtrs = new List<IntPtr>();
        static readonly List<IntPtr> _wellPtrs = new List<IntPtr>();
        static bool _handleLogged;

        static QiDel _dQi;
        static RelDel _dAdd;
        static RelDel _dRel;
        static GuidDel _dGuid;
        static BstrDel _dName;
        static BstrDel _dDesc;
        static BstrDel _dValueName;
        static EnabledDel _dEnabled;
        static OutIntDel _dRo;
        static OutShortDel _dType;
        static DataDel _dGet;
        static DataDel _dSet;
        static SinkDel _dConnect;
        static RelDel _dDisconnect;
        static MapDel _dMap;
        static CatDel _dCatName;
        static EnumNumDel _dEnumNum;
        static EnumNameDel _dEnumName;
        static EnumDataDel _dEnumData;

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int QiDel(IntPtr self, IntPtr riid, IntPtr ppv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate uint RelDel(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int GuidDel(IntPtr self, IntPtr pGuid);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int BstrDel(IntPtr self, IntPtr pName);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int EnabledDel(IntPtr self, IntPtr punk, IntPtr pEnabled);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int OutIntDel(IntPtr self, IntPtr pInt);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int OutShortDel(IntPtr self, IntPtr pVt);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int DataDel(IntPtr self, IntPtr punk, IntPtr pVar);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int SinkDel(IntPtr self, IntPtr sink);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int MapDel(IntPtr self, int dispid, IntPtr pCat);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int CatDel(IntPtr self, int cat, int lcid, IntPtr pName);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int EnumNumDel(IntPtr self, IntPtr pNum);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int EnumNameDel(IntPtr self, int index, IntPtr pName);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int EnumDataDel(IntPtr self, int index, IntPtr pVar);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int OnChangedDel(IntPtr sink, IntPtr prop);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int MgrDel(IntPtr self, IntPtr prop);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate IntPtr CreateDel(IntPtr self, IntPtr rxClass, int reserved);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate IntPtr GetMgrDel(IntPtr self);

        [DllImport("oleaut32.dll")]
        static extern int VariantClear(IntPtr pvarg);

        sealed class FactCell
        {
            public string Name;
            public bool Pipe;
            public Guid Id;
            public int Cat = 1;
            public string[] List;
            public IntPtr Sink;
        }

        public static void Attach()
        {
            int pipes = 0;
            int wells = 0;
            try { pipes = Bind(typeof(Autodesk.Civil.DatabaseServices.Pipe), true, ref _pipeMgr, _pipePtrs); }
            catch (Exc ex) { NvkLog.Write("[НВК] свойства труб: " + ex.Message); }
            try { wells = Bind(typeof(Autodesk.Civil.DatabaseServices.Structure), false, ref _wellMgr, _wellPtrs); }
            catch (Exc ex) { NvkLog.Write("[НВК] свойства колодцев: " + ex.Message); }
            NvkLog.Write("[НВК] свойства палитры труб " + pipes + " колодцев " + wells);
        }

        public static void Detach()
        {
            try
            {
                Drop(_pipeMgr, _pipePtrs);
                Drop(_wellMgr, _wellPtrs);
                ReleaseUnk(_pipeMgr);
                ReleaseUnk(_wellMgr);
            }
            catch (Exc ex)
            {
                try { NvkLog.Write("[НВК] снятие палитры: " + ex.Message); } catch (Exc) { }
            }
            _pipeMgr = IntPtr.Zero;
            _wellMgr = IntPtr.Zero;
        }

        static int Bind(Type t, bool pipe, ref IntPtr mgr, List<IntPtr> ptrs)
        {
            RXClass rx = RXObject.GetClass(t);
            if (rx == null) return 0;
            if (mgr == IntPtr.Zero) mgr = ManagerPtr(rx);
            if (mgr == IntPtr.Zero) return 0;
            string[] names = pipe ? NvkFactProps.PipeLabels() : NvkFactProps.WellLabels();
            if (names == null) return 0;
            int n = 0;
            for (int i = 0; i < names.Length; i++)
                n += AddProp(mgr, ptrs, pipe, names[i], 1, null);
            if (!pipe)
            {
                n += AddProp(mgr, ptrs, false, BodyName, 2, BodyItems);
                n += AddProp(mgr, ptrs, false, NeckName, 2, NeckItems);
            }
            return n;
        }

        static int AddProp(IntPtr mgr, List<IntPtr> ptrs, bool pipe, string name, int cat, string[] list)
        {
            IntPtr p = NewProp(pipe, name, cat, list);
            int hr = CallMgr(mgr, SlotAdd, p);
            if (hr < 0)
            {
                NvkLog.Write("[НВК] строка «" + name + "» " + hr.ToString("X8"));
                Release(p);
                return 0;
            }
            ptrs.Add(p);
            return 1;
        }

        static void Drop(IntPtr mgr, List<IntPtr> ptrs)
        {
            if (ptrs == null) return;
            for (int i = 0; i < ptrs.Count; i++)
            {
                if (mgr != IntPtr.Zero)
                {
                    try
                    {
                        int hr = CallMgr(mgr, SlotRemove, ptrs[i]);
                        if (hr < 0) NvkLog.Write("[НВК] снятие строки " + hr.ToString("X8"));
                    }
                    catch (Exc ex) { NvkLog.Write("[НВК] снятие строки: " + ex.Message); }
                }
                try
                {
                    FactCell cell = Cell(ptrs[i]);
                    if (cell.Sink != IntPtr.Zero)
                    {
                        ReleaseUnk(cell.Sink);
                        cell.Sink = IntPtr.Zero;
                    }
                }
                catch (Exc) { }
                try { Release(ptrs[i]); } catch (Exc) { }
            }
            ptrs.Clear();
        }

        static IntPtr ManagerPtr(RXClass target)
        {
            var dict = SystemObjects.ClassDictionary;
            var factoryClass = dict.At("OPMPropertyExtensionFactory") as RXClass;
            var dbClass = dict.At("AcDbDatabase") as RXClass;
            if (factoryClass == null || dbClass == null)
            {
                NvkLog.Write("[НВК] палитра: нет OPMPropertyExtensionFactory");
                return IntPtr.Zero;
            }
            IntPtr factory = dbClass.QueryX(factoryClass);
            if (factory == IntPtr.Zero)
            {
                NvkLog.Write("[НВК] палитра: QueryX пуст");
                return IntPtr.Zero;
            }
            IntPtr vt = Marshal.ReadIntPtr(factory);
            IntPtr createFp = Marshal.ReadIntPtr(vt, SlotCreate * IntPtr.Size);
            var create = Marshal.GetDelegateForFunctionPointer<CreateDel>(createFp);
            IntPtr ext = create(factory, target.UnmanagedObject, 0);
            if (ext == IntPtr.Zero)
            {
                NvkLog.Write("[НВК] палитра: протокол пуст " + target.Name);
                return IntPtr.Zero;
            }
            IntPtr evt = Marshal.ReadIntPtr(ext);
            IntPtr getFp = Marshal.ReadIntPtr(evt, SlotGetMgr * IntPtr.Size);
            var get = Marshal.GetDelegateForFunctionPointer<GetMgrDel>(getFp);
            IntPtr raw = get(ext);
            if (raw == IntPtr.Zero)
            {
                NvkLog.Write("[НВК] палитра: менеджер пуст " + target.Name);
                return IntPtr.Zero;
            }
            IntPtr mgr = Query(raw, IidMgr);
            ReleaseUnk(raw);
            if (mgr == IntPtr.Zero)
                NvkLog.Write("[НВК] палитра: менеджер не IPropertyManager2 " + target.Name);
            return mgr;
        }

        static int CallMgr(IntPtr mgr, int slot, IntPtr prop)
        {
            IntPtr vt = Marshal.ReadIntPtr(mgr);
            IntPtr fp = Marshal.ReadIntPtr(vt, slot * IntPtr.Size);
            var del = Marshal.GetDelegateForFunctionPointer<MgrDel>(fp);
            return del(mgr, prop);
        }

        static IntPtr Query(IntPtr unk, Guid iid)
        {
            if (unk == IntPtr.Zero) return IntPtr.Zero;
            IntPtr vt = Marshal.ReadIntPtr(unk);
            IntPtr fp = Marshal.ReadIntPtr(vt, 0);
            var qi = Marshal.GetDelegateForFunctionPointer<QiDel>(fp);
            IntPtr pIid = Marshal.AllocHGlobal(16);
            IntPtr ppv = Marshal.AllocHGlobal(IntPtr.Size);
            try
            {
                Marshal.StructureToPtr(iid, pIid, false);
                Marshal.WriteIntPtr(ppv, IntPtr.Zero);
                int hr = qi(unk, pIid, ppv);
                if (hr != 0) return IntPtr.Zero;
                return Marshal.ReadIntPtr(ppv);
            }
            finally
            {
                Marshal.FreeHGlobal(pIid);
                Marshal.FreeHGlobal(ppv);
            }
        }

        static void ReleaseUnk(IntPtr p)
        {
            if (p == IntPtr.Zero) return;
            IntPtr vt = Marshal.ReadIntPtr(p);
            IntPtr fp = Marshal.ReadIntPtr(vt, 2 * IntPtr.Size);
            var rel = Marshal.GetDelegateForFunctionPointer<RelDel>(fp);
            rel(p);
        }

        static void EnsureTables()
        {
            if (_vtDyn != IntPtr.Zero) return;
            _dQi = Qi;
            _dAdd = AddRef;
            _dRel = Release;
            _dGuid = GetGuid;
            _dName = GetDisplayName;
            _dDesc = GetDescription;
            _dValueName = GetValueName;
            _dEnabled = IsEnabled;
            _dRo = IsReadOnly;
            _dType = GetValueType;
            _dGet = GetData;
            _dSet = SetData;
            _dConnect = Connect;
            _dDisconnect = Disconnect;
            _dMap = MapCat;
            _dCatName = CatName;
            _dEnumNum = EnumNum;
            _dEnumName = EnumName;
            _dEnumData = EnumData;
            _vtDyn = Marshal.AllocHGlobal(14 * IntPtr.Size);
            Slot(_vtDyn, 0, _dQi);
            Slot(_vtDyn, 1, _dAdd);
            Slot(_vtDyn, 2, _dRel);
            Slot(_vtDyn, 3, _dGuid);
            Slot(_vtDyn, 4, _dName);
            Slot(_vtDyn, 5, _dEnabled);
            Slot(_vtDyn, 6, _dRo);
            Slot(_vtDyn, 7, _dDesc);
            Slot(_vtDyn, 8, _dValueName);
            Slot(_vtDyn, 9, _dType);
            Slot(_vtDyn, 10, _dGet);
            Slot(_vtDyn, 11, _dSet);
            Slot(_vtDyn, 12, _dConnect);
            Slot(_vtDyn, 13, _dDisconnect);
            _vtCat = Marshal.AllocHGlobal(5 * IntPtr.Size);
            Slot(_vtCat, 0, _dQi);
            Slot(_vtCat, 1, _dAdd);
            Slot(_vtCat, 2, _dRel);
            Slot(_vtCat, 3, _dMap);
            Slot(_vtCat, 4, _dCatName);
            _vtEnum = Marshal.AllocHGlobal(6 * IntPtr.Size);
            Slot(_vtEnum, 0, _dQi);
            Slot(_vtEnum, 1, _dAdd);
            Slot(_vtEnum, 2, _dRel);
            Slot(_vtEnum, 3, _dEnumNum);
            Slot(_vtEnum, 4, _dEnumName);
            Slot(_vtEnum, 5, _dEnumData);
        }

        static void Slot(IntPtr vt, int i, Delegate d)
        {
            Marshal.WriteIntPtr(vt, i * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(d));
        }

        static IntPtr NewProp(bool pipe, string name, int cat, string[] list)
        {
            EnsureTables();
            var cell = new FactCell();
            cell.Name = name;
            cell.Pipe = pipe;
            cell.Cat = cat;
            cell.List = list;
            cell.Id = IdOf(pipe, name);
            GCHandle gch = GCHandle.Alloc(cell);
            IntPtr mem = Marshal.AllocHGlobal(64);
            var blank = new byte[64];
            Marshal.Copy(blank, 0, mem, 64);
            Marshal.WriteIntPtr(mem, 0, _vtDyn);
            Marshal.WriteInt32(mem, 8, 1);
            Marshal.WriteIntPtr(mem, 16, GCHandle.ToIntPtr(gch));
            Marshal.WriteIntPtr(mem, 32, _vtCat);
            Marshal.WriteIntPtr(mem, 40, mem);
            Marshal.WriteIntPtr(mem, 48, _vtEnum);
            Marshal.WriteIntPtr(mem, 56, mem);
            return mem;
        }

        static Guid IdOf(bool pipe, string name)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                byte[] bytes = md5.ComputeHash(Encoding.UTF8.GetBytes((pipe ? "p:" : "w:") + name));
                return new Guid(bytes);
            }
        }

        static IntPtr MainOf(IntPtr self)
        {
            IntPtr vt = Marshal.ReadIntPtr(self);
            if (vt == _vtCat || vt == _vtEnum)
                return Marshal.ReadIntPtr(self, 8);
            return self;
        }

        static FactCell Cell(IntPtr self)
        {
            IntPtr main = MainOf(self);
            GCHandle gch = GCHandle.FromIntPtr(Marshal.ReadIntPtr(main, 16));
            return (FactCell)gch.Target;
        }

        static int Qi(IntPtr self, IntPtr riid, IntPtr ppv)
        {
            try
            {
                if (ppv == IntPtr.Zero) return E_Pointer;
                Guid g = Marshal.PtrToStructure<Guid>(riid);
                IntPtr hit = IntPtr.Zero;
                if (g == IidUnknown || g == IidDyn) hit = MainOf(self);
                else if (g == IidCat) hit = MainOf(self) + 32;
                else if (g == IidEnum && Cell(self).List != null) hit = MainOf(self) + 48;
                Marshal.WriteIntPtr(ppv, hit);
                if (hit == IntPtr.Zero) return E_NoInterface;
                AddRef(hit);
                return 0;
            }
            catch (Exc) { return E_Fail; }
        }

        static uint AddRef(IntPtr self)
        {
            IntPtr main = MainOf(self);
            int n = Marshal.ReadInt32(main, 8) + 1;
            Marshal.WriteInt32(main, 8, n);
            return (uint)n;
        }

        static uint Release(IntPtr self)
        {
            IntPtr main = MainOf(self);
            int n = Marshal.ReadInt32(main, 8);
            if (n > 0) n--;
            Marshal.WriteInt32(main, 8, n);
            return (uint)n;
        }

        static int GetGuid(IntPtr self, IntPtr pGuid)
        {
            try
            {
                if (pGuid == IntPtr.Zero) return E_Pointer;
                Marshal.StructureToPtr(Cell(self).Id, pGuid, false);
                return 0;
            }
            catch (Exc) { return E_Fail; }
        }

        static int WriteBstr(IntPtr pName, string text)
        {
            if (pName == IntPtr.Zero) return E_Pointer;
            Marshal.WriteIntPtr(pName, Marshal.StringToBSTR(text ?? ""));
            return 0;
        }

        static int GetDisplayName(IntPtr self, IntPtr pName)
        {
            try { return WriteBstr(pName, Cell(self).Name); }
            catch (Exc) { return E_Fail; }
        }

        static int GetDescription(IntPtr self, IntPtr pName)
        {
            try
            {
                FactCell cell = Cell(self);
                string text = "Отметка факта. Построение читает это число.";
                if (cell.Name == BodyName)
                    text = "Бетонный или пластиковый. Пусто — шаблон вкладки «Наполнение».";
                else if (cell.Name == NeckName)
                    text = "Конус или прямоугольник. У бетона горловина не задаётся.";
                return WriteBstr(pName, text);
            }
            catch (Exc) { return E_Fail; }
        }

        static int GetValueName(IntPtr self, IntPtr pName)
        {
            try { return WriteBstr(pName, ""); }
            catch (Exc) { return E_Fail; }
        }

        static int IsEnabled(IntPtr self, IntPtr punk, IntPtr pEnabled)
        {
            try
            {
                if (pEnabled == IntPtr.Zero) return E_Pointer;
                int on = 1;
                FactCell cell = Cell(self);
                if (cell.Name == NeckName)
                    on = KitPlastic(HandleOf(punk)) ? 1 : 0;
                Marshal.WriteInt32(pEnabled, on);
                return 0;
            }
            catch (Exc) { return E_Fail; }
        }

        static int IsReadOnly(IntPtr self, IntPtr pInt)
        {
            try
            {
                if (pInt == IntPtr.Zero) return E_Pointer;
                Marshal.WriteInt32(pInt, 0);
                return 0;
            }
            catch (Exc) { return E_Fail; }
        }

        static int GetValueType(IntPtr self, IntPtr pVt)
        {
            try
            {
                if (pVt == IntPtr.Zero) return E_Pointer;
                Marshal.WriteInt16(pVt, 8);
                return 0;
            }
            catch (Exc) { return E_Fail; }
        }

        static int GetData(IntPtr self, IntPtr punk, IntPtr pVar)
        {
            try
            {
                if (pVar == IntPtr.Zero) return E_Pointer;
                VariantClear(pVar);
                string text = "";
                FactCell cell = Cell(self);
                string handle = HandleOf(punk);
                if (cell.List != null)
                    text = KitText(cell, handle);
                else if (!string.IsNullOrEmpty(handle))
                {
                    Document doc = Application.DocumentManager.MdiActiveDocument;
                    double z;
                    if (doc != null && NvkFactProps.TryPeek(doc.Database, handle, cell.Pipe, cell.Name, out z))
                        text = z.ToString("0.000", CultureInfo.CurrentCulture);
                }
                Marshal.WriteInt16(pVar, 8);
                Marshal.WriteIntPtr(pVar, 8, Marshal.StringToBSTR(text));
                return 0;
            }
            catch (Exc ex)
            {
                LogOnce("[НВК] чтение палитры: " + ex.Message);
                try
                {
                    if (pVar != IntPtr.Zero)
                    {
                        Marshal.WriteInt16(pVar, 8);
                        Marshal.WriteIntPtr(pVar, 8, Marshal.StringToBSTR(""));
                    }
                }
                catch (Exc) { }
                return 0;
            }
        }

        static int SetData(IntPtr self, IntPtr punk, IntPtr pVar)
        {
            try
            {
                FactCell cell = Cell(self);
                string handle = HandleOf(punk);
                if (string.IsNullOrEmpty(handle))
                {
                    LogOnce("[НВК] палитра: не прочитан хэндл");
                    return 0;
                }
                if (cell.List != null)
                {
                    StoreKit(cell, handle, ReadListValue(pVar, cell.List));
                    PingKit();
                    return 0;
                }
                double z;
                if (!TryVariant(pVar, out z)) return 0;
                Document doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null) return 0;
                NvkFactProps.WriteValue(doc.Database, handle, cell.Pipe, cell.Name, z);
                return 0;
            }
            catch (Exc ex)
            {
                NvkLog.Write("[НВК] запись палитры: " + ex.Message);
                return E_Fail;
            }
        }

        static int Connect(IntPtr self, IntPtr sink)
        {
            try
            {
                FactCell cell = Cell(self);
                if (cell.Sink == sink) return 0;
                if (cell.Sink != IntPtr.Zero) ReleaseUnk(cell.Sink);
                cell.Sink = sink;
                if (sink != IntPtr.Zero) AddRefUnk(sink);
                return 0;
            }
            catch (Exc) { return E_Fail; }
        }

        static uint Disconnect(IntPtr self)
        {
            try
            {
                FactCell cell = Cell(self);
                if (cell.Sink != IntPtr.Zero)
                {
                    ReleaseUnk(cell.Sink);
                    cell.Sink = IntPtr.Zero;
                }
            }
            catch (Exc) { }
            return 0;
        }

        static int MapCat(IntPtr self, int dispid, IntPtr pCat)
        {
            try
            {
                if (pCat == IntPtr.Zero) return E_Pointer;
                Marshal.WriteInt32(pCat, Cell(self).Cat);
                return 0;
            }
            catch (Exc) { return E_Fail; }
        }

        static int CatName(IntPtr self, int cat, int lcid, IntPtr pName)
        {
            try { return WriteBstr(pName, cat == 2 ? "НВК набор" : "НВК факт"); }
            catch (Exc) { return E_Fail; }
        }

        static int EnumNum(IntPtr self, IntPtr pNum)
        {
            try
            {
                if (pNum == IntPtr.Zero) return E_Pointer;
                string[] list = Cell(self).List;
                Marshal.WriteInt32(pNum, list == null ? 0 : list.Length);
                return 0;
            }
            catch (Exc) { return E_Fail; }
        }

        static int EnumName(IntPtr self, int index, IntPtr pName)
        {
            try
            {
                string[] list = Cell(self).List;
                if (list == null || index < 0 || index >= list.Length) return E_Fail;
                return WriteBstr(pName, list[index]);
            }
            catch (Exc) { return E_Fail; }
        }

        static int EnumData(IntPtr self, int index, IntPtr pVar)
        {
            try
            {
                string[] list = Cell(self).List;
                if (pVar == IntPtr.Zero || list == null || index < 0 || index >= list.Length)
                    return E_Fail;
                VariantClear(pVar);
                Marshal.WriteInt16(pVar, 8);
                Marshal.WriteIntPtr(pVar, 8, Marshal.StringToBSTR(list[index]));
                return 0;
            }
            catch (Exc) { return E_Fail; }
        }

        static string TemplateNeck()
        {
            string n = NvkUiState.WellNeckCode;
            if (string.IsNullOrEmpty(n)) return NeckItems[0];
            return WellCatalog.PlasticConeUiOf(n);
        }

        static WellOwnSet OwnOfHandle(string handle)
        {
            if (string.IsNullOrEmpty(handle)) return null;
            return WellCatalog.PickOwn(NvkUiState.WellEach ?? "", handle, NvkUiState.WellBodyPlastic);
        }

        static bool KitPlastic(string handle)
        {
            WellOwnSet own = OwnOfHandle(handle);
            if (own != null) return own.Plastic;
            return NvkUiState.WellBodyPlastic;
        }

        static string KitText(FactCell cell, string handle)
        {
            if (cell != null && cell.Name == BodyName)
                return KitPlastic(handle) ? BodyItems[1] : BodyItems[0];
            WellOwnSet own = OwnOfHandle(handle);
            if (own != null && own.Plastic && !string.IsNullOrEmpty(own.Neck))
                return WellCatalog.PlasticConeUiOf(own.Neck);
            return TemplateNeck();
        }

        static void StoreKit(FactCell cell, string handle, string text)
        {
            if (cell == null || string.IsNullOrEmpty(handle) || string.IsNullOrEmpty(text)) return;
            text = text.Trim();
            WellOwnSet own = OwnOfHandle(handle);
            WellOwnSet next;
            if (cell.Name == BodyName)
            {
                bool plastic = text.IndexOf("пласт", StringComparison.OrdinalIgnoreCase) >= 0;
                bool concrete = text.IndexOf("бетон", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!plastic && !concrete) return;
                bool same = own != null && own.Plastic == plastic;
                next = new WellOwnSet
                {
                    Handle = handle,
                    Plastic = plastic,
                    TypeSet = true,
                    Neck = plastic
                        ? (same && !string.IsNullOrEmpty(own.Neck) ? own.Neck : TemplateNeck())
                        : "",
                    Parts = same && own != null ? (own.Parts ?? "") : ""
                };
            }
            else
            {
                if (text.IndexOf("конус", StringComparison.OrdinalIgnoreCase) < 0
                    && text.IndexOf("прямоуг", StringComparison.OrdinalIgnoreCase) < 0)
                    return;
                next = new WellOwnSet
                {
                    Handle = handle,
                    Plastic = true,
                    TypeSet = true,
                    Neck = WellCatalog.PlasticConeUiOf(text),
                    Parts = own != null && own.Plastic ? (own.Parts ?? "") : ""
                };
            }
            NvkUiState.WellEach = WellCatalog.ReplaceWell(
                NvkUiState.WellEach, new[] { handle }, new[] { next }) ?? "";
            Document doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            using (doc.LockDocument())
                NvkNod.PatchEntry(doc.Database, "MH_EACH", NvkUiState.WellEach);
        }

        static string ReadListValue(IntPtr pVar, string[] list)
        {
            string text = VariantText(pVar);
            if (!string.IsNullOrEmpty(text)) return text;
            int idx = VariantIndex(pVar);
            if (list != null && idx >= 0 && idx < list.Length) return list[idx];
            return null;
        }

        static string VariantText(IntPtr pVar)
        {
            if (pVar == IntPtr.Zero) return null;
            ushort vt = (ushort)Marshal.ReadInt16(pVar);
            if ((vt & 0x4000) != 0)
            {
                IntPtr inner = Marshal.ReadIntPtr(pVar, 8);
                if (inner == IntPtr.Zero) return null;
                ushort bare = (ushort)(vt & 0x0FFF);
                if (bare != 8) return null;
                return ScalarText(inner, 0);
            }
            if (vt != 8) return null;
            return ScalarText(pVar, 8);
        }

        static string ScalarText(IntPtr basePtr, int offset)
        {
            IntPtr b = Marshal.ReadIntPtr(basePtr, offset);
            if (b == IntPtr.Zero) return null;
            return Marshal.PtrToStringBSTR(b);
        }

        static int VariantIndex(IntPtr pVar)
        {
            if (pVar == IntPtr.Zero) return -1;
            ushort vt = (ushort)Marshal.ReadInt16(pVar);
            IntPtr src = pVar;
            int offset = 8;
            if ((vt & 0x4000) != 0)
            {
                src = Marshal.ReadIntPtr(pVar, 8);
                if (src == IntPtr.Zero) return -1;
                vt = (ushort)(vt & 0x0FFF);
                offset = 0;
            }
            if (vt == 3 || vt == 22) return Marshal.ReadInt32(src, offset);
            if (vt == 2) return Marshal.ReadInt16(src, offset);
            return -1;
        }

        static void PingKit()
        {
            for (int i = 0; i < _wellPtrs.Count; i++)
            {
                try
                {
                    FactCell cell = Cell(_wellPtrs[i]);
                    if (cell.List == null || cell.Sink == IntPtr.Zero) continue;
                    IntPtr vt = Marshal.ReadIntPtr(cell.Sink);
                    IntPtr fp = Marshal.ReadIntPtr(vt, 3 * IntPtr.Size);
                    var call = Marshal.GetDelegateForFunctionPointer<OnChangedDel>(fp);
                    call(cell.Sink, _wellPtrs[i]);
                }
                catch (Exc ex)
                {
                    LogOnce("[НВК] обновление набора: " + ex.Message);
                }
            }
        }

        static void AddRefUnk(IntPtr p)
        {
            if (p == IntPtr.Zero) return;
            IntPtr vt = Marshal.ReadIntPtr(p);
            IntPtr fp = Marshal.ReadIntPtr(vt, IntPtr.Size);
            var add = Marshal.GetDelegateForFunctionPointer<RelDel>(fp);
            add(p);
        }

        static string HandleOf(IntPtr punk)
        {
            if (punk == IntPtr.Zero) return null;
            object rcw = null;
            try
            {
                rcw = Marshal.GetObjectForIUnknown(punk);
                object h = rcw.GetType().InvokeMember(
                    "Handle",
                    System.Reflection.BindingFlags.GetProperty
                    | System.Reflection.BindingFlags.Public
                    | System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.IgnoreCase,
                    null, rcw, null, CultureInfo.InvariantCulture);
                string s = h as string;
                if (s == null && h != null) s = h.ToString();
                return CleanHandle(s);
            }
            catch (Exc ex)
            {
                string type = rcw != null ? rcw.GetType().FullName : "?";
                LogOnce("[НВК] палитра хэндл " + type + ": " + ex.GetType().Name + " " + ex.Message);
                return null;
            }
            finally
            {
                if (rcw != null)
                {
                    try { Marshal.ReleaseComObject(rcw); } catch (Exc) { }
                }
            }
        }

        static string CleanHandle(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f');
                if (hex) sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : null;
        }

        static bool TryVariant(IntPtr pVar, out double z)
        {
            z = 0.0;
            if (pVar == IntPtr.Zero) return false;
            ushort vt = (ushort)Marshal.ReadInt16(pVar);
            if ((vt & 0x4000) != 0)
            {
                IntPtr inner = Marshal.ReadIntPtr(pVar, 8);
                if (inner == IntPtr.Zero) return false;
                return ReadScalar((ushort)(vt & 0x0FFF), inner, 0, out z);
            }
            return ReadScalar(vt, pVar, 8, out z);
        }

        static bool ReadScalar(ushort vt, IntPtr basePtr, int offset, out double z)
        {
            z = 0.0;
            if (vt == 8)
            {
                IntPtr b = Marshal.ReadIntPtr(basePtr, offset);
                if (b == IntPtr.Zero) return false;
                return ParseZ(Marshal.PtrToStringBSTR(b), out z);
            }
            if (vt == 5)
            {
                z = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(basePtr, offset));
                return !double.IsNaN(z) && !double.IsInfinity(z);
            }
            if (vt == 4)
            {
                z = BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(basePtr, offset)), 0);
                return !double.IsNaN(z) && !double.IsInfinity(z);
            }
            if (vt == 3 || vt == 22)
            {
                z = Marshal.ReadInt32(basePtr, offset);
                return true;
            }
            if (vt == 2)
            {
                z = Marshal.ReadInt16(basePtr, offset);
                return true;
            }
            return false;
        }

        static bool ParseZ(string s, out double z)
        {
            z = 0.0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim();
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.CurrentCulture, out z))
                return !double.IsNaN(z) && !double.IsInfinity(z);
            s = s.Replace(',', '.');
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out z))
                return !double.IsNaN(z) && !double.IsInfinity(z);
            return false;
        }

        static void LogOnce(string msg)
        {
            if (_handleLogged) return;
            _handleLogged = true;
            NvkLog.Write(msg);
        }
    }
}
