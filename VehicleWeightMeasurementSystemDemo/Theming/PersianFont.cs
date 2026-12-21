using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;

namespace VehicleWeightMeasurementSystemDemo.Theming
{
    /// <summary>
    /// Shared Persian UI font resolver. Prefers Vazirmatn when it is installed,
    /// then falls back to widely available Windows Persian-capable fonts so text
    /// stays readable on clean machines.
    /// </summary>
    public static class PersianFont
    {
        private static readonly string ResolvedFamilyName = ResolveFamilyName();

        public static string FamilyName => ResolvedFamilyName;

        public static Font Create(float size, FontStyle style = FontStyle.Regular)
            => new(ResolvedFamilyName, size, style);

        private static string ResolveFamilyName()
        {
            string[] preferred =
            {
                "Vazirmatn",
                "Vazir",
                "IRANSans",
                "Sahel",
                "Tahoma",
                "Segoe UI"
            };

            try
            {
                using var installed = new InstalledFontCollection();
                var names = new HashSet<string>(
                    installed.Families.Select(f => f.Name),
                    StringComparer.OrdinalIgnoreCase);

                foreach (string candidate in preferred)
                {
                    if (names.Contains(candidate))
                        return candidate;
                }
            }
            catch
            {
                // Fall through to Tahoma which ships with Windows.
            }

            return "Tahoma";
        }
    }
}
