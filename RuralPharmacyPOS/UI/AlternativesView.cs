using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.UI
{
    public sealed class AlternativesView : UserControl, IRefreshableView
    {
        private readonly AppContext _ctx;
        private readonly MainShellForm _shell;

        private TextBox _txtSearch;
        private CheckBox _chkExactStrength;
        private CheckBox _chkInStockOnly;
        private DataGridView _gridTop;
        private DataGridView _gridAlts;

        private List<DrugInfo> _topResults = new List<DrugInfo>();
        private List<DrugInfo> _altResults = new List<DrugInfo>();

        public AlternativesView(AppContext ctx, MainShellForm shell)
        {
            _ctx = ctx;
            _shell = shell;
            RtlUiFactory.ConfigureView(this);
            BuildLayout();
        }

        private void BuildLayout()
        {
            var bar = RtlUiFactory.CreateRtlToolbar(8);
            _txtSearch = new TextBox { Width = 320, Font = RtlUiFactory.TitleFont };
            _txtSearch.TextChanged += (s, e) => SearchDrugs();
            _chkExactStrength = new CheckBox { Text = "نفس التركيز والشكل فقط", Checked = true, AutoSize = true, Font = RtlUiFactory.BoldFont, Margin = new Padding(8, 8, 8, 0) };
            _chkExactStrength.CheckedChanged += (s, e) => LoadAlternativesForSelected();
            _chkInStockOnly = new CheckBox { Text = "متوفر", Checked = false, AutoSize = true, Font = RtlUiFactory.BoldFont, Margin = new Padding(8, 8, 8, 0) };
            _chkInStockOnly.CheckedChanged += (s, e) => { SearchDrugs(); LoadAlternativesForSelected(); };

            var btnAddPos = RtlUiFactory.CreateButton("أضف للكاشير", RtlUiFactory.PrimaryActionColor, 130, 34);
            btnAddPos.Click += BtnAddToPos_Click;

            var btnShortage = RtlUiFactory.CreateButton("سجّل في النواقص", RtlUiFactory.WarningColor, 145, 34);
            btnShortage.Click += BtnShortage_Click;

            RtlUiFactory.AddLabeledControl(bar, "بحث (الاسم / المادة الفعالة / الباركود):", _txtSearch);
            bar.Controls.Add(_chkExactStrength);
            bar.Controls.Add(_chkInStockOnly);
            bar.Controls.Add(btnAddPos);
            bar.Controls.Add(btnShortage);

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 260
            };

            _gridTop = new DataGridView { Dock = DockStyle.Fill };
            _gridAlts = new DataGridView { Dock = DockStyle.Fill };
            SetupColumns(_gridTop);
            SetupColumns(_gridAlts);

            _gridTop.SelectionChanged += (s, e) => LoadAlternativesForSelected();

            var topCard = RtlUiFactory.CreateCard(DockStyle.Fill, 4);
            topCard.Controls.Add(_gridTop);
            var botCard = RtlUiFactory.CreateCard(DockStyle.Fill, 4);
            botCard.Controls.Add(_gridAlts);

            split.Panel1.Controls.Add(topCard);
            split.Panel2.Controls.Add(botCard);

            Controls.Add(split);
            Controls.Add(bar);
        }

        private static void SetupColumns(DataGridView g)
        {
            RtlUiFactory.StyleGrid(g, DataGridViewAutoSizeColumnsMode.Fill);
            g.Columns.Clear();
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Ar", HeaderText = "الاسم بالعربي", ReadOnly = true, FillWeight = 16 });
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "En", HeaderText = "الاسم بالإنجليزي", ReadOnly = true, FillWeight = 16 });
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Barcode", HeaderText = "الباركود", ReadOnly = true, FillWeight = 10 });
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Active", HeaderText = "المادة الفعالة", ReadOnly = true, FillWeight = 14 });
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Company", HeaderText = "الشركة", ReadOnly = true, FillWeight = 10 });
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Shelf", HeaderText = "الرف", ReadOnly = true, FillWeight = 6 });
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Strips", HeaderText = "عدد الشرائط", ReadOnly = true, FillWeight = 6 });
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Units", HeaderText = "عدد الأقراص", ReadOnly = true, FillWeight = 6 });
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "StripPrice", HeaderText = "سعر الشريط", ReadOnly = true, FillWeight = 6 });
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "BoxPrice", HeaderText = "سعر العلبة", ReadOnly = true, FillWeight = 5 });
            g.Columns.Add(new DataGridViewTextBoxColumn { Name = "Stock", HeaderText = "المخزون", ReadOnly = true, FillWeight = 5 });
        }

        public void RefreshData() => _txtSearch.Focus();

        private void SearchDrugs()
        {
            string q = ArabicTextNormalizer.NormalizeDigits(_txtSearch.Text.Trim());
            if (q.Length < 2) { _topResults.Clear(); PopulateGrid(_gridTop, _topResults); return; }

            if (_ctx.BarcodeCache.TryResolve(q, out long did))
            {
                var d = _ctx.DrugRepo.GetById(did);
                _topResults = (d != null && (!_chkInStockOnly.Checked || d.TotalStockUnits > 0))
                    ? new List<DrugInfo> { d }
                    : new List<DrugInfo>();
            }
            else
            {
                _topResults = _ctx.DrugRepo.SearchFts(q, 40, _chkInStockOnly.Checked);
            }
            PopulateGrid(_gridTop, _topResults);
        }

        private void LoadAlternativesForSelected()
        {
            if (_gridTop.CurrentRow == null || _gridTop.CurrentRow.Index < 0 || _gridTop.CurrentRow.Index >= _topResults.Count)
            {
                _altResults.Clear();
                PopulateGrid(_gridAlts, _altResults);
                return;
            }
            var selected = _topResults[_gridTop.CurrentRow.Index];
            _altResults = _ctx.DrugRepo.GetAlternatives(selected.ActiveIngredients, selected.Id, _chkInStockOnly.Checked)
                .Where(d => !_chkExactStrength.Checked || string.Equals(d.Concentration, selected.Concentration, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d.TotalStockUnits > 0)
                .ThenBy(d => d.PriceEgp)
                .ToList();
            PopulateGrid(_gridAlts, _altResults);
        }

        private static void PopulateGrid(DataGridView g, List<DrugInfo> list)
        {
            g.SuspendLayout();
            try
            {
                g.Rows.Clear();
                foreach (var d in list)
                {
                    double stripPrice = Math.Round(d.PriceEgp / Math.Max(1, d.StripsPerBox), 2);
                    g.Rows.Add(
                        d.TradeNameAr ?? string.Empty,
                        d.TradeNameEn ?? string.Empty,
                        d.Barcode ?? string.Empty,
                        d.ActiveIngredients ?? string.Empty,
                        d.Manufacturer ?? string.Empty,
                        "-",
                        d.StripsPerBox,
                        d.TotalPackQty,
                        stripPrice.ToString("0.00"),
                        d.PriceEgp.ToString("0.00"),
                        d.TotalStockUnits);
                }
            }
            finally
            {
                g.HorizontalScrollingOffset = 0;
                g.ResumeLayout();
            }
        }

        private void BtnAddToPos_Click(object sender, EventArgs e)
        {
            DrugInfo chosen = null;
            if (_gridAlts.Focused && _gridAlts.CurrentRow != null && _gridAlts.CurrentRow.Index < _altResults.Count)
                chosen = _altResults[_gridAlts.CurrentRow.Index];
            else if (_gridTop.CurrentRow != null && _gridTop.CurrentRow.Index < _topResults.Count)
                chosen = _topResults[_gridTop.CurrentRow.Index];

            if (chosen == null) return;
            var pos = _shell.GetOrOpenPosView();
            pos.AddDrugById(chosen.Id);
        }

        private void BtnShortage_Click(object sender, EventArgs e)
        {
            if (_gridTop.CurrentRow != null && _gridTop.CurrentRow.Index < _topResults.Count)
            {
                var d = _topResults[_gridTop.CurrentRow.Index];
                _ctx.Phase2Repo.AddShortageRequest(d.Id, null);
                _shell.RefreshStatusBar();
                RtlUiFactory.ShowInfo("تم تسجيل الصنف في قائمة النواقص.");
            }
        }
    }
}

