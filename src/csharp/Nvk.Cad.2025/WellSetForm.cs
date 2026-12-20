using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;
using Autodesk.AutoCAD.DatabaseServices;
using Nvk.Core;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;
using Exc = System.Exception;

namespace Nvk.Cad
{
    /// <summary>Свой набор колодца: тип, горловина и кольца. Пустой набор — шаблон вкладки.</summary>
    sealed class WellSetForm : Form
    {
        public string Packed = "";

        sealed class Row
        {
            public string Handle;
            public string Name;
            public double Diam;
            public double Height;
            public bool Own;
            public bool Plastic;
            public string Neck = "";
            public string Parts = "";

            public override string ToString()
            {
                var ru = CultureInfo.GetCultureInfo("ru-RU");
                string n = string.IsNullOrWhiteSpace(Name) ? Handle : Name;
                string kind = "";
                if (Own)
                {
                    kind = Plastic ? "  пластик" : "  бетон";
                    if (Plastic && !string.IsNullOrEmpty(Neck)) kind += "  " + Neck;
                }
                return n
                    + "   Ø" + Diam.ToString("0.00", ru)
                    + "  H=" + Height.ToString("0.00", ru)
                    + kind;
            }
        }

        readonly bool _plastic;
        readonly string _shaft;
        readonly string _base;
        readonly string _neck;
        readonly HashSet<string> _only;
        readonly List<Row> _rows = new List<Row>();
        readonly ListBox _list;
        readonly CheckBox _own;
        readonly GroupBox _kit;
        readonly ComboBox _body;
        readonly ComboBox _neckUi;
        readonly DataGridView _grid;
        readonly Label _hint;
        DataGridViewColumn _nameCol;
        int _cur = -1;
        bool _loading;
        bool _gridPlastic;

        public WellSetForm() : this(null) { }

        public WellSetForm(IList<string> onlyHandles)
        {
            _plastic = NvkUiState.WellBodyPlastic;
            _shaft = string.IsNullOrEmpty(NvkUiState.WellShaftCode) ? "Авто" : NvkUiState.WellShaftCode;
            _base = string.IsNullOrEmpty(NvkUiState.WellBaseCode) ? "Прямопроходная" : NvkUiState.WellBaseCode;
            _neck = string.IsNullOrEmpty(NvkUiState.WellNeckCode) ? "Конус" : NvkUiState.WellNeckCode;
            if (onlyHandles != null && onlyHandles.Count > 0)
                _only = new HashSet<string>(onlyHandles, StringComparer.OrdinalIgnoreCase);

            Text = _only != null ? "Набор выбранных колодцев" : "Наборы по колодцам";
            Font = new System.Drawing.Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new System.Drawing.Size(780, 548);
            ShowInTaskbar = false;

            _list = new ListBox { Left = 8, Top = 8, Width = 270, Height = 492 };
            _list.SelectedIndexChanged += OnSelect;
            _own = new CheckBox
            {
                Left = 290,
                Top = 8,
                AutoSize = true,
                Text = "Свой набор"
            };
            _own.CheckedChanged += OwnChanged;

            _kit = new GroupBox
            {
                Left = 290,
                Top = 32,
                Width = 478,
                Height = 78,
                Text = "Набор",
                Enabled = false
            };
            var labBody = new Label { Left = 12, Top = 24, AutoSize = true, Text = "Тип колодца" };
            _body = new ComboBox
            {
                Left = 140,
                Top = 20,
                Width = 200,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _body.Items.Add("Бетонный");
            _body.Items.Add("Пластиковый");
            _body.SelectedIndex = _plastic ? 1 : 0;
            _body.SelectedIndexChanged += BodyChanged;
            var labNeck = new Label { Left = 12, Top = 52, AutoSize = true, Text = "Тип горловины" };
            _neckUi = new ComboBox
            {
                Left = 140,
                Top = 48,
                Width = 200,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            for (int i = 0; i < WellCatalog.PlasticConeUi.Length; i++)
                _neckUi.Items.Add(WellCatalog.PlasticConeUi[i]);
            _neckUi.SelectedIndex = WellCatalog.PlasticConeUiOf(_neck) == WellCatalog.PlasticConeUi[1] ? 1 : 0;
            _neckUi.SelectedIndexChanged += NeckChanged;
            _kit.Controls.Add(labBody);
            _kit.Controls.Add(_body);
            _kit.Controls.Add(labNeck);
            _kit.Controls.Add(_neckUi);

            _hint = new Label
            {
                Left = 290,
                Top = 116,
                Width = 478,
                Height = 40,
                Text = "Свой набор хранит тип и горловину этого колодца. Пустой — шаблон вкладки «Наполнение»."
            };
            _grid = new DataGridView
            {
                Left = 290,
                Top = 160,
                Width = 478,
                Height = 286,
                AllowUserToAddRows = !_plastic,
                AllowUserToDeleteRows = !_plastic,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            _gridPlastic = _plastic;
            if (_plastic) BuildShaftGrid();
            else BuildConcreteGrid();

            var pick = new Button { Left = 290, Top = 452, Width = 150, Height = 28, Text = "Подобрать" };
            pick.Click += (s, e) => Pick();
            var pickPlan = new Button { Left = 448, Top = 452, Width = 200, Height = 28, Text = "Указать на плане…" };
            pickPlan.Click += (s, e) => PickOnPlan();
            var ok = new Button
            {
                Left = 572,
                Top = 508,
                Width = 96,
                Height = 28,
                Text = "ОК",
                DialogResult = DialogResult.OK
            };
            var cancel = new Button
            {
                Left = 676,
                Top = 508,
                Width = 96,
                Height = 28,
                Text = "Отмена",
                DialogResult = DialogResult.Cancel
            };
            AcceptButton = ok;
            CancelButton = cancel;
            Controls.Add(_list);
            Controls.Add(_own);
            Controls.Add(_kit);
            Controls.Add(_hint);
            Controls.Add(_grid);
            Controls.Add(pick);
            Controls.Add(pickPlan);
            Controls.Add(ok);
            Controls.Add(cancel);
            FormClosing += OnClose;
            LoadWells();
        }

        void BuildShaftGrid()
        {
            _grid.Columns.Add("h", "Шахта");
            _grid.Columns.Add("qty", "шт");
            _nameCol = _grid.Columns[0];
            _nameCol.ReadOnly = true;
            _grid.Columns[1].FillWeight = 40;
            _grid.Rows.Add("1,00 м", "0");
            _grid.Rows.Add("0,50 м", "0");
            _grid.Rows.Add("0,25 м", "0");
        }

        void BuildConcreteGrid()
        {
            var code = new DataGridViewComboBoxColumn
            {
                Name = "code",
                HeaderText = "Элемент",
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton
            };
            string[] codes = WellCatalog.ConcreteCodes();
            for (int i = 0; i < codes.Length; i++) code.Items.Add(codes[i]);
            _grid.Columns.Add(code);
            _grid.Columns.Add("qty", "шт");
            _grid.Columns[1].FillWeight = 40;
            _nameCol = code;
        }

        void EnsureGrid(bool plastic)
        {
            if (_grid.Columns.Count > 0 && _gridPlastic == plastic) return;
            _grid.Columns.Clear();
            _grid.Rows.Clear();
            _gridPlastic = plastic;
            _grid.AllowUserToAddRows = !plastic;
            _grid.AllowUserToDeleteRows = !plastic;
            if (plastic) BuildShaftGrid();
            else BuildConcreteGrid();
        }

        void LoadWells()
        {
            try
            {
                var doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null)
                {
                    _hint.Text = "Нет открытого чертежа.";
                    return;
                }
                List<WellPitInput> wells;
                using (doc.LockDocument())
                using (var tr = doc.TransactionManager.StartTransaction())
                {
                    wells = WellReader.AllIn(tr, doc.Database);
                    tr.Commit();
                }
                string packed = NvkUiState.WellEach ?? "";
                for (int i = 0; i < wells.Count; i++)
                {
                    var w = wells[i];
                    if (w == null || string.IsNullOrEmpty(w.Handle)) continue;
                    if (_only != null && !_only.Contains(w.Handle)) continue;
                    _rows.Add(RowOf(w, packed));
                    _list.Items.Add(_rows[_rows.Count - 1]);
                }
                if (_rows.Count == 0)
                    _hint.Text = _only != null
                        ? "Среди выбранных нет колодцев сети. Укажи AECC_STRUCTURE на плане."
                        : "В чертеже нет колодцев. Набор по колодцам появится, когда в сети будут структуры.";
                else
                    _list.SelectedIndex = 0;
            }
            catch (Exc ex)
            {
                _hint.Text = ex.Message;
            }
        }

        Row RowOf(WellPitInput w, string packed)
        {
            var row = new Row
            {
                Handle = w.Handle,
                Name = w.Name,
                Diam = w.Diam,
                Height = w.Height,
                Plastic = _plastic,
                Neck = _neck
            };
            var own = WellCatalog.PickOwn(packed, w.Handle, _plastic);
            if (own != null && (own.TypeSet || !string.IsNullOrEmpty(own.Parts)))
            {
                row.Own = true;
                row.Plastic = own.Plastic;
                row.Neck = string.IsNullOrEmpty(own.Neck) ? _neck : own.Neck;
                row.Parts = own.Parts ?? "";
            }
            return row;
        }

        void OnSelect(object sender, EventArgs e)
        {
            if (_loading) return;
            int next = _list.SelectedIndex;
            if (next == _cur) return;
            SaveGrid(_cur);
            _cur = next;
            ShowRow();
        }

        void ShowRow()
        {
            var row = RowAt(_cur);
            _loading = true;
            if (row == null)
            {
                _own.Checked = false;
                _kit.Enabled = false;
                _grid.ReadOnly = true;
                _loading = false;
                return;
            }
            bool plas = row.Own ? row.Plastic : _plastic;
            string neck = row.Own && !string.IsNullOrEmpty(row.Neck) ? row.Neck : _neck;
            _own.Checked = row.Own;
            _body.SelectedIndex = plas ? 1 : 0;
            _neckUi.SelectedIndex = WellCatalog.PlasticConeUiOf(neck) == WellCatalog.PlasticConeUi[1] ? 1 : 0;
            _kit.Enabled = row.Own;
            _neckUi.Enabled = plas;
            EnsureGrid(plas);
            _grid.ReadOnly = !row.Own;
            if (_nameCol != null) _nameCol.ReadOnly = true;
            string show = row.Own && !string.IsNullOrEmpty(row.Parts) ? row.Parts : AutoText(row, plas);
            FillFrom(show, row, plas);
            _loading = false;
        }

        void OwnChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            var row = RowAt(_cur);
            if (row == null) return;
            row.Own = _own.Checked;
            if (row.Own)
            {
                row.Plastic = _body.SelectedIndex == 1;
                row.Neck = row.Plastic ? NeckText() : "";
                if (string.IsNullOrEmpty(row.Parts))
                    row.Parts = AutoText(row, row.Plastic);
            }
            _kit.Enabled = row.Own;
            _neckUi.Enabled = row.Plastic;
            _grid.ReadOnly = !row.Own;
            if (_nameCol != null) _nameCol.ReadOnly = true;
            if (row.Own)
                FillFrom(row.Parts, row, row.Plastic);
            TouchList();
        }

        void BodyChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            var row = RowAt(_cur);
            if (row == null) return;
            row.Own = true;
            row.Plastic = _body.SelectedIndex == 1;
            row.Neck = row.Plastic ? NeckText() : "";
            row.Parts = AutoText(row, row.Plastic);
            _loading = true;
            _own.Checked = true;
            _kit.Enabled = true;
            _neckUi.Enabled = row.Plastic;
            _loading = false;
            EnsureGrid(row.Plastic);
            _grid.ReadOnly = false;
            if (_nameCol != null) _nameCol.ReadOnly = true;
            FillFrom(row.Parts, row, row.Plastic);
            TouchList();
        }

        void NeckChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            var row = RowAt(_cur);
            if (row == null) return;
            row.Own = true;
            row.Plastic = true;
            row.Neck = NeckText();
            _loading = true;
            _own.Checked = true;
            _loading = false;
            TouchList();
        }

        void PickOnPlan()
        {
            var doc = AcadApp.DocumentManager.MdiActiveDocument;
            if (doc == null)
            {
                _hint.Text = "Нет открытого чертежа.";
                return;
            }
            SaveGrid(_cur);
            Hide();
            List<ObjectId> ids;
            try
            {
                try { doc.Window.Focus(); }
                catch (Exc) { }
                ids = WellPitDrawer.PromptWells(doc.Editor);
            }
            finally
            {
                Show();
                Activate();
            }
            if (ids == null || ids.Count == 0)
            {
                _hint.Text = "Колодцы не указаны — список без изменений.";
                return;
            }
            var keep = new HashSet<string>(WellPitDrawer.HandlesOfIds(doc, ids),
                StringComparer.OrdinalIgnoreCase);
            if (keep.Count == 0)
            {
                _hint.Text = "Среди указанных нет колодцев сети.";
                return;
            }
            ReloadPicked(doc, keep);
        }

        void ReloadPicked(Autodesk.AutoCAD.ApplicationServices.Document doc, HashSet<string> keep)
        {
            if (doc == null || keep == null || keep.Count == 0) return;
            var prev = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i] != null && !string.IsNullOrEmpty(_rows[i].Handle))
                    prev[_rows[i].Handle] = _rows[i];
            }
            List<WellPitInput> wells;
            try
            {
                using (doc.LockDocument())
                using (var tr = doc.TransactionManager.StartTransaction())
                {
                    wells = WellReader.AllIn(tr, doc.Database);
                    tr.Commit();
                }
            }
            catch (Exc ex)
            {
                _hint.Text = ex.Message;
                return;
            }
            string packed = NvkUiState.WellEach ?? "";
            var next = new List<Row>();
            for (int i = 0; i < wells.Count; i++)
            {
                var w = wells[i];
                if (w == null || string.IsNullOrEmpty(w.Handle) || !keep.Contains(w.Handle))
                    continue;
                Row row;
                if (prev.TryGetValue(w.Handle, out row) && row != null)
                {
                    next.Add(row);
                    continue;
                }
                next.Add(RowOf(w, packed));
            }
            if (next.Count == 0)
            {
                _hint.Text = "Среди указанных нет колодцев сети.";
                return;
            }
            _rows.Clear();
            _rows.AddRange(next);
            _list.Items.Clear();
            for (int i = 0; i < _rows.Count; i++)
                _list.Items.Add(_rows[i]);
            _cur = -1;
            Text = "Набор выбранных колодцев";
            _list.SelectedIndex = 0;
            _hint.Text = "Показаны " + _rows.Count.ToString(CultureInfo.InvariantCulture)
                + " выбранных. ОК запишет набор только им.";
        }

        void Pick()
        {
            var row = RowAt(_cur);
            if (row == null) return;
            row.Own = true;
            row.Plastic = _body.SelectedIndex == 1;
            row.Neck = row.Plastic ? NeckText() : "";
            row.Parts = AutoText(row, row.Plastic);
            _loading = true;
            _own.Checked = true;
            _kit.Enabled = true;
            _neckUi.Enabled = row.Plastic;
            _loading = false;
            EnsureGrid(row.Plastic);
            _grid.ReadOnly = false;
            if (_nameCol != null) _nameCol.ReadOnly = true;
            FillFrom(row.Parts, row, row.Plastic);
            TouchList();
        }

        void FillFrom(string parts, Row row, bool plastic)
        {
            if (plastic) FillShaft(parts, row);
            else FillConcrete(parts);
        }

        void FillShaft(string parts, Row row)
        {
            if (_grid.Rows.Count < 3) return;
            var list = WellCatalog.ParseParts(parts);
            double[] hs = WellCatalog.PlasticShaftHeights();
            for (int i = 0; i < 3; i++)
            {
                int q = 0;
                for (int k = 0; k < list.Count; k++)
                {
                    if (list[k] == null) continue;
                    if (Math.Abs(list[k].Height - hs[i]) < 0.02) q += list[k].Qty;
                }
                int ser = SeriesOf(row);
                _grid.Rows[i].Cells[0].Value = hs[i].ToString("0.00", CultureInfo.GetCultureInfo("ru-RU"))
                    + " м  DN" + ser.ToString(CultureInfo.InvariantCulture);
                _grid.Rows[i].Cells[1].Value = q.ToString(CultureInfo.InvariantCulture);
            }
        }

        void FillConcrete(string parts)
        {
            _grid.Rows.Clear();
            var list = WellCatalog.ParseParts(parts);
            var col = _grid.Columns.Count > 0 ? _grid.Columns[0] as DataGridViewComboBoxColumn : null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] == null || list[i].Qty < 1) continue;
                if (col != null && !col.Items.Contains(list[i].Code)) continue;
                _grid.Rows.Add(list[i].Code, list[i].Qty.ToString(CultureInfo.InvariantCulture));
            }
        }

        void SaveGrid(int index)
        {
            var row = RowAt(index);
            if (row == null || !row.Own) return;
            if (_grid != null) _grid.EndEdit();
            row.Plastic = _body.SelectedIndex == 1;
            row.Neck = row.Plastic ? NeckText() : "";
            row.Parts = row.Plastic ? ReadShaft(row) : ReadConcrete();
        }

        string ReadShaft(Row row)
        {
            int ser = SeriesOf(row);
            double[] hs = WellCatalog.PlasticShaftHeights();
            var list = new List<WellPart>();
            for (int i = 0; i < 3 && i < _grid.Rows.Count; i++)
            {
                int q = 0;
                var cell = _grid.Rows[i].Cells[1].Value;
                if (cell != null)
                    int.TryParse(cell.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out q);
                if (q < 0) q = 0;
                var p = WellCatalog.MakePlasticShaft(ser, hs[i]);
                p.Qty = q;
                list.Add(p);
            }
            return WellCatalog.FormatParts(list);
        }

        string ReadConcrete()
        {
            var list = new List<WellPart>();
            foreach (DataGridViewRow grow in _grid.Rows)
            {
                if (grow.IsNewRow) continue;
                string code = grow.Cells[0].Value != null ? grow.Cells[0].Value.ToString().Trim() : "";
                if (code.Length == 0) continue;
                int q = 1;
                if (grow.Cells.Count > 1 && grow.Cells[1].Value != null)
                    int.TryParse(grow.Cells[1].Value.ToString(), NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out q);
                if (q < 1) continue;
                var p = WellCatalog.Find(code);
                if (p == null || p.Kind == WellPartKind.Shaft) continue;
                p.Qty = q;
                list.Add(p);
            }
            return WellCatalog.FormatParts(list);
        }

        string AutoText(Row row, bool plastic)
        {
            double h = row.Height < 0.4 ? 0.4 : row.Height;
            double d = row.Diam < 0.3 ? 1.0 : row.Diam;
            if (plastic)
            {
                int ser = WellCatalog.PlasticSeriesMm(_shaft, d);
                string neck = row != null && !string.IsNullOrEmpty(row.Neck) ? row.Neck : _neck;
                return WellCatalog.FormatParts(WellCatalog.PlasticShaftParts(ser, h, _base, neck, NvkUiState.WellFillOf()));
            }
            return WellCatalog.FormatParts(WellCatalog.AutoParts(d, h, NvkUiState.WellFillOf()));
        }

        string NeckText()
        {
            if (_neckUi.SelectedItem == null) return _neck;
            return _neckUi.SelectedItem.ToString();
        }

        int SeriesOf(Row row)
        {
            double d = row != null && row.Diam >= 0.3 ? row.Diam : 1.0;
            return WellCatalog.PlasticSeriesMm(_shaft, d);
        }

        Row RowAt(int i)
        {
            if (i < 0 || i >= _rows.Count) return null;
            return _rows[i];
        }

        void TouchList()
        {
            if (_cur < 0 || _cur >= _list.Items.Count) return;
            _loading = true;
            int i = _cur;
            _list.Items[i] = _rows[i];
            _list.SelectedIndex = i;
            _loading = false;
        }

        void OnClose(object sender, FormClosingEventArgs e)
        {
            if (DialogResult != DialogResult.OK) return;
            SaveGrid(_cur);
            var handles = new List<string>();
            var own = new List<WellOwnSet>();
            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                if (row == null || string.IsNullOrEmpty(row.Handle)) continue;
                handles.Add(row.Handle);
                if (!row.Own) continue;
                own.Add(new WellOwnSet
                {
                    Handle = row.Handle,
                    Plastic = row.Plastic,
                    TypeSet = true,
                    Neck = row.Plastic ? row.Neck : "",
                    Parts = row.Parts ?? ""
                });
            }
            Packed = WellCatalog.ReplaceWell(NvkUiState.WellEach, handles, own);
        }
    }
}
