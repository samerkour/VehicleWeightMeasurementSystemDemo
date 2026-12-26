using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ModernPersianDateTimePicker
{
    /// <summary>Compact 24-hour time editor with optional seconds.</summary>
    public sealed class PersianTimePicker : UserControl
    {
        private readonly NumericUpDown _hour = new NumericUpDown();
        private readonly NumericUpDown _minute = new NumericUpDown();
        private readonly NumericUpDown _second = new NumericUpDown();
        private readonly Label _hourUnit = new Label();
        private readonly Label _minuteUnit = new Label();
        private readonly Label _colon1 = new Label();
        private readonly Label _colon2 = new Label();
        private bool _showSeconds;

        public event EventHandler ValueChanged;

        public PersianTimePicker()
        {
            Height = 34;
            Width = 116;
            BackColor = Color.White;
            RightToLeft = RightToLeft.No;
            FlowLayoutPanel panel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false, Padding = new Padding(2, 2, 2, 2),
                BackColor = Color.White, RightToLeft = RightToLeft.No
            };
            Configure(_hour, 0, 23);
            Configure(_minute, 0, 59);
            Configure(_second, 0, 59);
            ConfigureUnit(_hourUnit, "lblHourUnit", "H");
            ConfigureUnit(_minuteUnit, "lblMinuteUnit", "M");
            ConfigureColon(_colon1);
            ConfigureColon(_colon2);
            panel.Controls.Add(_hour); panel.Controls.Add(_hourUnit); panel.Controls.Add(_colon1);
            panel.Controls.Add(_minute); panel.Controls.Add(_minuteUnit);
            panel.Controls.Add(_colon2); panel.Controls.Add(_second);
            Controls.Add(panel);
            _hour.ValueChanged += Changed; _minute.ValueChanged += Changed; _second.ValueChanged += Changed;
            ShowSeconds = false;
        }

        private static void Configure(NumericUpDown control, int min, int max)
        {
            control.Minimum = min; control.Maximum = max; control.Width = 38;
            control.Height = 26; control.Font = new Font("Segoe UI", 9F);
            control.TextAlign = HorizontalAlignment.Center;
            control.BorderStyle = BorderStyle.FixedSingle;
            control.Margin = new Padding(0, 1, 0, 1);
        }
        private static void ConfigureUnit(Label label, string name, string text)
        {
            label.Name = name; label.Text = text; label.AutoSize = false;
            label.Width = 11; label.Height = 25;
            label.TextAlign = ContentAlignment.MiddleCenter;
            label.ForeColor = Color.FromArgb(100, 116, 139);
            label.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
            label.Margin = new Padding(1, 0, 1, 0);
        }
        private static void ConfigureColon(Label label)
        {
            label.Text = ":"; label.AutoSize = false; label.Width = 5; label.Height = 25;
            label.TextAlign = ContentAlignment.MiddleCenter;
            label.ForeColor = Color.FromArgb(100, 116, 139);
            label.Margin = Padding.Empty;
        }
        private void Changed(object sender, EventArgs e) { ValueChanged?.Invoke(this, EventArgs.Empty); }

        [DefaultValue(false)]
        public bool ShowSeconds
        {
            get => _showSeconds;
            set { _showSeconds = value; _second.Visible = value; _colon2.Visible = value; Width = value ? 160 : 116; }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public TimeSpan Value
        {
            get => new TimeSpan((int)_hour.Value, (int)_minute.Value, ShowSeconds ? (int)_second.Value : 0);
            set
            {
                _hour.Value = Math.Max(0, Math.Min(23, value.Hours));
                _minute.Value = Math.Max(0, Math.Min(59, value.Minutes));
                _second.Value = Math.Max(0, Math.Min(59, value.Seconds));
            }
        }

        public void SetTime(int hour, int minute, int second = 0)
        {
            Value = new TimeSpan(hour, minute, second);
        }
    }
}
