using System;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystemDemo.ApplicationLayer.Configuration;
using VehicleWeightMeasurementSystemDemo.Domain.Services;
using VehicleWeightMeasurementSystemDemo.Domain.Weighing;
using Xunit;

namespace VehicleWeightMeasurementSystemDemo.Tests
{
    /// <summary>
    /// End-to-end checks for the weight/class/violation workflow: distances drive
    /// classification while the calibrated weight drives compliance limits,
    /// overweight and crime codes.
    /// </summary>
    public class VehicleViolationCalculationTests
    {
        private static VehicleClassificationSettings Config()
        {
            return new VehicleClassificationSettings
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
            };
        }

        private static VehicleDto CreateVehicle(
            double rawWeight,
            double speed,
            params double[] cumulativePositions)
        {
            var vehicle = new VehicleDto
            {
                AxleCount = cumulativePositions.Length,
                TotalWeight = rawWeight,
                Speed = speed
            };

            for (var i = 0; i < cumulativePositions.Length; i++)
            {
                vehicle.Axles.Add(new AxleDto
                {
                    AxleIndex = i + 1,
                    Distance = cumulativePositions[i]
                });
            }

            return vehicle;
        }

        // ─── Calibration ──────────────────────────────────────────────────────

        [Fact]
        public void Calibration_AppliesAlphaOnceAndRoundsLikePersistence()
        {
            Assert.Equal(15255d, VehicleWeightCalibration.Apply(10170, 1.5m));
            Assert.Equal(3939d, VehicleWeightCalibration.Apply(2626, 1.5m));
            Assert.Equal(34996d, VehicleWeightCalibration.Apply(23331, 1.5m));
        }

        [Fact]
        public void Calibration_AlphaOneKeepsRawWeight()
        {
            Assert.Equal(6960d, VehicleWeightCalibration.Apply(6960, 1m));
        }

        [Fact]
        public void Calibration_NullWeightStaysNull()
        {
            Assert.Null(VehicleWeightCalibration.Apply(null, 1.5m));
        }

        // ─── Whole workflow ────────────────────────────────────────────────────

        [Fact]
        public void Evaluate_UsesClassifiedClassAndCalibratedWeightForCompliance()
        {
            // 6 axles with consecutive distances 3.5, 1.5, 6.0, 1.5, 1.5 m
            // uniquely match class 14 (limit 40,000 kg).
            // 20,000 raw × 1.5 = 30,000 kg is within the configured maximum.
            var vehicle = CreateVehicle(20000, 80, 0, 3.5, 5.0, 11.0, 12.5, 14.0);
            var service = new VehicleComplianceService(Config());

            var assessment = VehicleViolationEvaluator.Evaluate(
                vehicle, Config(), service, 1.5m, plateRead: true);

            Assert.Equal(14, vehicle.VehicleClass);
            Assert.Equal(40000d, vehicle.MaxAllowedWeightForClass);
            Assert.Equal(0d, vehicle.TotalOverWeight);
            Assert.Null(vehicle.CrimeCodes);
            Assert.Empty(assessment.CrimeCodes);
            Assert.True(vehicle.Allowed);
        }

        [Fact]
        public void Evaluate_WeightAboveConfiguredClassMaximum_LeavesVehicleUnclassifiedWithoutGuessedViolation()
        {
            // 2 axles with a 4.8 m spacing match class 4 (maximum 10,000 kg).
            // 8,000 raw × 1.5 = 12,000 kg exceeds that configured maximum, so
            // classification returns WeightLimitExceeded and no class is guessed.
            var vehicle = CreateVehicle(8000, 120, 0, 4.8);
            var service = new VehicleComplianceService(Config());

            var assessment = VehicleViolationEvaluator.Evaluate(
                vehicle, Config(), service, 1.5m, plateRead: true);

            Assert.Null(vehicle.VehicleClass);
            Assert.Null(vehicle.CrimeCodes);
            Assert.False(vehicle.Allowed);
            Assert.Empty(assessment.CrimeCodes);
            Assert.False(assessment.WeightViolation);
            Assert.False(assessment.SpeedViolation);
        }

        [Fact]
        public void Evaluate_ReclassifiedVehicleUsesItsClassSpeedLimit()
        {
            // 2 axles with a 4.8 m spacing -> class 4 (heavy, 100 km/h).
            // 5,000 raw × 1.5 = 7,500 kg is below the class 4 weight limit, so
            // a 105 km/h pass is a speed violation only.
            var vehicle = CreateVehicle(5000, 105, 0, 4.8);
            var service = new VehicleComplianceService(Config());

            VehicleViolationEvaluator.Evaluate(vehicle, Config(), service, 1.5m, plateRead: true);

            Assert.Equal(4, vehicle.VehicleClass);
            Assert.Equal(100, vehicle.MaxAllowedSpeedForClass);
            Assert.Equal("2056", vehicle.CrimeCodes);
        }

        [Fact]
        public void Evaluate_NoViolationLeavesCrimeCodesNull()
        {
            // 2 axles with a 2.4 m spacing match only class 1 (limit 2,200 kg,
            // 110 km/h). 1,000 raw × 1.5 = 1,500 kg at 80 km/h is compliant.
            var vehicle = CreateVehicle(1000, 80, 0, 2.4);
            var service = new VehicleComplianceService(Config());

            var assessment = VehicleViolationEvaluator.Evaluate(
                vehicle, Config(), service, 1.5m, plateRead: true);

            Assert.Equal(1, vehicle.VehicleClass);
            Assert.True(assessment.IsCompliant);
            Assert.Null(vehicle.CrimeCodes);
            Assert.Equal(0d, vehicle.TotalOverWeight);
            Assert.True(vehicle.Allowed);
        }

        [Fact]
        public void Evaluate_UnreadPlateIsNotAllowedEvenWhenCompliant()
        {
            var vehicle = CreateVehicle(1000, 80, 0, 2.4);
            var service = new VehicleComplianceService(Config());

            var assessment = VehicleViolationEvaluator.Evaluate(
                vehicle, Config(), service, 1.5m, plateRead: false);

            Assert.Equal(1, vehicle.VehicleClass);
            Assert.True(assessment.IsCompliant);
            Assert.Null(vehicle.CrimeCodes);
            Assert.False(vehicle.Allowed);
        }

        [Fact]
        public void Evaluate_AmbiguousClassificationLeavesVehicleUnclassifiedAndNotAllowed()
        {
            // 5 axles with matching distances fit both class 12 and class 13.
            var vehicle = CreateVehicle(30000, 80, 0, 3.5, 9.5, 11.0, 12.5);
            var service = new VehicleComplianceService(Config());

            var assessment = VehicleViolationEvaluator.Evaluate(
                vehicle, Config(), service, 1.5m, plateRead: true);

            Assert.Null(vehicle.VehicleClass);
            Assert.Null(vehicle.CrimeCodes);
            Assert.False(vehicle.Allowed);
            Assert.Equal(0, assessment.VehicleClass);
            Assert.Equal(0, assessment.MaxAllowedSpeedForClass);
            Assert.Empty(assessment.CrimeCodes);
            Assert.False(assessment.WeightViolation);
            Assert.False(assessment.SpeedViolation);
        }

        [Fact]
        public void Evaluate_MissingAxleDistancesLeavesVehicleUnclassified()
        {
            var vehicle = new VehicleDto { AxleCount = 2, TotalWeight = 3000, Speed = 80 };
            var service = new VehicleComplianceService(Config());

            VehicleViolationEvaluator.Evaluate(vehicle, Config(), service, 1.0m, plateRead: true);

            Assert.Null(vehicle.VehicleClass);
            Assert.Null(vehicle.CrimeCodes);
            Assert.False(vehicle.Allowed);
        }

        // ─── Thresholds and configuration ─────────────────────────────────────

        [Fact]
        public void Assess_ValuesExactlyAtThresholdsAreNotViolations()
        {
            var service = new VehicleComplianceService(Config());

            // سرعت و وزن سبک: دقیقاً روی آستانه مجاز است؛ فقط بیشتر از آن تخلف است.
            Assert.Empty(service.Assess(1, speedKmh: 110, totalWeightKg: 2200).CrimeCodes);
            Assert.Single(service.Assess(1, speedKmh: 110.1, totalWeightKg: 2200).CrimeCodes);
            Assert.Single(service.Assess(1, speedKmh: 110, totalWeightKg: 2200.1).CrimeCodes);

            // وزن سنگین: دقیقاً ۱۱۰٪ مجاز و بیشتر از آن تخلف است.
            Assert.Empty(service.Assess(4, speedKmh: 80, totalWeightKg: 11000).CrimeCodes);
            Assert.Single(service.Assess(4, speedKmh: 80, totalWeightKg: 11000.1).CrimeCodes);
        }

        [Fact]
        public void Assess_ZeroSpeedCodeIsRejectedInsteadOfPersistingZero()
        {
            var settings = Config();
            settings.CrimeCodes.SpeedViolation = 0;
            var service = new VehicleComplianceService(settings);

            Assert.Throws<InvalidOperationException>(
                () => service.Assess(1, speedKmh: 120, totalWeightKg: 1500));
        }

        [Fact]
        public void Assess_ZeroWeightCodeIsRejectedInsteadOfPersistingZero()
        {
            var settings = Config();
            settings.CrimeCodes.WeightViolation = 0;
            var service = new VehicleComplianceService(settings);

            Assert.Throws<InvalidOperationException>(
                () => service.Assess(4, speedKmh: 80, totalWeightKg: 12000));
        }

        [Fact]
        public void UpdateSettings_AppliesNewLimitsImmediately()
        {
            var service = new VehicleComplianceService(Config());
            Assert.Empty(service.Assess(1, speedKmh: 100, totalWeightKg: 1500).CrimeCodes);

            var updated = Config();
            updated.Speed.LightVehicleThresholdKmh = 90;
            service.UpdateSettings(updated);

            Assert.Equal(new long[] { 2056 }, service.Assess(1, speedKmh: 100, totalWeightKg: 1500).CrimeCodes);
        }

        [Fact]
        public void AppSettings_ConfiguredCrimeCodesAreLoadedAndUsed()
        {
            var config = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.demo.json", optional: false)
                .Build();

            var settings = config.GetSection("VehicleClassification").Get<VehicleClassificationSettings>();

            Assert.NotNull(settings);
            Assert.Equal(2056, settings!.CrimeCodes.SpeedViolation);
            Assert.Equal(2020, settings.CrimeCodes.WeightViolation);
            Assert.Equal(110, settings.Speed.LightVehicleThresholdKmh);
            Assert.Equal(100, settings.Speed.HeavyVehicleThresholdKmh);

            var service = new VehicleComplianceService(settings);
            var codes = service.Assess(4, speedKmh: 120, totalWeightKg: 12000).CrimeCodes;
            Assert.Equal("2056,2020", VehicleComplianceService.FormatCrimeCodes(codes));
        }

        [Fact]
        public void MissingConfigurationSection_FallsBackToDocumentedDefaults()
        {
            var services = new ServiceCollection();
            var config = new ConfigurationBuilder().Build();

            services.Configure<VehicleClassificationSettings>(
                config.GetSection("VehicleClassification"));

            using var provider = services.BuildServiceProvider();
            var settings = provider
                .GetRequiredService<IOptions<VehicleClassificationSettings>>()
                .Value;

            Assert.Equal(2056, settings.CrimeCodes.SpeedViolation);
            Assert.Equal(2020, settings.CrimeCodes.WeightViolation);
        }

        [Fact]
        public void FormatCrimeCodes_UsesCommaSeparatedStorageFormat()
        {
            Assert.Null(VehicleComplianceService.FormatCrimeCodes(Array.Empty<long>()));
            Assert.Equal("2056", VehicleComplianceService.FormatCrimeCodes(new long[] { 2056 }));
            Assert.Equal("2056,2020", VehicleComplianceService.FormatCrimeCodes(new long[] { 2056, 2020 }));
        }
    }
}
