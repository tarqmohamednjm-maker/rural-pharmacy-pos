using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.UI
{
    public sealed class PosSaleView : UserControl, IRefreshableView
    {
        private readonly AppContext _ctx;
        private readonly MainShellForm _shell;
        private readonly List<CartRow> _cart = new List<CartRow>();

        private FlowLayoutPanel _quickRowA;
        private FlowLayoutPanel _quickRowB;
        private TextBox _txtSearch;
        private CheckBox _chkInStockOnly;
        private ListBox _lstSuggest;
        private Panel _bannerDuplicate;
        private Label _lblDuplicate;
        private FlowLayoutPanel _companionStrip;
        private DataGridView _grid;

        private Label _lblGrandTotal;
        private TextBox _txtPaidCash;
        private Label _lblChange;
        private TextBox _txtPatientFilter;
        private ComboBox _cmbPatient;
        private CheckBox _chkCredit;

        private long _lastSaleId;
        private List<PatientInfo> _patients = new List<PatientInfo>();

        private sealed class CartRow
        {
            public DrugInfo DrugInfo { get; set; }
            public string SellMode { get; set; } // BOX | STRIP | UNIT
            public int Qty { get; set; }
            public bool IsService { get; set; }
            public decimal UnitPrice
            {
                get
                {
                    if (IsService) return (decimal)DrugInfo.PriceEgp;
                    if (SellMode == "STRIP") return Math.Round((decimal)DrugInfo.PriceEgp / Math.Max(1, DrugInfo.StripsPerBox), 2);
                    if (SellMode == "UNIT") return Math.Round((decimal)DrugInfo.PriceEgp / Math.Max(1, DrugInfo.TotalPackQty), 2);
                    return (decimal)DrugInfo.PriceEgp;
                }
            }
            public decimal LineTotal => Math.Round(UnitPrice * Qty, 2);
        }

        private sealed class ParkedDto
        {
            public long DrugId { get; set; }
            public string SellMode { get; set; }
            public int Qty { get; set; }
        }

        public PosSaleView(AppContext ctx, MainShellForm shell)
        {
            _ctx = ctx;
            _shell = shell;
            RtlUiFactory.ConfigureView(this);
            BuildLayout();
            RefreshData();
        }

        private void BuildLayout()
        {
            // 1. Quick Bar (Top)
            var quickCard = RtlUiFactory.CreateCard(DockStyle.Top, 6);
            quickCard.AutoSize = true;
            _quickRowA = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.RightToLeft, WrapContents = true, AutoSize = true };
            _quickRowB = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.RightToLeft, WrapContents = true, AutoSize = true };
            quickCard.Controls.Add(_quickRowB);
            quickCard.Controls.Add(_quickRowA);

            // 2. Search & Scan Toolbar
            var searchBar = RtlUiFactory.CreateRtlToolbar(8);
            _txtSearch = new TextBox { Width = 360, Font = RtlUiFactory.TitleFont };
            _txtSearch.TextChanged += TxtSearch_TextChanged;
            _txtSearch.KeyDown += TxtSearch_KeyDown;
            RtlUiFactory.AddLabeledControl(searchBar, "باركود / اسم الصنف:", _txtSearch);

            _chkInStockOnly = new CheckBox { Text = "متوفر", Checked = false, AutoSize = true, Font = RtlUiFactory.BoldFont, Margin = new Padding(8, 8, 8, 0) };
            _chkInStockOnly.CheckedChanged += (s, e) => TxtSearch_TextChanged(s, e);
            searchBar.Controls.Add(_chkInStockOnly);

            var btnBudget = RtlUiFactory.CreateButton("بيع بالمبلغ", RtlUiFactory.SecondaryActionColor, 120, 34);
            btnBudget.Click += BtnBudget_Click;
            searchBar.Controls.Add(btnBudget);

            var btnShortage = RtlUiFactory.CreateButton("سجّل في النواقص", RtlUiFactory.WarningColor, 0, 34);
            btnShortage.AutoSize = true;
            btnShortage.Padding = new Padding(10, 4, 10, 4);
            btnShortage.Click += BtnShortage_Click;
            searchBar.Controls.Add(btnShortage);

            // Autocomplete dropdown
            _lstSuggest = new ListBox
            {
                Visible = false,
                Height = 170,
                Dock = DockStyle.Top,
                RightToLeft = RightToLeft.Yes,
                Font = RtlUiFactory.BodyFont
            };
            _lstSuggest.DoubleClick += (s, e) => AddSelectedSuggestion();
            _lstSuggest.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { AddSelectedSuggestion(); e.SuppressKeyPress = true; }
            };

            // 3. Clinical Safety & Companion Strip
            _bannerDuplicate = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Color.FromArgb(254, 243, 199), Visible = false, Padding = new Padding(8, 6, 8, 4) };
            _lblDuplicate = new Label { Dock = DockStyle.Fill, ForeColor = RtlUiFactory.DangerColor, Font = RtlUiFactory.BoldFont, TextAlign = ContentAlignment.MiddleRight };
            _bannerDuplicate.Controls.Add(_lblDuplicate);

            _companionStrip = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Visible = false, BackColor = Color.FromArgb(239, 246, 255), Padding = new Padding(6, 4, 6, 4) };

            // 4. Cart Grid
            var gridCard = RtlUiFactory.CreateCard(DockStyle.Fill, 4);
            _grid = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_grid);
            SetupCartColumns();
            _grid.CellClick += Grid_CellClick;
            _grid.KeyDown += Grid_KeyDown;
            gridCard.Controls.Add(_grid);

            // 5. Bottom Checkout Card (AutoSize 2-row layout, zero clipping)
            var checkoutCard = RtlUiFactory.CreateCard(DockStyle.Bottom, 12);
            checkoutCard.AutoSize = true;
            checkoutCard.AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var checkoutGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                RightToLeft = RightToLeft.Yes
            };
            checkoutGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            checkoutGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var rowTotals = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = true, AutoSize = true };
            _lblGrandTotal = new Label { Text = "الإجمالي: 0.00 ج", Font = RtlUiFactory.GrandTotalFont, ForeColor = RtlUiFactory.PrimaryHeaderColor, AutoSize = true, Margin = new Padding(12, 4, 12, 4) };
            _txtPaidCash = new TextBox { Width = 110, Font = RtlUiFactory.TitleFont, Text = "0" };
            _txtPaidCash.TextChanged += (s, e) => UpdateChangeLabel();
            _txtPaidCash.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { CompleteSale(); e.SuppressKeyPress = true; } };
            _lblChange = new Label { Text = "الباقي: 0.00 ج", Font = RtlUiFactory.TitleFont, ForeColor = RtlUiFactory.PrimaryActionColor, AutoSize = true, Margin = new Padding(12, 8, 12, 4) };
            _txtPatientFilter = new TextBox { Width = 110 };
            _txtPatientFilter.TextChanged += (s, e) => LoadPatients(_txtPatientFilter.Text);
            _cmbPatient = new ComboBox { Width = 220, DropDownStyle = ComboBoxStyle.DropDownList };
            var btnNewPatient = RtlUiFactory.CreateButton("+ مريض جديد", RtlUiFactory.PrimaryHeaderColor, 110, 32);
            btnNewPatient.Click += (s, e) =>
            {
                using (var dlg = new QuickAddPatientDialog(_ctx))
                {
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        _txtPatientFilter.Clear();
                        LoadPatients("", dlg.SavedPatientId);
                    }
                }
            };
            _chkCredit = new CheckBox { Text = "ترحيل الباقي للآجل", AutoSize = true, Font = RtlUiFactory.BoldFont, Margin = new Padding(8, 8, 8, 4) };

            rowTotals.Controls.Add(_lblGrandTotal);
            RtlUiFactory.AddLabeledControl(rowTotals, "المدفوع (F12):", _txtPaidCash);
            rowTotals.Controls.Add(_lblChange);
            RtlUiFactory.AddLabeledControl(rowTotals, "بحث مريض:", _txtPatientFilter);
            RtlUiFactory.AddLabeledControl(rowTotals, "المريض:", _cmbPatient);
            rowTotals.Controls.Add(btnNewPatient);
            rowTotals.Controls.Add(_chkCredit);

            var rowActions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = true, AutoSize = true, Padding = new Padding(0, 4, 0, 0) };
            var btnPark = RtlUiFactory.CreateButton("تعليق (F11)", RtlUiFactory.WarningColor, 120, 38);
            btnPark.Click += (s, e) => ParkCurrentCart();
            var btnResume = RtlUiFactory.CreateButton("المعلقة", RtlUiFactory.SecondaryActionColor, 100, 38);
            btnResume.Click += (s, e) => ResumeParkedCart();
            var btnReprint = RtlUiFactory.CreateButton("إعادة طباعة آخر فاتورة", RtlUiFactory.MutedTextColor, 165, 38);
            btnReprint.Click += (s, e) => ReprintLast();
            var btnComplete = RtlUiFactory.CreateButton("إتمام وطباعة (F12)", RtlUiFactory.PrimaryActionColor, 175, 38);
            btnComplete.Click += (s, e) => CompleteSale();

            rowActions.Controls.Add(btnComplete);
            rowActions.Controls.Add(btnPark);
            rowActions.Controls.Add(btnResume);
            rowActions.Controls.Add(btnReprint);

            checkoutGrid.Controls.Add(rowTotals, 0, 0);
            checkoutGrid.Controls.Add(rowActions, 0, 1);
            checkoutCard.Controls.Add(checkoutGrid);

            Controls.Add(gridCard);
            Controls.Add(_companionStrip);
            Controls.Add(_bannerDuplicate);
            Controls.Add(_lstSuggest);
            Controls.Add(searchBar);
            Controls.Add(quickCard);
            Controls.Add(checkoutCard);
        }

        private void SetupCartColumns()
        {
            _grid.Columns.Clear();
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "الصنف", ReadOnly = true, FillWeight = 28 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Shelf", HeaderText = "الرف", ReadOnly = true, FillWeight = 8 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Mode", HeaderText = "الوضع", ReadOnly = true, FillWeight = 10 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Qty", HeaderText = "الكمية", ReadOnly = true, FillWeight = 8 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "UnitPrice", HeaderText = "سعر الوحدة", ReadOnly = true, FillWeight = 10 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Total", HeaderText = "الإجمالي", ReadOnly = true, FillWeight = 11 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Stock", HeaderText = "المخزون", ReadOnly = true, FillWeight = 11 });
            _grid.Columns.Add(new DataGridViewButtonColumn { Name = "Alt", HeaderText = "بديل", Text = "بديل", UseColumnTextForButtonValue = true, FillWeight = 7 });
            _grid.Columns.Add(new DataGridViewButtonColumn { Name = "Del", HeaderText = "حذف", Text = "حذف", UseColumnTextForButtonValue = true, FillWeight = 7 });
        }

        public void RefreshData()
        {
            LoadQuickBar();
            LoadPatients(_txtPatientFilter != null ? _txtPatientFilter.Text : "");
            _txtSearch.Focus();
        }

        private void LoadQuickBar()
        {
            _quickRowA.Controls.Clear();
            _quickRowB.Controls.Clear();

            bool isEvening = DateTime.Now.Hour >= 15;
            var quickDrugs = _ctx.Phase2Repo.GetQuickBarDrugs(isEvening, 8);
            foreach (var d in quickDrugs)
            {
                var btn = RtlUiFactory.CreateButton(string.IsNullOrWhiteSpace(d.TradeNameAr) ? d.TradeNameEn : d.TradeNameAr, RtlUiFactory.PrimaryHeaderColor, 0, 30);
                btn.Margin = new Padding(3);
                btn.Click += (s, e) => AddDrugToCart(d);
                _quickRowA.Controls.Add(btn);
            }

            var recentDrugs = _ctx.Phase2Repo.GetRecentSoldDrugs(6);
            foreach (var d in recentDrugs)
            {
                var btn = RtlUiFactory.CreateButton(string.IsNullOrWhiteSpace(d.TradeNameAr) ? d.TradeNameEn : d.TradeNameAr, RtlUiFactory.SecondaryActionColor, 0, 28);
                btn.Margin = new Padding(3);
                btn.Click += (s, e) => AddDrugToCart(d);
                _quickRowB.Controls.Add(btn);
            }

            AddServiceButton("قياس ضغط", 15m);
            AddServiceButton("قياس سكر", 20m);
            AddServiceButton("حقنة", 10m);
        }

        private void AddServiceButton(string name, decimal price)
        {
            var btn = RtlUiFactory.CreateButton($"{name} ({price:0}ج)", RtlUiFactory.PrimaryActionColor, 0, 28);
            btn.Margin = new Padding(3);
            btn.Click += (s, e) =>
            {
                _cart.Add(new CartRow
                {
                    DrugInfo = new DrugInfo { Id = 0, TradeNameAr = name, TradeNameEn = name, PriceEgp = (double)price, TotalPackQty = 1, StripsPerBox = 1, UnitsPerStrip = 1 },
                    SellMode = "UNIT",
                    Qty = 1,
                    IsService = true
                });
                RefreshCartGrid();
            };
            _quickRowB.Controls.Add(btn);
        }

        private void LoadPatients(string query = "", long? selectPatientId = null)
        {
            _patients = _ctx.PatientRepo.Search(query ?? "");
            _cmbPatient.Items.Clear();
            _cmbPatient.Items.Add("-- عميل نقدي --");
            foreach (var p in _patients)
                _cmbPatient.Items.Add($"#{p.PatientId} | {p.FullName} ({p.CreditBalanceEgp:0.##} ج)");

            if (selectPatientId.HasValue)
            {
                int idx = _patients.FindIndex(p => p.PatientId == selectPatientId.Value);
                _cmbPatient.SelectedIndex = idx >= 0 ? idx + 1 : 0;
            }
            else if (!string.IsNullOrWhiteSpace(query) && _patients.Count > 0)
            {
                _cmbPatient.SelectedIndex = 1;
            }
            else
            {
                _cmbPatient.SelectedIndex = 0;
            }
        }

        public void AddDrugById(long drugId, string mode = null, int qty = 1)
        {
            var DrugInfo = _ctx.DrugRepo.GetById(drugId);
            if (DrugInfo != null) AddDrugToCart(DrugInfo, mode, qty);
        }

        private void AddDrugToCart(DrugInfo DrugInfo, string forcedMode = null, int qty = 1)
        {
            string mode = forcedMode ?? _ctx.Phase2Repo.GetPreferredSellMode(DrugInfo.Id);
            var existing = _cart.FirstOrDefault(c => !c.IsService && c.DrugInfo.Id == DrugInfo.Id && c.SellMode == mode);
            if (existing != null)
            {
                existing.Qty += qty;
            }
            else
            {
                _cart.Add(new CartRow { DrugInfo = DrugInfo, SellMode = mode, Qty = qty });
            }
            RefreshCartGrid();
            _txtSearch.Clear();
            _lstSuggest.Visible = false;
            _txtSearch.Focus();
        }

        private void TxtSearch_TextChanged(object sender, EventArgs e)
        {
            string q = ArabicTextNormalizer.NormalizeDigits(_txtSearch.Text.Trim());
            if (q.Length < 2) { _lstSuggest.Visible = false; return; }

            var results = _ctx.DrugRepo.SearchFts(q, 12, _chkInStockOnly.Checked);
            _lstSuggest.Items.Clear();
            foreach (var d in results)
                _lstSuggest.Items.Add(new SuggestItem { DrugInfo = d });
            _lstSuggest.Visible = _lstSuggest.Items.Count > 0;
        }

        private void TxtSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down && _lstSuggest.Visible && _lstSuggest.Items.Count > 0)
            {
                _lstSuggest.Focus();
                _lstSuggest.SelectedIndex = 0;
                e.Handled = true;
                return;
            }
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;

            string raw = ArabicTextNormalizer.NormalizeDigits(_txtSearch.Text.Trim());
            if (string.IsNullOrEmpty(raw)) return;

            if (_ctx.BarcodeCache.TryResolve(raw, out long drugId))
            {
                var d = _ctx.DrugRepo.GetById(drugId);
                if (d != null) { AddDrugToCart(d); return; }
            }

            if (_lstSuggest.Visible && _lstSuggest.Items.Count > 0)
            {
                _lstSuggest.SelectedIndex = 0;
                AddSelectedSuggestion();
            }
        }

        private void AddSelectedSuggestion()
        {
            if (_lstSuggest.SelectedItem is SuggestItem item)
            {
                _ctx.Phase2Repo.RecordSearchAlias(ArabicTextNormalizer.Normalize(_txtSearch.Text), item.DrugInfo.Id);
                AddDrugToCart(item.DrugInfo);
            }
        }

        private sealed class SuggestItem
        {
            public DrugInfo DrugInfo { get; set; }
            public override string ToString()
            {
                string ar = string.IsNullOrWhiteSpace(DrugInfo.TradeNameAr) ? DrugInfo.TradeNameEn : DrugInfo.TradeNameAr;
                return $"{ar} | {DrugInfo.PriceEgp:0.##} ج | المخزون: {DrugInfo.TotalStockUnits}";
            }
        }

        private void RefreshCartGrid()
        {
            _grid.Rows.Clear();
            foreach (var row in _cart)
            {
                string name = string.IsNullOrWhiteSpace(row.DrugInfo.TradeNameAr) ? row.DrugInfo.TradeNameEn : row.DrugInfo.TradeNameAr;
                if (row.DrugInfo.OldPriceEgp.HasValue && row.DrugInfo.OldPriceEgp.Value != row.DrugInfo.PriceEgp)
                    name += $" (كان: {row.DrugInfo.OldPriceEgp.Value:0.##} ج)";
                if (!row.IsService && row.DrugInfo.TotalPackQty > 0 && row.DrugInfo.TotalStockUnits % row.DrugInfo.TotalPackQty != 0)
                    name += " [علبة مفتوحة]";
                if (!row.IsService && row.DrugInfo.TotalStockUnits <= 0)
                    name += " [بيع بدون رصيد]";

                string modeAr = row.SellMode == "BOX" ? "علبة" : (row.SellMode == "STRIP" ? "شريط" : "وحدة");
                _grid.Rows.Add(name, "-", modeAr, row.Qty, row.UnitPrice.ToString("0.00"), row.LineTotal.ToString("0.00"),
                    row.IsService ? "خدمة" : row.DrugInfo.TotalStockUnits.ToString());
            }

            decimal total = _cart.Sum(c => c.LineTotal);
            _lblGrandTotal.Text = $"الإجمالي: {total:0.00} ج";
            _txtPaidCash.Text = total.ToString("0.00");
            UpdateChangeLabel();
            CheckClinicalSafetyAndCompanions();
        }

        private void CheckClinicalSafetyAndCompanions()
        {
            var actives = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var dupes = new List<string>();
            foreach (var c in _cart.Where(x => !x.IsService && !string.IsNullOrWhiteSpace(x.DrugInfo.ActiveIngredients)))
            {
                string act = c.DrugInfo.ActiveIngredients.Trim();
                actives[act] = actives.TryGetValue(act, out int cnt) ? cnt + 1 : 1;
                if (actives[act] == 2) dupes.Add(act);
            }
            _bannerDuplicate.Visible = dupes.Count > 0;
            if (dupes.Count > 0)
                _lblDuplicate.Text = $"⚠ تحذير: تكرار المادة الفعالة ({string.Join("، ", dupes)})";

            _companionStrip.Controls.Clear();
            var ids = _cart.Where(c => !c.IsService).Select(c => c.DrugInfo.Id).Distinct().ToList();
            if (ids.Count > 0)
            {
                var companions = _ctx.Phase2Repo.GetCompanionDrugs(ids, 5);
                if (companions.Count > 0)
                {
                    _companionStrip.Controls.Add(new Label { Text = "أصناف مرافقة:", AutoSize = true, Font = RtlUiFactory.BoldFont, Margin = new Padding(4, 6, 8, 0) });
                    foreach (var comp in companions)
                    {
                        var chip = RtlUiFactory.CreateButton("+ " + (string.IsNullOrWhiteSpace(comp.TradeNameAr) ? comp.TradeNameEn : comp.TradeNameAr), RtlUiFactory.SecondaryActionColor, 0, 26);
                        chip.Margin = new Padding(3);
                        chip.Click += (s, e) => AddDrugToCart(comp);
                        _companionStrip.Controls.Add(chip);
                    }
                    _companionStrip.Visible = true;
                }
                else _companionStrip.Visible = false;
            }
            else _companionStrip.Visible = false;
        }

        private void UpdateChangeLabel()
        {
            decimal total = _cart.Sum(c => c.LineTotal);
            decimal.TryParse(_txtPaidCash.Text, out decimal paid);
            decimal diff = paid - total;
            _lblChange.Text = diff >= 0 ? $"الباقي: {diff:0.00} ج" : $"متبقي: {Math.Abs(diff):0.00} ج";
            _lblChange.ForeColor = diff >= 0 ? RtlUiFactory.PrimaryActionColor : RtlUiFactory.DangerColor;
        }

        private void Grid_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _cart.Count) return;
            string col = _grid.Columns[e.ColumnIndex].Name;
            if (col == "Del")
            {
                _cart.RemoveAt(e.RowIndex);
                RefreshCartGrid();
            }
            else if (col == "Alt")
            {
                SwapRowWithAlternative(e.RowIndex);
            }
        }

        private void Grid_KeyDown(object sender, KeyEventArgs e)
        {
            if (_grid.CurrentRow == null) return;
            int idx = _grid.CurrentRow.Index;
            if (idx < 0 || idx >= _cart.Count) return;

            if (e.KeyCode == Keys.Add || e.KeyCode == Keys.Oemplus)
            {
                _cart[idx].Qty++;
                RefreshCartGrid();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Subtract || e.KeyCode == Keys.OemMinus)
            {
                if (_cart[idx].Qty > 1) _cart[idx].Qty--;
                else _cart.RemoveAt(idx);
                RefreshCartGrid();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Space)
            {
                var row = _cart[idx];
                row.SellMode = row.SellMode == "BOX" ? "STRIP" : (row.SellMode == "STRIP" ? "UNIT" : "BOX");
                RefreshCartGrid();
                e.Handled = true;
            }
        }

        private void SwapRowWithAlternative(int rowIndex)
        {
            var row = _cart[rowIndex];
            if (row.IsService) return;
            var alts = _ctx.DrugRepo.GetAlternatives(row.DrugInfo.ActiveIngredients, row.DrugInfo.Id).Where(a => a.TotalStockUnits > 0).ToList();
            if (alts.Count == 0)
            {
                RtlUiFactory.ShowInfo("لا توجد بدائل متوفرة في المخزون بنفس التركيز والشكل.");
                return;
            }

            using (var dlg = new Form())
            {
                RtlUiFactory.ConfigureForm(dlg, "اختر بديلاً متوفراً");
                dlg.Size = new Size(560, 340);
                dlg.StartPosition = FormStartPosition.CenterParent;
                var lb = new ListBox { Dock = DockStyle.Fill, Font = RtlUiFactory.BodyFont };
                foreach (var a in alts) lb.Items.Add(new SuggestItem { DrugInfo = a });
                lb.SelectedIndex = 0;
                var btnOk = RtlUiFactory.CreateButton("استبدال", RtlUiFactory.PrimaryActionColor, 110, 36);
                btnOk.Dock = DockStyle.Bottom;
                btnOk.Click += (s, e) => { dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                dlg.Controls.Add(lb);
                dlg.Controls.Add(btnOk);
                if (dlg.ShowDialog() == DialogResult.OK && lb.SelectedItem is SuggestItem chosen)
                {
                    _cart[rowIndex].DrugInfo = chosen.DrugInfo;
                    RefreshCartGrid();
                }
            }
        }

        private void BtnBudget_Click(object sender, EventArgs e)
        {
            if (_grid.CurrentRow == null || _grid.CurrentRow.Index >= _cart.Count)
            {
                RtlUiFactory.ShowInfo("اختر صنفاً من الفاتورة أولاً.");
                return;
            }
            string input = RtlUiFactory.PromptText("بيع بالمبلغ", "مع العميل كام جنيه؟", "20");
            if (!decimal.TryParse(input, out decimal budget) || budget <= 0) return;
            var row = _cart[_grid.CurrentRow.Index];
            if (row.UnitPrice <= 0) return;
            int maxQty = Math.Max(1, (int)Math.Floor(budget / row.UnitPrice));
            row.Qty = maxQty;
            RefreshCartGrid();
        }

        private void BtnShortage_Click(object sender, EventArgs e)
        {
            string name = RtlUiFactory.PromptText("تسجيل في النواقص", "اسم الصنف المطلوب:", _txtSearch.Text.Trim());
            if (string.IsNullOrWhiteSpace(name)) return;
            _ctx.Phase2Repo.AddShortageRequest(null, name);
            _shell.RefreshStatusBar();
            RtlUiFactory.ShowInfo("تم تسجيل الصنف في قائمة النواقص.");
        }

        private void ParkCurrentCart()
        {
            if (_cart.Count == 0) return;
            string label = RtlUiFactory.PromptText("تعليق الفاتورة", "اسم أو وصف العميل:", "عميل منتظر");
            if (label == null) return;
            var dto = _cart.Where(c => !c.IsService).Select(c => new ParkedDto { DrugId = c.DrugInfo.Id, SellMode = c.SellMode, Qty = c.Qty }).ToList();
            string json = new JavaScriptSerializer().Serialize(dto);
            _ctx.Phase2Repo.ParkCart(label, json);
            _cart.Clear();
            RefreshCartGrid();
            RtlUiFactory.ShowInfo("تم تعليق الفاتورة بنجاح.");
        }

        private void ResumeParkedCart()
        {
            var parked = _ctx.Phase2Repo.GetParkedCarts();
            if (parked.Count == 0) { RtlUiFactory.ShowInfo("لا توجد فواتير معلقة."); return; }

            using (var dlg = new Form())
            {
                RtlUiFactory.ConfigureForm(dlg, "استرجاع فاتورة معلقة");
                dlg.Size = new Size(460, 300);
                dlg.StartPosition = FormStartPosition.CenterParent;
                var lb = new ListBox { Dock = DockStyle.Fill };
                foreach (var p in parked) lb.Items.Add($"{p.ParkId} | {p.CustomerLabel} ({p.CreatedAt})");
                lb.SelectedIndex = 0;
                var btn = RtlUiFactory.CreateButton("استرجاع", RtlUiFactory.PrimaryActionColor, 110, 36);
                btn.Dock = DockStyle.Bottom;
                btn.Click += (s, e) => { dlg.DialogResult = DialogResult.OK; dlg.Close(); };
                dlg.Controls.Add(lb);
                dlg.Controls.Add(btn);
                if (dlg.ShowDialog() == DialogResult.OK && lb.SelectedIndex >= 0)
                {
                    var chosen = parked[lb.SelectedIndex];
                    var items = new JavaScriptSerializer().Deserialize<List<ParkedDto>>(chosen.CartJson);
                    _cart.Clear();
                    foreach (var it in items) AddDrugById(it.DrugId, it.SellMode, it.Qty);
                    _ctx.Phase2Repo.DeleteParkedCart(chosen.ParkId);
                }
            }
        }

        private void CompleteSale()
        {
            if (_cart.Count == 0) return;
            decimal total = _cart.Sum(c => c.LineTotal);
            if (!decimal.TryParse(_txtPaidCash.Text, out decimal paid)) paid = total;

            long? patientId = null;
            if (_cmbPatient.SelectedIndex > 0 && _cmbPatient.SelectedIndex - 1 < _patients.Count)
                patientId = _patients[_cmbPatient.SelectedIndex - 1].PatientId;

            if (paid < total && (!_chkCredit.Checked || !patientId.HasValue))
            {
                RtlUiFactory.ShowError("المدفوع أقل من الإجمالي. اختر مريضاً وفعّل (ترحيل للآجل) أو أكمل المبلغ.");
                return;
            }

            try
            {
                var drugItems = _cart.Where(c => !c.IsService).Select(c => new CartItem
                {
                    Drug = c.DrugInfo,
                    SellMode = c.SellMode,
                    QtySold = c.Qty,
                    UnitPriceEgp = (double)c.UnitPrice
                }).ToList();

                if (drugItems.Count > 0)
                {
                    string saleType = (paid < total) ? "CREDIT" : "OTC";
                    _lastSaleId = _ctx.SalesRepo.CompleteSale(drugItems, patientId, null, saleType, (double)paid);
                    double creditAdded = Math.Max(0, (double)(total - paid));
                    _ctx.Printer.PrintText(_ctx.Printer.BuildSaleReceiptText(_lastSaleId, drugItems, (double)total, (double)paid, creditAdded));
                }

                _cart.Clear();
                RefreshCartGrid();
                LoadQuickBar();
                _shell.RefreshStatusBar();
                _txtSearch.Focus();
            }
            catch (Exception ex)
            {
                RtlUiFactory.ShowError("تعذر إتمام البيع: " + ex.Message);
            }
        }

        private void ReprintLast()
        {
            if (_lastSaleId <= 0) { RtlUiFactory.ShowInfo("لا توجد فاتورة سابقة في هذه الجلسة."); return; }
            _ctx.Printer.PrintText($"إعادة طباعة فاتورة رقم #{_lastSaleId}");
        }

        public void HandleHotkey(Keys key)
        {
            if (key == Keys.F11) ParkCurrentCart();
            else if (key == Keys.F12) { _txtPaidCash.Focus(); _txtPaidCash.SelectAll(); }
        }
    }
}



