using System;
using System.Windows.Forms;

namespace RuralPharmacyPOS.UI
{
    public sealed class PriceSyncView : UserControl, IRefreshableView
    {
        private readonly AppContext _ctx;
        private readonly MainShellForm _shell;
        private TextBox _txtFilePath;
        private Label _lblResult;

        public PriceSyncView(AppContext ctx, MainShellForm shell)
        {
            _ctx = ctx;
            _shell = shell;
            RtlUiFactory.ConfigureView(this);
            BuildLayout();
        }

        private void BuildLayout()
        {
            var card = RtlUiFactory.CreateCard(DockStyle.Top, 16);
            card.Height = 180;

            var bar = RtlUiFactory.CreateRtlToolbar(8);
            _txtFilePath = new TextBox { Width = 400 };
            var btnBrowse = RtlUiFactory.CreateButton("اختيار ملف CSV", RtlUiFactory.SecondaryActionColor, 140, 34);
            btnBrowse.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog { Filter = "CSV Files|*.csv" })
                {
                    if (ofd.ShowDialog() == DialogResult.OK) _txtFilePath.Text = ofd.FileName;
                }
            };
            var btnSync = RtlUiFactory.CreateButton("تحديث الأسعار الآن", RtlUiFactory.PrimaryActionColor, 160, 34);
            btnSync.Click += BtnSync_Click;

            RtlUiFactory.AddLabeledControl(bar, "ملف التسعيرة (CSV):", _txtFilePath);
            bar.Controls.Add(btnBrowse);
            bar.Controls.Add(btnSync);

            _lblResult = new Label { Dock = DockStyle.Fill, Font = RtlUiFactory.TitleFont, ForeColor = RtlUiFactory.PrimaryHeaderColor, Padding = new Padding(8) };

            card.Controls.Add(_lblResult);
            card.Controls.Add(bar);
            Controls.Add(card);
        }

        public void RefreshData() { }

        private void BtnSync_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtFilePath.Text))
            {
                RtlUiFactory.ShowError("اختر ملف CSV أولاً.");
                return;
            }
            try
            {
                var records = _ctx.PriceSync.ParseFile(_txtFilePath.Text.Trim());
                var res = _ctx.PriceSync.ApplyUpdates(records);
                _ctx.BarcodeCache.Reload();
                _lblResult.Text = $"تم التحديث: {res.UpdatedCount} صنف";
                RtlUiFactory.ShowInfo(_lblResult.Text);
            }
            catch (Exception ex)
            {
                RtlUiFactory.ShowError("خطأ أثناء تحديث الأسعار: " + ex.Message);
            }
        }
    }
}

