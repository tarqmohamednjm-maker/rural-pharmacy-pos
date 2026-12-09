using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.UI
{
    public sealed class PrescriptionView : UserControl, IRefreshableView
    {
        private readonly AppContext _ctx;
        private readonly MainShellForm _shell;
        private readonly bool _autoRepeatMode;
        private bool _suppressAutoRepeat;

        private TextBox _txtPatientSearch;
        private ComboBox _cmbPatient;
        private Panel _allergyBanner;
        private Label _lblAllergy;
        private TextBox _txtDoctor;
        private TextBox _txtDiagnosis;
        private CheckBox _chkChronic;
        private TextBox _txtDrugSearch;
        private ListBox _lstSuggest;
        private DataGridView _grid;
        private string _attachedImagePath;
        private Label _lblImageStatus;

        private List<PatientInfo> _patients = new List<PatientInfo>();
        private readonly List<RxRow> _items = new List<RxRow>();

        private sealed class RxRow
        {
            public DrugInfo DrugInfo { get; set; }
            public int Qty { get; set; }
            public string Dosage { get; set; }
            public string Timing { get; set; }
            public int DurationDays { get; set; }
        }

        public PrescriptionView(AppContext ctx, MainShellForm shell, bool autoRepeatMode)
        {
            _ctx = ctx;
            _shell = shell;
            _autoRepeatMode = autoRepeatMode;
            RtlUiFactory.ConfigureView(this);
            BuildLayout();
            RefreshData();
        }

        private void BuildLayout()
        {
            // 1. PatientInfo Bar
            var patBar = RtlUiFactory.CreateRtlToolbar(8);
            _txtPatientSearch = new TextBox { Width = 200 };
            _txtPatientSearch.TextChanged += (s, e) => LoadPatients(_txtPatientSearch.Text);
            _cmbPatient = new ComboBox { Width = 260, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbPatient.SelectedIndexChanged += CmbPatient_SelectedIndexChanged;

            var btnRepeat = RtlUiFactory.CreateButton("تكرار آخر علاج (F3)", RtlUiFactory.SecondaryActionColor, 150, 34);
            btnRepeat.Click += (s, e) => LoadLastVisit();

            var btnQuickAdd = RtlUiFactory.CreateButton("+ مريض سريع", RtlUiFactory.PrimaryHeaderColor, 120, 34);
            btnQuickAdd.Click += BtnQuickAddPatient_Click;

            RtlUiFactory.AddLabeledControl(patBar, "بحث مريض/تليفون:", _txtPatientSearch);
            RtlUiFactory.AddLabeledControl(patBar, "المريض:", _cmbPatient);
            patBar.Controls.Add(btnRepeat);
            patBar.Controls.Add(btnQuickAdd);

            // 2. Allergy Banner
            _allergyBanner = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = RtlUiFactory.DangerColor, Visible = false, Padding = new Padding(8, 6, 8, 4) };
            _lblAllergy = new Label { Dock = DockStyle.Fill, ForeColor = Color.White, Font = RtlUiFactory.BoldFont, TextAlign = ContentAlignment.MiddleRight };
            _allergyBanner.Controls.Add(_lblAllergy);

            // 3. Rx Metadata Bar
            var rxBar = RtlUiFactory.CreateRtlToolbar(8);
            _txtDoctor = new TextBox { Width = 170 };
            _txtDiagnosis = new TextBox { Width = 190 };
            _chkChronic = new CheckBox { Text = "دواء مزمن", AutoSize = true, Font = RtlUiFactory.BoldFont, Margin = new Padding(8, 8, 8, 0) };
            var btnAttach = RtlUiFactory.CreateButton("إرفاق صورة الروشتة", RtlUiFactory.MutedTextColor, 155, 32);
            btnAttach.Click += BtnAttachImage_Click;
            _lblImageStatus = new Label { Text = "", AutoSize = true, ForeColor = RtlUiFactory.PrimaryActionColor, Margin = new Padding(6, 8, 6, 0) };

            RtlUiFactory.AddLabeledControl(rxBar, "اسم الطبيب:", _txtDoctor);
            RtlUiFactory.AddLabeledControl(rxBar, "التشخيص:", _txtDiagnosis);
            rxBar.Controls.Add(_chkChronic);
            rxBar.Controls.Add(btnAttach);
            rxBar.Controls.Add(_lblImageStatus);

            // 4. Add DrugInfo Bar
            var addBar = RtlUiFactory.CreateRtlToolbar(8);
            _txtDrugSearch = new TextBox { Width = 300 };
            _txtDrugSearch.TextChanged += (s, e) =>
            {
                string q = ArabicTextNormalizer.NormalizeDigits(_txtDrugSearch.Text.Trim());
                if (q.Length < 2) { _lstSuggest.Visible = false; return; }
                var res = _ctx.DrugRepo.SearchFts(q, 12);
                _lstSuggest.Items.Clear();
                foreach (var d in res) _lstSuggest.Items.Add(new RxSuggestItem { Drug = d });
                _lstSuggest.Visible = _lstSuggest.Items.Count > 0;
            };
            _txtDrugSearch.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down && _lstSuggest.Visible && _lstSuggest.Items.Count > 0)
                {
                    _lstSuggest.Focus();
                    _lstSuggest.SelectedIndex = 0;
                    e.Handled = true;
                    return;
                }
                if (e.KeyCode == Keys.Enter) { AddDrugFromSearch(); e.SuppressKeyPress = true; }
            };
            var btnAddDrug = RtlUiFactory.CreateButton("إضافة للروشتة", RtlUiFactory.PrimaryHeaderColor, 130, 32);
            btnAddDrug.Click += (s, e) => AddDrugFromSearch();
            RtlUiFactory.AddLabeledControl(addBar, "إضافة دواء (اسم/باركود):", _txtDrugSearch);
            addBar.Controls.Add(btnAddDrug);

            _lstSuggest = new ListBox { Visible = false, Height = 140, Dock = DockStyle.Top, RightToLeft = RightToLeft.Yes, Font = RtlUiFactory.BodyFont };
            _lstSuggest.DoubleClick += (s, e) => AddSelectedSuggestion();
            _lstSuggest.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { AddSelectedSuggestion(); e.SuppressKeyPress = true; } };

            // 5. Grid
            var gridCard = RtlUiFactory.CreateCard(DockStyle.Fill, 4);
            _grid = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_grid);
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "DrugInfo", HeaderText = "الدواء", ReadOnly = true, FillWeight = 28 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Qty", HeaderText = "العلب", FillWeight = 8 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Dosage", HeaderText = "الجرعة", FillWeight = 18 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Timing", HeaderText = "التوقيت", FillWeight = 16 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Days", HeaderText = "المدة (يوم)", FillWeight = 10 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Stock", HeaderText = "المخزون", ReadOnly = true, FillWeight = 10 });
            _grid.Columns.Add(new DataGridViewButtonColumn { Name = "Alt", HeaderText = "بديل", Text = "بديل", UseColumnTextForButtonValue = true, FillWeight = 5 });
            _grid.Columns.Add(new DataGridViewButtonColumn { Name = "Del", HeaderText = "حذف", Text = "حذف", UseColumnTextForButtonValue = true, FillWeight = 5 });
            _grid.CellClick += Grid_CellClick;
            gridCard.Controls.Add(_grid);

            // 6. Footer
            var footer = RtlUiFactory.CreateCard(DockStyle.Bottom, 10);
            footer.Height = 60;
            var btnSaveAndDispense = RtlUiFactory.CreateButton("صرف الروشتة + طباعة ملصقات الجرعة", RtlUiFactory.PrimaryActionColor, 290, 38);
            btnSaveAndDispense.Dock = DockStyle.Left;
            btnSaveAndDispense.Click += (s, e) => SaveAndDispense();
            footer.Controls.Add(btnSaveAndDispense);

            Controls.Add(gridCard);
            Controls.Add(_lstSuggest);
            Controls.Add(addBar);
            Controls.Add(rxBar);
            Controls.Add(_allergyBanner);
            Controls.Add(patBar);
            Controls.Add(footer);
        }

        public void RefreshData()
        {
            LoadPatients(_txtPatientSearch.Text);
            _txtDrugSearch.Focus();
        }

        private sealed class RxSuggestItem
        {
            public DrugInfo Drug { get; set; }
            public override string ToString()
            {
                string ar = string.IsNullOrWhiteSpace(Drug.TradeNameAr) ? Drug.TradeNameEn : Drug.TradeNameAr;
                return $"{ar} | {Drug.PriceEgp:0.##} ج | المخزون: {Drug.TotalStockUnits}";
            }
        }

        private void AddSelectedSuggestion()
        {
            if (_lstSuggest.SelectedItem is RxSuggestItem item)
            {
                _items.Add(new RxRow { DrugInfo = item.Drug, Qty = 1, Dosage = "قرص كل 12 ساعة", Timing = "بعد الأكل", DurationDays = 7 });
                _txtDrugSearch.Clear();
                _lstSuggest.Visible = false;
                RefreshGrid();
                _txtDrugSearch.Focus();
            }
        }

        private void LoadPatients(string q, long? selectPatientId = null)
        {
            _suppressAutoRepeat = true;
            try
            {
                _patients = _ctx.PatientRepo.Search(q ?? "");
                _cmbPatient.Items.Clear();
                foreach (var p in _patients)
                {
                    string phone = !string.IsNullOrWhiteSpace(p.PhonesSummary)
                        ? p.PhonesSummary
                        : (p.Phones.Count > 0 ? p.Phones[0].PhoneNumber : "-");
                    _cmbPatient.Items.Add($"#{p.PatientId} | {p.FullName} ({phone})");
                }
                if (_cmbPatient.Items.Count > 0)
                {
                    int idx = selectPatientId.HasValue ? _patients.FindIndex(p => p.PatientId == selectPatientId.Value) : 0;
                    _cmbPatient.SelectedIndex = idx >= 0 ? idx : 0;
                }
            }
            finally
            {
                _suppressAutoRepeat = false;
            }
        }

        private PatientInfo SelectedPatient => (_cmbPatient.SelectedIndex >= 0 && _cmbPatient.SelectedIndex < _patients.Count) ? _patients[_cmbPatient.SelectedIndex] : null;

        private void CmbPatient_SelectedIndexChanged(object sender, EventArgs e)
        {
            var p = SelectedPatient;
            if (p != null && !string.IsNullOrWhiteSpace(p.Notes))
            {
                _lblAllergy.Text = $"⚠ تنبيه طبي للمريض ({p.FullName}): {p.Notes}";
                _allergyBanner.Visible = true;
            }
            else
            {
                _allergyBanner.Visible = false;
            }
            if (_autoRepeatMode && p != null && !_suppressAutoRepeat)
                LoadLastVisit(silentIfNoHistory: true);
        }

        private void LoadLastVisit(bool silentIfNoHistory = false)
        {
            var p = SelectedPatient;
            if (p == null) return;
            var latest = _ctx.RxRepo.GetLatestForPatient(p.PatientId);
            if (latest == null)
            {
                if (!silentIfNoHistory)
                    RtlUiFactory.ShowInfo("لا توجد روشتات سابقة لهذا المريض.");
                return;
            }
            _items.Clear();
            foreach (var ri in latest.Items)
            {
                var d = _ctx.DrugRepo.GetById(ri.DrugId);
                if (d == null) continue;
                _items.Add(new RxRow
                {
                    DrugInfo = d,
                    Qty = 1,
                    Dosage = ri.DoseFrequency ?? "قرص واحد",
                    Timing = ri.MealTiming ?? "بعد الأكل",
                    DurationDays = Math.Max(1, ri.DurationDays)
                });
            }
            RefreshGrid();
        }

        private void AddDrugFromSearch()
        {
            string q = ArabicTextNormalizer.NormalizeDigits(_txtDrugSearch.Text.Trim());
            if (string.IsNullOrEmpty(q)) return;

            DrugInfo match = null;
            if (_ctx.BarcodeCache.TryResolve(q, out long did))
                match = _ctx.DrugRepo.GetById(did);
            else
                match = _ctx.DrugRepo.SearchFts(q, 1).FirstOrDefault();

            if (match == null) { RtlUiFactory.ShowInfo("لم يتم العثور على الصنف."); return; }
            _items.Add(new RxRow { DrugInfo = match, Qty = 1, Dosage = "قرص كل 12 ساعة", Timing = "بعد الأكل", DurationDays = 7 });
            _txtDrugSearch.Clear();
            _lstSuggest.Visible = false;
            RefreshGrid();
            _txtDrugSearch.Focus();
        }

        private void RefreshGrid()
        {
            _grid.Rows.Clear();
            foreach (var r in _items)
            {
                string name = string.IsNullOrWhiteSpace(r.DrugInfo.TradeNameAr) ? r.DrugInfo.TradeNameEn : r.DrugInfo.TradeNameAr;
                string stockTxt = r.DrugInfo.TotalStockUnits > 0 ? r.DrugInfo.TotalStockUnits.ToString() : "غير متوفر (اختر بديل)";
                _grid.Rows.Add(name, r.Qty, r.Dosage, r.Timing, r.DurationDays, stockTxt);
            }
        }

        private void Grid_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _items.Count) return;
            string col = _grid.Columns[e.ColumnIndex].Name;
            if (col == "Del") { _items.RemoveAt(e.RowIndex); RefreshGrid(); }
            else if (col == "Alt")
            {
                var alts = _ctx.DrugRepo.GetAlternatives(_items[e.RowIndex].DrugInfo.ActiveIngredients, _items[e.RowIndex].DrugInfo.Id).Where(a => a.TotalStockUnits > 0).ToList();
                if (alts.Count == 0) { RtlUiFactory.ShowInfo("لا توجد بدائل متوفرة."); return; }
                _items[e.RowIndex].DrugInfo = alts[0];
                RefreshGrid();
            }
        }

        private void BtnAttachImage_Click(object sender, EventArgs e)
        {
            using (var ofd = new OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp" })
            {
                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    _attachedImagePath = ofd.FileName;
                    _lblImageStatus.Text = "تم إرفاق الصورة ✓";
                }
            }
        }

        private void BtnQuickAddPatient_Click(object sender, EventArgs e)
        {
            using (var dlg = new QuickAddPatientDialog(_ctx))
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    _txtPatientSearch.Clear();
                    LoadPatients("", dlg.SavedPatientId);
                }
            }
        }

        private void SaveAndDispense()
        {
            var p = SelectedPatient;
            if (p == null || _items.Count == 0) { RtlUiFactory.ShowError("اختر مريضاً وأضف دواءً واحداً على الأقل."); return; }

            try
            {
                var rx = new PrescriptionRecord
                {
                    PatientId = p.PatientId,
                    DoctorName = _txtDoctor.Text.Trim(),
                    DiagnosisNote = _txtDiagnosis.Text.Trim(),
                    IsChronic = _chkChronic.Checked
                };
                var rxItems = _items.Select(i => new PrescriptionItemInput
                {
                    DrugId = i.DrugInfo.Id,
                    DoseFrequency = i.Dosage,
                    MealTiming = i.Timing,
                    DurationDays = i.DurationDays
                }).ToList();

                long rxId = _ctx.RxRepo.SavePrescription(new PrescriptionRecord { PatientId = rx.PatientId, DoctorName = rx.DoctorName, DiagnosisNote = rx.DiagnosisNote, IsChronic = rx.IsChronic, Items = rxItems });

                if (!string.IsNullOrEmpty(_attachedImagePath) && File.Exists(_attachedImagePath))
                {
                    string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "rx_images");
                    Directory.CreateDirectory(dir);
                    string dest = Path.Combine(dir, $"{rxId}.jpg");
                    File.Copy(_attachedImagePath, dest, true);
                }

                // Send items to POS Cart for checkout
                var pos = _shell.GetOrOpenPosView();
                foreach (var it in _items)
                    pos.AddDrugById(it.DrugInfo.Id, "BOX", it.Qty);

                RtlUiFactory.ShowInfo("تم حفظ الروشتة ونقل الأصناف للكاشير.");
            }
            catch (Exception ex)
            {
                RtlUiFactory.ShowError("خطأ أثناء حفظ الروشتة: " + ex.Message);
            }
        }
    }
}



