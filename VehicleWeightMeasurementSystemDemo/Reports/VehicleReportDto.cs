using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using VehicleWeightMeasurementSystemDemo.Controls;

namespace VehicleWeightMeasurementSystemDemo.Reports
{
    public class VehicleReportDto
    {
        public int Id { get; set; }

        public DateTime Timestamp { get; set; }

        public string PlateNumber { get; set; }

        /// <summary>
        /// Normalized plate text for UI display only. The original
        /// <see cref="PlateNumber"/> value is kept untouched for filtering,
        /// sorting, pagination, database operations and Excel export.
        /// </summary>
        public string PlateNumberDisplay =>
            IranianPlateHelper.NormalizeStoredPlateForDisplay(PlateNumber);

        public System.Drawing.Image? PlateImage { get; set; }

        public string LineName { get; set; }

        public double? Speed { get; set; }

        public double? TotalWeight { get; set; }

        public int? AxleCount { get; set; }

        public string? ADC1 { get; set; }
        public string? ADC2 { get; set; }
        public string? ADC3 { get; set; }
        public string? ADC4 { get; set; }

        public bool Overweight { get; set; }

        public double? AxleWeight1 { get; set; }
        public double? AxleWeight2 { get; set; }
        public double? AxleWeight3 { get; set; }
        public double? AxleWeight4 { get; set; }
        public double? AxleWeight5 { get; set; }
        public double? AxleWeight6 { get; set; }

        public double? Axle12 { get; set; }
        public double? Axle23 { get; set; }
        public double? Axle34 { get; set; }
        public double? Axle45 { get; set; }
        public double? Axle56 { get; set; }
    }
}
