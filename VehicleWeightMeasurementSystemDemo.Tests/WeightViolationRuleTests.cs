using VehicleWeightMeasurementSystemDemo.ApplicationLayer.Configuration;
using VehicleWeightMeasurementSystemDemo.Domain.Services;
using Xunit;

namespace VehicleWeightMeasurementSystemDemo.Tests
{
    /// <summary>
    /// Regression tests for the weight-violation crime-code rules:
    /// heavy vehicles (classes 4..14, including buses 5 and 6) must exceed
    /// 110% of their class limit; light/other classes are flagged as soon as
    /// they exceed their standard permitted weight.
    /// </summary>
    public class WeightViolationRuleTests
    {
        private const long WeightCrimeCode = 2020;

        private static VehicleComplianceService CreateService() =>
            new(new VehicleClassificationSettings
            {
                MaxAllowedWeightByClass = new()
                {
                    [1] = 2200,
                    [2] = 3500,
                    [3] = 6000,
                    [4] = 10000,
                    [5] = 15000,
                    [6] = 23000,
                    [7] = 18000,
                    [8] = 23000,
                    [9] = 24000,
                    [10] = 27000,
                    [11] = 30000,
                    [12] = 32000,
                    [13] = 38000,
                    [14] = 40000
                }
            });

        private static VehicleComplianceService CreateServiceWithClassWeights(
            params (int VehicleClass, double StandardWeightKg)[] weights)
        {
            var settings = new VehicleClassificationSettings();
            foreach (var (vehicleClass, standardWeightKg) in weights)
            {
                settings.MaxAllowedWeightByClass[vehicleClass] = standardWeightKg;
            }

            return new VehicleComplianceService(settings);
        }

        // ─── Buses: no separate 20,000 kg floor ───────────────────────────────

        [Fact]
        public void BusWeighingTwentyThousandKg_IsJudgedOnlyBy110PercentThreshold()
        {
            // Class 5 standard = 15,000; 110% = 16,500. The old 20,000 kg floor
            // is gone, so 20,000 kg now violates the 110% rule.
            var result = CreateService().Assess(
                5,
                speedKmh: 80,
                totalWeightKg: 20000);

            Assert.True(result.WeightViolation);
            Assert.Equal(new[] { WeightCrimeCode }, result.CrimeCodes);
            Assert.Equal(5000d, result.TotalOverWeight);
        }

        [Theory]
        [InlineData(5, 16000, 18000)]
        [InlineData(6, 17000, 19000)]
        public void BusBelowTwentyThousandKgButAbove110Percent_AssignsWeightViolation(
            int vehicleClass, double standardWeightKg, double weightKg)
        {
            // 18,000 > 16,000 × 110% = 17,600 and 19,000 > 17,000 × 110% = 18,700;
            // both buses are below 20,000 kg and must still trigger code 2020.
            var result = CreateServiceWithClassWeights((vehicleClass, standardWeightKg))
                .Assess(vehicleClass, speedKmh: 80, totalWeightKg: weightKg);

            Assert.True(result.WeightViolation);
            Assert.Equal(new[] { WeightCrimeCode }, result.CrimeCodes);
        }

        [Theory]
        [InlineData(5, 16000, 17600)]
        [InlineData(6, 17000, 18700)]
        public void BusAtExactly110Percent_HasNoWeightViolation(
            int vehicleClass, double standardWeightKg, double weightKg)
        {
            var result = CreateServiceWithClassWeights((vehicleClass, standardWeightKg))
                .Assess(vehicleClass, speedKmh: 80, totalWeightKg: weightKg);

            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Theory]
        [InlineData(5, 16000, 17599)]
        [InlineData(6, 17000, 18699)]
        public void BusBelow110Percent_HasNoWeightViolation(
            int vehicleClass, double standardWeightKg, double weightKg)
        {
            var result = CreateServiceWithClassWeights((vehicleClass, standardWeightKg))
                .Assess(vehicleClass, speedKmh: 80, totalWeightKg: weightKg);

            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Theory]
        [InlineData(5, 16500)]  // 15,000 × 110%
        [InlineData(6, 25300)] // 23,000 × 110%
        public void BusAtConfigured110Percent_HasNoWeightViolation(int vehicleClass, double weightKg)
        {
            // The threshold is strict: exactly 110% is not a violation.
            var result = CreateService().Assess(vehicleClass, speedKmh: 80, totalWeightKg: weightKg);

            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Theory]
        [InlineData(5, 16501)]  // 15,000 × 110% = 16,500
        [InlineData(6, 25301)] // 23,000 × 110% = 25,300
        public void BusAboveConfigured110Percent_AssignsWeightViolation(int vehicleClass, double weightKg)
        {
            var result = CreateService().Assess(vehicleClass, speedKmh: 80, totalWeightKg: weightKg);

            Assert.True(result.WeightViolation);
            Assert.Equal(new[] { WeightCrimeCode }, result.CrimeCodes);
        }

        [Fact]
        public void BusAboveTwentyThousandKgButWithin110Percent_HasNoWeightViolation()
        {
            // Class 6 standard = 23,000; 110% = 25,300.
            var result = CreateService().Assess(
                6,
                speedKmh: 80,
                totalWeightKg: 25000);

            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Fact]
        public void BusSpeedViolation_StillUsesSpeedCodeOnly()
        {
            // Bus classes use the heavy speed limit (100 km/h); weight 15,000
            // equals the class 5 standard and must not add code 2020.
            var result = CreateService().Assess(
                5,
                speedKmh: 120,
                totalWeightKg: 15000);

            Assert.True(result.SpeedViolation);
            Assert.False(result.WeightViolation);
            Assert.Equal(new long[] { 2056 }, result.CrimeCodes);
        }

        // ─── Heavy vehicles: unchanged strict 110% rule ───────────────────────

        [Theory]
        [InlineData(4, 11001)]  // 10,000 × 110% = 11,000
        [InlineData(7, 19801)]  // 18,000 × 110% = 19,800
        [InlineData(14, 44001)] // 40,000 × 110% = 44,000
        public void HeavyVehicleExceeding110Percent_AssignsWeightViolation(int vehicleClass, double weightKg)
        {
            var result = CreateService().Assess(vehicleClass, speedKmh: 80, totalWeightKg: weightKg);

            Assert.True(result.WeightViolation);
            Assert.Equal(new[] { WeightCrimeCode }, result.CrimeCodes);
        }

        [Theory]
        [InlineData(4, 11000)]
        [InlineData(14, 44000)]
        public void HeavyVehicleAtExactly110Percent_HasNoWeightViolation(int vehicleClass, double weightKg)
        {
            var result = CreateService().Assess(vehicleClass, speedKmh: 80, totalWeightKg: weightKg);

            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Theory]
        [InlineData(4, 10999)]
        [InlineData(14, 43999)]
        public void HeavyVehicleBelow110Percent_HasNoWeightViolation(int vehicleClass, double weightKg)
        {
            var result = CreateService().Assess(vehicleClass, speedKmh: 80, totalWeightKg: weightKg);

            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Fact]
        public void HeavyVehicleAtExactlyTwentyTwoThousandKg_NoViolation()
        {
            // Standard 20,000 × 110% = 22,000; equality must not trigger.
            var result = CreateServiceWithClassWeights((4, 20000))
                .Assess(4, speedKmh: 80, totalWeightKg: 22000);

            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Fact]
        public void HeavyVehicleAtTwentyTwoThousandAndOneKg_AssignsViolation()
        {
            var result = CreateServiceWithClassWeights((4, 20000))
                .Assess(4, speedKmh: 80, totalWeightKg: 22001);

            Assert.True(result.WeightViolation);
            Assert.Equal(new[] { WeightCrimeCode }, result.CrimeCodes);
        }

        // ─── Light and other classes: existing standard-weight rule unchanged ─

        [Theory]
        [InlineData(1, 3000)] // standard 2,200
        [InlineData(2, 4000)] // standard 3,500
        [InlineData(3, 7000)] // standard 6,000
        public void LightVehicleOverStandardWeight_AssignsWeightViolation(int vehicleClass, double weightKg)
        {
            var result = CreateService().Assess(vehicleClass, speedKmh: 80, totalWeightKg: weightKg);

            Assert.True(result.WeightViolation);
            Assert.Equal(new[] { WeightCrimeCode }, result.CrimeCodes);
        }

        [Theory]
        [InlineData(1, 2200)]
        [InlineData(2, 3500)]
        [InlineData(3, 6000)]
        public void LightVehicleAtExactlyStandardWeight_HasNoWeightViolation(int vehicleClass, double weightKg)
        {
            var result = CreateService().Assess(vehicleClass, speedKmh: 80, totalWeightKg: weightKg);

            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(15)]
        public void UnknownVehicleClass_HasNoGuessedViolationsEvenAboveThreshold(int vehicleClass)
        {
            // Unknown/unclassified classes must not receive guessed violations.
            var result = CreateService().Assess(vehicleClass, speedKmh: 80, totalWeightKg: 44000.1);

            Assert.Equal(0, result.VehicleClass);
            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(15)]
        public void UnknownVehicleClass_HasNoGuessedViolationsAtThreshold(int vehicleClass)
        {
            var result = CreateService().Assess(vehicleClass, speedKmh: 80, totalWeightKg: 44000);

            Assert.Equal(0, result.VehicleClass);
            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Fact]
        public void SpeedViolationLogic_RemainsUnchanged()
        {
            // Light class: 120 > 110 and 3,000 > 2,200 → both codes.
            var light = CreateService().Assess(1, speedKmh: 120, totalWeightKg: 3000);
            Assert.True(light.SpeedViolation);
            Assert.True(light.WeightViolation);
            Assert.Equal(new long[] { 2056, 2020 }, light.CrimeCodes);

            // Heavy class: 120 > 100 and 12,000 > 11,000 → both codes, no duplicates.
            var heavy = CreateService().Assess(4, speedKmh: 120, totalWeightKg: 12000);
            Assert.True(heavy.SpeedViolation);
            Assert.True(heavy.WeightViolation);
            Assert.Equal(new long[] { 2056, 2020 }, heavy.CrimeCodes);
        }
    }
}
