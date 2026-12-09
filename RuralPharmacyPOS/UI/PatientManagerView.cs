using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using RuralPharmacyPOS.Controls;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.UI
{
    public sealed class PatientManagerView : UserControl, IRefreshableView
    {
        private readonly AppContext _ctx;
        private readonly MainShellForm _shell;

        private TextBox _txtSearch;
        private DataGridView _gridPatients;
        private TextBox _txtPatientId;
        private TextBox _txtName;
        private TextBox _txtNickname;
        private TextBox _txtAge;
        private ComboBox _cmbGender;
        private TextBox _txtNotes;
        private TextBox _txtPhone;
        private TextBox _txtCredit;
        private Button _btnEditCredit;
        private DynamicFieldsPanel _dynamicFields;
        private DataGridView _gridRx;

        private List<PatientInfo> _patients = new List<PatientInfo>();
        private List<PrescriptionRecord> _rxs = new List<PrescriptionRecord>();
        private long _selectedPatientId;

        public PatientManagerView(AppContext ctx, MainShellForm shell)
        {
            _ctx = ctx;
            _shell = shell;
            RtlUiFactory.ConfigureView(this);
            BuildLayout();
            RefreshData();
        }

        private void BuildLayout()
        {
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                RightToLeft = RightToLeft.Yes,
                Panel1MinSize = 0,
                Panel2MinSize = 0
            };
            split.SizeChanged += (s, e) =>
            {
                if (split.Width >= 800)
                {
                    split.Panel1MinSize = 300;
                    split.Panel2MinSize = 460;
                    split.SplitterDistance = Math.Max(300, Math.Min(360, split.Width - 460));
                }
            };

            // Right Panel (Panel1 in RTL) - Search + PatientInfo List
            var rightCard = RtlUiFactory.CreateCard(DockStyle.Fill, 6);
            var searchBar = RtlUiFactory.CreateRtlToolbar(4);
            _txtSearch = new TextBox { Width = 220 };
            _txtSearch.TextChanged += (s, e) => LoadPatients(_txtSearch.Text);
            RtlUiFactory.AddLabeledControl(searchBar, "بحث مريض/تليفون:", _txtSearch);

            _gridPatients = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_gridPatients);
            _gridPatients.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "الكود", ReadOnly = true, FillWeight = 12 });
            _gridPatients.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "الاسم", ReadOnly = true, FillWeight = 30 });
            _gridPatients.Columns.Add(new DataGridViewTextBoxColumn { Name = "Nick", HeaderText = "اللقب", ReadOnly = true, FillWeight = 18 });
            _gridPatients.Columns.Add(new DataGridViewTextBoxColumn { Name = "Phone", HeaderText = "الهاتف", ReadOnly = true, FillWeight = 22 });
            _gridPatients.Columns.Add(new DataGridViewTextBoxColumn { Name = "Credit", HeaderText = "آجل", ReadOnly = true, FillWeight = 18 });
            _gridPatients.SelectionChanged += GridPatients_SelectionChanged;

            rightCard.Controls.Add(_gridPatients);
            rightCard.Controls.Add(searchBar);
            split.Panel1.Controls.Add(rightCard);

            // Left Panel (Panel2 in RTL) - Details + Custom Fields + Rx History
            var leftSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 320
            };

            var detailsCard = RtlUiFactory.CreateCard(DockStyle.Fill, 8);
            var detailsScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var formGrid = RtlUiFactory.CreateRtlFormGrid();
            _txtPatientId = new TextBox { ReadOnly = true, Text = "(تلقائي عند الحفظ)", Font = RtlUiFactory.BoldFont };
            _txtName = new TextBox();
            _txtNickname = new TextBox();
            _txtAge = new TextBox();
            _cmbGender = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbGender.Items.AddRange(new object[] { "ذكر", "أنثى" });
            _cmbGender.SelectedIndex = 0;
            _txtPhone = new TextBox();
            _txtNotes = new TextBox();
            _txtCredit = new TextBox { Text = "0.00", ReadOnly = false, Font = RtlUiFactory.BoldFont, ForeColor = RtlUiFactory.DangerColor };
            _btnEditCredit = RtlUiFactory.CreateButton("تعديل الرصيد", RtlUiFactory.WarningColor, 110, 28);
            _btnEditCredit.Click += (s, e) =>
            {
                if (_shell.RequireOwnerPin("تعديل رصيد الآجل"))
                {
                    _txtCredit.ReadOnly = false;
                    _txtCredit.Focus();
                    _txtCredit.SelectAll();
                }
            };
            var creditPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, AutoSize = true };
            creditPanel.Controls.Add(_txtCredit);
            creditPanel.Controls.Add(_btnEditCredit);

            RtlUiFactory.AddFormRow(formGrid, 0, "كود المريض:", _txtPatientId);
            RtlUiFactory.AddFormRow(formGrid, 1, "الاسم الكامل:", _txtName);
            RtlUiFactory.AddFormRow(formGrid, 2, "اللقب / الشهرة:", _txtNickname);
            RtlUiFactory.AddFormRow(formGrid, 3, "السن:", _txtAge);
            RtlUiFactory.AddFormRow(formGrid, 4, "النوع:", _cmbGender);
            RtlUiFactory.AddFormRow(formGrid, 5, "رقم الهاتف:", _txtPhone);
            RtlUiFactory.AddFormRow(formGrid, 6, "ملاحظات طبية:", _txtNotes);
            RtlUiFactory.AddFormRow(formGrid, 7, "رصيد الآجل:", creditPanel);

            _dynamicFields = new DynamicFieldsPanel { Dock = DockStyle.Top, AutoSize = true };
            _dynamicFields.LoadFields(_ctx.CustomFieldRepo, "PATIENT");

            var btnBar = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 44, Padding = new Padding(4) };
            var btnNew = RtlUiFactory.CreateButton("مريض جديد", RtlUiFactory.SecondaryActionColor, 115, 34);
            btnNew.Click += (s, e) => ClearForm();
            var btnSave = RtlUiFactory.CreateButton("حفظ البيانات", RtlUiFactory.PrimaryActionColor, 125, 34);
            btnSave.Click += (s, e) => SavePatient();
            btnBar.Controls.Add(btnSave);
            btnBar.Controls.Add(btnNew);

            detailsScroll.Controls.Add(_dynamicFields);
            detailsScroll.Controls.Add(formGrid);
            detailsCard.Controls.Add(detailsScroll);
            detailsCard.Controls.Add(btnBar);

            var rxCard = RtlUiFactory.CreateCard(DockStyle.Fill, 6);
            var rxTop = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.RightToLeft, Height = 38 };
            rxTop.Controls.Add(new Label { Text = "سجل الروشتات والأدوية السابقة:", AutoSize = true, Font = RtlUiFactory.BoldFont, Margin = new Padding(4, 8, 8, 0) });
            var btnRepeatToPos = RtlUiFactory.CreateButton("تكرار في الكاشير", RtlUiFactory.PrimaryActionColor, 145, 30);
            btnRepeatToPos.Click += BtnRepeatToPos_Click;
            var btnViewImg = RtlUiFactory.CreateButton("عرض صورة الروشتة", RtlUiFactory.SecondaryActionColor, 145, 30);
            btnViewImg.Click += BtnViewRxImage_Click;
            rxTop.Controls.Add(btnRepeatToPos);
            rxTop.Controls.Add(btnViewImg);

            _gridRx = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_gridRx);
            _gridRx.Columns.Add(new DataGridViewTextBoxColumn { Name = "Date", HeaderText = "التاريخ", ReadOnly = true, FillWeight = 22 });
            _gridRx.Columns.Add(new DataGridViewTextBoxColumn { Name = "Doctor", HeaderText = "الطبيب", ReadOnly = true, FillWeight = 25 });
            _gridRx.Columns.Add(new DataGridViewTextBoxColumn { Name = "Diag", HeaderText = "التشخيص", ReadOnly = true, FillWeight = 35 });
            _gridRx.Columns.Add(new DataGridViewTextBoxColumn { Name = "Chronic", HeaderText = "مزمن", ReadOnly = true, FillWeight = 18 });

            rxCard.Controls.Add(_gridRx);
            rxCard.Controls.Add(rxTop);

            leftSplit.Panel1.Controls.Add(detailsCard);
            leftSplit.Panel2.Controls.Add(rxCard);
            split.Panel2.Controls.Add(leftSplit);

            Controls.Add(split);
        }

        public void RefreshData() => LoadPatients(_txtSearch.Text);

        private void LoadPatients(string q)
        {
            _patients = _ctx.PatientRepo.Search(q ?? "");
            _gridPatients.Rows.Clear();
            foreach (var p in _patients)
            {
                string phone = !string.IsNullOrWhiteSpace(p.PhonesSummary)
                    ? p.PhonesSummary
                    : (p.Phones.Count > 0 ? p.Phones[0].PhoneNumber : "-");
                _gridPatients.Rows.Add(p.PatientId, p.FullName, p.Nickname ?? "", phone, p.CreditBalanceEgp.ToString("0.00"));
            }
        }

        private void GridPatients_SelectionChanged(object sender, EventArgs e)
        {
            if (_gridPatients.CurrentRow == null || _gridPatients.CurrentRow.Index < 0 || _gridPatients.CurrentRow.Index >= _patients.Count)
                return;
            var selected = _patients[_gridPatients.CurrentRow.Index];
            var p = _ctx.PatientRepo.GetById(selected.PatientId) ?? selected;
            _selectedPatientId = p.PatientId;
            _txtPatientId.Text = "#" + p.PatientId;
            _txtName.Text = p.FullName;
            _txtNickname.Text = p.Nickname ?? "";
            _txtAge.Text = p.Age?.ToString() ?? "";
            _cmbGender.SelectedItem = p.Gender == "أنثى" ? "أنثى" : "ذكر";
            _txtPhone.Text = p.Phones.Count > 0 ? p.Phones[0].PhoneNumber : "";
            _txtNotes.Text = p.Notes ?? "";
            _txtCredit.Text = p.CreditBalanceEgp.ToString("0.00");
            _txtCredit.ReadOnly = true;
            _dynamicFields.LoadFields(_ctx.CustomFieldRepo, "PATIENT", _selectedPatientId);

            _rxs = _ctx.RxRepo.GetForPatient(_selectedPatientId);
            _gridRx.Rows.Clear();
            foreach (var r in _rxs)
                _gridRx.Rows.Add(r.VisitDate, r.DoctorName ?? "", r.DiagnosisNote ?? "", r.IsChronic ? "نعم" : "لا");
        }

        private void ClearForm()
        {
            _selectedPatientId = 0;
            _txtPatientId.Text = "(تلقائي عند الحفظ)";
            _txtName.Clear();
            _txtNickname.Clear();
            _txtAge.Clear();
            _txtPhone.Clear();
            _txtNotes.Clear();
            _txtCredit.Text = "0.00";
            _txtCredit.ReadOnly = false;
            _dynamicFields.LoadFields(_ctx.CustomFieldRepo, "PATIENT", null);
            _gridRx.Rows.Clear();
            _txtName.Focus();
        }

        private void SavePatient()
        {
            if (string.IsNullOrWhiteSpace(_txtName.Text))
            {
                RtlUiFactory.ShowError("أدخل اسم المريض.");
                return;
            }
            int.TryParse(_txtAge.Text.Trim(), out int age);
            double.TryParse(_txtCredit.Text.Trim(), out double creditVal);
            var p = new PatientInfo
            {
                PatientId = _selectedPatientId,
                FullName = _txtName.Text.Trim(),
                Nickname = _txtNickname.Text.Trim(),
                Age = age > 0 ? (int?)age : null,
                Gender = _cmbGender.SelectedItem?.ToString() ?? "ذكر",
                Notes = _txtNotes.Text.Trim(),
                CreditBalanceEgp = creditVal
            };
            if (!string.IsNullOrWhiteSpace(_txtPhone.Text))
                p.Phones.Add(new PatientPhone { PhoneNumber = _txtPhone.Text.Trim(), OwnerLabel = "شخصي" });

            bool wasExisting = _selectedPatientId > 0;
            _selectedPatientId = _ctx.PatientRepo.SavePatient(p, _dynamicFields.CollectValues());
            if (wasExisting && !_txtCredit.ReadOnly)
            {
                _ctx.Audit.Log("CREDIT_EDIT", "patients", _selectedPatientId, $"تعديل رصيد الآجل إلى {creditVal:0.00} ج");
                _txtCredit.ReadOnly = true;
            }
            LoadPatients(_txtSearch.Text);
            RtlUiFactory.ShowInfo("تم حفظ بيانات المريض.");
        }

        private void BtnRepeatToPos_Click(object sender, EventArgs e)
        {
            if (_gridRx.CurrentRow == null || _gridRx.CurrentRow.Index >= _rxs.Count) return;
            var rx = _rxs[_gridRx.CurrentRow.Index];
            var fullRx = _ctx.RxRepo.GetById(rx.RxId);
            var pos = _shell.GetOrOpenPosView();
            if (fullRx != null)
            {
                foreach (var it in fullRx.Items)
                    pos.AddDrugById(it.DrugId, "BOX", 1);
            }
        }

        private void BtnViewRxImage_Click(object sender, EventArgs e)
        {
            if (_gridRx.CurrentRow == null || _gridRx.CurrentRow.Index >= _rxs.Count) return;
            var rx = _rxs[_gridRx.CurrentRow.Index];
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "rx_images", $"{rx.RxId}.jpg");
            if (!File.Exists(path)) { RtlUiFactory.ShowInfo("لا توجد صورة مرفقة لهذه الروشتة."); return; }
            using (var dlg = new Form { Size = new Size(700, 520), StartPosition = FormStartPosition.CenterParent })
            {
                RtlUiFactory.ConfigureForm(dlg, $"صورة الروشتة #{rx.RxId}");
                var pb = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Image = Image.FromFile(path) };
                dlg.Controls.Add(pb);
                dlg.ShowDialog();
            }
        }
    }
}



