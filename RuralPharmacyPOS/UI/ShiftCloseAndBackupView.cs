using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RuralPharmacyPOS.UI
{
    public sealed class ShiftCloseAndBackupView : UserControl, IRefreshableView
    {
        private readonly AppContext _ctx;
        private readonly MainShellForm _shell;

        private Label _lblCashSales;
        private Label _lblCreditAdded;
        private Label _lblExpenses;
        private Label _lblExpectedDrawer;
        private Label _lblCountedCash;
        private Label _lblVariance;
        private readonly Dictionary<int, TextBox> _denomBoxes = new Dictionary<int, TextBox>();
        private DataGridView _gridExpenses;

        private decimal _expectedDrawer;

        public ShiftCloseAndBackupView(AppContext ctx, MainShellForm shell)
        {
            _ctx = ctx;
            _shell = shell;
            RtlUiFactory.ConfigureView(this);
            BuildLayout();
            RefreshData();
        }

        private void BuildLayout()
        {
            var topSummary = RtlUiFactory.CreateCard(DockStyle.Top, 10);
            topSummary.Height = 95;
            var flowSum = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = true };
            _lblCashSales = new Label { AutoSize = true, Font = RtlUiFactory.TitleFont, ForeColor = RtlUiFactory.PrimaryHeaderColor, Margin = new Padding(14, 8, 14, 4) };
            _lblCreditAdded = new Label { AutoSize = true, Font = RtlUiFactory.TitleFont, ForeColor = RtlUiFactory.WarningColor, Margin = new Padding(14, 8, 14, 4) };
            _lblExpenses = new Label { AutoSize = true, Font = RtlUiFactory.TitleFont, ForeColor = RtlUiFactory.DangerColor, Margin = new Padding(14, 8, 14, 4) };
            _lblExpectedDrawer = new Label { AutoSize = true, Font = RtlUiFactory.GrandTotalFont, ForeColor = RtlUiFactory.PrimaryActionColor, Margin = new Padding(14, 4, 14, 4) };
            flowSum.Controls.AddRange(new Control[] { _lblCashSales, _lblCreditAdded, _lblExpenses, _lblExpectedDrawer });
            topSummary.Controls.Add(flowSum);

            var split = new SplitContainer { Dock = DockStyle.Fill, RightToLeft = RightToLeft.Yes, SplitterDistance = 420 };

            // Right: Banknote Counter + Backup
            var rightCard = RtlUiFactory.CreateCard(DockStyle.Fill, 10);
            var denomGrid = RtlUiFactory.CreateRtlFormGrid();
            int[] denoms = { 200, 100, 50, 20, 10, 5 };
            for (int i = 0; i < denoms.Length; i++)
            {
                var txt = new TextBox { Text = "0" };
                txt.TextChanged += (s, e) => RecalculateCash();
                _denomBoxes[denoms[i]] = txt;
                RtlUiFactory.AddFormRow(denomGrid, i, $"فئة {denoms[i]} ج:", txt);
            }
            _lblCountedCash = new Label { Text = "المعدود: 0.00 ج", Font = RtlUiFactory.TitleFont, AutoSize = true };
            _lblVariance = new Label { Text = "الفرق: 0.00 ج", Font = RtlUiFactory.TitleFont, AutoSize = true };
            RtlUiFactory.AddFormRow(denomGrid, 6, "إجمالي المعدود:", _lblCountedCash);
            RtlUiFactory.AddFormRow(denomGrid, 7, "عجز / زيادة:", _lblVariance);

            var btnBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 50, WrapContents = true };
            var btnBackup = RtlUiFactory.CreateButton("نسخ احتياطي على الفلاشة (USB)", RtlUiFactory.PrimaryActionColor, 210, 36);
            btnBackup.Click += BtnUsbBackup_Click;
            var btnRestore = RtlUiFactory.CreateButton("استعادة نسخة احتياطية", RtlUiFactory.WarningColor, 165, 36);
            btnRestore.Click += BtnRestoreBackup_Click;
            var btnProfit = RtlUiFactory.CreateButton("صافي الربح (PIN المالك)", RtlUiFactory.PrimaryHeaderColor, 175, 36);
            btnProfit.Click += BtnProfit_Click;
            btnBar.Controls.Add(btnBackup);
            btnBar.Controls.Add(btnRestore);
            btnBar.Controls.Add(btnProfit);

            rightCard.Controls.Add(denomGrid);
            rightCard.Controls.Add(btnBar);
            split.Panel1.Controls.Add(rightCard);

            // Left: Daily Expenses
            var leftCard = RtlUiFactory.CreateCard(DockStyle.Fill, 8);
            var expBar = RtlUiFactory.CreateRtlToolbar(4);
            var btnAddExp = RtlUiFactory.CreateButton("+ تسجيل مصروف يومي", RtlUiFactory.WarningColor, 175, 34);
            btnAddExp.Click += BtnAddExpense_Click;
            expBar.Controls.Add(btnAddExp);

            _gridExpenses = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_gridExpenses);
            _gridExpenses.Columns.Add(new DataGridViewTextBoxColumn { Name = "Desc", HeaderText = "بيان المصروف", ReadOnly = true, FillWeight = 50 });
            _gridExpenses.Columns.Add(new DataGridViewTextBoxColumn { Name = "Amt", HeaderText = "المبلغ (ج)", ReadOnly = true, FillWeight = 25 });
            _gridExpenses.Columns.Add(new DataGridViewTextBoxColumn { Name = "Time", HeaderText = "الوقت", ReadOnly = true, FillWeight = 25 });

            leftCard.Controls.Add(_gridExpenses);
            leftCard.Controls.Add(expBar);
            split.Panel2.Controls.Add(leftCard);

            Controls.Add(split);
            Controls.Add(topSummary);
        }

        public void RefreshData()
        {
            var summary = _ctx.SalesRepo.GetTodayShiftSummary();
            decimal exp = _ctx.Phase2Repo.GetTodayExpensesTotal();
            _expectedDrawer = (decimal)summary.NetCashDrawerEgp - exp;

            _lblCashSales.Text = $"مبيعات كاش: {summary.TotalCashSalesEgp:0.00} ج";
            _lblCreditAdded.Text = $"آجل اليوم: {summary.TotalCreditAddedEgp:0.00} ج";
            _lblExpenses.Text = $"المصروفات: {exp:0.00} ج";
            _lblExpectedDrawer.Text = $"صافي درج الكاش: {_expectedDrawer:0.00} ج";

            _gridExpenses.Rows.Clear();
            foreach (var e in _ctx.Phase2Repo.GetTodayExpenses())
                _gridExpenses.Rows.Add(e.Description, e.AmountEgp.ToString("0.00"), e.CreatedAt);

            RecalculateCash();
        }

        private void RecalculateCash()
        {
            decimal total = 0;
            foreach (var kv in _denomBoxes)
            {
                if (int.TryParse(kv.Value.Text.Trim(), out int cnt) && cnt > 0)
                    total += kv.Key * cnt;
            }
            _lblCountedCash.Text = $"{total:0.00} ج";
            decimal diff = total - _expectedDrawer;
            _lblVariance.Text = $"{diff:+0.00;-0.00;0.00} ج";
            _lblVariance.ForeColor = diff == 0 ? RtlUiFactory.PrimaryActionColor : RtlUiFactory.DangerColor;
        }

        private void BtnAddExpense_Click(object sender, EventArgs e)
        {
            string desc = RtlUiFactory.PromptText("مصروف يومي", "بيان المصروف (كهرباء / شاي / نقل):");
            if (string.IsNullOrWhiteSpace(desc)) return;
            string amtStr = RtlUiFactory.PromptText("مصروف يومي", "المبلغ بالجنيه:");
            if (!decimal.TryParse(amtStr, out decimal amt) || amt <= 0) return;

            _ctx.Phase2Repo.AddDailyExpense(desc, amt);
            RefreshData();
        }

        private void BtnProfit_Click(object sender, EventArgs e)
        {
            if (!_shell.RequireOwnerPin("عرض صافي الربح")) return;
            var summary = _ctx.SalesRepo.GetTodayShiftSummary();
            RtlUiFactory.ShowInfo($"إجمالي مبيعات اليوم: {summary.TotalCashSalesEgp + summary.TotalCreditAddedEgp:0.00} ج\nالمصروفات اليومية: {_ctx.Phase2Repo.GetTodayExpensesTotal():0.00} ج", "تقرير المالك");
        }

        private void BtnUsbBackup_Click(object sender, EventArgs e)
        {
            try
            {
                string dest = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, _ctx.LocalBackupDir);
                _ctx.Backup.CreateAutomaticBackups(dest);
                _shell.RefreshStatusBar();
                RtlUiFactory.ShowInfo("تم إنشاء نسخة احتياطية آمنة بنجاح.");
            }
            catch (Exception ex)
            {
                RtlUiFactory.ShowError("تعذر النسخ الاحتياطي: " + ex.Message);
            }
        }
        private void BtnRestoreBackup_Click(object sender, EventArgs e)
        {
            if (!_shell.RequireOwnerPin("استعادة نسخة احتياطية")) return;

            var confirm = MessageBox.Show(
                "سيتم استبدال قاعدة البيانات الحالية بالنسخة الاحتياطية المختارة. هل تريد المتابعة؟",
                "تأكيد الاستعادة",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
            if (confirm != DialogResult.Yes) return;

            using (var ofd = new OpenFileDialog
            {
                Title = "اختر ملف النسخة الاحتياطية",
                Filter = "نسخ احتياطية (*.db.gz;*.db)|*.db.gz;*.db"
            })
            {
                string defaultDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, _ctx.LocalBackupDir);
                if (Directory.Exists(defaultDir)) ofd.InitialDirectory = defaultDir;
                if (ofd.ShowDialog() != DialogResult.OK) return;

                try
                {
                    _ctx.Backup.RestoreBackup(ofd.FileName);
                    _ctx.BarcodeCache.Reload();
                    RefreshData();
                    _shell.RefreshStatusBar();
                    RtlUiFactory.ShowInfo("تمت استعادة النسخة الاحتياطية بنجاح.");
                }
                catch (Exception ex)
                {
                    RtlUiFactory.ShowError("تعذر استعادة النسخة الاحتياطية: " + ex.Message);
                }
            }
        }
    }
}
