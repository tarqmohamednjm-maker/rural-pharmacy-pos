using System;
using System.Windows.Forms;

namespace RuralPharmacyPOS.UI
{
    public sealed class ReturnSaleView : UserControl, IRefreshableView
    {
        private readonly AppContext _ctx;
        private readonly MainShellForm _shell;
        private TextBox _txtSaleId;
        private DataGridView _grid;

        public ReturnSaleView(AppContext ctx, MainShellForm shell)
        {
            _ctx = ctx;
            _shell = shell;
            RtlUiFactory.ConfigureView(this);
            BuildLayout();
        }

        private void BuildLayout()
        {
            var bar = RtlUiFactory.CreateRtlToolbar(8);
            _txtSaleId = new TextBox { Width = 180, Font = RtlUiFactory.TitleFont };
            _txtSaleId.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { LoadSale(); e.SuppressKeyPress = true; } };
            var btnLoad = RtlUiFactory.CreateButton("بحث الفاتورة", RtlUiFactory.PrimaryHeaderColor, 130, 34);
            btnLoad.Click += (s, e) => LoadSale();

            var btnReturn = RtlUiFactory.CreateButton("إتمام المرتجع (PIN المالك)", RtlUiFactory.DangerColor, 200, 34);
            btnReturn.Click += (s, e) => ProcessReturn();

            RtlUiFactory.AddLabeledControl(bar, "رقم الفاتورة:", _txtSaleId);
            bar.Controls.Add(btnLoad);
            bar.Controls.Add(btnReturn);

            var card = RtlUiFactory.CreateCard(DockStyle.Fill, 4);
            _grid = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_grid);
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ItemId", HeaderText = "رقم البند", ReadOnly = true, FillWeight = 10 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DrugName", HeaderText = "الصنف", ReadOnly = true, FillWeight = 35 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Qty", HeaderText = "الكمية", ReadOnly = true, FillWeight = 15 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Total", HeaderText = "الإجمالي", ReadOnly = true, FillWeight = 20 });
            card.Controls.Add(_grid);

            Controls.Add(card);
            Controls.Add(bar);
        }

        public void RefreshData() => _txtSaleId.Focus();

        private void LoadSale()
        {
            if (!long.TryParse(_txtSaleId.Text.Trim(), out long saleId))
            {
                RtlUiFactory.ShowError("أدخل رقم فاتورة صحيح.");
                return;
            }
            _grid.Rows.Clear();
            var items = _ctx.SalesRepo.GetSaleItems(saleId);
            foreach (var it in items)
                _grid.Rows.Add(it.SaleItemId, it.DrugName, it.BaseUnitsDeducted, it.LineTotalEgp.ToString("0.00"));
            if (items.Count == 0)
                RtlUiFactory.ShowInfo("لم يتم العثور على بنود لهذه الفاتورة.");
        }

        private void ProcessReturn()
        {
            if (!long.TryParse(_txtSaleId.Text.Trim(), out long saleId) || _grid.Rows.Count == 0)
            {
                RtlUiFactory.ShowError("ابحث عن فاتورة صالحة أولاً.");
                return;
            }
            if (!_shell.RequireOwnerPin("إتمام مرتجع فاتورة")) return;

            try
            {
                var items = _ctx.SalesRepo.GetSaleItems(saleId);
                foreach (var it in items)
                    _ctx.SalesRepo.ReturnSaleItem(saleId, it);
                _ctx.Audit.Log("RETURN", "sales", saleId, "مرتجع فاتورة كاملة");
                _grid.Rows.Clear();
                _shell.RefreshStatusBar();
                RtlUiFactory.ShowInfo("تم إتمام المرتجع وإعادة الكميات للمخزون.");
            }
            catch (Exception ex)
            {
                RtlUiFactory.ShowError("تعذر إتمام المرتجع: " + ex.Message);
            }
        }
    }
}

