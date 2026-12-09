using System;
using System.Collections.Generic;
using System.Windows.Forms;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.UI
{
    public sealed class ExpiryAndShortagesView : UserControl, IRefreshableView
    {
        private readonly AppContext _ctx;
        private readonly MainShellForm _shell;
        private DataGridView _gridExpiry;
        private DataGridView _gridShortages;
        private DataGridView _gridDead;
        private DataGridView _gridChronic;
        private DataGridView _gridVelocity;

        private List<VelocityLowStockRecord> _velocityItems = new List<VelocityLowStockRecord>();

        public ExpiryAndShortagesView(AppContext ctx, MainShellForm shell)
        {
            _ctx = ctx;
            _shell = shell;
            RtlUiFactory.ConfigureView(this);
            BuildLayout();
            RefreshData();
        }

        private void BuildLayout()
        {
            var tabs = new TabControl { Dock = DockStyle.Fill, RightToLeftLayout = true, Font = RtlUiFactory.BoldFont };

            var t1 = new TabPage("قريب الانتهاء (≤ 90 يوم)");
            _gridExpiry = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_gridExpiry);
            _gridExpiry.Columns.Add(new DataGridViewTextBoxColumn { Name = "DrugInfo", HeaderText = "الصنف", ReadOnly = true, FillWeight = 40 });
            _gridExpiry.Columns.Add(new DataGridViewTextBoxColumn { Name = "Exp", HeaderText = "تاريخ الصلاحية", ReadOnly = true, FillWeight = 30 });
            _gridExpiry.Columns.Add(new DataGridViewTextBoxColumn { Name = "Qty", HeaderText = "المخزون", ReadOnly = true, FillWeight = 30 });
            t1.Controls.Add(_gridExpiry);

            var t2 = new TabPage("النواقص وطلبات المخزن");
            _gridShortages = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_gridShortages);
            _gridShortages.Columns.Add(new DataGridViewTextBoxColumn { Name = "DrugInfo", HeaderText = "الصنف المطلوب", ReadOnly = true, FillWeight = 45 });
            _gridShortages.Columns.Add(new DataGridViewTextBoxColumn { Name = "Date", HeaderText = "التاريخ / المخزون", ReadOnly = true, FillWeight = 30 });
            _gridShortages.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "الحالة", ReadOnly = true, FillWeight = 25 });
            t2.Controls.Add(_gridShortages);

            var t3 = new TabPage("الأصناف الراكدة (90 يوم)");
            _gridDead = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_gridDead);
            _gridDead.Columns.Add(new DataGridViewTextBoxColumn { Name = "DrugInfo", HeaderText = "الصنف", ReadOnly = true, FillWeight = 45 });
            _gridDead.Columns.Add(new DataGridViewTextBoxColumn { Name = "Exp", HeaderText = "الصلاحية", ReadOnly = true, FillWeight = 25 });
            _gridDead.Columns.Add(new DataGridViewTextBoxColumn { Name = "Qty", HeaderText = "المخزون", ReadOnly = true, FillWeight = 15 });
            _gridDead.Columns.Add(new DataGridViewTextBoxColumn { Name = "Cost", HeaderText = "التكلفة", ReadOnly = true, FillWeight = 15 });
            t3.Controls.Add(_gridDead);

            var t4 = new TabPage("مواعيد الأدوية المزمنة");
            _gridChronic = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_gridChronic);
            _gridChronic.Columns.Add(new DataGridViewTextBoxColumn { Name = "PatientInfo", HeaderText = "المريض", ReadOnly = true, FillWeight = 35 });
            _gridChronic.Columns.Add(new DataGridViewTextBoxColumn { Name = "Phone", HeaderText = "الهاتف", ReadOnly = true, FillWeight = 25 });
            _gridChronic.Columns.Add(new DataGridViewTextBoxColumn { Name = "Last", HeaderText = "آخر صرف", ReadOnly = true, FillWeight = 20 });
            _gridChronic.Columns.Add(new DataGridViewTextBoxColumn { Name = "Next", HeaderText = "موعد التجديد", ReadOnly = true, FillWeight = 20 });
            t4.Controls.Add(_gridChronic);

            var t5 = new TabPage("الأكثر مبيعاً ويوشك على النفاد");
            _gridVelocity = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_gridVelocity);
            _gridVelocity.Columns.Add(new DataGridViewTextBoxColumn { Name = "DrugInfo", HeaderText = "الصنف", ReadOnly = true, FillWeight = 38 });
            _gridVelocity.Columns.Add(new DataGridViewTextBoxColumn { Name = "Sales30d", HeaderText = "مرات البيع (30 يوم)", ReadOnly = true, FillWeight = 18 });
            _gridVelocity.Columns.Add(new DataGridViewTextBoxColumn { Name = "Stock", HeaderText = "المخزون الحالي", ReadOnly = true, FillWeight = 15 });
            _gridVelocity.Columns.Add(new DataGridViewTextBoxColumn { Name = "DaysLeft", HeaderText = "يكفي تقريباً (يوم)", ReadOnly = true, FillWeight = 15 });
            _gridVelocity.Columns.Add(new DataGridViewButtonColumn { Name = "AddShortage", HeaderText = "نواقص", Text = "سجّل في النواقص", UseColumnTextForButtonValue = true, FillWeight = 14 });
            _gridVelocity.CellClick += GridVelocity_CellClick;
            t5.Controls.Add(_gridVelocity);

            tabs.TabPages.AddRange(new[] { t1, t2, t3, t4, t5 });
            Controls.Add(tabs);
        }

        public void RefreshData()
        {
            _gridExpiry.Rows.Clear();
            foreach (var b in _ctx.BatchRepo.GetExpiringBatches(90))
                _gridExpiry.Rows.Add(string.IsNullOrWhiteSpace(b.TradeNameAr) ? b.TradeNameEn : b.TradeNameAr, b.ExpiryDate, b.QtyBaseUnits);

            _gridShortages.Rows.Clear();
            var recordedDrugIds = new HashSet<long>();
            foreach (var s in _ctx.Phase2Repo.GetShortageRequests())
            {
                if (s.DrugId.HasValue) recordedDrugIds.Add(s.DrugId.Value);
                _gridShortages.Rows.Add(s.DrugName, s.RequestedAt, s.IsOrdered ? "تم الطلب" : "مطلوب للمخزن");
            }

            foreach (var low in _ctx.BatchRepo.GetShortageDrugs())
            {
                if (recordedDrugIds.Contains(low.Id)) continue;
                string name = string.IsNullOrWhiteSpace(low.TradeNameAr) ? low.TradeNameEn : low.TradeNameAr;
                _gridShortages.Rows.Add(name, $"المخزون: {low.TotalStockUnits} / الحد: {low.MinStockUnits}", "تلقائي (وصل للحد الأدنى)");
            }

            _gridDead.Rows.Clear();
            foreach (var d in _ctx.Phase2Repo.GetDeadStock(90))
                _gridDead.Rows.Add(string.IsNullOrWhiteSpace(d.TradeNameAr) ? d.TradeNameEn : d.TradeNameAr, d.ExpiryDate, d.QtyBaseUnits, d.CostPerBoxEgp.ToString("0.00"));

            _gridChronic.Rows.Clear();
            foreach (var c in _ctx.Phase2Repo.GetChronicRefillsDue(7))
                _gridChronic.Rows.Add(c.PatientName, c.Phone, c.VisitDate, c.NextRefillDate);

            _velocityItems = _ctx.Phase2Repo.GetVelocityLowStockDrugs(5, 7.0);
            _gridVelocity.Rows.Clear();
            foreach (var v in _velocityItems)
            {
                string name = string.IsNullOrWhiteSpace(v.TradeNameAr) ? v.TradeNameEn : v.TradeNameAr;
                _gridVelocity.Rows.Add(name, v.SoldLast30Days, v.CurrentStockUnits, v.EstimatedDaysLeft.ToString("0.0"));
            }
        }

        private void GridVelocity_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _velocityItems.Count) return;
            if (_gridVelocity.Columns[e.ColumnIndex].Name != "AddShortage") return;

            var v = _velocityItems[e.RowIndex];
            string name = string.IsNullOrWhiteSpace(v.TradeNameAr) ? v.TradeNameEn : v.TradeNameAr;
            _ctx.Phase2Repo.AddShortageRequest(v.DrugId, name);
            _shell.RefreshStatusBar();
            RefreshData();
            RtlUiFactory.ShowInfo($"تم تسجيل ({name}) في قائمة النواقص.");
        }
    }
}
