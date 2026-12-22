using VehicleWeightMeasurementSystemDemo.Controls;
using VehicleWeightMeasurementSystemDemo.Theming;

namespace VehicleWeightMeasurementSystemDemo
{
    partial class VehicleReportForm
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            DataGridViewCellStyle dataGridViewCellStyle1 = new DataGridViewCellStyle();
            DataGridViewCellStyle dataGridViewCellStyle2 = new DataGridViewCellStyle();
            DataGridViewCellStyle dataGridViewCellStyle3 = new DataGridViewCellStyle();
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(VehicleReportForm));
            grpFilters = new GroupBox();
            maxWeightLabel = new Label();
            minWeightLabel = new Label();
            plateLabel = new Label();
            lineLabel = new Label();
            toLabel = new Label();
            fromLabel = new Label();
            btnExcel = new Button();
            btnSearch = new Button();
            chkOverweight = new CheckBox();
            chkPlateImage = new CheckBox();
            chkHasPlate = new CheckBox();
            nudMaxWeight = new NumericUpDown();
            nudMinWeight = new NumericUpDown();
            txtPlate = new IranianPlateInput();
            cmbLine = new ComboBox();
            dtTo = new ModernPersianDateTimePicker.ModernPersianDateTimePicker();
            dtFrom = new ModernPersianDateTimePicker.ModernPersianDateTimePicker();
            dgvVehicles = new DataGridView();
            _btnPrev = new Button();
            _btnFirst = new Button();
            _btnNext = new Button();
            _btnLast = new Button();
            _cmbPageSize = new ComboBox();
            _pager = new Panel();
            _lblPageInfo = new Label();
            grpFilters.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)nudMaxWeight).BeginInit();
            ((System.ComponentModel.ISupportInitialize)nudMinWeight).BeginInit();
            ((System.ComponentModel.ISupportInitialize)dgvVehicles).BeginInit();
            _pager.SuspendLayout();
            SuspendLayout();
            // 
            // grpFilters
            // 
            grpFilters.BackColor = Color.White;
            grpFilters.Controls.Add(maxWeightLabel);
            grpFilters.Controls.Add(minWeightLabel);
            grpFilters.Controls.Add(plateLabel);
            grpFilters.Controls.Add(lineLabel);
            grpFilters.Controls.Add(toLabel);
            grpFilters.Controls.Add(fromLabel);
            grpFilters.Controls.Add(btnExcel);
            grpFilters.Controls.Add(btnSearch);
            grpFilters.Controls.Add(chkOverweight);
            grpFilters.Controls.Add(chkPlateImage);
            grpFilters.Controls.Add(chkHasPlate);
            grpFilters.Controls.Add(nudMaxWeight);
            grpFilters.Controls.Add(nudMinWeight);
            grpFilters.Controls.Add(txtPlate);
            grpFilters.Controls.Add(cmbLine);
            grpFilters.Controls.Add(dtTo);
            grpFilters.Controls.Add(dtFrom);
            grpFilters.Dock = DockStyle.Top;
            grpFilters.Font = new Font("Tahoma", 10F, FontStyle.Bold);
            grpFilters.ForeColor = Color.FromArgb(30, 30, 30);
            grpFilters.Location = new Point(15, 15);
            grpFilters.Margin = new Padding(4, 4, 4, 4);
            grpFilters.Name = "grpFilters";
            grpFilters.Padding = new Padding(12, 12, 12, 12);
            grpFilters.RightToLeft = RightToLeft.Yes;
            grpFilters.Size = new Size(1234, 375);
            grpFilters.TabIndex = 0;
            grpFilters.TabStop = false;
            grpFilters.Text = "فیلترها";
            // 
            // maxWeightLabel
            // 
            maxWeightLabel.Location = new Point(496, 178);
            maxWeightLabel.Margin = new Padding(4, 0, 4, 0);
            maxWeightLabel.Name = "maxWeightLabel";
            maxWeightLabel.Size = new Size(105, 30);
            maxWeightLabel.TabIndex = 14;
            maxWeightLabel.Text = "حداکثر وزن";
            // 
            // minWeightLabel
            // 
            minWeightLabel.Location = new Point(1110, 178);
            minWeightLabel.Margin = new Padding(4, 0, 4, 0);
            minWeightLabel.Name = "minWeightLabel";
            minWeightLabel.Size = new Size(105, 30);
            minWeightLabel.TabIndex = 13;
            minWeightLabel.Text = "حداقل وزن";
            // 
            // plateLabel
            // 
            plateLabel.Location = new Point(496, 119);
            plateLabel.Margin = new Padding(4, 0, 4, 0);
            plateLabel.Name = "plateLabel";
            plateLabel.Size = new Size(105, 30);
            plateLabel.TabIndex = 12;
            plateLabel.Text = "شماره پلاک";
            // 
            // lineLabel
            // 
            lineLabel.Location = new Point(1110, 119);
            lineLabel.Margin = new Padding(4, 0, 4, 0);
            lineLabel.Name = "lineLabel";
            lineLabel.Size = new Size(105, 30);
            lineLabel.TabIndex = 11;
            lineLabel.Text = "خط";
            // 
            // toLabel
            // 
            toLabel.Location = new Point(496, 58);
            toLabel.Margin = new Padding(4, 0, 4, 0);
            toLabel.Name = "toLabel";
            toLabel.Size = new Size(105, 30);
            toLabel.TabIndex = 10;
            toLabel.Text = "تا تاریخ";
            // 
            // fromLabel
            // 
            fromLabel.Location = new Point(1110, 58);
            fromLabel.Margin = new Padding(4, 0, 4, 0);
            fromLabel.Name = "fromLabel";
            fromLabel.Size = new Size(105, 30);
            fromLabel.TabIndex = 9;
            fromLabel.Text = "از تاریخ";
            // 
            // btnExcel
            // 
            btnExcel.Location = new Point(418, 295);
            btnExcel.Margin = new Padding(4, 4, 4, 4);
            btnExcel.Name = "btnExcel";
            btnExcel.Size = new Size(188, 42);
            btnExcel.TabIndex = 10;
            btnExcel.Text = "خروجی اکسل";
            btnExcel.UseVisualStyleBackColor = true;
            btnExcel.Click += btnExcel_Click;
            // 
            // btnSearch
            // 
            btnSearch.Location = new Point(628, 295);
            btnSearch.Margin = new Padding(4, 4, 4, 4);
            btnSearch.Name = "btnSearch";
            btnSearch.Size = new Size(188, 42);
            btnSearch.TabIndex = 9;
            btnSearch.Text = "جستجو";
            btnSearch.UseVisualStyleBackColor = true;
            btnSearch.Click += btnSearch_Click;
            // 
            // chkOverweight
            // 
            chkOverweight.AutoSize = true;
            chkOverweight.Location = new Point(806, 230);
            chkOverweight.Margin = new Padding(4, 4, 4, 4);
            chkOverweight.Name = "chkOverweight";
            chkOverweight.Size = new Size(189, 25);
            chkOverweight.TabIndex = 6;
            chkOverweight.Text = "خودروهای اضافه‌بار";
            chkOverweight.UseVisualStyleBackColor = true;
            // 
            // chkPlateImage
            // 
            chkPlateImage.AutoSize = true;
            chkPlateImage.Location = new Point(519, 230);
            chkPlateImage.Margin = new Padding(4, 4, 4, 4);
            chkPlateImage.Name = "chkPlateImage";
            chkPlateImage.Size = new Size(179, 25);
            chkPlateImage.TabIndex = 7;
            chkPlateImage.Text = "نمایش تصویر پلاک";
            chkPlateImage.UseVisualStyleBackColor = true;
            // 
            // chkHasPlate
            // 
            chkHasPlate.AutoSize = true;
            chkHasPlate.Location = new Point(238, 230);
            chkHasPlate.Margin = new Padding(4, 4, 4, 4);
            chkHasPlate.Name = "chkHasPlate";
            chkHasPlate.Size = new Size(245, 25);
            chkHasPlate.TabIndex = 8;
            chkHasPlate.Text = "فقط خودروهای دارای پلاک";
            chkHasPlate.UseVisualStyleBackColor = true;
            // 
            // nudMaxWeight
            // 
            nudMaxWeight.Location = new Point(259, 175);
            nudMaxWeight.Margin = new Padding(4, 4, 4, 4);
            nudMaxWeight.Maximum = new decimal(new int[] { 1000000, 0, 0, 0 });
            nudMaxWeight.Name = "nudMaxWeight";
            nudMaxWeight.Size = new Size(225, 28);
            nudMaxWeight.TabIndex = 5;
            nudMaxWeight.ThousandsSeparator = true;
            // 
            // nudMinWeight
            // 
            nudMinWeight.Location = new Point(872, 175);
            nudMinWeight.Margin = new Padding(4, 4, 4, 4);
            nudMinWeight.Maximum = new decimal(new int[] { 1000000, 0, 0, 0 });
            nudMinWeight.Name = "nudMinWeight";
            nudMinWeight.Size = new Size(225, 28);
            nudMinWeight.TabIndex = 4;
            nudMinWeight.ThousandsSeparator = true;
            // 
            // txtPlate
            // 
            txtPlate.BackColor = Color.White;
            txtPlate.Font = new Font("Tahoma", 11F, FontStyle.Bold);
            txtPlate.Location = new Point(146, 108);
            txtPlate.Margin = new Padding(4, 4, 4, 4);
            txtPlate.MinimumSize = new Size(312, 48);
            txtPlate.Name = "txtPlate";
            txtPlate.Padding = new Padding(5, 5, 5, 5);
            txtPlate.RightToLeft = RightToLeft.Yes;
            txtPlate.Size = new Size(338, 52);
            txtPlate.TabIndex = 3;
            // 
            // cmbLine
            // 
            cmbLine.FormattingEnabled = true;
            cmbLine.Location = new Point(872, 116);
            cmbLine.Margin = new Padding(4, 4, 4, 4);
            cmbLine.Name = "cmbLine";
            cmbLine.RightToLeft = RightToLeft.Yes;
            cmbLine.Size = new Size(224, 29);
            cmbLine.TabIndex = 2;
            cmbLine.Tag = "1";
            // 
            // dtTo
            // 
            dtTo.BackColor = Color.White;
            dtTo.BorderStyle = BorderStyle.FixedSingle;
            dtTo.Font = new Font("Tahoma", 9.5F);
            dtTo.Location = new Point(84, 48);
            dtTo.Margin = new Padding(4, 5, 4, 5);
            dtTo.MaxDate = new DateTime(2100, 12, 31, 23, 59, 59, 0);
            dtTo.MinDate = new DateTime(1900, 1, 1, 0, 0, 0, 0);
            dtTo.MinimumSize = new Size(224, 44);
            dtTo.Name = "dtTo";
            dtTo.RightToLeft = RightToLeft.Yes;
            dtTo.Size = new Size(400, 50);
            dtTo.TabIndex = 1;
            dtTo.Value = new DateTime(2026, 8, 5, 13, 54, 0, 0);
            // 
            // dtFrom
            // 
            dtFrom.BackColor = Color.White;
            dtFrom.BorderStyle = BorderStyle.FixedSingle;
            dtFrom.Font = new Font("Tahoma", 9.5F);
            dtFrom.Location = new Point(698, 48);
            dtFrom.Margin = new Padding(4, 5, 4, 5);
            dtFrom.MaxDate = new DateTime(2100, 12, 31, 23, 59, 59, 0);
            dtFrom.MinDate = new DateTime(1900, 1, 1, 0, 0, 0, 0);
            dtFrom.MinimumSize = new Size(224, 44);
            dtFrom.Name = "dtFrom";
            dtFrom.RightToLeft = RightToLeft.Yes;
            dtFrom.Size = new Size(400, 50);
            dtFrom.TabIndex = 0;
            dtFrom.Value = new DateTime(2026, 8, 5, 13, 54, 0, 0);
            // 
            // dgvVehicles
            // 
            dgvVehicles.AllowUserToAddRows = false;
            dgvVehicles.AllowUserToDeleteRows = false;
            dgvVehicles.AllowUserToOrderColumns = true;
            dgvVehicles.AllowUserToResizeRows = false;
            dataGridViewCellStyle1.BackColor = Color.FromArgb(248, 249, 251);
            dgvVehicles.AlternatingRowsDefaultCellStyle = dataGridViewCellStyle1;
            dgvVehicles.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            dgvVehicles.BackgroundColor = Color.White;
            dgvVehicles.BorderStyle = BorderStyle.None;
            dataGridViewCellStyle2.Alignment = DataGridViewContentAlignment.MiddleRight;
            dataGridViewCellStyle2.BackColor = Color.FromArgb(30, 30, 30);
            dataGridViewCellStyle2.Font = new Font("Tahoma", 9.5F, FontStyle.Bold);
            dataGridViewCellStyle2.ForeColor = Color.White;
            dataGridViewCellStyle2.Padding = new Padding(6, 0, 6, 0);
            dataGridViewCellStyle2.SelectionBackColor = Color.FromArgb(30, 30, 30);
            dataGridViewCellStyle2.SelectionForeColor = SystemColors.HighlightText;
            dataGridViewCellStyle2.WrapMode = DataGridViewTriState.True;
            dgvVehicles.ColumnHeadersDefaultCellStyle = dataGridViewCellStyle2;
            dgvVehicles.ColumnHeadersHeight = 46;
            dgvVehicles.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            dataGridViewCellStyle3.Alignment = DataGridViewContentAlignment.MiddleRight;
            dataGridViewCellStyle3.BackColor = Color.White;
            dataGridViewCellStyle3.Font = new Font("Tahoma", 9F);
            dataGridViewCellStyle3.ForeColor = SystemColors.ControlText;
            dataGridViewCellStyle3.Padding = new Padding(6, 2, 6, 2);
            dataGridViewCellStyle3.SelectionBackColor = Color.FromArgb(0, 120, 215);
            dataGridViewCellStyle3.SelectionForeColor = Color.White;
            dataGridViewCellStyle3.WrapMode = DataGridViewTriState.False;
            dgvVehicles.DefaultCellStyle = dataGridViewCellStyle3;
            dgvVehicles.EnableHeadersVisualStyles = false;
            dgvVehicles.GridColor = Color.FromArgb(220, 220, 220);
            dgvVehicles.Location = new Point(15, 390);
            dgvVehicles.Margin = new Padding(0, 10, 0, 0);
            dgvVehicles.MultiSelect = false;
            dgvVehicles.Name = "dgvVehicles";
            dgvVehicles.ReadOnly = true;
            dgvVehicles.RightToLeft = RightToLeft.Yes;
            dgvVehicles.RowHeadersVisible = false;
            dgvVehicles.RowHeadersWidth = 51;
            dgvVehicles.RowTemplate.Height = 32;
            dgvVehicles.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dgvVehicles.Size = new Size(1234, 418);
            dgvVehicles.TabIndex = 1;
            dgvVehicles.ColumnHeaderMouseClick += dgvVehicles_ColumnHeaderMouseClick;
            dgvVehicles.DataBindingComplete += dgvVehicles_DataBindingComplete;
            // 
            // _btnPrev
            // 
            _btnPrev.Location = new Point(129, 6);
            _btnPrev.Margin = new Padding(4, 4, 4, 4);
            _btnPrev.Name = "_btnPrev";
            _btnPrev.Size = new Size(112, 38);
            _btnPrev.TabIndex = 1;
            _btnPrev.Text = "قبلی";
            _btnPrev.UseVisualStyleBackColor = true;
            _btnPrev.Click += _btnPrev_Click;
            // 
            // _btnFirst
            // 
            _btnFirst.Location = new Point(4, 6);
            _btnFirst.Margin = new Padding(4, 4, 4, 4);
            _btnFirst.Name = "_btnFirst";
            _btnFirst.Size = new Size(112, 38);
            _btnFirst.TabIndex = 0;
            _btnFirst.Text = "اول";
            _btnFirst.UseVisualStyleBackColor = true;
            _btnFirst.Click += _btnFirst_Click;
            // 
            // _btnNext
            // 
            _btnNext.Location = new Point(469, 6);
            _btnNext.Margin = new Padding(4, 4, 4, 4);
            _btnNext.Name = "_btnNext";
            _btnNext.Size = new Size(112, 38);
            _btnNext.TabIndex = 3;
            _btnNext.Text = "بعدی";
            _btnNext.UseVisualStyleBackColor = true;
            _btnNext.Click += _btnNext_Click;
            // 
            // _btnLast
            // 
            _btnLast.Location = new Point(594, 6);
            _btnLast.Margin = new Padding(4, 4, 4, 4);
            _btnLast.Name = "_btnLast";
            _btnLast.Size = new Size(112, 38);
            _btnLast.TabIndex = 4;
            _btnLast.Text = "آخر";
            _btnLast.UseVisualStyleBackColor = true;
            _btnLast.Click += _btnLast_Click;
            // 
            // _cmbPageSize
            // 
            _cmbPageSize.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbPageSize.FormattingEnabled = true;
            _cmbPageSize.Items.AddRange(new object[] { "50", "100", "150", "200", "300", "400", "500", "1000", "10000" });
            _cmbPageSize.Location = new Point(361, 8);
            _cmbPageSize.Margin = new Padding(4, 4, 4, 4);
            _cmbPageSize.Name = "_cmbPageSize";
            _cmbPageSize.RightToLeft = RightToLeft.Yes;
            _cmbPageSize.Size = new Size(104, 28);
            _cmbPageSize.TabIndex = 2;
            _cmbPageSize.SelectedIndexChanged += _cmbPageSize_SelectedIndexChanged;
            // 
            // _pager
            // 
            _pager.Controls.Add(_btnFirst);
            _pager.Controls.Add(_btnPrev);
            _pager.Controls.Add(_lblPageInfo);
            _pager.Controls.Add(_cmbPageSize);
            _pager.Controls.Add(_btnNext);
            _pager.Controls.Add(_btnLast);
            _pager.Dock = DockStyle.Bottom;
            _pager.Location = new Point(15, 817);
            _pager.Margin = new Padding(4, 4, 4, 4);
            _pager.Name = "_pager";
            _pager.RightToLeft = RightToLeft.Yes;
            _pager.Size = new Size(1234, 50);
            _pager.TabIndex = 2;
            // 
            // _lblPageInfo
            // 
            _lblPageInfo.AutoSize = true;
            _lblPageInfo.Location = new Point(259, 12);
            _lblPageInfo.Margin = new Padding(4, 0, 4, 0);
            _lblPageInfo.Name = "_lblPageInfo";
            _lblPageInfo.Size = new Size(57, 20);
            _lblPageInfo.TabIndex = 7;
            _lblPageInfo.Text = "صفحه ۱";
            // 
            // VehicleReportForm
            // 
            AutoScaleDimensions = new SizeF(120F, 120F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1264, 882);
            Controls.Add(_pager);
            Controls.Add(dgvVehicles);
            Controls.Add(grpFilters);
            Icon = (Icon)resources.GetObject("$this.Icon");
            Margin = new Padding(4, 4, 4, 4);
            MinimumSize = new Size(1120, 738);
            Name = "VehicleReportForm";
            Padding = new Padding(15, 15, 15, 15);
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
            StartPosition = FormStartPosition.CenterParent;
            Text = "گزارش خودروها";
            grpFilters.ResumeLayout(false);
            grpFilters.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)nudMaxWeight).EndInit();
            ((System.ComponentModel.ISupportInitialize)nudMinWeight).EndInit();
            ((System.ComponentModel.ISupportInitialize)dgvVehicles).EndInit();
            _pager.ResumeLayout(false);
            _pager.PerformLayout();
            ResumeLayout(false);
        }

        #endregion

        private GroupBox grpFilters;
        private IranianPlateInput txtPlate;
        private ComboBox cmbLine;
        private ModernPersianDateTimePicker.ModernPersianDateTimePicker dtTo;
        private ModernPersianDateTimePicker.ModernPersianDateTimePicker dtFrom;
        private CheckBox chkOverweight;
        private CheckBox chkPlateImage;
        private CheckBox chkHasPlate;
        private NumericUpDown nudMaxWeight;
        private NumericUpDown nudMinWeight;
        private Button btnExcel;
        private Button btnSearch;
        private DataGridView dgvVehicles;
        private Label maxWeightLabel;
        private Label minWeightLabel;
        private Label plateLabel;
        private Label lineLabel;
        private Label toLabel;
        private Label fromLabel;
        private Button _btnPrev;
        private Button _btnFirst;
        private Button _btnNext;
        private Button _btnLast;
        private ComboBox _cmbPageSize;
        private Panel _pager;
        private Label _lblPageInfo;
    }
}