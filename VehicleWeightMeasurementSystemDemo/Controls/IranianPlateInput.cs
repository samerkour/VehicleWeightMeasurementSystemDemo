using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using VehicleWeightMeasurementSystemDemo.Theming;

namespace VehicleWeightMeasurementSystemDemo.Controls
{
    /// <summary>
    /// Reusable segmented input styled as an Iranian vehicle plate.
    /// The visual layout is always left-to-right:
    /// part3 (2 digits) | letter | part2 (3 digits) | ایران | part1 (2 digits),
    /// regardless of the parent form's RTL settings. The logical value remains
    /// part1 (2 digits) | ایران | part2 (3 digits) | letter | part3 (2 digits).
    /// The Iranian section is green, the Persian letter section is highlighted,
    /// and every section has a visible border. Accepts Persian, Arabic and
    /// English digits, maps Arabic letter variants to Persian, supports
    /// typing/pasting/editing/deleting per section, and exposes the formatted
    /// plate through <see cref="Text"/>.
    /// </summary>
    [DesignerCategory("Code")]
    public class IranianPlateInput : UserControl
    {
        private static readonly Color PlateBackground = Color.White;
        private static readonly Color SectionBorder = Color.FromArgb(100, 116, 139);
        private static readonly Color FocusBorder = Color.FromArgb(22, 163, 74);
        private static readonly Color IranGreen = Color.FromArgb(12, 122, 62);
        private static readonly Color LetterBackground = Color.FromArgb(255, 244, 214);
        private static readonly Color LetterForeground = Color.FromArgb(92, 61, 0);

        private readonly TextBox _part1;
        private readonly TextBox _part2;
        private readonly TextBox _letter;
        private readonly TextBox _part3;
        private readonly Label _sep1;
        private readonly Label _sep2;
        private readonly Label _sep3;
        private readonly Label _sep4;
        private readonly Label _iranLabel;

        private bool _updating;
        private bool _sectionFocused;

        public IranianPlateInput()
        {
            SetStyle(
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.ResizeRedraw,
                true);

            Font = PersianFont.Create(11F, FontStyle.Bold);
            BackColor = PlateBackground;
            BorderStyle = BorderStyle.None;
            RightToLeft = RightToLeft.Yes;
            Padding = new Padding(4);
            MinimumSize = new Size(250, 38);

            _part3 = CreateSectionBox("txtPlatePart3", digitsOnly: true, maxLength: 2, tabIndex: 3);
            _part2 = CreateSectionBox("txtPlatePart2", digitsOnly: true, maxLength: 3, tabIndex: 2);
            _letter = CreateSectionBox("txtPlateLetter", digitsOnly: false, maxLength: 3, tabIndex: 1);
            _part1 = CreateSectionBox("txtPlatePart1", digitsOnly: true, maxLength: 2, tabIndex: 0);

            _letter.BackColor = LetterBackground;
            _letter.ForeColor = LetterForeground;

            _sep1 = CreateSeparatorLabel("lblPlateSep4");
            _sep2 = CreateSeparatorLabel("lblPlateSep3");
            _sep3 = CreateSeparatorLabel("lblPlateSep2");
            _sep4 = CreateSeparatorLabel("lblPlateSep1");

            _iranLabel = new Label
            {
                Name = "lblPlateIran",
                Text = IranianPlateHelper.IranLabel,
                AutoSize = false,
                BorderStyle = BorderStyle.FixedSingle,
                TextAlign = ContentAlignment.MiddleCenter,
                RightToLeft = RightToLeft.Yes,
                ForeColor = Color.White,
                BackColor = IranGreen,
                Font = Font,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };

            Controls.AddRange(new Control[]
            {
                _part1, _sep1, _iranLabel, _sep2, _part2, _sep3, _letter, _sep4, _part3
            });

            Size = new Size(270, 42);
            LayoutChildren();
        }

        /// <summary>
        /// Formatted plate text in the standard left-to-right display format,
        /// e.g. "۶۸ ایران ۱۱۴ ع ۹۸". Partial input returns only populated
        /// sections (with the country section when a leading part exists).
        /// </summary>
        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        [AllowNull]
        public override string Text
        {
            get
            {
                if (_part1 == null || _part2 == null || _letter == null || _part3 == null)
                    return base.Text;

                return IranianPlateHelper.NormalizePlateForDisplay(ReadSections());
            }
            set
            {
                if (_updating || _part1 == null || _part2 == null || _letter == null || _part3 == null)
                    return;

                if (string.IsNullOrWhiteSpace(value))
                {
                    ApplySections(default);
                    return;
                }

                if (IranianPlateHelper.TryParsePlate(value, out PlateSections sections))
                    ApplySections(sections);
                else
                    ApplySections(default);
            }
        }

        /// <summary>Clears all plate sections.</summary>
        public void Clear()
        {
            if (_part1 == null || _part2 == null || _letter == null || _part3 == null)
                return;

            ApplySections(default);
        }

        internal PlateSections ReadSections()
        {
            return new PlateSections(
                IranianPlateHelper.NormalizeToEnglishDigits(_part1.Text),
                IranianPlateHelper.NormalizeToEnglishDigits(_part2.Text),
                IranianPlateHelper.NormalizeLetters(_letter.Text),
                IranianPlateHelper.NormalizeToEnglishDigits(_part3.Text));
        }

        internal void ApplySections(PlateSections sections)
        {
            _updating = true;
            try
            {
                _part1.Text = IranianPlateHelper.ToPersianDigits(sections.Part1);
                _part2.Text = IranianPlateHelper.ToPersianDigits(sections.Part2);
                _letter.Text = IranianPlateHelper.NormalizeLetters(sections.Letter);
                _part3.Text = IranianPlateHelper.ToPersianDigits(sections.Part3);
            }
            finally
            {
                _updating = false;
            }

            OnTextChanged(EventArgs.Empty);
        }

        /// <summary>
        /// Applies clipboard/inserted text to a specific section. A single
        /// section value edits only that section (preserving the rest); a full
        /// plate is parsed and distributed across all sections.
        /// </summary>
        internal void PasteIntoSection(TextBox box, string? rawText)
        {
            if (box == null || string.IsNullOrEmpty(rawText))
                return;

            bool digitsOnly = box != _letter;
            int maxLength = GetMaxLength(box);
            string trimmed = rawText.Trim();

            bool isSingleSection = false;
            string singleValue = string.Empty;

            if (trimmed.Length > 0)
            {
                if (digitsOnly)
                {
                    if (trimmed.All(IranianPlateHelper.IsDigitChar))
                    {
                        singleValue = IranianPlateHelper.ToPersianDigits(trimmed);
                        isSingleSection = singleValue.Length <= maxLength;
                    }
                }
                else
                {
                    if (trimmed.All(c => IranianPlateHelper.IsPersianLetterChar(c)))
                    {
                        singleValue = IranianPlateHelper.NormalizeLetters(trimmed);
                        isSingleSection = singleValue.Length <= maxLength;
                    }
                }
            }

            if (isSingleSection)
            {
                string current = box.Text ?? string.Empty;
                int start = Math.Clamp(box.SelectionStart, 0, current.Length);
                int selectionLength = Math.Clamp(box.SelectionLength, 0, current.Length - start);
                string updated = current.Remove(start, selectionLength).Insert(start, singleValue);
                if (updated.Length > maxLength)
                    updated = updated[..maxLength];

                _updating = true;
                try
                {
                    box.Text = updated;
                    box.SelectionStart = Math.Min(start + singleValue.Length, updated.Length);
                    box.SelectionLength = 0;
                }
                finally
                {
                    _updating = false;
                }

                OnTextChanged(EventArgs.Empty);
                return;
            }

            if (IranianPlateHelper.TryParsePlate(rawText, out PlateSections sections))
                ApplySections(sections);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            ApplySectionFonts();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);

            if (Width < 12 || Height < 12)
                return;

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var outerRect = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            using var path = CreateRoundedRectangle(outerRect, 9);
            using var pen = new Pen(_sectionFocused ? FocusBorder : SectionBorder, _sectionFocused ? 2f : 1.5f);
            e.Graphics.DrawPath(pen, path);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            LayoutChildren();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        private void ApplySectionFonts()
        {
            if (_part1 == null || _part2 == null || _letter == null || _part3 == null || _iranLabel == null)
                return;

            _part1.Font = Font;
            _part2.Font = Font;
            _letter.Font = Font;
            _part3.Font = Font;
            _iranLabel.Font = Font;
        }

        private void LayoutChildren()
        {
            if (_part1 == null || _part2 == null || _letter == null || _part3 == null ||
                _sep1 == null || _sep2 == null || _sep3 == null || _sep4 == null || _iranLabel == null)
            {
                return;
            }

            float scale = Math.Clamp(DeviceDpi / 96f, 0.85f, 1.5f);
            int gap = Math.Max(1, (int)Math.Round(2 * scale));
            int sepWidth = Math.Max(4, (int)Math.Round(6 * scale));
            int iranWidth = Math.Max(42, (int)Math.Round(54 * scale));
            int letterWidth = Math.Max(30, (int)Math.Round(38 * scale));

            int left = Math.Max(2, Padding.Left);
            int right = Math.Max(2, Padding.Right);
            int top = Math.Max(2, Padding.Top);
            int bottom = Math.Max(2, Padding.Bottom);
            int height = Math.Max(22, ClientSize.Height - top - bottom);
            int width = Math.Max(160, ClientSize.Width - left - right);

            // Four digit boxes share the remaining width by their digit counts (2, 3, 2).
            // Eight gaps surround the four separator marks.
            int fixedWidth = iranWidth + letterWidth + (sepWidth * 4) + (gap * 8);
            int digitTotal = width - fixedWidth;
            if (digitTotal < 36)
            {
                int minimumDigitTotal = 36;
                int overflow = minimumDigitTotal - digitTotal;
                int adjustable = iranWidth + letterWidth;
                if (adjustable > overflow)
                {
                    int newIranWidth = Math.Max(36, iranWidth - overflow / 2);
                    int newLetterWidth = Math.Max(26, letterWidth - (overflow - (iranWidth - newIranWidth)));
                    iranWidth = newIranWidth;
                    letterWidth = newLetterWidth;
                }

                digitTotal = Math.Max(24, width - iranWidth - letterWidth - (sepWidth * 4) - (gap * 8));
            }

            int part1Width = (int)Math.Round(digitTotal * 2.0 / 7.0);
            int part2Width = (int)Math.Round(digitTotal * 3.0 / 7.0);
            int part3Width = Math.Max(1, digitTotal - part1Width - part2Width);

            // Explicit physical left-to-right placement. This order is
            // independent of the control's or parent's RightToLeft setting:
            // part3 | letter | part2 | ایران | part1.
            int x = left;
            Place(_part3, ref x, top, part3Width, height);
            x += gap;
            Place(_sep4, ref x, top, sepWidth, height);
            x += gap;
            Place(_letter, ref x, top, letterWidth, height);
            x += gap;
            Place(_sep3, ref x, top, sepWidth, height);
            x += gap;
            Place(_part2, ref x, top, part2Width, height);
            x += gap;
            Place(_sep2, ref x, top, sepWidth, height);
            x += gap;
            Place(_iranLabel, ref x, top, iranWidth, height);
            x += gap;
            Place(_sep1, ref x, top, sepWidth, height);
            x += gap;
            Place(_part1, ref x, top, part1Width, height);
        }

        private static void Place(Control control, ref int x, int y, int width, int height)
        {
            control.Bounds = new Rectangle(x, y, Math.Max(1, width), height);
            x += width;
        }

        private TextBox CreateSectionBox(string name, bool digitsOnly, int maxLength, int tabIndex)
        {
            var box = new TextBox
            {
                Name = name,
                AutoSize = false,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = PlateBackground,
                ForeColor = Color.FromArgb(20, 24, 31),
                TextAlign = HorizontalAlignment.Center,
                RightToLeft = RightToLeft.Yes,
                MaxLength = 64,
                TabIndex = tabIndex,
                Font = Font,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };

            box.KeyPress += (_, e) => HandleKeyPress(box, e, digitsOnly, maxLength);
            box.KeyDown += (_, e) => HandleKeyDown(box, e);
            box.TextChanged += (_, _) => HandleBoxTextChanged(box, digitsOnly, maxLength);
            box.Enter += (_, _) => SetSectionFocus(true);
            box.Leave += (_, _) => SetSectionFocus(false);
            return box;
        }

        private void SetSectionFocus(bool focused)
        {
            if (_sectionFocused == focused)
                return;

            _sectionFocused = focused;
            Invalidate();
        }

        private static Label CreateSeparatorLabel(string name)
        {
            return new Label
            {
                Name = name,
                Text = "|",
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.FromArgb(100, 116, 139),
                BackColor = PlateBackground,
                Font = PersianFont.Create(9F, FontStyle.Bold),
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
        }

        private static GraphicsPath CreateRoundedRectangle(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            int diameter = radius * 2;
            if (rect.Width <= diameter || rect.Height <= diameter)
            {
                path.AddRectangle(rect);
                return path;
            }

            path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
            path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private int GetMaxLength(TextBox box)
        {
            if (box == _part1) return 2;
            if (box == _part2) return 3;
            if (box == _letter) return 3;
            if (box == _part3) return 2;
            return 2;
        }

        private void HandleKeyPress(TextBox box, KeyPressEventArgs e, bool digitsOnly, int maxLength)
        {
            if (char.IsControl(e.KeyChar))
                return;

            if (digitsOnly)
            {
                if (!IranianPlateHelper.TryMapInputDigit(e.KeyChar, out char persianDigit))
                {
                    e.Handled = true;
                    return;
                }

                if (box.SelectionLength == 0 && box.Text.Length >= maxLength)
                {
                    e.Handled = true;
                    return;
                }

                e.KeyChar = persianDigit;
            }
            else
            {
                if (!IranianPlateHelper.TryMapInputLetter(e.KeyChar, out char persianLetter))
                {
                    e.Handled = true;
                    return;
                }

                if (box.SelectionLength == 0 && box.Text.Length >= maxLength)
                {
                    e.Handled = true;
                    return;
                }

                e.KeyChar = persianLetter;
            }
        }

        private void HandleKeyDown(TextBox box, KeyEventArgs e)
        {
            bool pasteShortcut = (e.Control && e.KeyCode == Keys.V) ||
                                 (e.Shift && e.KeyCode == Keys.Insert);
            if (!pasteShortcut)
                return;

            e.Handled = true;
            e.SuppressKeyPress = true;

            string? clipboardText = null;
            try
            {
                if (Clipboard.ContainsText())
                    clipboardText = Clipboard.GetText();
            }
            catch
            {
                // Clipboard can be unavailable/locked; ignore and keep editing.
            }

            if (!string.IsNullOrEmpty(clipboardText))
                PasteIntoSection(box, clipboardText);
        }

        private void HandleBoxTextChanged(TextBox box, bool digitsOnly, int maxLength)
        {
            if (_updating)
                return;

            string original = box.Text ?? string.Empty;
            if (original.Length == 0)
            {
                OnTextChanged(EventArgs.Empty);
                return;
            }

            if (ShouldDistributeAcrossSections(original, digitsOnly))
            {
                if (IranianPlateHelper.TryParsePlate(original, out PlateSections parsed))
                {
                    ApplySections(parsed);
                    return;
                }
            }

            string sanitized = digitsOnly
                ? IranianPlateHelper.ExtractPersianDigits(original)
                : IranianPlateHelper.ExtractPersianLetters(original);

            if (sanitized.Length > maxLength)
                sanitized = sanitized[..maxLength];

            if (!string.Equals(sanitized, original, StringComparison.Ordinal))
            {
                int caret = Math.Clamp(box.SelectionStart, 0, original.Length);
                int newCaret = CountValidCharactersBefore(original, caret, digitsOnly);
                if (newCaret > sanitized.Length)
                    newCaret = sanitized.Length;

                _updating = true;
                try
                {
                    box.Text = sanitized;
                    box.SelectionStart = newCaret;
                    box.SelectionLength = 0;
                }
                finally
                {
                    _updating = false;
                }
            }

            OnTextChanged(EventArgs.Empty);
        }

        private static bool ShouldDistributeAcrossSections(string text, bool digitsOnly)
        {
            if (text.Contains(IranianPlateHelper.IranLabel, StringComparison.Ordinal) ||
                text.Contains("iran", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            bool hasSeparator = text.Any(c => char.IsWhiteSpace(c) || c == '|' || c == '-' ||
                                              c == '/' || c == '\\' || c == '_' || c == '.');
            if (hasSeparator)
                return true;

            bool hasDigit = text.Any(IranianPlateHelper.IsDigitChar);
            bool hasLetter = text.Any(IranianPlateHelper.IsPersianLetterChar);

            if (digitsOnly)
                return hasLetter;
            return hasDigit;
        }

        private static int CountValidCharactersBefore(string text, int caret, bool digitsOnly)
        {
            int count = 0;
            int limit = Math.Min(caret, text.Length);
            for (int i = 0; i < limit; i++)
            {
                char c = text[i];
                if (digitsOnly)
                {
                    if (IranianPlateHelper.IsDigitChar(c))
                        count++;
                }
                else if (IranianPlateHelper.IsPersianLetterChar(c))
                {
                    count++;
                }
            }
            return count;
        }
    }
}
