using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Configuration;
using VehicleWeightMeasurementSystemDemo.ApplicationLayer.Configuration;
using VehicleWeightMeasurementSystemDemo.Domain.Entities;
using VehicleWeightMeasurementSystemDemo.Domain.Services;
using VehicleWeightMeasurementSystemDemo.Domain.Weighing;
using Xunit;

namespace VehicleWeightMeasurementSystemDemo.Tests
{
    /// <summary>
    /// Deterministic 14-class classification tests: axle count + ordered
    /// consecutive axle distances + validated total weight filtered against the
    /// existing configured MaxAllowedWeightByClass values.
    /// </summary>
    public class VehicleClassificationTests
    {
        public static IEnumerable<object[]> TwoAxleBoundaryCases => new[]
        {
            new object[] { 2.29m, Array.Empty<int>() },
            new object[] { 2.3m, new[] { 1 } },
            new object[] { 2.49m, new[] { 1 } },
            new object[] { 2.5m, new[] { 1, 2 } },
            new object[] { 2.6m, new[] { 1, 2 } },
            new object[] { 3.0m, new[] { 1, 2, 3 } },
            new object[] { 3.2m, new[] { 1, 2, 3 } },
            new object[] { 3.3m, new[] { 2, 3 } },
            new object[] { 3.5m, new[] { 2, 3, 4 } },
            new object[] { 3.8m, new[] { 2, 3, 4 } },
            new object[] { 4.0m, new[] { 3, 4 } },
            new object[] { 4.5m, new[] { 3, 4 } },
            new object[] { 4.51m, new[] { 4 } },
            new object[] { 4.8m, new[] { 4 } },
            new object[] { 4.99m, new[] { 4 } },
            new object[] { 5.0m, new[] { 4, 5 } },
            new object[] { 5.5m, new[] { 4, 5 } },
            new object[] { 6.0m, new[] { 4, 5 } },
            new object[] { 6.01m, new[] { 5 } },
            new object[] { 6.5m, new[] { 5 } },
            new object[] { 7.5m, new[] { 5 } },
            new object[] { 7.51m, Array.Empty<int>() }
        };

        public static IEnumerable<object[]> NonPositiveDistanceCases => new[]
        {
            new object[] { 2, new[] { 0m } },
            new object[] { 2, new[] { -0.1m } },
            new object[] { 2, new[] { -1.5m } },
            new object[] { 3, new[] { 6.0m, 0m } },
            new object[] { 3, new[] { 6.0m, -0.1m } }
        };

        public static IEnumerable<object[]> InvalidWeightCases => new[]
        {
            new object[] { 0m },
            new object[] { -1m },
            new object[] { decimal.MinValue }
        };

        public static IEnumerable<object[]> NoMatchCases => new[]
        {
            new object[] { 2, new[] { 2.29m } },
            new object[] { 2, new[] { 7.51m } },
            new object[] { 3, new[] { 2.0m, 1.5m } },
            new object[] { 4, new[] { 4.0m, 3.0m, 1.5m } },
            new object[] { 6, new[] { 3.5m, 1.5m, 1.5m, 6.0m, 1.5m } }
        };

        public static IEnumerable<object[]> NonIncreasingPositionCases => new[]
        {
            new object[] { new[] { 0d, 6d, 6d } },
            new object[] { new[] { 0d, 6d, 5d } },
            new object[] { new[] { 0d, 0d, 1.5d } }
        };

        public static IEnumerable<object[]> MissingDtoDistanceCases => new[]
        {
            new object[] { new[] { (double?)null, (double?)6.0 }, "AxleIndex 1" },
            new object[] { new[] { (double?)0, (double?)null }, "AxleIndex 2" },
            new object[] { new[] { (double?)0, (double?)null, (double?)7.5 }, "AxleIndex 2" }
        };

        public static IEnumerable<object[]> InvalidDtoDistanceCases => new[]
        {
            new object[] { new[] { (double?)0, double.NaN }, "Invalid distance for AxleIndex 2" },
            new object[] { new[] { (double?)0, double.PositiveInfinity }, "Invalid distance for AxleIndex 2" },
            new object[] { new[] { (double?)0, double.NegativeInfinity }, "Invalid distance for AxleIndex 2" },
            new object[] { new[] { (double?)0, -0.5 }, "Invalid distance for AxleIndex 2" },
            new object[] { new[] { (double?)0, 0.0 }, "strictly increasing" }
        };

        public static IEnumerable<object[]> InvalidDtoWeightCases => new[]
        {
            new object[] { double.NaN },
            new object[] { double.PositiveInfinity },
            new object[] { double.NegativeInfinity },
            new object[] { double.MaxValue },
            new object[] { 0d },
            new object[] { -1d }
        };

        private static VehicleClassificationSettings CreateSettings()
        {
            return new VehicleClassificationSettings
            {
                MaxAllowedWeightByClass = new Dictionary<int, double>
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

        private static VehicleDto CreateDto(double? weight, params double[] cumulativePositions)
        {
            var vehicle = new VehicleDto
            {
                AxleCount = cumulativePositions.Length,
                TotalWeight = weight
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

        [Fact]
        public void RulesTable_ContainsClasses1Through14WithOrderedPairwiseRanges()
        {
            var rules = VehicleClassificationRules.All;

            Assert.Equal(14, rules.Count);
            Assert.Equal(
                Enumerable.Range(1, 14),
                rules.Select(rule => rule.VehicleClass).OrderBy(classId => classId));

            foreach (var rule in rules)
            {
                Assert.InRange(rule.AxleCount, 2, 6);
                Assert.Equal(rule.AxleCount - 1, rule.DistanceRanges.Count);
                Assert.False(string.IsNullOrWhiteSpace(rule.VehicleType));

                foreach (var range in rule.DistanceRanges)
                {
                    Assert.True(range.MinimumMeters > 0);
                    Assert.True(range.MaximumMeters >= range.MinimumMeters);
                }
            }
        }

        [Fact]
        public void DistanceRange_IsInclusiveAtBothBounds()
        {
            var range = new AxleDistanceRange(2.3m, 3.2m);

            Assert.True(range.Contains(2.3m));
            Assert.True(range.Contains(2.75m));
            Assert.True(range.Contains(3.2m));
            Assert.False(range.Contains(2.2999m));
            Assert.False(range.Contains(3.2001m));
        }

        [Fact]
        public void EveryRule_AcceptsItsMinimumAndMaximumOrderedDistancesInclusively()
        {
            var settings = CreateSettings();
            foreach (var rule in VehicleClassificationRules.All)
            {
                var minimums = rule.DistanceRanges.Select(range => range.MinimumMeters).ToArray();
                var maximums = rule.DistanceRanges.Select(range => range.MaximumMeters).ToArray();

                var minResult = VehicleClassifier.ClassifyVehicle(rule.AxleCount, minimums, 1000m, settings);
                var maxResult = VehicleClassifier.ClassifyVehicle(rule.AxleCount, maximums, 1000m, settings);

                Assert.Contains(rule.VehicleClass, minResult.CandidateClasses);
                Assert.Contains(rule.VehicleClass, maxResult.CandidateClasses);
                Assert.True(minResult.IsSuccessful || minResult.IsAmbiguous);
                Assert.True(maxResult.IsSuccessful || maxResult.IsAmbiguous);
                Assert.True(minResult.TotalWeightValidated);
                Assert.True(maxResult.TotalWeightValidated);
            }
        }

        [Theory]
        [MemberData(nameof(TwoAxleBoundaryCases))]
        public void TwoAxleDistance_RespectsInclusiveOrderedRanges(
            decimal distance,
            int[] expectedCandidates)
        {
            var result = VehicleClassifier.ClassifyVehicle(
                2,
                new[] { distance },
                1000m,
                CreateSettings());

            Assert.Equal(expectedCandidates, result.CandidateClasses.ToArray());
            Assert.Equal(1000m, result.TotalWeight);
            Assert.True(result.TotalWeightValidated);

            if (expectedCandidates.Length == 1)
            {
                Assert.Equal(VehicleClassificationStatus.Success, result.Status);
                Assert.True(result.IsSuccessful);
                Assert.False(result.IsAmbiguous);
                Assert.Equal(expectedCandidates[0], result.VehicleClass);
                Assert.Equal(CreateSettings().MaxAllowedWeightByClass[expectedCandidates[0]], (double)result.MaximumAllowedWeight!.Value);
            }
            else if (expectedCandidates.Length == 0)
            {
                Assert.Equal(VehicleClassificationStatus.Unclassified, result.Status);
                Assert.False(result.IsSuccessful);
                Assert.False(result.IsAmbiguous);
                Assert.Null(result.VehicleClass);
                Assert.Null(result.MaximumAllowedWeight);
                Assert.Contains("No vehicle class matches", result.FailureReason);
            }
            else
            {
                Assert.Equal(VehicleClassificationStatus.Ambiguous, result.Status);
                Assert.False(result.IsSuccessful);
                Assert.True(result.IsAmbiguous);
                Assert.Null(result.VehicleClass);
                Assert.Null(result.VehicleType);
                Assert.Null(result.MaximumAllowedWeight);
                Assert.Contains("Ambiguous classification", result.FailureReason);
            }
        }

        [Fact]
        public void UniqueAxleConfigurations_WithValidWeight_ReturnUniqueClassAndConfiguredMaximum()
        {
            var settings = CreateSettings();

            var cases = new[]
            {
                (Class: 1, Distances: new[] { 2.4m }, Weight: 2000m, Max: 2200m),
                (Class: 4, Distances: new[] { 4.8m }, Weight: 8000m, Max: 10000m),
                (Class: 5, Distances: new[] { 6.5m }, Weight: 12000m, Max: 15000m),
                (Class: 6, Distances: new[] { 6.0m, 1.5m }, Weight: 20000m, Max: 23000m),
                (Class: 7, Distances: new[] { 4.0m, 1.5m }, Weight: 15000m, Max: 18000m),
                (Class: 8, Distances: new[] { 4.0m, 6.0m }, Weight: 20000m, Max: 23000m),
                (Class: 9, Distances: new[] { 4.0m, 1.5m, 1.5m }, Weight: 20000m, Max: 24000m),
                (Class: 14, Distances: new[] { 3.5m, 1.5m, 6.0m, 1.5m, 1.5m }, Weight: 30000m, Max: 40000m)
            };

            foreach (var testCase in cases)
            {
                var result = VehicleClassifier.ClassifyVehicle(
                    testCase.Distances.Length + 1,
                    testCase.Distances,
                    testCase.Weight,
                    settings);

                Assert.Equal(VehicleClassificationStatus.Success, result.Status);
                Assert.True(result.IsSuccessful);
                Assert.False(result.IsAmbiguous);
                Assert.Equal(testCase.Class, result.VehicleClass);
                Assert.Equal(new[] { testCase.Class }, result.CandidateClasses.ToArray());
                Assert.NotNull(result.VehicleType);
                Assert.Equal(testCase.Weight, result.TotalWeight);
                Assert.Equal(testCase.Max, result.MaximumAllowedWeight);
                Assert.True(result.TotalWeightValidated);
                Assert.Null(result.FailureReason);
            }
        }

        [Fact]
        public void WeightEqualToConfiguredMaximum_RemainsEligible()
        {
            var settings = CreateSettings();

            var class1 = VehicleClassifier.ClassifyVehicle(2, new[] { 2.4m }, 2200m, settings);
            var class4 = VehicleClassifier.ClassifyVehicle(2, new[] { 4.8m }, 10000m, settings);

            Assert.Equal(VehicleClassificationStatus.Success, class1.Status);
            Assert.Equal(1, class1.VehicleClass);
            Assert.Equal(2200m, class1.MaximumAllowedWeight);

            Assert.Equal(VehicleClassificationStatus.Success, class4.Status);
            Assert.Equal(4, class4.VehicleClass);
            Assert.Equal(10000m, class4.MaximumAllowedWeight);
        }

        [Fact]
        public void WeightExceedingAllMatchingMaximums_ReturnsWeightLimitExceeded()
        {
            var result = VehicleClassifier.ClassifyVehicle(
                2,
                new[] { 2.4m },
                2200.01m,
                CreateSettings());

            Assert.Equal(VehicleClassificationStatus.WeightLimitExceeded, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.Null(result.VehicleClass);
            Assert.Null(result.VehicleType);
            Assert.Empty(result.CandidateClasses);
            Assert.Null(result.MaximumAllowedWeight);
            Assert.Equal(2200.01m, result.TotalWeight);
            Assert.True(result.TotalWeightValidated);
            Assert.Contains("exceeds", result.FailureReason);
        }

        [Fact]
        public void Classes2And3_UseConfiguredMaximumWeightsToDifferentiate()
        {
            var settings = CreateSettings();
            var distances = new[] { 3.3m };

            var bothEligible = VehicleClassifier.ClassifyVehicle(2, distances, 3000m, settings);
            Assert.Equal(VehicleClassificationStatus.Ambiguous, bothEligible.Status);
            Assert.Equal(new[] { 2, 3 }, bothEligible.CandidateClasses.ToArray());
            Assert.Null(bothEligible.VehicleClass);

            var exactClass2Maximum = VehicleClassifier.ClassifyVehicle(2, distances, 3500m, settings);
            Assert.Equal(VehicleClassificationStatus.Ambiguous, exactClass2Maximum.Status);
            Assert.Equal(new[] { 2, 3 }, exactClass2Maximum.CandidateClasses.ToArray());

            var class2Exceeded = VehicleClassifier.ClassifyVehicle(2, distances, 4000m, settings);
            Assert.Equal(VehicleClassificationStatus.Success, class2Exceeded.Status);
            Assert.Equal(3, class2Exceeded.VehicleClass);
            Assert.Equal(new[] { 3 }, class2Exceeded.CandidateClasses.ToArray());
            Assert.Equal(6000m, class2Exceeded.MaximumAllowedWeight);

            var bothExceeded = VehicleClassifier.ClassifyVehicle(2, distances, 6000.01m, settings);
            Assert.Equal(VehicleClassificationStatus.WeightLimitExceeded, bothExceeded.Status);
        }

        [Fact]
        public void Classes10And11_UseConfiguredMaximumWeightsToDifferentiate()
        {
            var settings = CreateSettings();
            var distances = new[] { 3.5m, 6.0m, 1.5m };

            var bothEligible = VehicleClassifier.ClassifyVehicle(4, distances, 27000m, settings);
            Assert.Equal(VehicleClassificationStatus.Ambiguous, bothEligible.Status);
            Assert.Equal(new[] { 10, 11 }, bothEligible.CandidateClasses.ToArray());
            Assert.True(bothEligible.IsAmbiguous);
            Assert.Null(bothEligible.VehicleClass);
            Assert.Null(bothEligible.VehicleType);

            var class10Exceeded = VehicleClassifier.ClassifyVehicle(4, distances, 28000m, settings);
            Assert.Equal(VehicleClassificationStatus.Success, class10Exceeded.Status);
            Assert.Equal(11, class10Exceeded.VehicleClass);
            Assert.Equal(new[] { 11 }, class10Exceeded.CandidateClasses.ToArray());
            Assert.Equal(30000m, class10Exceeded.MaximumAllowedWeight);

            var bothExceeded = VehicleClassifier.ClassifyVehicle(4, distances, 30000.01m, settings);
            Assert.Equal(VehicleClassificationStatus.WeightLimitExceeded, bothExceeded.Status);
        }

        [Fact]
        public void Classes12And13_UseConfiguredMaximumWeightsToDifferentiate()
        {
            var settings = CreateSettings();
            var distances = new[] { 3.5m, 6.0m, 1.5m, 1.5m };

            var bothEligible = VehicleClassifier.ClassifyVehicle(5, distances, 32000m, settings);
            Assert.Equal(VehicleClassificationStatus.Ambiguous, bothEligible.Status);
            Assert.Equal(new[] { 12, 13 }, bothEligible.CandidateClasses.ToArray());
            Assert.True(bothEligible.IsAmbiguous);
            Assert.Null(bothEligible.VehicleClass);
            Assert.Null(bothEligible.VehicleType);

            var class12Exceeded = VehicleClassifier.ClassifyVehicle(5, distances, 35000m, settings);
            Assert.Equal(VehicleClassificationStatus.Success, class12Exceeded.Status);
            Assert.Equal(13, class12Exceeded.VehicleClass);
            Assert.Equal(new[] { 13 }, class12Exceeded.CandidateClasses.ToArray());
            Assert.Equal(38000m, class12Exceeded.MaximumAllowedWeight);

            var bothExceeded = VehicleClassifier.ClassifyVehicle(5, distances, 38000.01m, settings);
            Assert.Equal(VehicleClassificationStatus.WeightLimitExceeded, bothExceeded.Status);
        }

        [Fact]
        public void OverlappingTwoAxleCandidates_AreFilteredByConfiguredMaximumWeight()
        {
            var settings = CreateSettings();

            // 2.5 m: classes 1 (2200) and 2 (3500).
            Assert.Equal(new[] { 1, 2 }, VehicleClassifier.ClassifyVehicle(2, new[] { 2.5m }, 2000m, settings).CandidateClasses.ToArray());
            var class2 = VehicleClassifier.ClassifyVehicle(2, new[] { 2.5m }, 3000m, settings);
            Assert.Equal(VehicleClassificationStatus.Success, class2.Status);
            Assert.Equal(2, class2.VehicleClass);
            Assert.Equal(VehicleClassificationStatus.WeightLimitExceeded,
                VehicleClassifier.ClassifyVehicle(2, new[] { 2.5m }, 3500.01m, settings).Status);

            // 3.0 m: classes 1 (2200), 2 (3500), 3 (6000).
            Assert.Equal(new[] { 1, 2, 3 }, VehicleClassifier.ClassifyVehicle(2, new[] { 3.0m }, 2000m, settings).CandidateClasses.ToArray());
            Assert.Equal(new[] { 2, 3 }, VehicleClassifier.ClassifyVehicle(2, new[] { 3.0m }, 2500m, settings).CandidateClasses.ToArray());
            var class3 = VehicleClassifier.ClassifyVehicle(2, new[] { 3.0m }, 4000m, settings);
            Assert.Equal(VehicleClassificationStatus.Success, class3.Status);
            Assert.Equal(3, class3.VehicleClass);
            Assert.Equal(6000m, class3.MaximumAllowedWeight);
            Assert.Equal(VehicleClassificationStatus.WeightLimitExceeded,
                VehicleClassifier.ClassifyVehicle(2, new[] { 3.0m }, 6000.01m, settings).Status);

            // 4.0 m: classes 3 (6000) and 4 (10000).
            Assert.Equal(new[] { 3, 4 }, VehicleClassifier.ClassifyVehicle(2, new[] { 4.0m }, 5000m, settings).CandidateClasses.ToArray());
            var class4 = VehicleClassifier.ClassifyVehicle(2, new[] { 4.0m }, 8000m, settings);
            Assert.Equal(VehicleClassificationStatus.Success, class4.Status);
            Assert.Equal(4, class4.VehicleClass);
            Assert.Equal(VehicleClassificationStatus.WeightLimitExceeded,
                VehicleClassifier.ClassifyVehicle(2, new[] { 4.0m }, 10000.01m, settings).Status);

            // 5.5 m: classes 4 (10000) and 5 (15000).
            Assert.Equal(new[] { 4, 5 }, VehicleClassifier.ClassifyVehicle(2, new[] { 5.5m }, 9000m, settings).CandidateClasses.ToArray());
            var class5 = VehicleClassifier.ClassifyVehicle(2, new[] { 5.5m }, 12000m, settings);
            Assert.Equal(VehicleClassificationStatus.Success, class5.Status);
            Assert.Equal(5, class5.VehicleClass);
            Assert.Equal(VehicleClassificationStatus.WeightLimitExceeded,
                VehicleClassifier.ClassifyVehicle(2, new[] { 5.5m }, 15000.01m, settings).Status);
        }

        [Fact]
        public void ConfiguredWeightsAreUsedInsteadOfHardcodedValues()
        {
            var settings = CreateSettings();
            settings.MaxAllowedWeightByClass[2] = 10000;

            // Same 3.3 m and 5,000 kg: default class 2 limit (3,500) would leave
            // only class 3, but the configured override makes both eligible.
            var result = VehicleClassifier.ClassifyVehicle(2, new[] { 3.3m }, 5000m, settings);

            Assert.Equal(VehicleClassificationStatus.Ambiguous, result.Status);
            Assert.Equal(new[] { 2, 3 }, result.CandidateClasses.ToArray());
        }

        [Fact]
        public void AppSettings_MaxAllowedWeightByClass_IsLoadedAndUsedByClassifier()
        {
            var config = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.demo.json", optional: false)
                .Build();

            var settings = config.GetSection("VehicleClassification").Get<VehicleClassificationSettings>();
            Assert.NotNull(settings);
            Assert.Equal(2200, settings!.MaxAllowedWeightByClass[1]);
            Assert.Equal(40000, settings.MaxAllowedWeightByClass[14]);

            var eligible = VehicleClassifier.ClassifyVehicle(2, new[] { 2.4m }, 2200m, settings);
            Assert.Equal(VehicleClassificationStatus.Success, eligible.Status);
            Assert.Equal(1, eligible.VehicleClass);
            Assert.Equal(2200m, eligible.MaximumAllowedWeight);

            var exceeded = VehicleClassifier.ClassifyVehicle(2, new[] { 2.4m }, 2200.01m, settings);
            Assert.Equal(VehicleClassificationStatus.WeightLimitExceeded, exceeded.Status);
        }

        [Fact]
        public void OrderedDistances_ArePositionalNotUnordered()
        {
            var settings = CreateSettings();
            var correct = VehicleClassifier.ClassifyVehicle(3, new[] { 6.0m, 1.5m }, 10000m, settings);
            Assert.True(correct.IsSuccessful);
            Assert.Equal(6, correct.VehicleClass);

            var reversed = VehicleClassifier.ClassifyVehicle(3, new[] { 1.5m, 6.0m }, 10000m, settings);
            Assert.Equal(VehicleClassificationStatus.Unclassified, reversed.Status);
            Assert.False(reversed.IsSuccessful);
            Assert.False(reversed.IsAmbiguous);
            Assert.True(reversed.TotalWeightValidated);
            Assert.Null(reversed.VehicleClass);
            Assert.Contains("No vehicle class matches", reversed.FailureReason);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(100)]
        public void InvalidAxleCount_ReturnsUnsupportedAxleCount(int axleCount)
        {
            var result = VehicleClassifier.ClassifyVehicle(
                axleCount,
                Array.Empty<decimal>(),
                10000m,
                CreateSettings());

            Assert.Equal(VehicleClassificationStatus.UnsupportedAxleCount, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.False(result.TotalWeightValidated);
            Assert.Null(result.VehicleClass);
            Assert.Null(result.TotalWeight);
            Assert.Empty(result.CandidateClasses);
            Assert.Contains("Axle count must be between 2 and 6", result.FailureReason);
        }

        [Fact]
        public void MissingDistances_ReturnMissingAxleDistance()
        {
            var settings = CreateSettings();

            var nullDistances = VehicleClassifier.ClassifyVehicle(2, null!, 1000m, settings);
            Assert.Equal(VehicleClassificationStatus.MissingAxleDistance, nullDistances.Status);
            Assert.True(nullDistances.TotalWeightValidated);
            Assert.Equal(1000m, nullDistances.TotalWeight);
            Assert.Contains("missing", nullDistances.FailureReason);

            var missingForTwoAxles = VehicleClassifier.ClassifyVehicle(2, Array.Empty<decimal>(), 1000m, settings);
            Assert.Equal(VehicleClassificationStatus.MissingAxleDistance, missingForTwoAxles.Status);
            Assert.True(missingForTwoAxles.TotalWeightValidated);
            Assert.Contains("Missing axle distances", missingForTwoAxles.FailureReason);

            var missingForThreeAxles = VehicleClassifier.ClassifyVehicle(3, new[] { 6.0m }, 1000m, settings);
            Assert.Equal(VehicleClassificationStatus.MissingAxleDistance, missingForThreeAxles.Status);
            Assert.True(missingForThreeAxles.TotalWeightValidated);
            Assert.Contains("Missing axle distances", missingForThreeAxles.FailureReason);
        }

        [Fact]
        public void ExtraDistances_ReturnInvalidInput()
        {
            var result = VehicleClassifier.ClassifyVehicle(
                2,
                new[] { 2.4m, 1.0m },
                1000m,
                CreateSettings());

            Assert.Equal(VehicleClassificationStatus.InvalidInput, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.True(result.TotalWeightValidated);
            Assert.Equal(1000m, result.TotalWeight);
            Assert.Contains("does not match", result.FailureReason);
        }

        [Theory]
        [MemberData(nameof(NonPositiveDistanceCases))]
        public void NonPositiveDistances_ReturnInvalidInput(int axleCount, decimal[] distances)
        {
            var result = VehicleClassifier.ClassifyVehicle(axleCount, distances, 10000m, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.InvalidInput, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.True(result.TotalWeightValidated);
            Assert.Null(result.VehicleClass);
            Assert.Contains("valid positive", result.FailureReason);
        }

        [Theory]
        [MemberData(nameof(InvalidWeightCases))]
        public void InvalidTotalWeight_ReturnsInvalidInput(decimal totalWeight)
        {
            var result = VehicleClassifier.ClassifyVehicle(
                2,
                new[] { 2.4m },
                totalWeight,
                CreateSettings());

            Assert.Equal(VehicleClassificationStatus.InvalidInput, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.False(result.TotalWeightValidated);
            Assert.Null(result.TotalWeight);
            Assert.Null(result.VehicleClass);
            Assert.Contains("Total weight", result.FailureReason);
        }

        [Theory]
        [MemberData(nameof(NoMatchCases))]
        public void ValidInputsWithoutReferenceMatch_ReturnUnclassified(
            int axleCount,
            decimal[] distances)
        {
            var result = VehicleClassifier.ClassifyVehicle(axleCount, distances, 10000m, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.Unclassified, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.True(result.TotalWeightValidated);
            Assert.Equal(10000m, result.TotalWeight);
            Assert.Null(result.VehicleClass);
            Assert.Empty(result.CandidateClasses);
            Assert.Contains("No vehicle class matches", result.FailureReason);
        }

        [Fact]
        public void MissingWeightConfiguration_ReturnsExplicitStatus()
        {
            var settings = CreateSettings();
            settings.MaxAllowedWeightByClass.Remove(7);

            var missingClass = VehicleClassifier.ClassifyVehicle(2, new[] { 2.4m }, 1000m, settings);
            Assert.Equal(VehicleClassificationStatus.MissingWeightConfiguration, missingClass.Status);
            Assert.False(missingClass.IsSuccessful);
            Assert.False(missingClass.IsAmbiguous);
            Assert.Null(missingClass.VehicleClass);
            Assert.True(missingClass.TotalWeightValidated);
            Assert.Equal(1000m, missingClass.TotalWeight);
            Assert.Contains("class(es): 7", missingClass.FailureReason);

            var nullSettings = VehicleClassifier.ClassifyVehicle(
                2,
                new[] { 2.4m },
                1000m,
                (VehicleClassificationSettings?)null);
            Assert.Equal(VehicleClassificationStatus.MissingWeightConfiguration, nullSettings.Status);
            Assert.Contains("missing", nullSettings.FailureReason);

            var nullMap = VehicleClassifier.ClassifyVehicle(
                2,
                new[] { 2.4m },
                1000m,
                (IReadOnlyDictionary<int, double>?)null);
            Assert.Equal(VehicleClassificationStatus.MissingWeightConfiguration, nullMap.Status);
        }

        [Theory]
        [InlineData(0d)]
        [InlineData(-1d)]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        public void InvalidConfiguredMaximumWeight_ReturnsMissingWeightConfiguration(double invalidWeight)
        {
            var settings = CreateSettings();
            settings.MaxAllowedWeightByClass[3] = invalidWeight;

            var result = VehicleClassifier.ClassifyVehicle(2, new[] { 2.4m }, 1000m, settings);

            Assert.Equal(VehicleClassificationStatus.MissingWeightConfiguration, result.Status);
            Assert.Contains("invalid configured maximum allowed weight for class(es): 3", result.FailureReason);
        }

        [Fact]
        public void CompatibilityOverloadWithoutConfiguration_ReturnsMissingWeightConfiguration()
        {
            var result = VehicleClassifier.ClassifyVehicle(2, new[] { 2.4m }, 1000m);

            Assert.Equal(VehicleClassificationStatus.MissingWeightConfiguration, result.Status);
            Assert.Equal(1000m, result.TotalWeight);
            Assert.True(result.TotalWeightValidated);
        }

        [Fact]
        public void ClassifyDto_OrdersAxlesByIndexAndSubtractsCumulativePositions()
        {
            var vehicle = new VehicleDto
            {
                AxleCount = 3,
                TotalWeight = 20000,
                Axles = new List<AxleDto>
                {
                    new() { AxleIndex = 3, Distance = 7.5 },
                    new() { AxleIndex = 1, Distance = 0 },
                    new() { AxleIndex = 2, Distance = 6.0 }
                }
            };

            var result = VehicleClassifier.ClassifyVehicle(vehicle, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.Success, result.Status);
            Assert.True(result.IsSuccessful);
            Assert.Equal(6, result.VehicleClass);
            Assert.Equal(new[] { 6 }, result.CandidateClasses.ToArray());
            Assert.Equal(20000m, result.TotalWeight);
            Assert.Equal(23000m, result.MaximumAllowedWeight);
        }

        [Fact]
        public void ClassifyDto_UsesOnlyDifferencesSoPositiveFirstPositionIsValid()
        {
            var vehicle = CreateDto(20000, 1.5, 7.5, 9.0);

            var result = VehicleClassifier.ClassifyVehicle(vehicle, CreateSettings());

            Assert.True(result.IsSuccessful);
            Assert.Equal(6, result.VehicleClass);
        }

        [Fact]
        public void ClassifyDto_IgnoresTrailingParserSlotsAboveDeclaredAxleCount()
        {
            var vehicle = new VehicleDto
            {
                AxleCount = 3,
                TotalWeight = 20000,
                Axles = new List<AxleDto>
                {
                    new() { AxleIndex = 1, Distance = 0 },
                    new() { AxleIndex = 2, Distance = 6.0 },
                    new() { AxleIndex = 3, Distance = 7.5 },
                    new() { AxleIndex = 4, Distance = null },
                    new() { AxleIndex = 5, Distance = 0 },
                    new() { AxleIndex = 6, Distance = 999 }
                }
            };

            var result = VehicleClassifier.ClassifyVehicle(vehicle, CreateSettings());

            Assert.True(result.IsSuccessful);
            Assert.Equal(6, result.VehicleClass);
        }

        [Fact]
        public void ClassifyDto_RejectsMissingDuplicateAndInvalidAxleRecords()
        {
            var settings = CreateSettings();
            var missing = new VehicleDto
            {
                AxleCount = 3,
                TotalWeight = 20000,
                Axles = new List<AxleDto>
                {
                    new() { AxleIndex = 1, Distance = 0 },
                    new() { AxleIndex = 3, Distance = 7.5 }
                }
            };
            var missingResult = VehicleClassifier.ClassifyVehicle(missing, settings);
            Assert.Equal(VehicleClassificationStatus.MissingAxleDistance, missingResult.Status);
            Assert.False(missingResult.IsSuccessful);
            Assert.True(missingResult.TotalWeightValidated);
            Assert.Equal(20000m, missingResult.TotalWeight);
            Assert.Contains("Missing axle record or distance for AxleIndex 2", missingResult.FailureReason);

            var duplicate = new VehicleDto
            {
                AxleCount = 2,
                TotalWeight = 1000,
                Axles = new List<AxleDto>
                {
                    new() { AxleIndex = 1, Distance = 0 },
                    new() { AxleIndex = 1, Distance = 2.0 },
                    new() { AxleIndex = 2, Distance = 2.4 }
                }
            };
            var duplicateResult = VehicleClassifier.ClassifyVehicle(duplicate, settings);
            Assert.Equal(VehicleClassificationStatus.InvalidInput, duplicateResult.Status);
            Assert.Contains("Duplicate axle record for AxleIndex 1", duplicateResult.FailureReason);

            var invalidIndex = new VehicleDto
            {
                AxleCount = 2,
                TotalWeight = 1000,
                Axles = new List<AxleDto>
                {
                    new() { AxleIndex = 0, Distance = 0 },
                    new() { AxleIndex = 1, Distance = 0 },
                    new() { AxleIndex = 2, Distance = 2.4 }
                }
            };
            var invalidIndexResult = VehicleClassifier.ClassifyVehicle(invalidIndex, settings);
            Assert.Equal(VehicleClassificationStatus.InvalidInput, invalidIndexResult.Status);
            Assert.Contains("Invalid axle index 0", invalidIndexResult.FailureReason);

            var nullList = new VehicleDto
            {
                AxleCount = 2,
                TotalWeight = 1000,
                Axles = null!
            };
            var nullListResult = VehicleClassifier.ClassifyVehicle(nullList, settings);
            Assert.Equal(VehicleClassificationStatus.MissingAxleDistance, nullListResult.Status);
            Assert.Contains("missing", nullListResult.FailureReason);

            var nullRecord = new VehicleDto
            {
                AxleCount = 2,
                TotalWeight = 1000,
                Axles = new List<AxleDto> { null! }
            };
            var nullRecordResult = VehicleClassifier.ClassifyVehicle(nullRecord, settings);
            Assert.Equal(VehicleClassificationStatus.InvalidInput, nullRecordResult.Status);
            Assert.Contains("null axle record", nullRecordResult.FailureReason);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        public void ClassifyDto_UnsupportedAxleCount_ReturnsUnsupportedStatus(int axleCount)
        {
            var vehicle = new VehicleDto
            {
                AxleCount = axleCount,
                TotalWeight = 1000
            };

            var result = VehicleClassifier.ClassifyVehicle(vehicle, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.UnsupportedAxleCount, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.TotalWeightValidated);
            Assert.Null(result.VehicleClass);
            Assert.Contains("Axle count must be between 2 and 6", result.FailureReason);
        }

        [Theory]
        [MemberData(nameof(NonIncreasingPositionCases))]
        public void ClassifyDto_RejectsNonIncreasingCumulativePositions(double[] positions)
        {
            var vehicle = CreateDto(20000, positions);

            var result = VehicleClassifier.ClassifyVehicle(vehicle, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.InvalidInput, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.True(result.TotalWeightValidated);
            Assert.Null(result.VehicleClass);
            Assert.Contains("strictly increasing", result.FailureReason);
        }

        [Theory]
        [MemberData(nameof(MissingDtoDistanceCases))]
        public void ClassifyDto_MissingFirstOrIntermediateDistance_ReturnsMissingAxleDistance(
            double?[] distances,
            string expectedAxleIndex)
        {
            var vehicle = new VehicleDto
            {
                AxleCount = distances.Length,
                TotalWeight = 10000,
                Axles = distances
                    .Select((distance, index) => new AxleDto
                    {
                        AxleIndex = index + 1,
                        Distance = distance
                    })
                    .ToList()
            };

            var result = VehicleClassifier.ClassifyVehicle(vehicle, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.MissingAxleDistance, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.True(result.TotalWeightValidated);
            Assert.Equal(10000m, result.TotalWeight);
            Assert.Null(result.VehicleClass);
            Assert.Empty(result.CandidateClasses);
            Assert.Contains("Missing axle distance", result.FailureReason);
            Assert.Contains(expectedAxleIndex, result.FailureReason);
        }

        [Theory]
        [MemberData(nameof(InvalidDtoDistanceCases))]
        public void ClassifyDto_RejectsInvalidDistances(
            double?[] distances,
            string expectedReasonFragment)
        {
            var vehicle = new VehicleDto
            {
                AxleCount = distances.Length,
                TotalWeight = 10000,
                Axles = distances
                    .Select((distance, index) => new AxleDto
                    {
                        AxleIndex = index + 1,
                        Distance = distance
                    })
                    .ToList()
            };

            var result = VehicleClassifier.ClassifyVehicle(vehicle, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.InvalidInput, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.True(result.TotalWeightValidated);
            Assert.Null(result.VehicleClass);
            Assert.Contains(expectedReasonFragment, result.FailureReason);
        }

        [Theory]
        [MemberData(nameof(InvalidDtoWeightCases))]
        public void ClassifyDto_RejectsInvalidTotalWeight(double? weight)
        {
            var vehicle = CreateDto(weight, 0, 2.4);

            var result = VehicleClassifier.ClassifyVehicle(vehicle, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.InvalidInput, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.False(result.TotalWeightValidated);
            Assert.Null(result.TotalWeight);
            Assert.Null(result.VehicleClass);
            Assert.Contains("Total weight", result.FailureReason);
        }

        [Fact]
        public void ClassifyDto_RejectsMissingTotalWeight()
        {
            var vehicle = CreateDto(null, 0, 2.4);

            var result = VehicleClassifier.ClassifyVehicle(vehicle, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.InvalidInput, result.Status);
            Assert.False(result.TotalWeightValidated);
            Assert.Null(result.TotalWeight);
            Assert.Null(result.VehicleClass);
            Assert.Contains("Total weight", result.FailureReason);
        }

        [Fact]
        public void ClassifyDto_EffectiveWeightOverrideIsValidatedAndFiltersCandidates()
        {
            var settings = CreateSettings();
            var vehicle = CreateDto(1000, 0, 2.4);

            var raw = VehicleClassifier.ClassifyVehicle(vehicle, settings);
            Assert.Equal(1, raw.VehicleClass);
            Assert.Equal(1000m, raw.TotalWeight);

            var heavyOverride = VehicleClassifier.ClassifyVehicle(vehicle, settings, 5000);
            Assert.Equal(VehicleClassificationStatus.WeightLimitExceeded, heavyOverride.Status);
            Assert.Equal(5000m, heavyOverride.TotalWeight);

            var invalidOverride = VehicleClassifier.ClassifyVehicle(vehicle, settings, 0);
            Assert.Equal(VehicleClassificationStatus.InvalidInput, invalidOverride.Status);
            Assert.False(invalidOverride.TotalWeightValidated);

            vehicle.TotalWeight = null;
            var fallbackToOverride = VehicleClassifier.ClassifyVehicle(vehicle, settings, 1500);
            Assert.Equal(1, fallbackToOverride.VehicleClass);
            Assert.Equal(1500m, fallbackToOverride.TotalWeight);
        }

        [Fact]
        public void ClassifyDto_RoundsFloatingPositionsAtInclusiveBoundary()
        {
            // 2.6 - 0.1 is 2.5; the inclusive boundary matches classes 1 and 2.
            var vehicle = CreateDto(1000, 0.1, 2.6);

            var result = VehicleClassifier.ClassifyVehicle(vehicle, CreateSettings());

            Assert.True(result.IsAmbiguous);
            Assert.True(result.TotalWeightValidated);
            Assert.Equal(new[] { 1, 2 }, result.CandidateClasses.ToArray());
        }

        [Fact]
        public void ClassifyStoredVehicle_OrdersAxlesByIndexAndSubtractsCumulativePositions()
        {
            var vehicle = new VehicleEntity
            {
                AxleCount = 6,
                TotalWeight = 30000
            };
            var axles = new[]
            {
                new AxleEntity { AxleIndex = 4, Distance = 11.0 },
                new AxleEntity { AxleIndex = 1, Distance = 0 },
                new AxleEntity { AxleIndex = 6, Distance = 14.0 },
                new AxleEntity { AxleIndex = 2, Distance = 3.5 },
                new AxleEntity { AxleIndex = 5, Distance = 12.5 },
                new AxleEntity { AxleIndex = 3, Distance = 5.0 }
            };

            var result = VehicleClassifier.ClassifyStoredVehicle(vehicle, axles, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.Success, result.Status);
            Assert.True(result.IsSuccessful);
            Assert.True(result.TotalWeightValidated);
            Assert.Equal(14, result.VehicleClass);
            Assert.Equal(new[] { 14 }, result.CandidateClasses.ToArray());
            Assert.Equal(30000m, result.TotalWeight);
            Assert.Equal(40000m, result.MaximumAllowedWeight);
        }

        [Fact]
        public void ClassifyStoredVehicle_IgnoresTrailingRowsAboveDeclaredAxleCount()
        {
            var vehicle = new VehicleEntity { AxleCount = 2, TotalWeight = 1000 };
            var axles = new[]
            {
                new AxleEntity { AxleIndex = 1, Distance = 0 },
                new AxleEntity { AxleIndex = 2, Distance = 2.4 },
                new AxleEntity { AxleIndex = 7, Distance = null }
            };

            var result = VehicleClassifier.ClassifyStoredVehicle(vehicle, axles, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.Success, result.Status);
            Assert.True(result.IsSuccessful);
            Assert.Equal(1, result.VehicleClass);
        }

        [Fact]
        public void ClassifyStoredVehicle_MissingFirstAxleDistance_ReturnsMissingAxleDistanceAndDoesNotAssumeZero()
        {
            var vehicle = new VehicleEntity { AxleCount = 2, TotalWeight = 1000 };
            var axles = new[]
            {
                // Persistence maps a first-axle Distance of 0 to NULL.
                new AxleEntity { AxleIndex = 1, Distance = null },
                new AxleEntity { AxleIndex = 2, Distance = 2.4 }
            };

            var result = VehicleClassifier.ClassifyStoredVehicle(vehicle, axles, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.MissingAxleDistance, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.True(result.TotalWeightValidated);
            Assert.Equal(1000m, result.TotalWeight);
            Assert.Null(result.VehicleClass);
            Assert.Empty(result.CandidateClasses);
            Assert.Contains("Missing axle distance for AxleIndex 1", result.FailureReason);
        }

        [Fact]
        public void ClassifyStoredVehicle_MissingIntermediateAxleDistance_ReturnsMissingAxleDistance()
        {
            var vehicle = new VehicleEntity { AxleCount = 3, TotalWeight = 20000 };
            var axles = new[]
            {
                new AxleEntity { AxleIndex = 1, Distance = 0 },
                new AxleEntity { AxleIndex = 2, Distance = null },
                new AxleEntity { AxleIndex = 3, Distance = 7.5 }
            };

            var result = VehicleClassifier.ClassifyStoredVehicle(vehicle, axles, CreateSettings());

            Assert.Equal(VehicleClassificationStatus.MissingAxleDistance, result.Status);
            Assert.False(result.IsSuccessful);
            Assert.False(result.IsAmbiguous);
            Assert.True(result.TotalWeightValidated);
            Assert.Equal(20000m, result.TotalWeight);
            Assert.Null(result.VehicleClass);
            Assert.Empty(result.CandidateClasses);
            Assert.Contains("Missing axle distance for AxleIndex 2", result.FailureReason);
        }

        [Fact]
        public void ClassifyStoredVehicle_AppliesSameValidationAsDtoAdapter()
        {
            var settings = CreateSettings();
            var validVehicle = new VehicleEntity { AxleCount = 3, TotalWeight = 20000 };

            var missing = VehicleClassifier.ClassifyStoredVehicle(
                validVehicle,
                new[]
                {
                    new AxleEntity { AxleIndex = 1, Distance = 0 },
                    new AxleEntity { AxleIndex = 3, Distance = 7.5 }
                },
                settings);
            Assert.Equal(VehicleClassificationStatus.MissingAxleDistance, missing.Status);
            Assert.Contains("Missing axle record", missing.FailureReason);

            var duplicate = VehicleClassifier.ClassifyStoredVehicle(
                new VehicleEntity { AxleCount = 2, TotalWeight = 1000 },
                new[]
                {
                    new AxleEntity { AxleIndex = 1, Distance = 0 },
                    new AxleEntity { AxleIndex = 1, Distance = 1.0 },
                    new AxleEntity { AxleIndex = 2, Distance = 2.4 }
                },
                settings);
            Assert.Equal(VehicleClassificationStatus.InvalidInput, duplicate.Status);
            Assert.Contains("Duplicate axle record", duplicate.FailureReason);

            var decreasing = VehicleClassifier.ClassifyStoredVehicle(
                validVehicle,
                new[]
                {
                    new AxleEntity { AxleIndex = 1, Distance = 0 },
                    new AxleEntity { AxleIndex = 2, Distance = 6.0 },
                    new AxleEntity { AxleIndex = 3, Distance = 5.0 }
                },
                settings);
            Assert.Equal(VehicleClassificationStatus.InvalidInput, decreasing.Status);
            Assert.Contains("strictly increasing", decreasing.FailureReason);

            var missingWeight = VehicleClassifier.ClassifyStoredVehicle(
                new VehicleEntity { AxleCount = 2, TotalWeight = 0 },
                new[]
                {
                    new AxleEntity { AxleIndex = 1, Distance = 0 },
                    new AxleEntity { AxleIndex = 2, Distance = 2.4 }
                },
                settings);
            Assert.Equal(VehicleClassificationStatus.InvalidInput, missingWeight.Status);
            Assert.False(missingWeight.TotalWeightValidated);
            Assert.Contains("Total weight", missingWeight.FailureReason);

            var missingAxleCount = VehicleClassifier.ClassifyStoredVehicle(
                new VehicleEntity { AxleCount = null, TotalWeight = 1000 },
                Array.Empty<AxleEntity>(),
                settings);
            Assert.Equal(VehicleClassificationStatus.InvalidInput, missingAxleCount.Status);
            Assert.False(missingAxleCount.TotalWeightValidated);
            Assert.Contains("axle count is missing", missingAxleCount.FailureReason);

            var missingConfig = VehicleClassifier.ClassifyStoredVehicle(
                new VehicleEntity { AxleCount = 2, TotalWeight = 1000 },
                new[]
                {
                    new AxleEntity { AxleIndex = 1, Distance = 0 },
                    new AxleEntity { AxleIndex = 2, Distance = 2.4 }
                });
            Assert.Equal(VehicleClassificationStatus.MissingWeightConfiguration, missingConfig.Status);
        }

        [Fact]
        public void ClassifyCompatibilityWrapper_UsesDistanceAndWeightResultAndNeverAppliesConfiguredFallback()
        {
            var settings = CreateSettings();
            settings.Settings.FallbackMode = "Fixed";
            settings.Settings.FixedFallbackClass = 7;

            var unambiguous = CreateDto(1000, 0, 2.4);
            Assert.Equal(1, VehicleClassifier.Classify(unambiguous, settings));

            var ambiguous = CreateDto(1000, 0, 2.5);
            Assert.Null(VehicleClassifier.Classify(ambiguous, settings));

            var weightExceeded = CreateDto(3000, 0, 2.4);
            Assert.Null(VehicleClassifier.Classify(weightExceeded, settings));

            var invalid = new VehicleDto { AxleCount = 2, TotalWeight = 3000 };
            Assert.Null(VehicleClassifier.Classify(invalid, settings));

            Assert.Null(VehicleClassifier.Classify(unambiguous, null!));
        }
    }
}
