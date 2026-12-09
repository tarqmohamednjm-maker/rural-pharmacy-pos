using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.UI
{
    public sealed class StockReceivingView : UserControl, IRefreshableView
    {
        private readonly AppContext _ctx;
        private readonly MainShellForm _shell;

        private ComboBox _cmbSupplier;
        private TextBox _txtInvoiceNo;
        private TextBox _txtDefaultDiscount;
        private ComboBox _cmbPayType;

        private TextBox _txtScan;
        private ListBox _lstSuggest;
        private Label _lblMatchedDrug;
        private TextBox _txtBoxes;
        private TextBox _txtBonus;
        private TextBox _txtDiscount;
        private TextBox _txtExpiry;
        private DataGridView _grid;
        private Label _lblInvoiceTotal;

        private DrugInfo _currentDrug;
        private readonly List<StagingLine> _lines = new List<StagingLine>();

        private sealed class StagingLine
        {
            public DrugInfo DrugInfo { get; set; }
            public int Boxes { get; set; }
            public int Bonus { get; set; }
            public decimal DiscountPct { get; set; }
            public decimal CostPerBox { get; set; }
            public string ExpiryIso { get; set; }
            public decimal LineTotal => Math.Round(CostPerBox * Boxes, 2);
        }

        public StockReceivingView(AppContext ctx, MainShellForm shell)
        {
            _ctx = ctx;
            _shell = shell;
            RtlUiFactory.ConfigureView(this);
            BuildLayout();
            RefreshData();
        }

        private void BuildLayout()
        {
            // 1. Invoice Header
            var hdrBar = RtlUiFactory.CreateRtlToolbar(8);
            _cmbSupplier = new ComboBox { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbSupplier.Items.AddRange(new object[] { "مخزن الجمهورية", "المتحدة للصيادلة", "ابن سينا", "أخرى" });
            _cmbSupplier.SelectedIndex = 0;
            _txtInvoiceNo = new TextBox { Width = 120 };
            _txtDefaultDiscount = new TextBox { Width = 60, Text = "20" };
            _cmbPayType = new ComboBox { Width = 100, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbPayType.Items.AddRange(new object[] { "نقدي", "آجل" });
            _cmbPayType.SelectedIndex = 0;

            RtlUiFactory.AddLabeledControl(hdrBar, "المورد:", _cmbSupplier);
            RtlUiFactory.AddLabeledControl(hdrBar, "رقم الفاتورة:", _txtInvoiceNo);
            RtlUiFactory.AddLabeledControl(hdrBar, "الخصم الافتراضي %:", _txtDefaultDiscount);
            RtlUiFactory.AddLabeledControl(hdrBar, "دفع للمورد:", _cmbPayType);

            // 2. Barcode Quick-Entry Strip
            var entryBar = RtlUiFactory.CreateRtlToolbar(8);
            _txtScan = new TextBox { Width = 230, Font = RtlUiFactory.TitleFont };
            _txtScan.TextChanged += (s, e) =>
            {
                string q = ArabicTextNormalizer.NormalizeDigits(_txtScan.Text.Trim());
                if (q.Length < 2) { _lstSuggest.Visible = false; return; }
                var res = _ctx.DrugRepo.SearchFts(q, 12);
                _lstSuggest.Items.Clear();
                foreach (var d in res) _lstSuggest.Items.Add(new ReceiveSuggestItem { Drug = d });
                _lstSuggest.Visible = _lstSuggest.Items.Count > 0;
            };
            _txtScan.KeyDown += TxtScan_KeyDown;
            _lblMatchedDrug = new Label { Text = "امسح الباركود...", AutoSize = true, ForeColor = RtlUiFactory.PrimaryHeaderColor, Font = RtlUiFactory.BoldFont, Margin = new Padding(8, 10, 8, 0) };

            _txtBoxes = new TextBox { Width = 55, Text = "1" };
            _txtBonus = new TextBox { Width = 50, Text = "0" };
            _txtDiscount = new TextBox { Width = 55, Text = "20" };
            _txtExpiry = new TextBox { Width = 85, Text = DateTime.Now.AddMonths(24).ToString("MM/yyyy") };
            _txtExpiry.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { AddStagingLine(); e.SuppressKeyPress = true; } };

            var btnAddLine = RtlUiFactory.CreateButton("إضافة للفاتورة", RtlUiFactory.PrimaryHeaderColor, 130, 32);
            btnAddLine.Click += (s, e) => AddStagingLine();

            RtlUiFactory.AddLabeledControl(entryBar, "الباركود / الاسم:", _txtScan);
            entryBar.Controls.Add(_lblMatchedDrug);
            RtlUiFactory.AddLabeledControl(entryBar, "العلب:", _txtBoxes);
            RtlUiFactory.AddLabeledControl(entryBar, "بونص:", _txtBonus);
            RtlUiFactory.AddLabeledControl(entryBar, "الخصم %:", _txtDiscount);
            RtlUiFactory.AddLabeledControl(entryBar, "الصلاحية (MM/YYYY):", _txtExpiry);
            entryBar.Controls.Add(btnAddLine);

            // 3. Staging Grid
            var card = RtlUiFactory.CreateCard(DockStyle.Fill, 4);
            _grid = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_grid);
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DrugInfo", HeaderText = "الصنف", ReadOnly = true, FillWeight = 28 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Barcode", HeaderText = "الباركود", ReadOnly = true, FillWeight = 14 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Boxes", HeaderText = "العلب", ReadOnly = true, FillWeight = 8 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Bonus", HeaderText = "بونص", ReadOnly = true, FillWeight = 8 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Disc", HeaderText = "الخصم %", ReadOnly = true, FillWeight = 8 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Cost", HeaderText = "تكلفة العلبة", ReadOnly = true, FillWeight = 10 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Exp", HeaderText = "الصلاحية", ReadOnly = true, FillWeight = 10 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Total", HeaderText = "الإجمالي", ReadOnly = true, FillWeight = 8 });
            _grid.Columns.Add(new DataGridViewButtonColumn { Name = "Del", HeaderText = "حذف", Text = "حذف", UseColumnTextForButtonValue = true, FillWeight = 6 });
            _grid.CellClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.RowIndex < _lines.Count && _grid.Columns[e.ColumnIndex].Name == "Del")
                {
                    _lines.RemoveAt(e.RowIndex);
                    RefreshGrid();
                }
            };
            card.Controls.Add(_grid);

            // 4. Footer
            var footer = RtlUiFactory.CreateCard(DockStyle.Bottom, 10);
            footer.Height = 60;
            _lblInvoiceTotal = new Label { Text = "إجمالي الفاتورة: 0.00 ج", Dock = DockStyle.Right, AutoSize = true, Font = RtlUiFactory.TitleFont, ForeColor = RtlUiFactory.PrimaryHeaderColor };
            var btnCommit = RtlUiFactory.CreateButton("حفظ الفاتورة وإضافة للمخزون", RtlUiFactory.PrimaryActionColor, 240, 38);
            btnCommit.Dock = DockStyle.Left;
            btnCommit.Click += (s, e) => CommitInvoice();
            footer.Controls.Add(_lblInvoiceTotal);
            footer.Controls.Add(btnCommit);

            _lstSuggest = new ListBox { Visible = false, Height = 140, Dock = DockStyle.Top, RightToLeft = RightToLeft.Yes, Font = RtlUiFactory.BodyFont };
            _lstSuggest.DoubleClick += (s, e) => SelectSuggestedDrug();
            _lstSuggest.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { SelectSuggestedDrug(); e.SuppressKeyPress = true; } };

            Controls.Add(card);
            Controls.Add(_lstSuggest);
            Controls.Add(entryBar);
            Controls.Add(hdrBar);
            Controls.Add(footer);
        }

        public void RefreshData() => _txtScan.Focus();

        private sealed class ReceiveSuggestItem
        {
            public DrugInfo Drug { get; set; }
            public override string ToString()
            {
                string ar = string.IsNullOrWhiteSpace(Drug.TradeNameAr) ? Drug.TradeNameEn : Drug.TradeNameAr;
                return $"{ar} | {Drug.PriceEgp:0.##} ج | المخزون: {Drug.TotalStockUnits}";
            }
        }

        private void SelectSuggestedDrug()
        {
            if (_lstSuggest.SelectedItem is ReceiveSuggestItem item)
            {
                _currentDrug = item.Drug;
                _lstSuggest.Visible = false;
                string name = string.IsNullOrWhiteSpace(_currentDrug.TradeNameAr) ? _currentDrug.TradeNameEn : _currentDrug.TradeNameAr;
                _lblMatchedDrug.Text = $"{name} | جمهور: {_currentDrug.PriceEgp:0.##} ج | المخزون: {_currentDrug.TotalStockUnits}";
                _txtDiscount.Text = _txtDefaultDiscount.Text;
                _txtBoxes.Focus();
                _txtBoxes.SelectAll();
            }
        }

        private void TxtScan_KeyDown(object sender, KeyEventArgs e)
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
            string q = ArabicTextNormalizer.NormalizeDigits(_txtScan.Text.Trim());
            if (string.IsNullOrEmpty(q)) return;

            if (_ctx.BarcodeCache.TryResolve(q, out long did))
                _currentDrug = _ctx.DrugRepo.GetById(did);
            else if (_lstSuggest.Visible && _lstSuggest.Items.Count > 0)
            {
                _lstSuggest.SelectedIndex = 0;
                SelectSuggestedDrug();
                return;
            }
            else
                _currentDrug = _ctx.DrugRepo.SearchFts(q, 1).FirstOrDefault();

            if (_currentDrug == null)
            {
                _lblMatchedDrug.Text = "غير موجود!";
                return;
            }
            string name = string.IsNullOrWhiteSpace(_currentDrug.TradeNameAr) ? _currentDrug.TradeNameEn : _currentDrug.TradeNameAr;
            _lblMatchedDrug.Text = $"{name} | جمهور: {_currentDrug.PriceEgp:0.##} ج | المخزون: {_currentDrug.TotalStockUnits}";
            _txtDiscount.Text = _txtDefaultDiscount.Text;
            _txtBoxes.Focus();
            _txtBoxes.SelectAll();
        }

        private void AddStagingLine()
        {
            if (_currentDrug == null) { RtlUiFactory.ShowError("امسح باركود الصنف أولاً."); return; }
            int.TryParse(_txtBoxes.Text.Trim(), out int boxes);
            int.TryParse(_txtBonus.Text.Trim(), out int bonus);
            decimal.TryParse(_txtDiscount.Text.Trim(), out decimal disc);
            if (boxes <= 0) boxes = 1;

            string expIso = ParseExpiry(_txtExpiry.Text.Trim());
            decimal cost = Math.Round((decimal)_currentDrug.PriceEgp * (1m - disc / 100m), 2);

            _lines.Add(new StagingLine
            {
                DrugInfo = _currentDrug,
                Boxes = boxes,
                Bonus = Math.Max(0, bonus),
                DiscountPct = disc,
                CostPerBox = cost,
                ExpiryIso = expIso
            });

            _currentDrug = null;
            _txtScan.Clear();
            _lblMatchedDrug.Text = "امسح الباركود...";
            _txtBoxes.Text = "1";
            _txtBonus.Text = "0";
            RefreshGrid();
            _txtScan.Focus();
        }

        private static string ParseExpiry(string raw)
        {
            string digits = ArabicTextNormalizer.NormalizeDigits(raw).Replace("/", "").Replace("-", "");
            if (digits.Length == 4 && int.TryParse(digits.Substring(0, 2), out int m) && int.TryParse(digits.Substring(2, 2), out int y))
            {
                int year = 2000 + y;
                m = Math.Max(1, Math.Min(12, m));
                return $"{year:0000}-{m:00}-28";
            }
            if (DateTime.TryParseExact("01/" + raw, "dd/MM/yyyy", null, System.Globalization.DateTimeStyles.None, out var dt))
                return dt.ToString("yyyy-MM-28");
            return DateTime.Now.AddMonths(24).ToString("yyyy-MM-28");
        }

        private void RefreshGrid()
        {
            _grid.Rows.Clear();
            foreach (var l in _lines)
            {
                string name = string.IsNullOrWhiteSpace(l.DrugInfo.TradeNameAr) ? l.DrugInfo.TradeNameEn : l.DrugInfo.TradeNameAr;
                _grid.Rows.Add(name, l.DrugInfo.Barcode ?? "", l.Boxes, l.Bonus, l.DiscountPct.ToString("0.#"), l.CostPerBox.ToString("0.00"), l.ExpiryIso, l.LineTotal.ToString("0.00"));
            }
            _lblInvoiceTotal.Text = $"إجمالي الفاتورة: {_lines.Sum(x => x.LineTotal):0.00} ج";
        }

        private void CommitInvoice()
        {
            if (_lines.Count == 0) return;
            try
            {
                foreach (var l in _lines)
                {
                    int totalUnits = (l.Boxes + l.Bonus) * Math.Max(1, l.DrugInfo.TotalPackQty);
                    _ctx.BatchRepo.AddBatch(l.DrugInfo.Id, null, _txtInvoiceNo.Text.Trim(), l.ExpiryIso, (double)l.CostPerBox, totalUnits);
                }
                _lines.Clear();
                RefreshGrid();
                _shell.RefreshStatusBar();
                RtlUiFactory.ShowInfo("تمت إضافة الفاتورة إلى المخزون بنجاح.");
            }
            catch (Exception ex)
            {
                RtlUiFactory.ShowError("خطأ أثناء حفظ الفاتورة: " + ex.Message);
            }
        }
    }
}


