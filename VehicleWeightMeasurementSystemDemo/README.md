# VehicleWeightMeasurementSystemDemo

WinForms application for capturing weigh-in-motion (WIM) records, associating camera snapshots and SATPA plate-recognition results, calculating vehicle classification/compliance fields, and persisting the result in SQL Server.

## Project scope

- **Target:** .NET 10 Windows Forms (`net10.0-windows10.0.19041.0`).
- **Input:** WIM serial frames, axle measurements, camera snapshots, and optional SATPA plate results.
- **Persistence:** SQL Server tables including `Vehicles`, `Axles`, and `CameraPhotos`.
- **Downstream integration:** `Vehicles.VehicleClass` is exposed as `CarClass13` by `dbo.vw_CameraFullData` for downstream consumers. This application does not itself send the Rahdari TTO/ITS payload.

## Capture and evaluation workflow

1. `SerialPortService` receives a WIM frame and `VehicleParser` creates a `VehicleDto`.
2. `DistanceCalculator` calculates each axle's `Distance` position (meters) from vehicle speed and axle `TimeMs`.
3. `MainForm` associates the pass with a snapshot and, when possible, invokes SATPA plate recognition.
4. `PopulateComprehensiveFieldsAsync` populates plate confidence, plate direction, plate-read status, vehicle length, and speed type.
5. `VehicleViolationEvaluator.Evaluate` calibrates gross weight, classifies the vehicle from axle count, ordered consecutive axle distances, and the calibrated total weight filtered by the configured `MaxAllowedWeightByClass`, assesses speed/weight compliance, and sets the class limits, overweight value, crime codes, and `Allowed` flag. Only a unique `Success` classification yields a `VehicleClass`; every other classification outcome leaves `VehicleClass` null.
6. `SqlRepository.SaveAsync` persists the evaluated vehicle and axle information transactionally. A missing plate image does not discard the WIM weight record.

### Weight calibration

`VehicleWeightCalibration.Apply` calculates the calibrated gross weight using `WeightSettings:Alpha` and rounds it to an integer. The same calibrated value is passed to classification as its total-weight input, used for compliance assessment, and persisted as `Vehicles.TotalWeight`. Axle weights are also multiplied by the weight alpha during persistence; axle distances use `AxleSettings:Alpha`.

## Vehicle classification

Classification is deterministic and uses exactly three vehicle inputs:

- `Vehicles.AxleCount` (must be `2..6`);
- the ordered consecutive axle distances in meters, derived from the axle records;
- the total vehicle weight in kilograms (validated as positive and finite), filtered against the existing configured `VehicleClassification:MaxAllowedWeightByClass` values.

The configured maximum weights are read from `VehicleClassificationSettings.MaxAllowedWeightByClass`; class thresholds are not duplicated or hardcoded in the classifier.

These are the only vehicle inputs to classification. Speed, plate status, direction, line, body type, wheel count, and axle weights do not select or override a class. The evaluator passes the same calibrated total weight described under [Weight calibration](#weight-calibration) to both classification and compliance.

The rules live in `Domain/Services/VehicleClassificationRules.cs`; there is one implementation in `Domain/Services/VehicleClassifier.cs`.

### Reference table (classes 1–14)

Each bracket is an inclusive range in meters. Ranges are ordered: the first range is axle 1–2, the second is axle 2–3, and so on.

| Class | Vehicle type | Axles | Ordered consecutive axle distances (m, inclusive) |
|---:|---|---:|---|
| 1 | Passenger car | 2 | `[2.3, 3.2]` |
| 2 | Pickup | 2 | `[2.5, 3.8]` |
| 3 | Light truck | 2 | `[3.0, 4.5]` |
| 4 | Heavy truck (2 axles) | 2 | `[3.5, 6.0]` |
| 5 | Bus (2 axles) | 2 | `[5.0, 7.5]` |
| 6 | Bus (3 axles) | 3 | `[5.0, 7.0], [1.2, 2.0]` |
| 7 | Truck (3 axles) | 3 | `[3.5, 5.5], [1.2, 1.8]` |
| 8 | Semi-trailer (3 axles) | 3 | `[3.5, 5.0], [5.0, 9.0]` |
| 9 | Truck (4 axles) | 4 | `[3.0, 5.5], [1.2, 2.0], [1.2, 2.0]` |
| 10 | Semi-trailer (4 axles, 12 wheels) | 4 | `[3.0, 4.5], [5.0, 9.0], [1.2, 2.0]` |
| 11 | Semi-trailer (4 axles, 14 wheels) | 4 | `[3.0, 4.5], [5.0, 9.0], [1.2, 2.0]` |
| 12 | Semi-trailer (5 axles, 12 wheels) | 5 | `[3.0, 4.5], [5.0, 9.0], [1.2, 2.0], [1.2, 2.0]` |
| 13 | Semi-trailer (5 axles, 18 wheels) | 5 | `[3.0, 4.5], [5.0, 9.0], [1.2, 2.0], [1.2, 2.0]` |
| 14 | Semi-trailer (6 axles) | 6 | `[3.0, 4.5], [1.2, 2.0], [5.0, 9.0], [1.2, 2.0], [1.2, 2.0]` |

### Classification algorithm

The pure API is:

```csharp
VehicleClassificationResult VehicleClassifier.ClassifyVehicle(
    int axleCount,
    IReadOnlyList<decimal> axleDistances,
    decimal totalWeight,
    VehicleClassificationSettings? settings);
```

An overload accepting `IReadOnlyDictionary<int, double>? maxAllowedWeightByClass` directly is also available. Compatibility overloads without configuration validate the remaining inputs and then return `MissingWeightConfiguration`; they never substitute hardcoded class limits.

1. Validate input in order: axle count is `2..6` (otherwise `UnsupportedAxleCount`), total weight is positive and within the supported numeric range in kilograms (otherwise `InvalidInput` with `TotalWeightValidated = false`), and the number of supplied distances is exactly `axleCount - 1` (missing distances return `MissingAxleDistance`; extra distances return `InvalidInput`); every supplied distance must be positive.
2. Validate that `MaxAllowedWeightByClass` contains a positive, finite value for every class ID `1..14`; missing or invalid configuration returns `MissingWeightConfiguration`.
3. Consider only reference rules whose axle count equals the input axle count.
4. A rule matches when every ordered distance is greater than or equal to the rule minimum and less than or equal to the rule maximum (inclusive bounds). The exclusive boundaries in the unique two-axle regions below arise from overlap with adjacent inclusive rules, not from invented rules.
5. If no axle-configuration rule matches, return `Unclassified`.
6. Filter the axle-matched candidates by `totalWeight <= MaxAllowedWeightByClass[classId]`; weight is never used to override an axle-count or axle-distance mismatch. If no candidate remains eligible, return `WeightLimitExceeded`.
7. If exactly one candidate remains, return `Success` with that class, vehicle type, and its configured maximum allowed weight.
8. If multiple candidates remain, return `Ambiguous` (`VehicleClass = null`, `VehicleType = null`) with all remaining `CandidateClasses`. No candidate is guessed by highest/lowest limit, and no minimum weight thresholds are invented.

### Result model and statuses

`VehicleClassificationResult` exposes `Status`, nullable `VehicleClass`, `VehicleType` (only for a unique match), `CandidateClasses`, `TotalWeight`, nullable `MaximumAllowedWeight` (only for a unique match), `TotalWeightValidated`, `FailureReason`, and compatibility properties `IsSuccessful`/`IsAmbiguous` derived from `Status`.

| Status | Meaning | `VehicleClass` / `VehicleType` | `CandidateClasses` |
|---|---|---|---|
| `Success` | Exactly one class remains eligible. | Populated | The selected class |
| `Ambiguous` | Multiple classes remain eligible; no class is guessed. | Null | All remaining eligible classes |
| `WeightLimitExceeded` | Axle-distance matches exist, but total weight exceeds every matching class maximum. | Null | Empty |
| `Unclassified` | No class matches the axle count and ordered distances. | Null | Empty |
| `UnsupportedAxleCount` | Axle count is outside `2..6`. | Null | Empty |
| `MissingAxleDistance` | Axle records or distance values are missing (`NULL` is never converted to `0`). | Null | Empty |
| `InvalidInput` | Required input is missing or invalid (weight, distances, indexes, duplicates, or numeric values). | Null | Empty |
| `MissingWeightConfiguration` | `MaxAllowedWeightByClass` is absent, incomplete, or contains an invalid value. | Null | Empty |

`TotalWeight` is populated once weight validation succeeds; `TotalWeightValidated` indicates whether a valid positive weight was accepted. `MaximumAllowedWeight` is set only for `Success`. `IsSuccessful` is true only for `Success`, and `IsAmbiguous` is true only for `Ambiguous`.

The compatibility entry point `VehicleClassifier.Classify(VehicleDto, settings, effectiveWeightKg)` returns `int?` and returns the class only for `Success`; it returns `null` for every other status, including missing configuration. Configured `FallbackMode`/`FixedFallbackClass` values are not applied to guessed classification.

### Distance semantics and source-data handling

`AxleDto.Distance` and `AxleEntity.Distance` are interpreted as cumulative positions in meters in physical axle order, not independent per-gap distances. The adapters:

- order axle records by `AxleIndex` and do not rely on database or list row order;
- require `AxleCount` explicitly; they do not fall back to `Axles.Count` when it is missing;
- compute each consecutive axle distance as `position[i] - position[i - 1]`;
- accept an explicitly supplied first-axle position of `0` (or any non-negative anchor) and require later cumulative positions to be strictly increasing;
- ignore records with `AxleIndex > AxleCount`, because the WIM parser emits six axle slots regardless of the declared axle count;
- return `MissingAxleDistance` when an axle record or its `Distance` is missing (`NULL` — including a persisted first-axle zero), never converting `NULL` to `0` and never guessing the missing gap;
- reject duplicate `AxleIndex` records, invalid indexes (`<= 0`), null records, non-finite/negative cumulative positions, and non-increasing positions as `InvalidInput`;
- convert stored `double` positions to `decimal` and round each cumulative position to 4 decimal places before range comparison, avoiding binary floating-point noise at inclusive boundaries.

### Weight eligibility and remaining ambiguities

The reference ranges overlap, and some classes are intentionally identical. Candidate classes are filtered using the existing configured `MaxAllowedWeightByClass` maximum per class:

- **2-axle classes 1–5 overlap substantially.** Distance-only unique regions are class 1 for `[2.3, 2.5)`, class 4 for `(4.5, 5.0)`, and class 5 for `(6.0, 7.5]`. In overlap regions, candidates whose configured maximum is below the total weight are removed; if one candidate remains it is returned, and if several remain the result stays ambiguous. For example, classes 2 (3,500 kg) and 3 (6,000 kg) remain ambiguous at weights up to 3,500 kg; weights above 3,500 kg and up to 6,000 kg leave only class 3.
- **Classes 10 and 11 have identical ranges** for 4 axles. They remain ambiguous up to class 10's 27,000 kg configured maximum; above 27,000 kg and up to 30,000 kg only class 11 remains eligible.
- **Classes 12 and 13 have identical ranges** for 5 axles. They remain ambiguous up to class 12's 32,000 kg configured maximum; above 32,000 kg and up to 38,000 kg only class 13 remains eligible.
- Classes 6, 7, 8, 9, and 14 can classify uniquely in their non-overlapping regions; overlapping combinations are filtered by the same maximum-weight rule.
- Any vehicle above all configured maximums for its axle-distance matching classes returns `WeightLimitExceeded`; it is not reassigned to a heavier class. No minimum weight thresholds, highest/lowest-limit selection, or weight override of axle configuration is used.

Ambiguity remains whenever multiple axle-distance candidates stay within their respective configured maximums. `Thresholds.*` and `WeightViolationThresholdKg` are not used as classification thresholds; classification uses only `MaxAllowedWeightByClass` exactly as configured. Because the same limits also drive compliance, a classified pass cannot be above its selected class's configured maximum; an overweight record above every candidate maximum is `WeightLimitExceeded`/unclassified rather than assigned a guessed class, and compliance calculations were not changed.

**Stored-data limitation (`MissingAxleDistance`):** the existing `SqlRepository` persistence maps a `Distance` of `0` to `NULL` when saving `Axles`. The classifier therefore returns the specific `MissingAxleDistance` status for a stored `NULL` first-axle or intermediate-axle distance; it does **not** convert `NULL` to `0`, reconstruct the distance, or guess a value. Persistence and database schema are unchanged.

**Acquisition investigation:** `VehicleParser` parses six axle slots, each with weight and `TimeMs` (`raw / 10`); `DistanceCalculator` computes each axle position as `round((speed / 3.6) * (TimeMs / 1000), 2)`, where speed is in km/h and the result is in meters. There is no separate raw first-axle spacing field or preserved zero-distance marker beyond `TimeMs`/computed `Distance`. Because `SqlRepository` also maps zero `TimeMs` to `NULL`, acquisition/storage does not provide a reliable independent value that can be reconstructed under the current data convention. Whether `0` should remain a valid stored first-axle anchor or be represented explicitly is an unresolved data-convention decision. Historical reclassification remains separate from current classification until that decision is approved.

### Configuration groups

The `VehicleClassification` section in `appsettings.json` is the configuration source for classification maximum weights, compliance limits, and legacy/compatibility settings. The current grouped structure is:

```json
"VehicleClassification": {
  "Thresholds": {
    "SedanMaxWeight": 1500,
    "PickupMaxWeight": 3500,
    "LightTruckMaxWeight": 6000,
    "Truck3MaxWeight": 18000,
    "Truck4MaxWeight": 24000,
    "Truck5MaxWeight": 32000,
    "Truck6MaxWeight": 40000,
    "WeightViolationThresholdKg": 44000
  },
  "Settings": {
    "ExpectedDirection": 1,
    "MinConfidence": 0.65,
    "SupportedAxleCounts": [1, 2, 3, 4, 5, 6],
    "FallbackMode": "Unclassified",
    "FixedFallbackClass": 1
  },
  "Speed": {
    "SpeedTypeNone": 0,
    "SpeedTypeInstant": 1,
    "SpeedTypeAverage": 2,
    "SpeedTypeInstantAndAverage": 3,
    "HeavyVehicleThresholdKmh": 100,
    "LightVehicleThresholdKmh": 110
  },
  "CrimeCodes": {
    "SpeedViolation": 2056,
    "WeightViolation": 2020
  },
  "Rules": [
    { "Axles": 2, "BodyType": "PassengerCar", "VehicleClasss": 1 },
    { "Axles": 2, "BodyType": "Pickup", "VehicleClasss": 2 },
    { "Axles": 2, "BodyType": "Truck", "MaxWeight": "LightTruckMaxWeight", "VehicleClasss": 3 },
    { "Axles": 2, "BodyType": "Truck", "MinWeightExclusive": "LightTruckMaxWeight", "VehicleClasss": 4 },
    { "Axles": 2, "BodyType": "Bus", "VehicleClasss": 5 },
    { "Axles": 3, "BodyType": "Bus", "VehicleClasss": 6 },
    { "Axles": 3, "BodyType": "Truck", "VehicleClasss": 7 },
    { "Axles": 3, "BodyType": "Trailer", "VehicleClasss": 8 },
    { "Axles": 4, "BodyType": "Truck", "VehicleClasss": 9 },
    { "Axles": 4, "BodyType": "Trailer", "WheelCount": 12, "VehicleClasss": 10 },
    { "Axles": 4, "BodyType": "Trailer", "WheelCount": 14, "VehicleClasss": 11 },
    { "Axles": 5, "BodyType": "Trailer", "WheelCount": 12, "VehicleClasss": 12 },
    { "Axles": 5, "BodyType": "Trailer", "WheelCount": 18, "VehicleClasss": 13 },
    { "Axles": 6, "BodyType": "Trailer", "VehicleClasss": 14 }
  ],
  "MaxAllowedWeightByClass": {
    "1": 2200, "2": 3500, "3": 6000, "4": 10000,
    "5": 15000, "6": 23000, "7": 18000, "8": 23000,
    "9": 24000, "10": 27000, "11": 30000, "12": 32000,
    "13": 38000, "14": 40000
  }
}
```

`VehicleClasss` is intentionally spelled with three trailing `s` characters in the supplied JSON and is mapped to the `VehicleClassificationRule.VehicleClasss` C# property. Keep the spelling consistent unless both the JSON and C# contract are deliberately migrated together.

| Group | Purpose and current use |
|---|---|
| `Thresholds` | Legacy named kilogram thresholds; `WeightViolationThresholdKg` is a fallback limit for unclassified/direct compliance assessment. Not used as classification weight boundaries. |
| `Settings.ExpectedDirection` | Used by `MainForm` to set `WrongDirection`. Not used by the classifier. |
| `Settings.MinConfidence` | Used by `MainForm` to determine plate-read status and `Allowed`. Not used by the classifier. |
| `Settings.SupportedAxleCounts` | Legacy configuration retained for compatibility. Classification always validates axle counts `2..6` from the reference table. |
| `Settings.FallbackMode` / `FixedFallbackClass` | Legacy configuration retained for compatibility. The classifier never guesses a class on failure or ambiguity. |
| `Speed` | Speed type identifiers and light/heavy speed limits used for compliance. |
| `CrimeCodes` | Crime code identifiers used for speed and weight violations. Both configured codes must be positive when their corresponding violation is detected. |
| `Rules` | Legacy ordered `BodyType`/`WheelCount`/weight-bound rules retained in configuration and DTO models; **not evaluated** by the new deterministic distance classifier. |
| `MaxAllowedWeightByClass` | Maximum allowed gross weight for each class, in kilograms, used as the weight-eligibility maximum during classification and by compliance. Classification requires a positive, finite value for every class `1..14`; missing, zero, negative, non-finite, or out-of-range values return `MissingWeightConfiguration`. |

The legacy `Rules`, `BodyType`, and `WheelCount` properties are not inputs to classification now. No upstream source of body type or wheel count is required to classify a pass; axle count, ordered distances, and total weight filtered by `MaxAllowedWeightByClass` determine the result.

## Vehicle classes and configured weight limits

The values below reflect the current `appsettings.json`; configuration remains the source of truth. The configured class-to-weight limits are used both as maximum-weight eligibility filters during classification and as compliance limits. Classification does not fall back to a default when a class limit is missing or invalid.

| Class | Vehicle type | Maximum allowed weight (kg) |
|---:|---|---:|
| 1 | Passenger car | 2,200 |
| 2 | Pickup | 3,500 |
| 3 | 2-axle light truck | 6,000 |
| 4 | 2-axle heavy truck | 10,000 |
| 5 | 2-axle bus | 15,000 |
| 6 | 3-axle bus | 23,000 |
| 7 | 3-axle truck | 18,000 |
| 8 | 3-axle trailer | 23,000 |
| 9 | 4-axle truck | 24,000 |
| 10 | 4-axle, 12-wheel trailer | 27,000 |
| 11 | 4-axle, 14-wheel trailer | 30,000 |
| 12 | 5-axle, 12-wheel trailer | 32,000 |
| 13 | 5-axle, 18-wheel trailer | 38,000 |
| 14 | 6-axle trailer | 40,000 |

For direct compliance-service calls only, if a class key is absent from `MaxAllowedWeightByClass`, compliance falls back to `Thresholds.WeightViolationThresholdKg` (default 44,000 kg). Classification itself never uses that fallback and rejects incomplete configuration with `MissingWeightConfiguration`.

## Compliance rules

Compliance is evaluated after classification by `VehicleComplianceService`:

- **Speed:** classes 1–3 use `Speed.LightVehicleThresholdKmh` (default 110 km/h); classes 4–14 use `Speed.HeavyVehicleThresholdKmh` (default 100 km/h). A violation occurs only when measured speed is strictly greater than the limit.
- **Weight:** classes 1–3 violate when calibrated gross weight is strictly greater than the class limit. Classes 4–14 (including buses) violate when calibrated gross weight is strictly greater than 110% of the class limit.
- **TotalOverWeight:** `max(0, calibrated gross weight - class weight limit)`. This can be positive without triggering a heavy-vehicle violation because of the 110% tolerance.
- **Crime code order:** speed code (`2056` by default) is added before weight code (`2020`). No violation produces `CrimeCodes = null`.
- **Unclassified:** a null or invalid class receives no guessed speed/weight violation. The assessment uses the configured fallback weight threshold and a speed limit of zero; `Allowed` remains false because the evaluator requires a valid class.
- **Allowed:** true only when the plate is accepted, the class is valid, and neither speed nor weight violation is present.

## Settings UI and runtime updates

The Vehicle Classification settings form currently edits:

- sedan, pickup, light-truck, three-axle truck, and four-axle truck thresholds;
- expected direction and minimum confidence;
- the 14 per-class maximum allowed weights.

The form preserves the other loaded configuration values when saving. The save handler writes the `VehicleClassification` section to the deployed `appsettings.json`, reloads the section, and calls `IVehicleComplianceService.UpdateSettings`. Changes apply to subsequent records; historical database rows are not recalculated automatically.

> **Note:** the settings form currently accepts non-negative class weights, including `0`, while classification requires every class weight to be strictly positive. Setting any class maximum to `0` will make subsequent classifications return `MissingWeightConfiguration`; use positive values for all 14 classes.

The form does not currently expose every new configuration property. In particular, `Truck5MaxWeight`, `Truck6MaxWeight`, `WeightViolationThresholdKg`, `SupportedAxleCounts`, `FallbackMode`, `FixedFallbackClass`, speed type identifiers, speed limits, crime codes, and rule definitions are not editable through this form. Edit these values in `appsettings.json` or extend the form deliberately. Classification distance ranges are code-defined in `VehicleClassificationRules.cs` and are not currently externalized to configuration.

## Key source files

| Responsibility | File |
|---|---|
| Configuration contracts | `ApplicationLayer/Configuration/VehicleClassificationSettings.cs` |
| WIM frame parsing | `ApplicationLayer/Parsing/VehicleParser.cs` |
| Vehicle DTO and classification inputs | `Domain/Weighing/VehicleDto.cs`, `Domain/Weighing/AxleDto.cs` |
| Classification reference table (classes 1–14) | `Domain/Services/VehicleClassificationRules.cs` |
| Classification result model | `Domain/Services/VehicleClassificationResult.cs` |
| Deterministic classification and adapters | `Domain/Services/VehicleClassifier.cs` |
| Distance calculation | `Domain/Services/DistanceCalculator.cs` |
| Weight calibration | `Domain/Services/VehicleWeightCalibration.cs` |
| Classification/compliance orchestration | `Domain/Services/VehicleViolationEvaluator.cs` |
| Speed and weight compliance | `Domain/Services/VehicleComplianceService.cs` |
| Capture and comprehensive-field population | `MainForm.cs` (`HandleSerialData`, `PopulateComprehensiveFieldsAsync`) |
| Settings UI | `VehicleClassificationSettingsForm.cs` |
| Startup configuration and dependency injection | `Program.cs` |
| SQL persistence | `Infrastructure/Persistence/SqlRepository.cs` |

## Build and run

Requirements:

- Windows with the .NET 10 SDK and Windows Desktop targeting support;
- SQL Server reachable through `ConnectionStrings:DefaultConnection`;
- configured WIM serial port and camera/SATPA settings as required by the deployment.

Build from the project directory:

```powershell
dotnet restore
dotnet build VehicleWeightMeasurementSystemDemo.csproj
```

Run:

```powershell
dotnet run --project VehicleWeightMeasurementSystemDemo.csproj
```

The application loads `appsettings.json` from `AppContext.BaseDirectory`. The project is configured to copy the settings file to the output directory. Protect deployment credentials and do not commit real database or camera passwords.

## Testing

The test project is not included in `VehicleWeightMeasurementSystemDemo.slnx`; run it explicitly by project path from the repository root:

```powershell
dotnet test VehicleWeightMeasurementSystemDemo.Tests\VehicleWeightMeasurementSystemDemo.Tests.csproj
```

The tests cover the 14-class reference table, inclusive distance boundaries, ordered/cumulative distance handling, all classification statuses, missing and invalid maximum-weight configuration, weight-eligibility filtering, DTO and stored-record adapters, and evaluator/compliance integration.

## Operational notes

- Database migrations are attempted during startup. If SQL Server is unavailable, the application logs the condition and continues with file-only logging; database-backed capture/persistence still requires a working database connection.
- A settings change affects new records only. Historical records require a separately reviewed and controlled recalculation process.
- Classification is only as reliable as the captured axle count, ordered axle distance positions, and calibrated total weight. Missing axle distances return `MissingAxleDistance`; duplicate, non-monotonic, or invalid axle data returns `InvalidInput`; an absent, incomplete, or invalid `MaxAllowedWeightByClass` map returns `MissingWeightConfiguration`. All leave the record unclassified rather than guessing a class.
- Ambiguous matches remaining after `MaxAllowedWeightByClass` filtering (such as overlapping 2-axle classes both below their maximums, classes 10/11 at or below 27,000 kg, and classes 12/13 at or below 32,000 kg) remain unclassified; weights above all matching class maximums return `WeightLimitExceeded`.
- The compatibility wrapper `VehicleClassifier.Classify` returns `int?` and yields a class only for `Success`; all other outcomes return `null`. The full `VehicleClassificationResult` status is available from the `ClassifyVehicle` methods.
- No source-level claim of successful build or test execution is made by this README; run the commands above in the target Windows/.NET environment.
