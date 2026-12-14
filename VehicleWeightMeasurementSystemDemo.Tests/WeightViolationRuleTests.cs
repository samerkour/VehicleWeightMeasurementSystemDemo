using VehicleWeightMeasurementSystemDemo.ApplicationLayer.Configuration;
using VehicleWeightMeasurementSystemDemo.Domain.Services;
using Xunit;

namespace VehicleWeightMeasurementSystemDemo.Tests
{
    /// <summary>
    /// Regression tests for the weight-violation crime-code rules:
    /// heavy vehicles must exceed 110% of their class limit, buses must also
    /// exceed 20,000 kg, and light/other classes are flagged as soon as they
    /// exceed their standard permitted weight.
    /// </summary>
    public class WeightViolationRuleTests
    {
        private const long WeightCrimeCode = 2020;

        private static VehicleComplianceService CreateService() =>
            new(new VehicleClassificationSettings());

        [Fact]
        public void BusWeighingExactlyTwentyThousandKg_HasNoWeightViolation()
        {
            // Class 5 standard = 15,000; 20,000 is above 110% (16,500)
            // but the bus floor is strict, so 20,000 itself must not trigger.
            var result = CreateService().Assess(
                VehicleComplianceService.BusTwoAxleClass,
                speedKmh: 80,
                totalWeightKg: 20000);

            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
            Assert.Equal(5000d, result.TotalOverWeight);
        }

        [Fact]
        public void BusAboveTwentyThousandKgButWithin110Percent_HasNoWeightViolation()
        {
            // Class 6 standard = 23,000; 110% = 25,300.
            var result = CreateService().Assess(
                VehicleComplianceService.BusThreeAxleClass,
                speedKmh: 80,
                totalWeightKg: 25000);

            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Fact]
        public void BusAtExactly110Percent_HasNoWeightViolation()
        {
            // 23,000 × 110% = 25,300; the threshold is strict.
            var result = CreateService().Assess(
                VehicleComplianceService.BusThreeAxleClass,
                speedKmh: 80,
                totalWeightKg: 25300);

            Assert.False(result.WeightViolation);
            Assert.Empty(result.CrimeCodes);
        }

        [Theory]
        [InlineData(VehicleComplianceService.BusTwoAxleClass, 20001)]   // 110% = 16,500
        [InlineData(VehicleComplianceService.BusThreeAxleClass, 25301)] // 110% = 25,300
        public void BusExceedingBothThresholds_AssignsWeightViolation(int vehicleClass, double weightKg)
        {
            var result = CreateService().Assess(vehicleClass, speedKmh: 80, totalWeightKg: weightKg);

            Assert.True(result.WeightViolation);
            Assert.Equal(new[] { WeightCrimeCode }, result.CrimeCodes);
        }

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
        public void OtherVehicleCategoriesOverStandardWeight_AssignWeightViolation(int vehicleClass)
        {
            // Unknown classes fall back to WeightViolationThresholdKg = 44,000.
            var result = CreateService().Assess(vehicleClass, speedKmh: 80, totalWeightKg: 44000.1);

            Assert.True(result.WeightViolation);
            Assert.Equal(new[] { WeightCrimeCode }, result.CrimeCodes);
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
