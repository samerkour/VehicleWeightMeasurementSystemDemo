using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace ModernPersianDateTimePicker
{
    /// <summary>Popup month calendar. Saturday is the first weekday.</summary>
    public sealed class PersianCalendarPopup : Form
    {
        private readonly TableLayoutPanel _grid = new TableLayoutPanel();
        private readonly Label _monthLabel = new Label();
        private readonly Button _previous = new Button();
        private readonly Button _next = new Button();
        private readonly Button _today = new Button();
        private readonly Button _clear = new Button();
        private DateTime _selected;
        private DateTime _displayMonth;
        private bool _allowClear;

        public event Action<DateTime?> DateSelected;
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public DateTime SelectedDate { get => _selected; set { _selected = value.Date; _displayMonth = new DateTime(value.Year, value.Month, 1); RenderCalendar(); } }
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool AllowClear { get => _allowClear; set { _allowClear = value; _clear.Visible = value; } }

        public PersianCalendarPopup()
        {
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false; MinimizeBox = false; MaximizeBox = false;
            Width = 380; Height = 420; BackColor = Color.White;
            RightToLeft = RightToLeft.Yes; RightToLeftLayout = true;
            BuildLayout();
            _displayMonth = DateTime.Today;
            RenderCalendar();
        }

        private void BuildLayout()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Padding = new Padding(10), BackColor = Color.White };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42));
            StyleButton(_previous, "›"); StyleButton(_next, "‹");
            _monthLabel.Dock = DockStyle.Fill; _monthLabel.TextAlign = ContentAlignment.MiddleCenter;
            _monthLabel.Font = new Font("Segoe UI", 10.5F, FontStyle.Bold);
            _previous.Click += (s, e) => { _displayMonth = _displayMonth.AddMonths(-1); RenderCalendar(); };
            _next.Click += (s, e) => { _displayMonth = _displayMonth.AddMonths(1); RenderCalendar(); };
            header.Controls.Add(_previous, 0, 0); header.Controls.Add(_monthLabel, 1, 0); header.Controls.Add(_next, 2, 0);
            _grid.Dock = DockStyle.Fill; _grid.ColumnCount = 7; _grid.RowCount = 7;
            _grid.Padding = new Padding(0, 4, 0, 4);
            for (int i = 0; i < 7; i++) _grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 7));
            for (int i = 0; i < 7; i++) _grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / 7));
            var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            StyleButton(_today, "امروز"); StyleButton(_clear, "پاک کردن");
            _today.Width = 90; _clear.Width = 90; _clear.Visible = false;
            _today.Click += (s, e) => SelectDate(DateTime.Today);
            _clear.Click += (s, e) => { DateSelected?.Invoke(null); Close(); };
            footer.Controls.Add(_today); footer.Controls.Add(_clear);
            root.Controls.Add(header, 0, 0); root.Controls.Add(_grid, 0, 1); root.Controls.Add(footer, 0, 2);
            Controls.Add(root);
        }

        private static void StyleButton(Button b, string text)
        {
            b.Text = text; b.Dock = DockStyle.Fill; b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(225, 229, 235);
            b.BackColor = Color.White; b.Font = new Font("Segoe UI", 9F);
            b.Cursor = Cursors.Hand;
        }

        private void RenderCalendar()
        {
            _grid.SuspendLayout(); _grid.Controls.Clear();
            int py = PersianDateConverter.GetYear(_displayMonth);
            int pm = PersianDateConverter.GetMonth(_displayMonth);
            _monthLabel.Text = PersianDateConverter.GetMonthName(pm) + " " + PersianDateConverter.Digits(py.ToString(CultureInfo.InvariantCulture), true);

            string[] weekdays = { "ش", "ی", "د", "س", "چ", "پ", "ج" };
            for (int col = 0; col < 7; col++)
            {
                var label = new Label { Text = weekdays[col], Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.Gray, Font = new Font("Segoe UI", 9F, FontStyle.Bold) };
                _grid.Controls.Add(label, col, 0);
            }

            DateTime first = PersianDateConverter.ToGregorian(py, pm, 1);
            int offset = ((int)first.DayOfWeek + 1) % 7; // Saturday=0
            int days = PersianDateConverter.DaysInMonth(py, pm);
            for (int day = 1; day <= days; day++)
            {
                int index = offset + day - 1;
                var date = PersianDateConverter.ToGregorian(py, pm, day);
                var button = new Button
                {
                    Text = PersianDateConverter.Digits(day.ToString(CultureInfo.InvariantCulture), true),
                    Dock = DockStyle.Fill, Margin = new Padding(2), FlatStyle = FlatStyle.Flat,
                    BackColor = date.Date == _selected.Date ? Color.FromArgb(37, 99, 235) : Color.White,
                    ForeColor = date.Date == _selected.Date ? Color.White : Color.FromArgb(35, 42, 52),
                    FlatAppearance = { BorderColor = Color.FromArgb(235, 238, 242) },
                    Font = new Font("Segoe UI", 11F), Cursor = Cursors.Hand, Tag = date,
                    AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Padding = Padding.Empty
                };
                button.Click += (s, e) => SelectDate((DateTime)((Button)s).Tag);
                _grid.Controls.Add(button, index % 7, 1 + index / 7);
            }
            _grid.ResumeLayout();
        }

        private void SelectDate(DateTime date)
        {
            DateSelected?.Invoke(date.Date);
            Close();
        }
    }
}
