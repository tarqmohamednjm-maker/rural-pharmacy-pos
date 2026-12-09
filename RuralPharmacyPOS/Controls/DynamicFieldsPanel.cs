using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.Controls
{
    public sealed class DynamicFieldsPanel : UserControl
    {
        private readonly TableLayoutPanel _layout;
        private readonly Dictionary<long, Control> _inputs = new Dictionary<long, Control>();

        public DynamicFieldsPanel()
        {
            RightToLeft = RightToLeft.Yes;
            DoubleBuffered = true;
            AutoSize = true;
            AutoScroll = true;
            Font = new Font("Segoe UI", 10.5F, FontStyle.Regular);

            _layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 2,
                RightToLeft = RightToLeft.Yes
            };
            _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35F));
            _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65F));
            Controls.Add(_layout);
        }

        public void LoadFields(CustomFieldRepository repo, string entityType, long? recordId = null)
        {
            _layout.SuspendLayout();
            _layout.Controls.Clear();
            _layout.RowStyles.Clear();
            _inputs.Clear();

            var defs = repo.GetFields(entityType, visibleOnly: true);
            var values = recordId.HasValue && recordId.Value > 0
                ? repo.GetValues(entityType, recordId.Value)
                : new Dictionary<long, string>();

            _layout.RowCount = defs.Count;
            for (int i = 0; i < defs.Count; i++)
            {
                var def = defs[i];
                _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

                var lbl = new Label
                {
                    Text = def.FieldLabelAr + ":",
                    AutoSize = true,
                    Anchor = AnchorStyles.Right,
                    Margin = new Padding(4, 6, 4, 6)
                };

                string existing = values.ContainsKey(def.FieldId) ? values[def.FieldId] : "";
                Control input;

                switch (def.FieldType)
                {
                    case "NUMBER":
                        var num = new NumericUpDown
                        {
                            DecimalPlaces = 2,
                            Maximum = 1000000,
                            Minimum = -1000000,
                            Dock = DockStyle.Fill,
                            RightToLeft = RightToLeft.No
                        };
                        if (decimal.TryParse(existing, out decimal dVal))
                            num.Value = dVal;
                        input = num;
                        break;

                    case "YES_NO":
                        var chk = new CheckBox
                        {
                            Text = "نعم",
                            Checked = existing == "1" || existing.Equals("true", StringComparison.OrdinalIgnoreCase) || existing == "نعم",
                            AutoSize = true
                        };
                        input = chk;
                        break;

                    case "DROPDOWN":
                        var cmb = new ComboBox
                        {
                            DropDownStyle = ComboBoxStyle.DropDownList,
                            Dock = DockStyle.Fill
                        };
                        if (!string.IsNullOrWhiteSpace(def.DropdownOptions))
                        {
                            foreach (var opt in def.DropdownOptions.Split(new[] { ',', '،' }, StringSplitOptions.RemoveEmptyEntries))
                                cmb.Items.Add(opt.Trim());
                        }
                        if (!string.IsNullOrEmpty(existing) && cmb.Items.Contains(existing))
                            cmb.SelectedItem = existing;
                        else if (cmb.Items.Count > 0)
                            cmb.SelectedIndex = 0;
                        input = cmb;
                        break;

                    default:
                        input = new TextBox { Text = existing, Dock = DockStyle.Fill };
                        break;
                }

                input.Margin = new Padding(4);
                _inputs[def.FieldId] = input;
                _layout.Controls.Add(lbl, 0, i);
                _layout.Controls.Add(input, 1, i);
            }

            _layout.ResumeLayout();
        }

        public Dictionary<long, string> CollectValues()
        {
            var result = new Dictionary<long, string>();
            foreach (var kv in _inputs)
            {
                string val = "";
                if (kv.Value is TextBox tb) val = tb.Text.Trim();
                else if (kv.Value is NumericUpDown nud) val = nud.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                else if (kv.Value is CheckBox chk) val = chk.Checked ? "نعم" : "لا";
                else if (kv.Value is ComboBox cmb) val = cmb.SelectedItem?.ToString() ?? "";
                result[kv.Key] = val;
            }
            return result;
        }
    }
}
