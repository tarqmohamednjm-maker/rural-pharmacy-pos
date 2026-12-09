using System;
using System.Drawing;
using System.Windows.Forms;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.UI
{
    public sealed class QuickAddPatientDialog : Form
    {
        private readonly AppContext _ctx;

        private TextBox _txtName;
        private TextBox _txtNickname;
        private TextBox _txtAge;
        private ComboBox _cmbGender;
        private TextBox _txtPhone;
        private TextBox _txtPhoneLabel;
        private TextBox _txtNotes;
        private TextBox _txtOpeningCredit;

        public long SavedPatientId { get; private set; }
        public PatientInfo SavedPatient { get; private set; }

        public QuickAddPatientDialog(AppContext ctx)
        {
            _ctx = ctx ?? throw new ArgumentNullException(nameof(ctx));
            RtlUiFactory.ConfigureForm(this, "إضافة مريض جديد");
            Size = new Size(520, 440);
            MinimumSize = new Size(460, 400);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            BuildLayout();
        }

        private void BuildLayout()
        {
            var bodyPanel = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(12)
            };

            var formGrid = RtlUiFactory.CreateRtlFormGrid();

            _txtName = new TextBox { Font = RtlUiFactory.BodyFont };
            _txtNickname = new TextBox { Font = RtlUiFactory.BodyFont };
            _txtAge = new TextBox { Font = RtlUiFactory.BodyFont };
            _cmbGender = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = RtlUiFactory.BodyFont };
            _cmbGender.Items.AddRange(new object[] { "ذكر", "أنثى" });
            _cmbGender.SelectedIndex = 0;
            _txtPhone = new TextBox { Font = RtlUiFactory.BodyFont };
            _txtPhoneLabel = new TextBox { Font = RtlUiFactory.BodyFont, Text = "شخصي" };
            _txtNotes = new TextBox { Font = RtlUiFactory.BodyFont };
            _txtOpeningCredit = new TextBox { Font = RtlUiFactory.BoldFont, ForeColor = RtlUiFactory.DangerColor, Text = "0.00" };

            RtlUiFactory.AddFormRow(formGrid, 0, "الاسم الكامل *:", _txtName);
            RtlUiFactory.AddFormRow(formGrid, 1, "اللقب / الشهرة:", _txtNickname);
            RtlUiFactory.AddFormRow(formGrid, 2, "السن:", _txtAge);
            RtlUiFactory.AddFormRow(formGrid, 3, "النوع:", _cmbGender);
            RtlUiFactory.AddFormRow(formGrid, 4, "رقم الهاتف:", _txtPhone);
            RtlUiFactory.AddFormRow(formGrid, 5, "صلة القرابة للهاتف:", _txtPhoneLabel);
            RtlUiFactory.AddFormRow(formGrid, 6, "ملاحظات طبية / حساسية:", _txtNotes);
            RtlUiFactory.AddFormRow(formGrid, 7, "رصيد آجل افتتاحي (ج):", _txtOpeningCredit);

            bodyPanel.Controls.Add(formGrid);

            var btnBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                FlowDirection = FlowDirection.RightToLeft,
                Height = 52,
                Padding = new Padding(10, 8, 10, 8),
                BackColor = RtlUiFactory.CardSurfaceColor
            };

            var btnSave = RtlUiFactory.CreateButton("حفظ واختيار", RtlUiFactory.PrimaryActionColor, 140, 36);
            btnSave.Click += (s, e) => SaveAndClose();

            var btnCancel = RtlUiFactory.CreateButton("إلغاء", RtlUiFactory.MutedTextColor, 100, 36);
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            btnBar.Controls.Add(btnSave);
            btnBar.Controls.Add(btnCancel);

            AcceptButton = btnSave;
            CancelButton = btnCancel;

            Controls.Add(bodyPanel);
            Controls.Add(btnBar);
        }

        private void SaveAndClose()
        {
            if (string.IsNullOrWhiteSpace(_txtName.Text))
            {
                RtlUiFactory.ShowError("أدخل اسم المريض أولاً.");
                _txtName.Focus();
                return;
            }

            int.TryParse(ArabicTextNormalizer.NormalizeDigits(_txtAge.Text.Trim()), out int age);
            double.TryParse(ArabicTextNormalizer.NormalizeDigits(_txtOpeningCredit.Text.Trim()), out double openingCredit);
            if (openingCredit < 0) openingCredit = 0;

            var patient = new PatientInfo
            {
                FullName = _txtName.Text.Trim(),
                Nickname = _txtNickname.Text.Trim(),
                Age = age > 0 ? (int?)age : null,
                Gender = _cmbGender.SelectedItem?.ToString() ?? "ذكر",
                Notes = _txtNotes.Text.Trim(),
                CreditBalanceEgp = openingCredit
            };

            if (!string.IsNullOrWhiteSpace(_txtPhone.Text))
            {
                patient.Phones.Add(new PatientPhone
                {
                    PhoneNumber = ArabicTextNormalizer.NormalizeDigits(_txtPhone.Text.Trim()),
                    OwnerLabel = string.IsNullOrWhiteSpace(_txtPhoneLabel.Text) ? "شخصي" : _txtPhoneLabel.Text.Trim()
                });
            }

            SavedPatientId = _ctx.PatientRepo.SavePatient(patient);
            patient.PatientId = SavedPatientId;
            SavedPatient = patient;

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
