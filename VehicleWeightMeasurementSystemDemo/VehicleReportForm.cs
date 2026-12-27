using ClosedXML.Excel;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Serilog;
using VehicleWeightMeasurementSystemDemo.ApplicationLayer.Abstractions;
using VehicleWeightMeasurementSystemDemo.Controls;
using VehicleWeightMeasurementSystemDemo.Domain.Weighing;
using VehicleWeightMeasurementSystemDemo.Infrastructure.Persistence;
using VehicleWeightMeasurementSystemDemo.Reports;
using VehicleWeightMeasurementSystemDemo.Theming;

namespace VehicleWeightMeasurementSystemDemo
{
    public partial class VehicleReportForm : Form
    {

        int _pageSize = 50;
        int _currentPage = 1;
        private int _totalCount;
        private bool _loading;
        private readonly BindingSource _gridSource = new();
        private string _sortProperty = "Timestamp";
        private ListSortDirection _sortDirection = ListSortDirection.Descending;
        private readonly ToolTip _toolTip = new();

        private int TotalPages => Math.Max(1, (int)Math.Ceiling(_totalCount / (double)_pageSize));


        public SqlRepository _repo { get; }
        private readonly IPlateRecognitionService _plateService;

        public VehicleReportForm(SqlRepository repo, IPlateRecognitionService plateService)
        {
            InitializeComponent();
            // With Dock.Fill the grid must be first in the docking z-order so the
            // docked top filters and bottom pager reserve their space before the
            // grid fills the remaining area. This also keeps the grid's horizontal
            // and vertical scrollbars above the pager instead of hidden behind it.
            dgvVehicles.BringToFront();
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _plateService = plateService ?? throw new ArgumentNullException(nameof(plateService));

            _cmbPageSize.SelectedIndex = 0;

            dtFrom.Value = DateTime.Today.AddMonths(-1);
            dtTo.Value = DateTime.Now;

            ConfigureGrid();
            Style();
            ConfigureToolTips();
            FormClosed += (_, _) => _toolTip.Dispose();

            _ = LoadLineAsync();
        }

        private async Task LoadLineAsync()
        {
            try
            {
                var lineIds = await _repo.GetActiveLineIdsAsync();

                if (cmbLine.IsDisposed)
                    return;

                // گزینه‌ی اول = همه خطوط (با 0 نشان داده می‌شود)
                cmbLine.Items.Add(0);
                foreach (var id in lineIds)
                    cmbLine.Items.Add(id);

                cmbLine.SelectedIndex = 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"خطا در بارگذاری خطوط: {ex.Message}",
                    "خطا", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ConfigureGrid()
        {
            dgvVehicles.AutoGenerateColumns = false;
            dgvVehicles.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            dgvVehicles.Dock = DockStyle.Fill;
            dgvVehicles.ScrollBars = ScrollBars.Both;
            dgvVehicles.RightToLeft = RightToLeft.Yes;
            dgvVehicles.Columns.Clear();

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Id",
                HeaderText = "ردیف",
                DataPropertyName = "Id",
                FillWeight = 12
            });

            dgvVehicles.Columns.Add(new DataGridViewImageColumn
            {
                Name = "PlateImage",
                HeaderText = "تصویر پلاک",
                DataPropertyName = "PlateImage",
                FillWeight = 18,
                ImageLayout = DataGridViewImageCellLayout.Zoom
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "PlateNumber",
                HeaderText = "شماره پلاک",
                DataPropertyName = nameof(VehicleReportDto.PlateNumberDisplay),
                //CellTemplate = new LeftToRightPlateCell(),
                FillWeight = 20,
                
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Speed",
                HeaderText = "سرعت",
                DataPropertyName = "Speed",
                FillWeight = 10
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "LineName",
                HeaderText = "خط",
                DataPropertyName = "LineName",
                FillWeight = 10
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "AxleCount",
                HeaderText = "تعداد محور",
                DataPropertyName = "AxleCount",
                FillWeight = 10
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "W1",
                HeaderText = "وزن محور ۱ (kg)",
                DataPropertyName = "AxleWeight1",
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "W2",
                HeaderText = "وزن محور ۲ (kg)",
                DataPropertyName = "AxleWeight2",
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "W3",
                HeaderText = "وزن محور ۳ (kg)",
                DataPropertyName = "AxleWeight3",
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "W4",
                HeaderText = "وزن محور ۴ (kg)",
                DataPropertyName = "AxleWeight4",
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "W5",
                HeaderText = "وزن محور ۵ (kg)",
                DataPropertyName = "AxleWeight5",
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "W6",
                HeaderText = "وزن محور ۶ (kg)",
                DataPropertyName = "AxleWeight6",
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "TotalWeight",
                HeaderText = "وزن کل (kg)",
                DataPropertyName = "TotalWeight",
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Axle12",
                HeaderText = "فاصله ۱-۲ (m)",
                DataPropertyName = "Axle12",
                DefaultCellStyle = new DataGridViewCellStyle { Format = "F2" },
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Axle23",
                HeaderText = "فاصله ۲-۳ (m)",
                DataPropertyName = "Axle23",
                DefaultCellStyle = new DataGridViewCellStyle { Format = "F2" },
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Axle34",
                HeaderText = "فاصله ۳-۴ (m)",
                DataPropertyName = "Axle34",
                DefaultCellStyle = new DataGridViewCellStyle { Format = "F2" },
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Axle45",
                HeaderText = "فاصله ۴-۵ (m)",
                DataPropertyName = "Axle45",
                DefaultCellStyle = new DataGridViewCellStyle { Format = "F2" },
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Axle56",
                HeaderText = "فاصله ۵-۶ (m)",
                DataPropertyName = "Axle56",
                DefaultCellStyle = new DataGridViewCellStyle { Format = "F2" },
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ADC1",
                HeaderText = "ADC ۱",
                DataPropertyName = "ADC1",
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ADC2",
                HeaderText = "ADC ۲",
                DataPropertyName = "ADC2",
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ADC3",
                HeaderText = "ADC ۳",
                DataPropertyName = "ADC3",
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ADC4",
                HeaderText = "ADC ۴",
                DataPropertyName = "ADC4",
                FillWeight = 15
            });

            dgvVehicles.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Timestamp",
                HeaderText = "تاریخ و زمان",
                DataPropertyName = "Timestamp",
                FillWeight = 15,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Format = "yyyy/MM/dd HH:mm:ss",
                    FormatProvider = PersianCulture
                }
            });

            // Keep every report column readable instead of squeezing 23 columns into
            // one viewport. Fixed widths enable the grid's horizontal scrollbar while
            // the identifying columns stay frozen (visible on the RTL right side).
            var columnWidths = new Dictionary<string, int>
            {
                ["Id"] = 60,
                ["PlateImage"] = 85,
                ["PlateNumber"] = 130,
                ["Speed"] = 65,
                ["LineName"] = 65,
                ["AxleCount"] = 85,
                ["W1"] = 112,
                ["W2"] = 112,
                ["W3"] = 112,
                ["W4"] = 112,
                ["W5"] = 112,
                ["W6"] = 112,
                ["TotalWeight"] = 95,
                ["Axle12"] = 100,
                ["Axle23"] = 100,
                ["Axle34"] = 100,
                ["Axle45"] = 100,
                ["Axle56"] = 100,
                ["ADC1"] = 62,
                ["ADC2"] = 62,
                ["ADC3"] = 62,
                ["ADC4"] = 62,
                ["Timestamp"] = 150
            };

            var frozenColumns = new HashSet<string> { "Id", "PlateImage", "PlateNumber" };

            foreach (DataGridViewColumn column in dgvVehicles.Columns)
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                if (columnWidths.TryGetValue(column.Name, out int width))
                    column.Width = width;

                if (frozenColumns.Contains(column.Name))
                    column.Frozen = true;

                if (column is DataGridViewImageColumn)
                    column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                else
                    column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
        }

        private static System.Globalization.CultureInfo PersianCulture
        {
            get
            {
                var culture = new System.Globalization.CultureInfo("fa-IR");
                culture.DateTimeFormat.Calendar = new System.Globalization.PersianCalendar();
                culture.DateTimeFormat.DateSeparator = "/";
                return culture;
            }
        }

        private void Style()
        {
            this.BackColor = UITheme.Background;
            this.Font = PersianFont.Create(10F);
            this.RightToLeft = RightToLeft.Yes;
            this.RightToLeftLayout = true;
            this.Text = "گزارش خودروها";

            grpFilters.BackColor = UITheme.CardBack;
            grpFilters.ForeColor = Color.Black;
            grpFilters.Font = PersianFont.Create(10F, FontStyle.Bold);
            grpFilters.Padding = new Padding(14);
            grpFilters.RightToLeft = RightToLeft.Yes;

            StyleLabel(fromLabel);
            StyleLabel(toLabel);
            StyleLabel(lineLabel);
            StyleLabel(plateLabel);
            StyleLabel(minWeightLabel);
            StyleLabel(maxWeightLabel);

            StyleButton(btnSearch, UITheme.Success);
            StyleButton(btnExcel, Color.FromArgb(33, 150, 243));

            cmbLine.Font = PersianFont.Create(9.5F);
            cmbLine.RightToLeft = RightToLeft.Yes;
            dtFrom.Font = PersianFont.Create(9.5F);
            dtFrom.RightToLeft = RightToLeft.Yes;
            dtTo.Font = PersianFont.Create(9.5F);
            dtTo.RightToLeft = RightToLeft.Yes;
            nudMinWeight.Font = PersianFont.Create(10F);
            nudMaxWeight.Font = PersianFont.Create(10F);

            foreach (var chk in new[] { chkOverweight, chkPlateImage, chkHasPlate })
            {
                chk.Font = PersianFont.Create(9.5F);
                chk.ForeColor = Color.FromArgb(30, 30, 30);
                chk.RightToLeft = RightToLeft.Yes;
                chk.AutoSize = true;
            }

            _cmbPageSize.Font = PersianFont.Create(9.5F);
            StylePagerButton(_btnFirst);
            StylePagerButton(_btnPrev);
            StylePagerButton(_btnNext);
            StylePagerButton(_btnLast);

            _lblPageInfo.AutoSize = true;
            _lblPageInfo.Font = PersianFont.Create(9.5F, FontStyle.Bold);
            _lblPageInfo.ForeColor = Color.FromArgb(60, 60, 60);
            _lblPageInfo.TextAlign = ContentAlignment.MiddleCenter;
            _lblPageInfo.RightToLeft = RightToLeft.Yes;
            _lblPageInfo.Text = "صفحه ۱";

            _pager.BackColor = Color.White;
            _pager.RightToLeft = RightToLeft.Yes;
            _pager.Paint += (_, e) =>
            {
                using var pen = new Pen(UITheme.Border);
                e.Graphics.DrawLine(pen, 0, 0, Math.Max(0, _pager.Width - 1), 0);
            };

            LayoutFilterControls();
            LayoutPager();

            grpFilters.Resize += (_, _) => LayoutFilterControls();
            _pager.Resize += (_, _) => LayoutPager();
            this.Load += (_, _) =>
            {
                LayoutFilterControls();
                LayoutPager();
            };
        }

        private void ConfigureToolTips()
        {
            _toolTip.SetToolTip(fromLabel, "تاریخ و زمان شروع بازه گزارش");
            _toolTip.SetToolTip(dtFrom, "تاریخ و زمان شروع بازه گزارش");
            _toolTip.SetToolTip(toLabel, "تاریخ و زمان پایان بازه گزارش");
            _toolTip.SetToolTip(dtTo, "تاریخ و زمان پایان بازه گزارش");
            _toolTip.SetToolTip(lineLabel, "خط تردد؛ عدد ۰ یعنی همه خطوط");
            _toolTip.SetToolTip(cmbLine, "انتخاب خط تردد؛ عدد ۰ یعنی همه خطوط");
            _toolTip.SetToolTip(plateLabel, "جستجو بر اساس پلاک کامل یا بخشی از پلاک");
            _toolTip.SetToolTip(txtPlate, "پلاک را کامل یا بخشی از آن وارد کنید؛ ارقام فارسی، عربی و انگلیسی پذیرفته می‌شود");
            _toolTip.SetToolTip(minWeightLabel, "حداقل وزن کل بر حسب کیلوگرم");
            _toolTip.SetToolTip(nudMinWeight, "حداقل وزن کل بر حسب کیلوگرم");
            _toolTip.SetToolTip(maxWeightLabel, "حداکثر وزن کل بر حسب کیلوگرم");
            _toolTip.SetToolTip(nudMaxWeight, "حداکثر وزن کل بر حسب کیلوگرم");
            _toolTip.SetToolTip(chkOverweight, "نمایش فقط خودروهای دارای اضافه‌بار");
            _toolTip.SetToolTip(chkPlateImage, "بارگذاری تصویر پلاک در جدول و خروجی اکسل");
            _toolTip.SetToolTip(chkHasPlate, "نمایش فقط خودروهایی که شماره پلاک دارند");
            _toolTip.SetToolTip(btnSearch, "جستجو با فیلترهای انتخاب‌شده");
            _toolTip.SetToolTip(btnExcel, "ذخیره نتایج جستجو در فایل اکسل");
            _toolTip.SetToolTip(_btnFirst, "صفحه اول");
            _toolTip.SetToolTip(_btnPrev, "صفحه قبلی");
            _toolTip.SetToolTip(_btnNext, "صفحه بعدی");
            _toolTip.SetToolTip(_btnLast, "صفحه آخر");
            _toolTip.SetToolTip(_cmbPageSize, "تعداد ردیف‌های هر صفحه");
        }

        private void LayoutFilterControls()
        {
            if (grpFilters == null || grpFilters.Width <= 0)
                return;

            float scale = Math.Clamp(grpFilters.DeviceDpi / 96f, 0.85f, 1.75f);
            int pad = (int)Math.Round(14 * scale);
            int labelWidth = (int)Math.Round(88 * scale);
            int labelHeight = (int)Math.Round(28 * scale);
            int columnGap = (int)Math.Round(24 * scale);
            int labelGap = (int)Math.Round(10 * scale);

            int clientWidth = grpFilters.ClientSize.Width;
            int available = Math.Max(320, clientWidth - (pad * 2));
            int columnWidth = Math.Max(160, (available - columnGap) / 2);

            // RTL layout: the right column starts with "From" and is read first.
            int leftColumnLeft = pad;
            int leftColumnRight = leftColumnLeft + columnWidth;
            int rightColumnLeft = leftColumnRight + columnGap;
            int rightColumnRight = rightColumnLeft + columnWidth;

            int leftLabelLeft = leftColumnRight - labelWidth;
            int leftInputRight = leftLabelLeft - labelGap;
            int rightLabelLeft = rightColumnRight - labelWidth;
            int rightInputRight = rightLabelLeft - labelGap;

            int inputMaxWidth = Math.Max(120, leftInputRight - leftColumnLeft);
            int dateWidth = Math.Min((int)Math.Round(320 * scale), inputMaxWidth);
            int dateHeight = (int)Math.Round(40 * scale);
            int dateY = (int)Math.Round(38 * scale);

            PlaceControl(dtFrom, rightInputRight - dateWidth, dateY, dateWidth, dateHeight);
            PlaceControl(dtTo, leftInputRight - dateWidth, dateY, dateWidth, dateHeight);
            PlaceControl(fromLabel, rightLabelLeft, dateY + ((dateHeight - labelHeight) / 2), labelWidth, labelHeight);
            PlaceControl(toLabel, leftLabelLeft, dateY + ((dateHeight - labelHeight) / 2), labelWidth, labelHeight);

            int plateWidth = Math.Min((int)Math.Round(270 * scale), inputMaxWidth);
            int plateHeight = (int)Math.Round(42 * scale);
            int plateY = (int)Math.Round(86 * scale);
            PlaceControl(txtPlate, leftInputRight - plateWidth, plateY, plateWidth, plateHeight);
            PlaceControl(plateLabel, leftLabelLeft, plateY + ((plateHeight - labelHeight) / 2), labelWidth, labelHeight);

            int comboWidth = Math.Min((int)Math.Round(180 * scale), inputMaxWidth);
            int comboHeight = (int)Math.Round(28 * scale);
            int comboY = plateY + ((plateHeight - comboHeight) / 2);
            PlaceControl(cmbLine, rightInputRight - comboWidth, comboY, comboWidth, comboHeight);
            PlaceControl(lineLabel, rightLabelLeft, plateY + ((plateHeight - labelHeight) / 2), labelWidth, labelHeight);

            int numberWidth = Math.Min((int)Math.Round(180 * scale), inputMaxWidth);
            int numberHeight = (int)Math.Round(28 * scale);
            int numberY = (int)Math.Round(140 * scale);
            PlaceControl(nudMinWeight, rightInputRight - numberWidth, numberY, numberWidth, numberHeight);
            PlaceControl(nudMaxWeight, leftInputRight - numberWidth, numberY, numberWidth, numberHeight);
            PlaceControl(minWeightLabel, rightLabelLeft, numberY + ((numberHeight - labelHeight) / 2), labelWidth, labelHeight);
            PlaceControl(maxWeightLabel, leftLabelLeft, numberY + ((numberHeight - labelHeight) / 2), labelWidth, labelHeight);

            // Checkboxes are centered as a group in RTL reading order:
            // overweight (rightmost) -> plate image -> has plate (leftmost).
            CheckBox[] checkBoxesLeftToRight = { chkHasPlate, chkPlateImage, chkOverweight };
            Size[] checkSizes = new Size[checkBoxesLeftToRight.Length];
            int checkGap = (int)Math.Round(26 * scale);
            int checkTotalWidth = 0;
            for (int i = 0; i < checkBoxesLeftToRight.Length; i++)
            {
                checkSizes[i] = checkBoxesLeftToRight[i].PreferredSize;
                checkTotalWidth += checkSizes[i].Width;
            }
            checkTotalWidth += checkGap * (checkBoxesLeftToRight.Length - 1);
            int checkX = Math.Max(pad, (clientWidth - checkTotalWidth) / 2);
            int checkY = (int)Math.Round(183 * scale);
            for (int i = 0; i < checkBoxesLeftToRight.Length; i++)
            {
                PlaceControl(checkBoxesLeftToRight[i], checkX, checkY, checkSizes[i].Width, checkSizes[i].Height);
                checkX += checkSizes[i].Width + checkGap;
            }

            // Primary action (Search) sits on the right; Excel export on the left.
            int buttonWidth = Math.Min((int)Math.Round(150 * scale), Math.Max(100, (available - columnGap) / 2));
            int buttonHeight = (int)Math.Round(34 * scale);
            int buttonGap = (int)Math.Round(18 * scale);
            int buttonsTotalWidth = (buttonWidth * 2) + buttonGap;
            int buttonX = Math.Max(pad, (clientWidth - buttonsTotalWidth) / 2);
            int buttonY = (int)Math.Round(236 * scale);
            PlaceControl(btnExcel, buttonX, buttonY, buttonWidth, buttonHeight);
            PlaceControl(btnSearch, buttonX + buttonWidth + buttonGap, buttonY, buttonWidth, buttonHeight);
        }

        private void LayoutPager()
        {
            if (_pager == null || _pager.Width <= 0)
                return;

            float scale = Math.Clamp(_pager.DeviceDpi / 96f, 0.85f, 1.75f);
            int gap = Math.Max(6, (int)Math.Round(10 * scale));
            Control[] rtlOrder = { _btnFirst, _btnPrev, _lblPageInfo, _cmbPageSize, _btnNext, _btnLast };

            Size[] itemSizes = new Size[rtlOrder.Length];
            int total = 0;
            for (int i = 0; i < rtlOrder.Length; i++)
            {
                Control item = rtlOrder[i];
                itemSizes[i] = item == _lblPageInfo
                    ? item.GetPreferredSize(Size.Empty)
                    : item.Size;
                total += itemSizes[i].Width;
            }
            total += gap * (rtlOrder.Length - 1);

            int x = Math.Max(0, (_pager.ClientSize.Width - total) / 2);
            for (int i = rtlOrder.Length - 1; i >= 0; i--)
            {
                Control item = rtlOrder[i];
                Size size = itemSizes[i];
                int y = Math.Max(0, (_pager.ClientSize.Height - size.Height) / 2);
                PlaceControl(item, x, y, size.Width, size.Height);
                x += size.Width + gap;
            }
        }

        private static void PlaceControl(Control control, int x, int y, int width, int height)
        {
            control.Bounds = new Rectangle(
                Math.Max(0, x),
                Math.Max(0, y),
                Math.Max(1, width),
                Math.Max(1, height));
        }

        private void StyleLabel(Label label)
        {
            label.AutoSize = false;
            label.Font = PersianFont.Create(9.5F, FontStyle.Bold);
            label.ForeColor = Color.FromArgb(30, 30, 30);
            label.TextAlign = ContentAlignment.MiddleRight;
            label.RightToLeft = RightToLeft.Yes;
        }

        private void StyleButton(Button button, Color back)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back);
            button.BackColor = back;
            button.ForeColor = Color.White;
            button.Font = PersianFont.Create(9.5F, FontStyle.Bold);
            button.Cursor = Cursors.Hand;
            button.UseVisualStyleBackColor = false;
            button.RightToLeft = RightToLeft.Yes;
        }

        private void StylePagerButton(Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = UITheme.Border;
            button.BackColor = Color.White;
            button.ForeColor = Color.FromArgb(30, 30, 30);
            button.Font = PersianFont.Create(9F, FontStyle.Bold);
            button.Cursor = Cursors.Hand;
            button.UseVisualStyleBackColor = false;
            button.RightToLeft = RightToLeft.Yes;
        }

        /// <summary>
        /// Validates that the selected From/To range is not inverted. The picker's
        /// Value is already a Gregorian DateTime with DateTimeKind.Unspecified, so it
        /// is passed to SQL without any timezone conversion.
        /// </summary>
        internal static bool TryValidateDateRange(DateTime from, DateTime to, out string error)
        {
            if (from <= to)
            {
                error = string.Empty;
                return true;
            }

            error = "تاریخ/زمان «از تاریخ» نمی‌تواند بعد از تاریخ/زمان «تا تاریخ» باشد.";
            return false;
        }

        private bool TryGetDateRange(out DateTime from, out DateTime to)
        {
            from = DateTime.SpecifyKind(dtFrom.Value, DateTimeKind.Unspecified);
            to = DateTime.SpecifyKind(dtTo.Value, DateTimeKind.Unspecified);

            if (TryValidateDateRange(from, to, out string error))
                return true;

            MessageBox.Show(this, error, "بازه تاریخ نامعتبر",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }


        private async void btnSearch_Click(object sender, EventArgs e)
        {
            if (!TryGetDateRange(out _, out _))
                return;

            _currentPage = 1;
            _totalCount = 0;

            // پاک‌سازی نتایج قبلی پیش از شروع جست‌وجوی جدید
            dgvVehicles.DataSource = null;
            dgvVehicles.Rows.Clear();
            UpdatePagerState();

            await LoadPageAsync();

        }

        private void dgvVehicles_ColumnHeaderMouseClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            var column = dgvVehicles.Columns[e.ColumnIndex];
            if (string.IsNullOrEmpty(column.DataPropertyName))
                return;

            // Sorting always uses the original database-backed property, never
            // the display-normalized plate string.
            string sortProperty = column.DataPropertyName == nameof(VehicleReportDto.PlateNumberDisplay)
                ? nameof(VehicleReportDto.PlateNumber)
                : column.DataPropertyName;

            // اگر روی همان ستون کلیک شد، جهت عوض می‌شود؛ در غیر این صورت نزولی
            if (_sortProperty == sortProperty)
                _sortDirection = _sortDirection == ListSortDirection.Ascending
                    ? ListSortDirection.Descending
                    : ListSortDirection.Ascending;
            else
            {
                _sortProperty = sortProperty;
                _sortDirection = ListSortDirection.Descending;
            }

            ApplySort();
        }

        private void ApplySort()
        {
            _gridSource.Sort = $"{_sortProperty} {(_sortDirection == ListSortDirection.Ascending ? "ASC" : "DESC")}";
        }

        private void dgvVehicles_DataBindingComplete(object sender, DataGridViewBindingCompleteEventArgs e)
        {
            var timestampColumn = dgvVehicles.Columns["Timestamp"];
            if (timestampColumn != null)
            {
                timestampColumn.HeaderText = "تاریخ و زمان";
                timestampColumn.DefaultCellStyle.FormatProvider =
                    new System.Globalization.CultureInfo("fa-IR");
                timestampColumn.DefaultCellStyle.Format = "yyyy/MM/dd HH:mm:ss";
            }
        }

        private async void btnExcel_Click(object sender, EventArgs e)
        {

            if (_loading) return;
            if (!TryGetDateRange(out var from, out var to)) return;
            _loading = true;
            btnExcel.Enabled = false;
            UseWaitCursor = true;

            try
            {
                var result = await _repo.SearchAsync(
                from, to, cmbLine.SelectedItem as int?,
                txtPlate.Text, (double)nudMinWeight.Value,
                (double)nudMaxWeight.Value, chkOverweight.Checked,
                page: 1, pageSize: int.MaxValue, hasPlate: chkHasPlate.Checked,
                includeToDateWholeDay: true);
                var data = result.Items;

                if (data.Count == 0)
                {
                    MessageBox.Show(this, "اطلاعاتی یافت نشد.", "اطلاعات",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                var dt = ToDataTable(data); // your converter

                using (SaveFileDialog sfd = new SaveFileDialog())
                {
                    sfd.Title = "ذخیره خروجی اکسل";
                    sfd.Filter = "فایل‌های اکسل (*.xlsx)|*.xlsx";
                    var now = DateTime.Now;
                    var pc = new System.Globalization.PersianCalendar();
                    sfd.FileName = $"گزارش_خودروها_{pc.GetYear(now):0000}{pc.GetMonth(now):00}{pc.GetDayOfMonth(now):00}_{now:HHmmss}.xlsx";

                    if (sfd.ShowDialog() == DialogResult.OK)
                    {
                        string filePath = sfd.FileName;

                        using (var wb = new XLWorkbook())
                        {
                            var ws = CreateExportWorksheet(wb, dt);

                            List<Bitmap?>? plateImages = null;

                            try
                            {
                                // 🔥 تصاویر فقط وقتی chkPlateImage فعال است (وگرنه خروجی سریع بدون عکس)
                                if (chkPlateImage.Checked)
                                {
                                    // اندازه ستون تصویر و ارتفاع ردیف‌ها
                                    ws.Column(2).Width = 24;

                                    plateImages = await LoadPlateImagesAsync(data);

                                    for (int i = 0; i < data.Count; i++)
                                    {
                                        var image = plateImages[i];
                                        if (image == null)
                                            continue;

                                        using var ms = new MemoryStream();
                                        image.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                                        ms.Position = 0;

                                        // ارتفاع ردیف متناسب با تصویر
                                        ws.Row(i + 2).Height = 40;

                                        var cell = ws.Cell(i + 2, 2);
                                        var picture = ws.AddPicture(ms).MoveTo(cell);

                                        // تطبیق تصویر با اندازه سلول (حفظ نسبت ابعاد)
                                        double cellWidthPx = (ws.Column(cell.Address.ColumnNumber).Width * 7 + 5) * 0.5;
                                        double cellHeightPx = (ws.Row(cell.Address.RowNumber).Height * 96 / 72.0) * 0.5;

                                        double cellRatio = cellWidthPx / cellHeightPx;
                                        double imgRatio = (double)image.Width / image.Height;

                                        if (imgRatio >= cellRatio)
                                        {
                                            picture.Width = (int)cellWidthPx;
                                            picture.Height = (int)(cellWidthPx / imgRatio);
                                        }
                                        else
                                        {
                                            picture.Height = (int)cellHeightPx;
                                            picture.Width = (int)(cellHeightPx * imgRatio);
                                        }
                                    }
                                }

                                wb.SaveAs(filePath);
                            }
                            finally
                            {
                                if (plateImages != null)
                                {
                                    foreach (var img in plateImages)
                                        img?.Dispose();
                                }
                            }
                        }

                        MessageBox.Show("خروجی اکسل با موفقیت ذخیره شد.", "موفق",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"خطا در ایجاد فایل اکسل: {ex.Message}", "خطا",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _loading = false;
                btnExcel.Enabled = true;
                UseWaitCursor = false;
            }
        }

        /// <summary>
        /// تصاویر کراپ پلاک همه‌ی رکوردها با «حداقل کوئری»:
        /// ۱) یک کوئری برای همه‌ی PlateFullPathها
        /// ۲) خواندن موازی فایل‌ها از دیسک
        /// ۳) فقط رکوردهای قدیمیِ بدون فایل → یک کوئری برای عکس اصلی + استخراج SATPA (ترتیبی)
        /// </summary>
        private async Task<List<Bitmap?>> LoadPlateImagesAsync(List<VehicleReportDto> data)
        {
            if (data.Count == 0)
                return new List<Bitmap?>();

            var ids = data.Select(d => d.Id).ToList();

            // 🔥 1. یک کوئری برای همه‌ی مسیرهای کراپ ذخیره‌شده (به‌جای N+1)
            var platePaths = await _repo.GetVehiclePlateImagePathsAsync(ids);

            var images = new Bitmap?[data.Count];
            var missingIdx = new List<int>();

            // 🔥 2. خواندن موازی فایل‌های موجود از دیسک (محدودشده)
            using var gate = new SemaphoreSlim(8, 8);
            var readTasks = new List<Task>(data.Count);

            for (int i = 0; i < data.Count; i++)
            {
                if (platePaths.TryGetValue(data[i].Id, out var platePath))
                {
                    int idx = i;
                    readTasks.Add(Task.Run(async () =>
                    {
                        await gate.WaitAsync();
                        try
                        {
                            images[idx] = TryLoadBitmapFromFile(platePath);
                        }
                        finally
                        {
                            gate.Release();
                        }
                    }));
                }
                else
                {
                    missingIdx.Add(i);
                }
            }

            await Task.WhenAll(readTasks);

            // 🔥 3. Fallback: فقط رکوردهای قدیمی بدون فایل کراپ → استخراج مجدد از عکس اصلی.
            //    موتور SATPA native تک‌نمونه‌ای است → ترتیبی اجرا می‌شود.
            if (missingIdx.Count > 0)
            {
                var missingIds = missingIdx.Select(i => data[i].Id).ToList();
                var photoPaths = await _repo.GetVehiclePhotoPathsAsync(missingIds);

                foreach (var idx in missingIdx)
                {
                    if (!photoPaths.TryGetValue(data[idx].Id, out var photoPath) ||
                        !File.Exists(photoPath))
                        continue;

                    try
                    {
                        var plate = await Task.Run(() => _plateService.Extract(photoPath));
                        images[idx] = plate?.PlateImage;
                    }
                    catch (Exception ex)
                    {
                        Log.Warning("Plate extraction failed for vehicle {Id}: {Message}",
                            data[idx].Id, ex.Message);
                    }
                }
            }

            return images.ToList();
        }

        private static Bitmap? TryLoadBitmapFromFile(string path)
        {
            try
            {
                if (!File.Exists(path))
                    return null;

                // کپی در حافظه تا فایل روی دیسک قفل نشود
                var bytes = File.ReadAllBytes(path);
                return new Bitmap(new MemoryStream(bytes));
            }
            catch (Exception ex)
            {
                Log.Warning("Failed to load stored plate {Path}: {Message}", path, ex.Message);
                return null;
            }
        }

        public DataTable ToDataTable(List<VehicleReportDto> list)
        {
            var dt = new DataTable();
            dt.Columns.Add("ردیف");
            dt.Columns.Add("تصویر پلاک");
            dt.Columns.Add("شماره پلاک", typeof(string));
            dt.Columns.Add("سرعت");
            dt.Columns.Add("خط");
            dt.Columns.Add("تعداد محور");
            dt.Columns.Add("وزن محور ۱ (kg)");
            dt.Columns.Add("وزن محور ۲ (kg)");
            dt.Columns.Add("وزن محور ۳ (kg)");
            dt.Columns.Add("وزن محور ۴ (kg)");
            dt.Columns.Add("وزن محور ۵ (kg)");
            dt.Columns.Add("وزن محور ۶ (kg)");
            dt.Columns.Add("ADC ۱");
            dt.Columns.Add("ADC ۲");
            dt.Columns.Add("ADC ۳");
            dt.Columns.Add("ADC ۴");
            dt.Columns.Add("وزن کل (kg)");
            dt.Columns.Add("فاصله ۱-۲ (m)");
            dt.Columns.Add("فاصله ۲-۳ (m)");
            dt.Columns.Add("فاصله ۳-۴ (m)");
            dt.Columns.Add("فاصله ۴-۵ (m)");
            dt.Columns.Add("فاصله ۵-۶ (m)");
            dt.Columns.Add("تاریخ و زمان");

            foreach (var v in list)
            {
                dt.Rows.Add(
                    v.Id,
                    "",
                    v.PlateNumber ?? string.Empty,
                    v.Speed,
                    v.LineName,
                    v.AxleCount,
                    v.AxleWeight1,
                    v.AxleWeight2,
                    v.AxleWeight3,
                    v.AxleWeight4,
                    v.AxleWeight5,
                    v.AxleWeight6,
                    v.ADC1,
                    v.ADC2,
                    v.ADC3,
                    v.ADC4,
                    v.TotalWeight,
                    v.Axle12,
                    v.Axle23,
                    v.Axle34,
                    v.Axle45,
                    v.Axle56,
                    v.Timestamp.ToString("yyyy/MM/dd HH:mm:ss", PersianCulture)
                );
            }

            return dt;
        }

        /// <summary>
        /// Adds the export table to the workbook and forces the PlateNumber
        /// column to be written as text. The cell values are the exact raw
        /// database strings from <see cref="ToDataTable"/> (no display
        /// normalization, digit conversion or section swapping).
        /// </summary>
        internal static IXLWorksheet CreateExportWorksheet(XLWorkbook workbook, DataTable table)
        {
            ArgumentNullException.ThrowIfNull(workbook);
            ArgumentNullException.ThrowIfNull(table);

            var worksheet = workbook.Worksheets.Add(table, "خودروها");
            DataColumn plateColumn = table.Columns["شماره پلاک"]
                ?? throw new InvalidOperationException("ستون شماره پلاک در جدول خروجی یافت نشد.");
            int plateColumnNumber = plateColumn.Ordinal + 1;

            worksheet.Column(plateColumnNumber).Style.NumberFormat.Format = "@";
            for (int rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
            {
                var cell = worksheet.Cell(rowIndex + 2, plateColumnNumber);
                cell.Style.NumberFormat.Format = "@";
                cell.Value = table.Rows[rowIndex][plateColumn] as string ?? string.Empty;
            }

            return worksheet;
        }

        private async void GoToPage(int page)
        {
            if (_loading) return;

            page = Math.Clamp(page, 1, TotalPages);
            if (page == _currentPage) return;

            _currentPage = page;
            await LoadPageAsync();
        }

        private async Task LoadPageAsync()
        {
            if (_loading) return;
            if (!TryGetDateRange(out var from, out var to)) return;
            _loading = true;
            //SetPagerEnabled(false);
            UseWaitCursor = true;

            try
            {
                var (items, total) = await _repo.SearchAsync(
                    from,
                    to,
                    cmbLine.SelectedItem as int?,
                    txtPlate.Text,
                    (double)nudMinWeight.Value,
                    (double)nudMaxWeight.Value,
                    chkOverweight.Checked,
                    _currentPage,
                    _pageSize,
                    chkHasPlate.Checked,
                    includeToDateWholeDay: true);

                _totalCount = total;

                // 🔥 بارگذاری تصویر کراپ پلاک هر ردیف (فقط وقتی chkPlateImage فعال است)
                if (chkPlateImage.Checked)
                {
                    try
                    {
                        // یک کوئری برای همه‌ی مسیرها + خواندن موازی فایل‌ها (بدون N+1)
                        var images = await LoadPlateImagesAsync(items);

                        for (int i = 0; i < items.Count && _loading; i++)
                            items[i].PlateImage = images[i];
                    }
                    catch (Exception ex)
                    {
                        Log.Warning("Failed to load plate images: {Message}", ex.Message);
                    }
                }

                // اگر صفحه فعلی بعد از تغییر فیلتر خارج از محدوده شد
                if (items.Count == 0 && _currentPage > TotalPages)
                {
                    _currentPage = TotalPages;
                    _loading = false;
                    await LoadPageAsync();
                    return;
                }

                dgvVehicles.DataSource = _gridSource;
                _gridSource.DataSource = items;
                ApplySort();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"خطا در بارگذاری گزارش: {ex.Message}",
                    "خطا", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _loading = false;
                UseWaitCursor = false;
                UpdatePagerState();
            }
        }

        private static string FormatPersianNumber(int value)
        {
            string formatted = value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
                .Replace(",", "٬");
            return IranianPlateHelper.ToPersianDigits(formatted);
        }

        /// <summary>
        /// Prepares the display-only text painted in the plate cell so the
        /// components stay in the required left-to-right order even though
        /// the report grid is right-to-left. LRE/PDF establish a left-to-right
        /// embedding and LRM before each space (after each component) keeps
        /// the components in logical order. The cell's Value/FormattedValue
        /// remains the plain normalized display string without these controls.
        /// </summary>
        internal static string BuildLeftToRightPlatePaintText(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            return "\u202A" + text.Replace(" ", "\u200E ") + "\u202C";
        }

        /// <summary>
        /// Paints the plate cell left-to-right (required component order) even
        /// though the report grid itself is right-to-left.
        /// </summary>
        private sealed class LeftToRightPlateCell : DataGridViewTextBoxCell
        {
            protected override void Paint(
                Graphics graphics,
                Rectangle clipBounds,
                Rectangle cellBounds,
                int rowIndex,
                DataGridViewElementStates cellState,
                object? value,
                object? formattedValue,
                string? errorText,
                DataGridViewCellStyle cellStyle,
                DataGridViewAdvancedBorderStyle advancedBorderStyle,
                DataGridViewPaintParts paintParts)
            {
                object? ltrValue = formattedValue is string text && text.Length > 0
                    ? BuildLeftToRightPlatePaintText(text)
                    : formattedValue;

                base.Paint(
                    graphics, clipBounds, cellBounds, rowIndex, cellState,
                    value, ltrValue, errorText, cellStyle, advancedBorderStyle, paintParts);
            }
        }

        private void UpdatePagerState()
        {
            _lblPageInfo.Text = _totalCount == 0
                ? "اطلاعاتی یافت نشد"
                : $"صفحه {FormatPersianNumber(_currentPage)} از {FormatPersianNumber(TotalPages)}  |  تعداد کل: {FormatPersianNumber(_totalCount)}";

            _btnFirst.Enabled = _btnPrev.Enabled = _currentPage > 1;
            _btnNext.Enabled = _btnLast.Enabled = _currentPage < TotalPages;
            _cmbPageSize.Enabled = true;
            LayoutPager();
        }

        private void _btnFirst_Click(object sender, EventArgs e)
        {
            GoToPage(1);
        }

        private void _btnPrev_Click(object sender, EventArgs e)
        {
            GoToPage(_currentPage - 1);
        }

        private void _btnNext_Click(object sender, EventArgs e)
        {
            GoToPage(_currentPage + 1);
        }

        private void _btnLast_Click(object sender, EventArgs e)
        {
            GoToPage(TotalPages);
        }

        private async void _cmbPageSize_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_cmbPageSize.SelectedItem is int size)
            {
                _pageSize = size;
                _currentPage = 1;
                await LoadPageAsync();
            }
        }

     
    }
}
