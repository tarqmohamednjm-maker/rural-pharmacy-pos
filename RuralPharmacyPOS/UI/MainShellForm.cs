using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace RuralPharmacyPOS.UI
{
    public sealed class MainShellForm : Form
    {
        private readonly AppContext _ctx;
        private readonly Panel _viewport;
        private readonly Panel _navRail;
        private readonly Dictionary<string, Button> _navButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, UserControl> _views = new Dictionary<string, UserControl>();

        private Label _lblExpiryPill;
        private Label _lblShortagePill;
        private TextBox _txtShiftNote;
        private Button _btnOwnerPin;
        private Label _lblUsbStatus;
        private string _activeKey = "F1";

        public bool IsOwnerUnlocked { get; private set; }

        public MainShellForm(AppContext ctx)
        {
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
            RtlUiFactory.ConfigureForm(this, "صيدلية دكتور سمير طنطاوي — نظام الإدارة والمبيعات");
            WindowState = FormWindowState.Maximized;
            MinimumSize = new Size(1100, 680);
            KeyPreview = true;

            var topBar = BuildTopStatusBar();
            _navRail = BuildNavRail();
            _viewport = new Panel { Dock = DockStyle.Fill, BackColor = RtlUiFactory.AppCanvasColor, Padding = new Padding(8) };

            Controls.Add(_viewport);
            Controls.Add(_navRail);
            Controls.Add(topBar);

            KeyDown += MainShellForm_KeyDown;
            Load += (s, e) =>
            {
                RefreshStatusBar();
                NavigateTo("F1");
            };
        }

        private Panel BuildTopStatusBar()
        {
            var bar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 50,
                BackColor = RtlUiFactory.PrimaryHeaderColor,
                Padding = new Padding(10, 6, 10, 6)
            };

            var flowRight = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                BackColor = Color.Transparent
            };

            var lblTitle = new Label
            {
                Text = _ctx.PharmacyName,
                ForeColor = Color.White,
                Font = RtlUiFactory.TitleFont,
                AutoSize = true,
                Margin = new Padding(8, 6, 4, 0)
            };
            var lblSub = new Label
            {
                Text = "نظام الإدارة والمبيعات",
                ForeColor = Color.FromArgb(188, 214, 224),
                Font = RtlUiFactory.BodyFont,
                AutoSize = true,
                Margin = new Padding(12, 9, 4, 0)
            };
            flowRight.Controls.Add(lblTitle);
            flowRight.Controls.Add(lblSub);

            var flowCenter = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                BackColor = Color.Transparent,
                Padding = new Padding(12, 4, 12, 0)
            };

            _lblExpiryPill = new Label
            {
                Text = "قرب انتهاء: 0",
                BackColor = RtlUiFactory.WarningColor,
                ForeColor = Color.White,
                Font = RtlUiFactory.BoldFont,
                AutoSize = true,
                Padding = new Padding(8, 4, 8, 4),
                Margin = new Padding(6, 2, 6, 2),
                Cursor = Cursors.Hand
            };
            _lblExpiryPill.Click += (s, e) => NavigateTo("F9");

            _lblShortagePill = new Label
            {
                Text = "نواقص: 0",
                BackColor = RtlUiFactory.DangerColor,
                ForeColor = Color.White,
                Font = RtlUiFactory.BoldFont,
                AutoSize = true,
                Padding = new Padding(8, 4, 8, 4),
                Margin = new Padding(6, 2, 6, 2),
                Cursor = Cursors.Hand
            };
            _lblShortagePill.Click += (s, e) => NavigateTo("F9");

            var lblNote = new Label
            {
                Text = "ملاحظة للوردية:",
                ForeColor = Color.White,
                Font = RtlUiFactory.BoldFont,
                AutoSize = true,
                Margin = new Padding(4, 6, 12, 0)
            };
            _txtShiftNote = new TextBox
            {
                Width = 230,
                Text = _ctx.Phase2Repo.GetLatestShiftNote(),
                BackColor = Color.FromArgb(248, 250, 252),
                ForeColor = RtlUiFactory.PrimaryTextColor,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(4, 3, 4, 0)
            };
            _txtShiftNote.Leave += (s, e) => _ctx.Phase2Repo.SaveShiftNote(_txtShiftNote.Text);
            _txtShiftNote.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    _ctx.Phase2Repo.SaveShiftNote(_txtShiftNote.Text);
                    e.SuppressKeyPress = true;
                }
            };

            flowCenter.Controls.Add(_lblExpiryPill);
            flowCenter.Controls.Add(_lblShortagePill);
            flowCenter.Controls.Add(lblNote);
            flowCenter.Controls.Add(_txtShiftNote);

            var flowLeft = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 3, 0, 0)
            };

            _btnOwnerPin = RtlUiFactory.CreateButton("وضع المالك: مقفل", Color.FromArgb(51, 78, 104), 145, 32);
            _btnOwnerPin.Click += ToggleOwnerPin;

            _lblUsbStatus = new Label
            {
                Text = "USB: غير متصل",
                ForeColor = Color.FromArgb(188, 214, 224),
                Font = RtlUiFactory.BodyFont,
                AutoSize = true,
                Margin = new Padding(8, 7, 8, 0)
            };

            flowLeft.Controls.Add(_btnOwnerPin);
            flowLeft.Controls.Add(_lblUsbStatus);

            bar.Controls.Add(flowCenter);
            bar.Controls.Add(flowRight);
            bar.Controls.Add(flowLeft);
            return bar;
        }

        private Panel BuildNavRail()
        {
            var rail = new Panel
            {
                Dock = DockStyle.Right,
                Width = 205,
                BackColor = RtlUiFactory.NavRailColor,
                Padding = new Padding(6, 10, 6, 10)
            };

            var bottomPanel = new Panel { Dock = DockStyle.Bottom, Height = 86, BackColor = Color.Transparent };
            AddNavButton(bottomPanel, "CUSTOM", "تخصيص الحقول", DockStyle.Bottom);
            AddNavButton(bottomPanel, "SYNC", "تحديث الأسعار", DockStyle.Bottom);

            var topScroll = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                BackColor = Color.Transparent
            };

            var items = new[]
            {
                ("F1", "F1 — الكاشير (البيع)"),
                ("F2", "F2 — صرف روشتة"),
                ("F3", "F3 — تكرار آخر علاج"),
                ("F4", "F4 — البحث والبدائل"),
                ("F5", "F5 — مرتجع فاتورة"),
                ("F6", "F6 — المرضى والروشتات"),
                ("F7", "F7 — دفتر الآجل"),
                ("F8", "F8 — استلام مشتريات"),
                ("F9", "F9 — النواقص والصلاحية"),
                ("F10", "F10 — تقفيل الوردية")
            };

            foreach (var item in items)
            {
                var btn = CreateNavButton(item.Item1, item.Item2);
                btn.Width = 188;
                topScroll.Controls.Add(btn);
            }

            rail.Controls.Add(topScroll);
            rail.Controls.Add(bottomPanel);
            return rail;
        }

        private void AddNavButton(Panel parent, string key, string text, DockStyle dock)
        {
            var btn = CreateNavButton(key, text);
            btn.Dock = dock;
            parent.Controls.Add(btn);
        }

        private Button CreateNavButton(string key, string text)
        {
            var btn = new Button
            {
                Text = text,
                Height = 40,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.FromArgb(217, 226, 236),
                BackColor = RtlUiFactory.NavRailColor,
                Font = RtlUiFactory.BoldFont,
                TextAlign = ContentAlignment.MiddleRight,
                Padding = new Padding(6, 0, 10, 0),
                Margin = new Padding(0, 2, 0, 2),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += (s, e) => NavigateTo(key);
            _navButtons[key] = btn;
            return btn;
        }

        public void NavigateTo(string key)
        {
            _activeKey = key;
            foreach (var kv in _navButtons)
            {
                bool active = kv.Key == key;
                kv.Value.BackColor = active ? RtlUiFactory.PrimaryActionColor : RtlUiFactory.NavRailColor;
                kv.Value.ForeColor = active ? Color.White : Color.FromArgb(217, 226, 236);
            }

            if (!_views.TryGetValue(key, out var view))
            {
                view = CreateView(key);
                _views[key] = view;
            }

            _viewport.Controls.Clear();
            _viewport.Controls.Add(view);
            view.Focus();

            if (view is IRefreshableView refreshable)
                refreshable.RefreshData();
        }

        private UserControl CreateView(string key)
        {
            switch (key)
            {
                case "F1": return new PosSaleView(_ctx, this);
                case "F2": return new PrescriptionView(_ctx, this, false);
                case "F3": return new PrescriptionView(_ctx, this, true);
                case "F4": return new AlternativesView(_ctx, this);
                case "F5": return new ReturnSaleView(_ctx, this);
                case "F6": return new PatientManagerView(_ctx, this);
                case "F7": return new CreditCollectionView(_ctx, this);
                case "F8": return new StockReceivingView(_ctx, this);
                case "F9": return new ExpiryAndShortagesView(_ctx, this);
                case "F10": return new ShiftCloseAndBackupView(_ctx, this);
                case "SYNC": return new PriceSyncView(_ctx, this);
                case "CUSTOM": return new CustomFieldsView(_ctx, this);
                default: return new PosSaleView(_ctx, this);
            }
        }

        public PosSaleView GetOrOpenPosView()
        {
            NavigateTo("F1");
            return (PosSaleView)_views["F1"];
        }

        public bool RequireOwnerPin(string actionDescription)
        {
            if (IsOwnerUnlocked) return true;
            string pin = RtlUiFactory.PromptText("صلاحية صاحب الصيدلية", $"أدخل الرقم السري للمالك (PIN) لـ: {actionDescription}", "", true);
            if (pin == null) return false;
            if (_ctx.Phase2Repo.VerifyOwnerPin(pin))
            {
                IsOwnerUnlocked = true;
                _btnOwnerPin.Text = "وضع المالك: مفتوح";
                _btnOwnerPin.BackColor = RtlUiFactory.PrimaryActionColor;
                return true;
            }
            RtlUiFactory.ShowError("الرقم السري غير صحيح.");
            return false;
        }

        private void ToggleOwnerPin(object sender, EventArgs e)
        {
            if (IsOwnerUnlocked)
            {
                IsOwnerUnlocked = false;
                _btnOwnerPin.Text = "وضع المالك: مقفل";
                _btnOwnerPin.BackColor = Color.FromArgb(51, 78, 104);
            }
            else
            {
                RequireOwnerPin("فتح صلاحيات المالك");
            }
        }

        public void RefreshStatusBar()
        {
            try
            {
                int exp = _ctx.Phase2Repo.GetNearExpiryCount(90);
                int low = _ctx.Phase2Repo.GetLowStockCount();
                _lblExpiryPill.Text = $"قرب انتهاء: {exp}";
                _lblShortagePill.Text = $"نواقص: {low}";

                bool usbConnected = false;
                foreach (var d in DriveInfo.GetDrives())
                {
                    if (d.DriveType == DriveType.Removable && d.IsReady)
                    {
                        usbConnected = true;
                        break;
                    }
                }
                _lblUsbStatus.Text = usbConnected ? "USB: متصل ✓" : "USB: غير متصل";
                _lblUsbStatus.ForeColor = usbConnected ? Color.LightGreen : Color.FromArgb(188, 214, 224);
            }
            catch
            {
                // Keep status bar resilient
            }
        }

        private void MainShellForm_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.F1: NavigateTo("F1"); e.Handled = true; break;
                case Keys.F2: NavigateTo("F2"); e.Handled = true; break;
                case Keys.F3: NavigateTo("F3"); e.Handled = true; break;
                case Keys.F4: NavigateTo("F4"); e.Handled = true; break;
                case Keys.F5: NavigateTo("F5"); e.Handled = true; break;
                case Keys.F6: NavigateTo("F6"); e.Handled = true; break;
                case Keys.F7: NavigateTo("F7"); e.Handled = true; break;
                case Keys.F8: NavigateTo("F8"); e.Handled = true; break;
                case Keys.F9: NavigateTo("F9"); e.Handled = true; break;
                case Keys.F10: NavigateTo("F10"); e.Handled = true; break;
                case Keys.F11:
                case Keys.F12:
                    if (_activeKey == "F1" && _views.TryGetValue("F1", out var v) && v is PosSaleView pos)
                    {
                        pos.HandleHotkey(e.KeyCode);
                        e.Handled = true;
                    }
                    break;
            }
        }
    }

    public interface IRefreshableView
    {
        void RefreshData();
    }
}

