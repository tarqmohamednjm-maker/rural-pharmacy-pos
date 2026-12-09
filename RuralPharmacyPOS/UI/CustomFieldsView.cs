using System;
using System.Windows.Forms;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.UI
{
    public sealed class CustomFieldsView : UserControl, IRefreshableView
    {
        private readonly AppContext _ctx;
        private readonly MainShellForm _shell;

        private ComboBox _cmbEntity;
        private TextBox _txtLabel;
        private ComboBox _cmbType;
        private TextBox _txtOptions;
        private DataGridView _grid;

        public CustomFieldsView(AppContext ctx, MainShellForm shell)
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
            _cmbEntity = new ComboBox { Width = 130, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbEntity.Items.AddRange(new object[] { "PatientInfo", "DrugInfo", "PrescriptionRecord" });
            _cmbEntity.SelectedIndex = 0;
            _cmbEntity.SelectedIndexChanged += (s, e) => RefreshData();

            _txtLabel = new TextBox { Width = 180 };
            _cmbType = new ComboBox { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbType.Items.AddRange(new object[] { "TEXT", "NUMBER", "YES_NO", "DROPDOWN" });
            _cmbType.SelectedIndex = 0;

            _txtOptions = new TextBox { Width = 180 };
            var btnAdd = RtlUiFactory.CreateButton("إضافة حقل", RtlUiFactory.PrimaryActionColor, 110, 34);
            btnAdd.Click += BtnAdd_Click;

            RtlUiFactory.AddLabeledControl(bar, "الشاشة:", _cmbEntity);
            RtlUiFactory.AddLabeledControl(bar, "اسم الحقل:", _txtLabel);
            RtlUiFactory.AddLabeledControl(bar, "النوع:", _cmbType);
            RtlUiFactory.AddLabeledControl(bar, "خيارات (للقائمة):", _txtOptions);
            bar.Controls.Add(btnAdd);

            var card = RtlUiFactory.CreateCard(DockStyle.Fill, 4);
            _grid = new DataGridView { Dock = DockStyle.Fill };
            RtlUiFactory.StyleGrid(_grid);
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "رقم", ReadOnly = true, FillWeight = 10 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Entity", HeaderText = "الشاشة", ReadOnly = true, FillWeight = 20 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Label", HeaderText = "اسم الحقل", ReadOnly = true, FillWeight = 35 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Type", HeaderText = "النوع", ReadOnly = true, FillWeight = 20 });
            _grid.Columns.Add(new DataGridViewButtonColumn { Name = "Del", HeaderText = "حذف", Text = "حذف", UseColumnTextForButtonValue = true, FillWeight = 15 });
            _grid.CellClick += (s, e) =>
            {
                if (e.RowIndex >= 0 && _grid.Columns[e.ColumnIndex].Name == "Del")
                {
                    long id = Convert.ToInt64(_grid.Rows[e.RowIndex].Cells["Id"].Value);
                    _ctx.CustomFieldRepo.SetFieldVisibility(id, false);
                    RefreshData();
                }
            };
            card.Controls.Add(_grid);

            Controls.Add(card);
            Controls.Add(bar);
        }

        public void RefreshData()
        {
            string entity = _cmbEntity.SelectedItem?.ToString() ?? "PatientInfo";
            var fields = _ctx.CustomFieldRepo.GetFields(entity, false);
            _grid.Rows.Clear();
            foreach (var f in fields)
                _grid.Rows.Add(f.FieldId, f.EntityType, f.FieldLabelAr, f.FieldType);
        }

        private void BtnAdd_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtLabel.Text)) return;
            _ctx.CustomFieldRepo.AddField(new CustomFieldDef
            {
                EntityType = _cmbEntity.SelectedItem.ToString(),
                FieldLabelAr = _txtLabel.Text.Trim(),
                FieldType = _cmbType.SelectedItem.ToString(),
                DropdownOptions = _txtOptions.Text.Trim(),
                IsVisible = true,
                SortOrder = _grid.Rows.Count + 1
            });
            _txtLabel.Clear();
            _txtOptions.Clear();
            RefreshData();
        }
    }
}

