using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RuralPharmacyPOS.UI
{
    public static class RtlUiFactory
    {
        // Commercial POS Color Palette (06_MODERN_FRONTEND_DESIGN_SYSTEM_AND_RTL.md)
        public static readonly Color PrimaryHeaderColor = ColorTranslator.FromHtml("#0B3B49");
        public static readonly Color NavRailColor = ColorTranslator.FromHtml("#102A43");
        public static readonly Color PrimaryActionColor = ColorTranslator.FromHtml("#147D64");
        public static readonly Color SecondaryActionColor = ColorTranslator.FromHtml("#1D6FA5");
        public static readonly Color AppCanvasColor = ColorTranslator.FromHtml("#F3F6F8");
        public static readonly Color CardSurfaceColor = Color.White;
        public static readonly Color CardBorderColor = ColorTranslator.FromHtml("#D9E2EC");
        public static readonly Color PrimaryTextColor = ColorTranslator.FromHtml("#1F2933");
        public static readonly Color MutedTextColor = ColorTranslator.FromHtml("#616E7C");
        public static readonly Color DangerColor = ColorTranslator.FromHtml("#D64545");
        public static readonly Color WarningColor = ColorTranslator.FromHtml("#D97706");
        public static readonly Color AltRowColor = Color.FromArgb(248, 250, 252);

        public static readonly Font TitleFont = new Font("Segoe UI", 13F, FontStyle.Bold);
        public static readonly Font BodyFont = new Font("Segoe UI", 10.5F, FontStyle.Regular);
        public static readonly Font BoldFont = new Font("Segoe UI", 10.5F, FontStyle.Bold);
        public static readonly Font GrandTotalFont = new Font("Segoe UI", 18F, FontStyle.Bold);

        private static Icon _cachedAppIcon;

        public static Icon GetAppIcon()
        {
            if (_cachedAppIcon != null) return _cachedAppIcon;
            try
            {
                string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "pharmacy.ico");
                if (File.Exists(icoPath))
                {
                    _cachedAppIcon = new Icon(icoPath);
                    return _cachedAppIcon;
                }
            }
            catch
            {
                // Fallback to null if icon file is missing
            }
            return null;
        }

        public static void ConfigureForm(Form form, string title)
        {
            form.Text = title;
            form.RightToLeft = RightToLeft.Yes;
            form.RightToLeftLayout = true;
            form.Font = BodyFont;
            form.BackColor = AppCanvasColor;
            form.ForeColor = PrimaryTextColor;
            var icon = GetAppIcon();
            if (icon != null)
                form.Icon = icon;
        }

        public static void ConfigureView(UserControl view)
        {
            view.Dock = DockStyle.Fill;
            view.RightToLeft = RightToLeft.Yes;
            view.Font = BodyFont;
            view.BackColor = AppCanvasColor;
            view.ForeColor = PrimaryTextColor;
            EnableDoubleBuffer(view);
        }

        public static FlowLayoutPanel CreateRtlToolbar(int padding = 8)
        {
            return new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                RightToLeft = RightToLeft.Yes,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = true,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = CardSurfaceColor,
                Padding = new Padding(padding),
                Margin = new Padding(0, 0, 0, 8)
            };
        }

        public static void AddLabeledControl(FlowLayoutPanel bar, string labelText, Control input)
        {
            var pair = new TableLayoutPanel
            {
                ColumnCount = 2,
                RowCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                RightToLeft = RightToLeft.Yes,
                Margin = new Padding(6, 2, 6, 2)
            };
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pair.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var lbl = new Label
            {
                Text = labelText,
                AutoSize = true,
                ForeColor = PrimaryTextColor,
                Font = BoldFont,
                Anchor = AnchorStyles.Right,
                Margin = new Padding(4, 7, 4, 2)
            };
            input.RightToLeft = RightToLeft.Yes;
            input.Margin = new Padding(2, 2, 2, 2);

            pair.Controls.Add(lbl, 0, 0);
            pair.Controls.Add(input, 1, 0);
            bar.Controls.Add(pair);
        }

        public static TableLayoutPanel CreateRtlFormGrid()
        {
            var tlp = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                RightToLeft = RightToLeft.Yes,
                ColumnCount = 2,
                RowCount = 0,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8),
                BackColor = CardSurfaceColor
            };
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            return tlp;
        }

        public static void AddFormRow(TableLayoutPanel grid, int rowIndex, string labelText, Control input)
        {
            grid.RowCount = Math.Max(grid.RowCount, rowIndex + 1);
            while (grid.RowStyles.Count <= rowIndex)
                grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var lbl = new Label
            {
                Text = labelText,
                AutoSize = true,
                Anchor = AnchorStyles.Right,
                Font = BoldFont,
                ForeColor = PrimaryTextColor,
                Margin = new Padding(6, 8, 6, 6)
            };
            if (input.Dock == DockStyle.None)
                input.Dock = DockStyle.Fill;
            input.Margin = new Padding(4, 4, 4, 4);
            grid.Controls.Add(lbl, 0, rowIndex);
            grid.Controls.Add(input, 1, rowIndex);
        }

        public static Panel CreateCard(DockStyle dock = DockStyle.Fill, int padding = 10)
        {
            var panel = new Panel
            {
                Dock = dock,
                BackColor = CardSurfaceColor,
                Padding = new Padding(padding),
                Margin = new Padding(4)
            };
            panel.Paint += (s, e) =>
            {
                using (var pen = new Pen(CardBorderColor, 1))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
                }
            };
            return panel;
        }

        public static Button CreateButton(string text, Color backColor, int width = 0, int height = 36)
        {
            var btn = new Button
            {
                Text = text,
                BackColor = backColor,
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = BoldFont,
                Height = height,
                Cursor = Cursors.Hand,
                AutoSize = width <= 0,
                Padding = new Padding(10, 0, 10, 0)
            };
            if (width > 0) btn.Width = width;
            btn.FlatAppearance.BorderSize = 0;
            return btn;
        }

        public static void StyleGrid(DataGridView grid, DataGridViewAutoSizeColumnsMode autoSizeMode = DataGridViewAutoSizeColumnsMode.Fill)
        {
            grid.RightToLeft = RightToLeft.Yes;
            grid.EnableHeadersVisualStyles = false;
            grid.BackgroundColor = CardSurfaceColor;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.GridColor = CardBorderColor;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = PrimaryHeaderColor,
                ForeColor = Color.White,
                Font = BoldFont,
                Alignment = DataGridViewContentAlignment.MiddleRight,
                Padding = new Padding(4, 0, 4, 0)
            };
            grid.ColumnHeadersHeight = 36;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.RowTemplate.Height = 34;
            grid.AlternatingRowsDefaultCellStyle.BackColor = AltRowColor;
            grid.DefaultCellStyle.Font = BodyFont;
            grid.DefaultCellStyle.ForeColor = PrimaryTextColor;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(219, 234, 254);
            grid.DefaultCellStyle.SelectionForeColor = PrimaryTextColor;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            grid.AllowUserToResizeColumns = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.RowHeadersVisible = false;
            grid.AutoGenerateColumns = false;
            grid.ShowCellToolTips = true;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.MultiSelect = false;
            grid.SizeChanged += (s, e) => ResizeGridColumnsProportionally(grid);
            EnableDoubleBuffer(grid);
        }

        public static void ResizeGridColumnsProportionally(DataGridView grid)
        {
            if (grid.Columns.Count == 0 || grid.ClientSize.Width <= SystemInformation.VerticalScrollBarWidth + 20)
                return;

            int availableWidth = grid.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 2;
            float totalWeight = 0f;
            foreach (DataGridViewColumn col in grid.Columns)
            {
                if (col.Visible) totalWeight += Math.Max(1f, col.FillWeight);
            }
            if (totalWeight <= 0f) return;

            foreach (DataGridViewColumn col in grid.Columns)
            {
                if (col.Visible)
                    col.Width = Math.Max(40, (int)Math.Floor(availableWidth * (Math.Max(1f, col.FillWeight) / totalWeight)));
            }
        }

        public static void EnableDoubleBuffer(Control control)
        {
            try
            {
                typeof(Control).InvokeMember(
                    "DoubleBuffered",
                    BindingFlags.SetProperty | BindingFlags.Instance | BindingFlags.NonPublic,
                    null,
                    control,
                    new object[] { true });
            }
            catch
            {
                // Ignore if reflection is restricted
            }
        }

        public static void ShowInfo(string message, string title = "معلومة")
        {
            MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        }

        public static void ShowError(string message, string title = "تنبيه")
        {
            MessageBox.Show(message, title, MessageBoxButtons.OK, MessageBoxIcon.Error,
                MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        }

        public static bool Confirm(string message, string title = "تأكيد")
        {
            return MessageBox.Show(message, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) == DialogResult.Yes;
        }

        public static string PromptText(string title, string prompt, string defaultValue = "", bool isPassword = false)
        {
            using (var dlg = new Form())
            {
                ConfigureForm(dlg, title);
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.Size = new Size(400, 175);

                var lbl = new Label { Text = prompt, Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(12, 12, 12, 6), Font = BoldFont };
                var txt = new TextBox { Text = defaultValue ?? string.Empty, Dock = DockStyle.Top, Margin = new Padding(12), UseSystemPasswordChar = isPassword };
                var btnOk = CreateButton("موافق", PrimaryActionColor, 100, 34);
                var btnCancel = CreateButton("إلغاء", MutedTextColor, 90, 34);
                btnOk.DialogResult = DialogResult.OK;
                btnCancel.DialogResult = DialogResult.Cancel;

                var btnBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 48, Padding = new Padding(8) };
                btnBar.Controls.Add(btnOk);
                btnBar.Controls.Add(btnCancel);

                var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 4) };
                body.Controls.Add(txt);
                body.Controls.Add(lbl);

                dlg.Controls.Add(body);
                dlg.Controls.Add(btnBar);
                dlg.AcceptButton = btnOk;
                dlg.CancelButton = btnCancel;

                return dlg.ShowDialog() == DialogResult.OK ? txt.Text : null;
            }
        }
    }
}
