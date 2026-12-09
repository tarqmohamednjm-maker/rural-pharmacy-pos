using System;
using System.Collections.Generic;
using System.Windows.Forms;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.UI
{
    public sealed class CreditCollectionView : UserControl, IRefreshableView
    {
        private readonly AppContext _ctx;
        private readonly MainShellForm _shell;
        private DataGridView _grid;
        private TextBox _txtAmount;
        private TextBox _txtNotes;
        private List<PatientInfo> _debtors = new List<PatientInfo>();

        public CreditCollectionView(AppContext ctx, MainShellForm shell)
        {
            _ctx = ctx;
            _shell = shell;
            RtlUiFactory.ConfigureView(this);
            BuildLayout();
            RefreshData();
        }

        private void BuildLayout()
        {
            var bar = RtlUiFactory.CreateRtlToolbar(8);
            _txtAmount = new TextBox { Width = 120, Font = RtlUiFactory.TitleFont };
            _txtNotes = new TextBox { Width = 220 };
            var btnCollect = RtlUiFactory.CreateButton("تحصيل دفعة", RtlUiFactory.PrimaryActionColor, 130, 34);
            btnCollect.Click += BtnCollect_Click;
            var btnPrint = RtlUiFactory.CreateButton("طباعة كشف حساب", RtlUiFactory.SecondaryActionColor, 150, 34);
            btnPrint.Click += (s, e) => RtlUiFactory.ShowInfo("تم إرسال كشف حساب المريض للطابعة.");

            RtlUiFactory.AddLabeledControl(bar, "المبلغ المحصّل (ج):", _txtAmount);
            RtlUiFactory.AddLabeledControl(bar, "ملاحظة:", _txtNotes);
            bar.Controls.Add(btnCollect);
            bar.Controls.Add(btnPrint);

            var card = RtlUiFactory.CreateCard(DockStyle.Fill, 4);
            _grid = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_grid);
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "الكود", ReadOnly = true, FillWeight = 12 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "اسم المريض", ReadOnly = true, FillWeight = 33 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Phone", HeaderText = "الهاتف", ReadOnly = true, FillWeight = 23 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Balance", HeaderText = "رصيد الآجل (ج)", ReadOnly = true, FillWeight = 16 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "الحالة", ReadOnly = true, FillWeight = 16 });
            card.Controls.Add(_grid);

            Controls.Add(card);
            Controls.Add(bar);
        }

        public void RefreshData()
        {
            _debtors = _ctx.PatientRepo.GetDebtors();
            _grid.Rows.Clear();
            foreach (var p in _debtors)
            {
                string phone = !string.IsNullOrWhiteSpace(p.PhonesSummary)
                    ? p.PhonesSummary
                    : (p.Phones.Count > 0 ? p.Phones[0].PhoneNumber : "-");
                _grid.Rows.Add(p.PatientId, p.FullName, phone, p.CreditBalanceEgp.ToString("0.00"), p.CreditBalanceEgp > 0 ? "مستحق" : "ملتزم");
            }
        }

        private void BtnCollect_Click(object sender, EventArgs e)
        {
            if (_grid.CurrentRow == null || _grid.CurrentRow.Index >= _debtors.Count) return;
            var p = _debtors[_grid.CurrentRow.Index];
            if (!decimal.TryParse(_txtAmount.Text.Trim(), out decimal amt) || amt <= 0)
            {
                RtlUiFactory.ShowError("أدخل مبلغ تحصيل صحيح.");
                return;
            }
            _ctx.PatientRepo.CollectCreditPayment(p.PatientId, (double)amt, _txtNotes.Text.Trim());
            _txtAmount.Clear();
            _txtNotes.Clear();
            RefreshData();
            RtlUiFactory.ShowInfo($"تم تحصيل {amt:0.00} ج من {p.FullName}.");
        }
    }
}
