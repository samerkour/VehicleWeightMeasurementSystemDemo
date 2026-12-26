using System;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace ModernPersianDateTimePicker
{
    /// <summary>
    /// Reusable modern Jalali date/time selector. Value is always a Gregorian DateTime.
    /// The date part is split into editable year, month and day sections while the
    /// calendar popup remains available from the calendar button.
    /// </summary>
    [DefaultEvent(nameof(ValueChanged))]
    [DefaultProperty(nameof(Value))]
    public sealed class ModernPersianDateTimePicker : UserControl
    {
        private readonly TableLayoutPanel _rootLayout = new TableLayoutPanel();
        private readonly Panel _datePanel = new Panel();
        private readonly TextBox _yearBox = new TextBox();
        private readonly TextBox _monthBox = new TextBox();
        private readonly TextBox _dayBox = new TextBox();
        private readonly Label _dateSep1 = new Label();
        private readonly Label _dateSep2 = new Label();
        private readonly Button _calendarButton = new Button();
        private readonly PersianTimePicker _timePicker = new PersianTimePicker();
        private DateTime _value = DateTime.Now;
        private DateTime _editStartValue = DateTime.Now;
        private DateTime _minDate = new DateTime(1900, 1, 1);
        private DateTime _maxDate = new DateTime(2100, 12, 31, 23, 59, 59);
        private bool _showTime = true;
        private bool _showSeconds;
        private bool _persianDigits = true;
        private bool _readOnly;
        private bool _initialized;
        private bool _updatingDisplay;
        private bool _editingDate;
        private PersianCalendarPopup _popup;

        public event EventHandler ValueChanged;

        public ModernPersianDateTimePicker()
        {
            Height = 38; Width = 280; MinimumSize = new Size(180, 36);
            BackColor = Color.White; Font = new Font("Segoe UI", 9.5F);
            RightToLeft = RightToLeft.Yes;
            BuildControl();
            _timePicker.ValueChanged += (s, e) =>
            {
                if (_showTime)
                {
                    _value = _value.Date.Add(_timePicker.Value);
                    RaiseValueChanged();
                    UpdateDisplay();
                }
            };
            _editStartValue = _value;
            UpdateDisplay();
        }

        private void BuildControl()
        {
            _rootLayout.Dock = DockStyle.Fill;
            _rootLayout.ColumnCount = 3;
            _rootLayout.RowCount = 1;
            _rootLayout.BackColor = Color.White;
            _rootLayout.Padding = new Padding(1);
            _rootLayout.RightToLeft = RightToLeft.Yes;
            _rootLayout.ColumnStyles.Clear();
            _rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
            _rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
            _rootLayout.RowStyles.Clear();
            _rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _datePanel.Dock = DockStyle.Fill;
            _datePanel.BackColor = Color.White;
            _datePanel.Margin = Padding.Empty;
            _datePanel.Padding = Padding.Empty;
            _datePanel.RightToLeft = RightToLeft.Yes;

            // Visual left-to-right order matches the existing numeric date display:
            // year / month / day. The day box is deliberately wider so two-digit
            // Persian/Jalali days are never clipped.
            ConfigureDateBox(_yearBox, "txtDateYear", 0);
            ConfigureDateBox(_monthBox, "txtDateMonth", 1);
            ConfigureDateBox(_dayBox, "txtDateDay", 2);
            ConfigureDateSeparator(_dateSep1, "lblDateSep1");
            ConfigureDateSeparator(_dateSep2, "lblDateSep2");
            _datePanel.Controls.Add(_yearBox);
            _datePanel.Controls.Add(_dateSep1);
            _datePanel.Controls.Add(_monthBox);
            _datePanel.Controls.Add(_dateSep2);
            _datePanel.Controls.Add(_dayBox);
            _datePanel.Resize += (s, e) => LayoutDatePanel();

            _calendarButton.Text = "▦"; _calendarButton.Dock = DockStyle.Fill;
            _calendarButton.FlatStyle = FlatStyle.Flat; _calendarButton.FlatAppearance.BorderSize = 0;
            _calendarButton.BackColor = Color.FromArgb(243, 246, 250); _calendarButton.Font = new Font("Segoe UI", 13F);
            _calendarButton.Cursor = Cursors.Hand;
            _calendarButton.Click += (s, e) => ShowCalendar();
            _timePicker.Dock = DockStyle.Fill;
            _timePicker.Margin = new Padding(2, 1, 2, 1);
            _rootLayout.Controls.Add(_datePanel, 0, 0);
            _rootLayout.Controls.Add(_timePicker, 1, 0);
            _rootLayout.Controls.Add(_calendarButton, 2, 0);
            Controls.Add(_rootLayout);
            _timePicker.Visible = _showTime;
            Resize += (s, e) => PositionTimePicker();
            _initialized = true;
            UpdateLayoutColumns();
            LayoutDatePanel();
        }

        private void ConfigureDateBox(TextBox box, string name, int tabIndex)
        {
            box.Name = name;
            box.AutoSize = false;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Color.White;
            box.ForeColor = Color.FromArgb(20, 24, 31);
            box.TextAlign = HorizontalAlignment.Center;
            box.Font = Font;
            box.RightToLeft = RightToLeft.Yes;
            box.TabIndex = tabIndex;
            box.Margin = Padding.Empty;
            box.Padding = Padding.Empty;
            box.Cursor = Cursors.IBeam;
            box.KeyPress += DateBox_KeyPress;
            box.KeyDown += DateBox_KeyDown;
            box.TextChanged += DateBox_TextChanged;
            box.Enter += (s, e) =>
            {
                if (!_readOnly)
                {
                    box.SelectAll();
                }
            };
            box.Click += (s, e) =>
            {
                if (!_readOnly)
                {
                    box.SelectAll();
                }
            };
            box.Leave += DateBox_Leave;
        }

        private void ConfigureDateSeparator(Label label, string name)
        {
            label.Name = name;
            label.Text = "/";
            label.AutoSize = false;
            label.TextAlign = ContentAlignment.MiddleCenter;
            label.ForeColor = Color.FromArgb(100, 116, 139);
            label.BackColor = Color.White;
            label.Font = Font;
            label.Margin = Padding.Empty;
            label.Padding = Padding.Empty;
            label.TabStop = false;
        }

        private void PositionTimePicker()
        {
            if (!_initialized)
                return;

            _timePicker.Visible = _showTime;
            _timePicker.ShowSeconds = _showSeconds;
            UpdateLayoutColumns();
            LayoutDatePanel();
        }

        private void UpdateLayoutColumns()
        {
            if (!_initialized || _rootLayout.ColumnStyles.Count < 3)
                return;

            int timeWidth = !_showTime ? 0 : (_showSeconds ? 160 : 116);
            if ((int)_rootLayout.ColumnStyles[1].Width != timeWidth)
                _rootLayout.ColumnStyles[1].Width = timeWidth;
            if ((int)_rootLayout.ColumnStyles[2].Width != 40)
                _rootLayout.ColumnStyles[2].Width = 40;
        }

        private void LayoutDatePanel()
        {
            if (!_initialized || _datePanel == null)
                return;

            int panelWidth = _datePanel.ClientSize.Width;
            int panelHeight = _datePanel.ClientSize.Height;
            if (panelWidth <= 0 || panelHeight <= 0)
                return;

            float scale = Math.Max(0.85f, Math.Min(1.75f, DeviceDpi / 96f));
            int top = Math.Max(1, (int)Math.Round(2 * scale));
            int height = Math.Max(18, panelHeight - (top * 2));
            int gap = Math.Max(1, (int)Math.Round(2 * scale));
            int sepWidth = Math.Max(4, (int)Math.Round(6 * scale));

            Size twoDigits = MeasureText("00");
            Size twoDigitsPersian = MeasureText("\u06F0\u06F0");
            Size fourDigits = MeasureText("0000");
            Size fourDigitsPersian = MeasureText("\u06F0\u06F0\u06F0\u06F0");
            int twoDigitWidth = Math.Max(twoDigits.Width, twoDigitsPersian.Width);
            int fourDigitWidth = Math.Max(fourDigits.Width, fourDigitsPersian.Width);

            int dayWidth = Math.Max((int)Math.Round(42 * scale), twoDigitWidth + (int)Math.Round(14 * scale));
            int monthWidth = Math.Max((int)Math.Round(34 * scale), twoDigitWidth + (int)Math.Round(10 * scale));
            int yearWidth = Math.Max((int)Math.Round(58 * scale), fourDigitWidth + (int)Math.Round(14 * scale));

            int available = Math.Max(1, panelWidth - 4);
            int total = yearWidth + sepWidth + monthWidth + sepWidth + dayWidth + (gap * 4);
            if (total > available)
            {
                // Compact the gaps/separators first, then shrink the year/month
                // boxes. The day box keeps enough room for a full two-digit day.
                gap = 0;
                sepWidth = Math.Max(2, sepWidth / 2);
                total = yearWidth + sepWidth + monthWidth + sepWidth + dayWidth;
                if (total > available)
                {
                    int minYear = Math.Max((int)Math.Round(34 * scale), fourDigitWidth + 6);
                    int minMonth = Math.Max((int)Math.Round(28 * scale), twoDigitWidth + 6);
                    int minDay = Math.Max((int)Math.Round(38 * scale), twoDigitWidth + 8);

                    int excess = total - available;
                    int reduce = Math.Min(excess, Math.Max(0, yearWidth - minYear));
                    yearWidth -= reduce; excess -= reduce;
                    reduce = Math.Min(excess, Math.Max(0, monthWidth - minMonth));
                    monthWidth -= reduce; excess -= reduce;
                    reduce = Math.Min(excess, Math.Max(0, dayWidth - minDay));
                    dayWidth -= reduce;
                    total = yearWidth + sepWidth + monthWidth + sepWidth + dayWidth;
                }
            }

            int x = Math.Max(0, (panelWidth - total) / 2);
            Place(_yearBox, ref x, top, yearWidth, height);
            x += gap;
            Place(_dateSep1, ref x, top, sepWidth, height);
            x += gap;
            Place(_monthBox, ref x, top, monthWidth, height);
            x += gap;
            Place(_dateSep2, ref x, top, sepWidth, height);
            x += gap;
            Place(_dayBox, ref x, top, dayWidth, height);
        }

        private Size MeasureText(string text)
        {
            return TextRenderer.MeasureText(
                text,
                Font,
                new Size(1000, 100),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }

        private static void Place(Control control, ref int x, int y, int width, int height)
        {
            control.Bounds = new Rectangle(x, y, Math.Max(1, width), Math.Max(1, height));
            x += Math.Max(1, width);
        }

        private void ShowCalendar()
        {
            if (_readOnly || !Enabled) return;
            FinalizeManualEdit();
            if (_popup != null && !_popup.IsDisposed) { _popup.Close(); _popup.Dispose(); }
            _popup = new PersianCalendarPopup { SelectedDate = _value.Date, AllowClear = true };
            _popup.DateSelected += (date) =>
            {
                if (date.HasValue)
                {
                    DateTime next = date.Value.Date.Add(_showTime ? _value.TimeOfDay : TimeSpan.Zero);
                    SetValueInternal(next, true);
                }
            };
            Point screen = PointToScreen(new Point(0, Height));
            Rectangle working = Screen.FromControl(this).WorkingArea;
            if (screen.Y + _popup.Height > working.Bottom) screen.Y = PointToScreen(Point.Empty).Y - _popup.Height;
            if (screen.X + _popup.Width > working.Right) screen.X = working.Right - _popup.Width;
            if (screen.X < working.Left) screen.X = working.Left;
            _popup.Location = screen;
            _popup.Show(this);
        }

        private void SetValueInternal(DateTime value, bool notify)
        {
            if (value < _minDate || value > _maxDate)
                throw new ArgumentOutOfRangeException(nameof(value), "Value is outside MinDate and MaxDate.");
            _editingDate = false;
            ApplyDateValue(value, true, notify);
            _editStartValue = _value;
        }

        private void ApplyDateValue(DateTime value, bool updateDisplay, bool notify)
        {
            bool changed = _value != value;
            _value = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
            _timePicker.Value = _value.TimeOfDay;
            if (updateDisplay)
                UpdateDisplay();
            if (changed && notify)
                RaiseValueChanged();
        }

        private void RaiseValueChanged() => ValueChanged?.Invoke(this, EventArgs.Empty);

        private void UpdateDisplay()
        {
            if (!_initialized)
                return;

            var p = PersianDateConverter.FromGregorian(_value);
            string year = FormatComponent(p.Year, 4);
            string month = FormatComponent(p.Month, 2);
            string day = FormatComponent(p.Day, 2);

            _updatingDisplay = true;
            try
            {
                if (_yearBox.Text != year) _yearBox.Text = year;
                if (_monthBox.Text != month) _monthBox.Text = month;
                if (_dayBox.Text != day) _dayBox.Text = day;
            }
            finally
            {
                _updatingDisplay = false;
            }
        }

        private string FormatComponent(int value, int digits)
        {
            string ascii = value.ToString("D" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            return PersianDateConverter.Digits(ascii, _persianDigits);
        }

        private void DateBox_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (_readOnly)
            {
                e.Handled = true;
                return;
            }

            if (char.IsControl(e.KeyChar))
                return;

            if (!IsDigitChar(e.KeyChar))
            {
                e.Handled = true;
                return;
            }

            var box = (TextBox)sender;
            int maxLength = box == _yearBox ? 4 : 2;
            if (box.SelectionLength == 0 && ExtractAsciiDigits(box.Text).Length >= maxLength)
            {
                e.Handled = true;
                return;
            }

            char ascii = ToAsciiDigit(e.KeyChar);
            e.KeyChar = _persianDigits
                ? (char)('\u06F0' + (ascii - '0'))
                : ascii;
        }

        private void DateBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (_readOnly)
                return;

            var box = (TextBox)sender;
            if (e.KeyCode == Keys.Enter)
            {
                FinalizeManualEdit();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }

            if (e.KeyCode == Keys.Escape)
            {
                CancelManualEdit();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }

            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                AdjustDateSection(box, e.KeyCode == Keys.Up ? 1 : -1);
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }

            if (e.KeyCode == Keys.Left)
            {
                TextBox next = box == _dayBox ? _monthBox : (box == _monthBox ? _yearBox : null);
                if (next != null)
                {
                    FocusDateBox(next);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                return;
            }

            if (e.KeyCode == Keys.Right)
            {
                TextBox next = box == _yearBox ? _monthBox : (box == _monthBox ? _dayBox : null);
                if (next != null)
                {
                    FocusDateBox(next);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            }
        }

        private static void FocusDateBox(TextBox box)
        {
            box.Focus();
            box.SelectAll();
        }

        private void DateBox_TextChanged(object sender, EventArgs e)
        {
            if (_updatingDisplay)
                return;

            if (_readOnly)
            {
                UpdateDisplay();
                return;
            }

            var box = (TextBox)sender;
            string raw = box.Text ?? string.Empty;
            bool hasNonDigit = false;
            for (int i = 0; i < raw.Length; i++)
            {
                if (!IsDigitChar(raw[i]))
                {
                    hasNonDigit = true;
                    break;
                }
            }

            if (hasNonDigit)
            {
                if (TryApplyFullDateText(raw))
                    return;
                RestoreBoxFromValue(box);
                return;
            }

            if (!_editingDate)
            {
                _editingDate = true;
                _editStartValue = _value;
            }

            int maxLength = box == _yearBox ? 4 : 2;
            string digits = ExtractAsciiDigits(raw);
            if (digits.Length > maxLength)
                digits = digits.Substring(0, maxLength);

            string formatted = PersianDateConverter.Digits(digits, _persianDigits);
            if (!string.Equals(formatted, raw, StringComparison.Ordinal))
            {
                int caret = box.SelectionStart;
                int digitsBefore = CountDigitsBefore(raw, caret);
                if (digitsBefore > maxLength)
                    digitsBefore = maxLength;

                _updatingDisplay = true;
                try
                {
                    box.Text = formatted;
                    box.SelectionStart = Math.Min(digitsBefore, formatted.Length);
                    box.SelectionLength = 0;
                }
                finally
                {
                    _updatingDisplay = false;
                }
            }

            ApplyManualDate(false, false);
        }

        private bool TryApplyFullDateText(string raw)
        {
            if (!PersianDateConverter.TryParse(raw, out DateTime parsed))
                return false;

            DateTime next = parsed.Date.Add(_showTime ? _value.TimeOfDay : TimeSpan.Zero);
            if (next < _minDate || next > _maxDate)
                return false;

            SetValueInternal(next, true);
            return true;
        }

        private void RestoreBoxFromValue(TextBox box)
        {
            var p = PersianDateConverter.FromGregorian(_value);
            string text = box == _yearBox
                ? FormatComponent(p.Year, 4)
                : (box == _monthBox ? FormatComponent(p.Month, 2) : FormatComponent(p.Day, 2));

            _updatingDisplay = true;
            try
            {
                box.Text = text;
            }
            finally
            {
                _updatingDisplay = false;
            }
        }

        private void DateBox_Leave(object sender, EventArgs e)
        {
            if (_readOnly || !_initialized || IsDisposed)
                return;

            if (!IsHandleCreated)
            {
                FinalizeManualEdit();
                return;
            }

            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (IsDisposed || !IsHandleCreated)
                        return;
                    if (!_datePanel.ContainsFocus)
                        FinalizeManualEdit();
                }));
            }
            catch (InvalidOperationException)
            {
                // Handle can disappear while the host form is closing.
            }
        }

        private void FinalizeManualEdit()
        {
            if (!_editingDate)
                return;

            ApplyManualDate(true, true);
            _editingDate = false;
            _editStartValue = _value;
        }

        private void CancelManualEdit()
        {
            if (_editingDate)
            {
                ApplyDateValue(_editStartValue, true, true);
                _editingDate = false;
                _editStartValue = _value;
            }
            else
            {
                UpdateDisplay();
            }
        }

        private void ApplyManualDate(bool normalizeDisplay, bool revertOnInvalid)
        {
            if (_updatingDisplay)
                return;

            if (!TryReadManualDate(out DateTime date))
            {
                RevertIntermediateManualValue();
                if (revertOnInvalid)
                    UpdateDisplay();
                return;
            }

            DateTime next = date.Date.Add(_showTime ? _value.TimeOfDay : TimeSpan.Zero);
            if (next < _minDate || next > _maxDate)
            {
                RevertIntermediateManualValue();
                if (revertOnInvalid)
                    UpdateDisplay();
                return;
            }

            ApplyDateValue(next, normalizeDisplay, true);
        }

        private void RevertIntermediateManualValue()
        {
            if (!_editingDate)
                return;
            if (_value == _editStartValue)
                return;

            ApplyDateValue(_editStartValue, false, true);
        }

        private bool TryReadManualDate(out DateTime date)
        {
            date = default(DateTime);

            string yearDigits = ExtractAsciiDigits(_yearBox.Text);
            string monthDigits = ExtractAsciiDigits(_monthBox.Text);
            string dayDigits = ExtractAsciiDigits(_dayBox.Text);

            if (yearDigits.Length != 4 ||
                monthDigits.Length == 0 || monthDigits.Length > 2 ||
                dayDigits.Length == 0 || dayDigits.Length > 2)
            {
                return false;
            }

            if (!int.TryParse(yearDigits, NumberStyles.None, CultureInfo.InvariantCulture, out int year) ||
                !int.TryParse(monthDigits, NumberStyles.None, CultureInfo.InvariantCulture, out int month) ||
                !int.TryParse(dayDigits, NumberStyles.None, CultureInfo.InvariantCulture, out int day))
            {
                return false;
            }

            if (year < 1 || month < 1 || month > 12)
                return false;

            int daysInMonth;
            try
            {
                daysInMonth = PersianDateConverter.DaysInMonth(year, month);
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }

            if (day < 1 || day > daysInMonth)
                return false;

            try
            {
                date = PersianDateConverter.ToGregorian(year, month, day);
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }

        private void AdjustDateSection(TextBox box, int delta)
        {
            if (!_editingDate)
            {
                _editingDate = true;
                _editStartValue = _value;
            }

            var current = PersianDateConverter.FromGregorian(_value);
            int year = ParseBoxValue(_yearBox, current.Year);
            int month = ParseBoxValue(_monthBox, current.Month);
            int day = ParseBoxValue(_dayBox, current.Day);

            if (year < 1 || year > 9378)
                year = current.Year;
            if (month < 1 || month > 12)
                month = current.Month;

            int daysInMonth;
            try
            {
                daysInMonth = PersianDateConverter.DaysInMonth(year, month);
            }
            catch (ArgumentOutOfRangeException)
            {
                year = current.Year;
                month = current.Month;
                daysInMonth = PersianDateConverter.DaysInMonth(year, month);
            }

            if (day < 1 || day > daysInMonth)
                day = Math.Min(Math.Max(current.Day, 1), daysInMonth);

            if (box == _dayBox)
            {
                day += delta;
                while (day > daysInMonth) day -= daysInMonth;
                while (day < 1) day += daysInMonth;
            }
            else if (box == _monthBox)
            {
                month += delta;
                while (month > 12) month -= 12;
                while (month < 1) month += 12;
                daysInMonth = PersianDateConverter.DaysInMonth(year, month);
                if (day > daysInMonth)
                    day = daysInMonth;
            }
            else if (box == _yearBox)
            {
                year += delta;
                if (year < 1) year = 1;
                if (year > 9378) year = 9378;
                try
                {
                    daysInMonth = PersianDateConverter.DaysInMonth(year, month);
                }
                catch (ArgumentOutOfRangeException)
                {
                    return;
                }
                if (day > daysInMonth)
                    day = daysInMonth;
            }

            _updatingDisplay = true;
            try
            {
                _yearBox.Text = FormatComponent(year, 4);
                _monthBox.Text = FormatComponent(month, 2);
                _dayBox.Text = FormatComponent(day, 2);
            }
            finally
            {
                _updatingDisplay = false;
            }

            ApplyManualDate(true, true);
            _editingDate = false;
            _editStartValue = _value;
        }

        private static int ParseBoxValue(TextBox box, int fallback)
        {
            if (box == null)
                return fallback;
            string digits = ExtractAsciiDigits(box.Text);
            if (box.Name == "txtDateYear" && digits.Length != 4)
                return fallback;
            if (digits.Length == 0)
                return fallback;
            return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
                ? value
                : fallback;
        }

        private static bool IsDigitChar(char c)
        {
            return (c >= '0' && c <= '9') ||
                   (c >= '\u06F0' && c <= '\u06F9') ||
                   (c >= '\u0660' && c <= '\u0669');
        }

        private static char ToAsciiDigit(char c)
        {
            if (c >= '0' && c <= '9')
                return c;
            if (c >= '\u06F0' && c <= '\u06F9')
                return (char)('0' + (c - '\u06F0'));
            return (char)('0' + (c - '\u0660'));
        }

        private static string ExtractAsciiDigits(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            string normalized = PersianDateConverter.NormalizeDigits(text);
            var sb = new StringBuilder(normalized.Length);
            for (int i = 0; i < normalized.Length; i++)
            {
                char c = normalized[i];
                if (c >= '0' && c <= '9')
                    sb.Append(c);
            }
            return sb.ToString();
        }

        private static int CountDigitsBefore(string text, int caret)
        {
            int count = 0;
            int limit = Math.Min(Math.Max(caret, 0), text.Length);
            for (int i = 0; i < limit; i++)
            {
                if (IsDigitChar(text[i]))
                    count++;
            }
            return count;
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            if (!_initialized)
                return;

            _yearBox.Font = Font;
            _monthBox.Font = Font;
            _dayBox.Font = Font;
            _dateSep1.Font = Font;
            _dateSep2.Font = Font;
            LayoutDatePanel();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (_initialized)
            {
                UpdateLayoutColumns();
                LayoutDatePanel();
            }
        }

        [Category("Data")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public DateTime Value
        {
            get => _value;
            set => SetValueInternal(value, true);
        }

        [Browsable(false)]
        public string PersianDate => PersianDateConverter.FormatDate(_value, _persianDigits);

        [Browsable(false)]
        public string PersianDateTime => PersianDateConverter.FormatDateTime(_value, _persianDigits, _showSeconds);

        [Category("Appearance")]
        [DefaultValue(true)]
        public bool ShowTime
        {
            get => _showTime;
            set
            {
                _showTime = value;
                PositionTimePicker(); UpdateDisplay();
                Height = value ? 40 : 38;
            }
        }

        [Category("Appearance")]
        [DefaultValue(false)]
        public bool ShowSeconds
        {
            get => _showSeconds;
            set { _showSeconds = value; PositionTimePicker(); UpdateDisplay(); }
        }

        [Category("Appearance")]
        [DefaultValue(true)]
        public bool UsePersianDigits
        {
            get => _persianDigits;
            set { _persianDigits = value; UpdateDisplay(); }
        }

        [Category("Behavior")]
        [DefaultValue(false)]
        public bool ReadOnly
        {
            get => _readOnly;
            set
            {
                _readOnly = value;
                _yearBox.ReadOnly = value;
                _monthBox.ReadOnly = value;
                _dayBox.ReadOnly = value;
                _calendarButton.Enabled = !value;
                _timePicker.Enabled = !value;
            }
        }

        [Category("Behavior")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public DateTime MinDate
        {
            get => _minDate;
            set { if (value > _maxDate) throw new ArgumentException("MinDate cannot exceed MaxDate."); _minDate = value; if (_value < value) Value = value; }
        }

        [Category("Behavior")]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Visible)]
        public DateTime MaxDate
        {
            get => _maxDate;
            set { if (value < _minDate) throw new ArgumentException("MaxDate cannot be earlier than MinDate."); _maxDate = value; if (_value > value) Value = value; }
        }

        public void SetPersianDate(string date)
        {
            if (!PersianDateConverter.TryParse(date, out DateTime parsed))
                throw new FormatException("Invalid Jalali date. Expected yyyy/MM/dd.");
            Value = parsed.Date.Add(_value.TimeOfDay);
        }

        public void SetPersianDateTime(string dateTime)
        {
            if (!PersianDateConverter.TryParse(dateTime, out DateTime parsed))
                throw new FormatException("Invalid Jalali date/time. Expected yyyy/MM/dd HH:mm[:ss].");
            Value = parsed;
        }
    }
}
