# VehicleWeightMeasurementSystemDemo — WIM Capture, Classification, and Persistence

This document describes the verified behavior of the WinForms weighing and capture application. It is a source-level reference for the **vehicle classification algorithm** and for the surrounding fields that are calculated with it. It intentionally does not change or prescribe business rules; every rule below is traced to the current source files.

> **Key distinction:** classification uses only **axle count** and **calibrated gross weight**. Weight-violation status, speed-violation status, `TotalOverWeight`, and `CrimeCodes` are calculated *after* classification by a separate compliance step. They are closely related, but they are not the same calculation.

## Scope

- **Project:** `VehicleWeightMeasurementSystemDemo/VehicleWeightMeasurementSystemDemo.csproj`
- **Type / target:** WinForms `WinExe`, `net10.0-windows10.0.19041.0`
- **Role:** reads WIM serial frames, associates a camera image and optional SATPA plate result, calculates classification and violation fields, and saves the pass to SQL Server (`dbo.Vehicles`, `dbo.Axles`, `dbo.CameraPhotos`).
- **Not in this project:** the real-time Web dashboard (`VehicleWeightMeasurementSystem.Web`) and Rahdari TSO/ITS transmission (`RmtoSync`). The Demo project stores the 14-class code in `Vehicles.VehicleClass`; it does not send data to Rahdari.

---

## 1. Classification at a glance

| Question | Verified answer |
|---|---|
| What inputs choose the class? | `AxleCount` (falling back to `Axles.Count`) and the calibrated gross weight (`VehicleWeightCalibration.Apply(TotalWeight, weightAlpha)`). |
| Are individual axle weights used? | Only indirectly: `VehicleParser` sums the six parsed axle weights to produce raw `TotalWeight`. The classifier does not inspect axle weights separately. |
| Are axle distances, dimensions, speed, plate, line, or direction used? | No. `VehicleLen` is calculated from distances and stored, but it is not an input to `VehicleClassifier.Classify`. Speed is used later for speed-violation assessment. Plate status affects `Allowed`, not the class. |
| What are the configured classification thresholds? | `SedanMaxWeight=1500`, `PickupMaxWeight=3500`, `LightTruckMaxWeight=6000`, `Truck3MaxWeight=18000`, `Truck4MaxWeight=24000` kg. |
| Which classes can current rules produce? | `1, 2, 3, 4, 7, 8, 9, 10, 12, 14`. Classes `5, 6, 11, 13` exist in the 14-class taxonomy and limits table but are unreachable through the current switch. |
| What does `null` mean? | `VehicleClassifier.Classify` returns `null` if `vehicle` or `settings` is `null`. In normal capture those inputs are non-null, so the switch always returns an integer class. |
| Where is the class stored? | `Vehicles.VehicleClass`. The database view `dbo.vw_CameraFullData` exposes `v.VehicleClass AS CarClass13`; `RmtoSync` reads that alias/column later. |

Primary code:

- `VehicleWeightMeasurementSystemDemo/Domain/Services/VehicleClassifier.cs:22-48`
- `VehicleWeightMeasurementSystemDemo/Domain/Services/VehicleWeightCalibration.cs:20-26`
- `VehicleWeightMeasurementSystemDemo/ApplicationLayer/Configuration/VehicleClassificationSettings.cs:25-60`
- `VehicleWeightMeasurementSystemDemo/Domain/Services/VehicleViolationEvaluator.cs:16-42`

---

## 2. Measurement-to-class execution path

### 2.1 Serial frame parsing

`VehicleParser.Parse(raw)` splits the raw frame on commas and maps:

| Frame position | Parsed field | Transformation |
|---|---|---|
| `parts[0]` | `ADC1` | string |
| `parts[1]` | `ADC2` | string |
| `parts[3]` | `Speed` | `double.Parse(...) / 10` (km/h) |
| `parts[4]` | `LineId` | integer |
| `parts[5]` | `AxleCount` | integer |
| `parts[7]` through `parts[18]` | six axle records | six pairs of `(Weight, TimeMs)`, where `TimeMs = parse / 10`; `AxleIndex` is `1..6` |
| `parts[18]` | `ADC3` | string (same index also holds the sixth axle time) |
| `parts[19]` | `ADC4` | string |

`VehicleParser` always constructs **six** `AxleDto` entries, regardless of the declared `parts[5]` axle count. Raw `TotalWeight` is then set to `axles.Sum(a => a.Weight)`. There is no validation that `parts[5]` is between 1 and 6.

Reference: `VehicleWeightMeasurementSystemDemo/ApplicationLayer/Parsing/VehicleParser.cs:13-55`

### 2.2 Frame handling and plate readiness

`MainForm.HandleSerialData` serializes frame processing through `_processingGate` and performs:

1. `VehicleParser.Parse(raw)`; the `if (vehicle == null)` branch is effectively unreachable because `Parse` returns a new DTO or throws.
2. `DistanceCalculator.CalculateDistances(vehicle)`.
3. Updates the UI and waits for a snapshot image for `vehicle.LineId` (up to `SnapshotCamera:ImageWaitTimeoutMs`).
4. If an image is ready, runs SATPA plate extraction and optionally saves the cropped plate image.
5. Calls `PopulateComprehensiveFieldsAsync(vehicle, plate)`.
6. Calls `SqlRepository.SaveAsync(vehicle, imagePath, plate, _axleAlpha, _alpha)`.

If no image or plate is available, the pass is still sent to evaluation and persistence with an empty plate/`plateRead = false`; weight data is retained. The code comment at `MainForm.cs:702` explicitly says the record is saved even without an image so weight data is not lost.

References: `VehicleWeightMeasurementSystemDemo/MainForm.cs:643-738`

### 2.3 Evaluation and classification

`PopulateComprehensiveFieldsAsync` prepares the fields consumed by the classifier and compliance service:

```csharp
bool plateRead = plate != null && !string.IsNullOrEmpty(plate.PlateNumber);
//&& plate.Confidence >= (_classificationSettings?.MinConfidence ?? 0.65f);  // commented out

vehicle.PlateConfidence = plate?.Confidence;
vehicle.PlateReadStatus = plateRead ? 1 : 0;
vehicle.PlateReadAt = plateRead ? DateTime.Now : (DateTime?)null;
vehicle.VehicleLen = VehicleClassifier.ComputeVehicleLength(vehicle);

VehicleViolationEvaluator.Evaluate(
    vehicle, _classificationSettings, _complianceService, _alpha, plateRead);
```

Important details:

- `MinConfidence` (default `0.65`) exists in settings, but the confidence condition is **commented out**. In the current build, `plateRead` means only “plate number is non-empty”; confidence does not gate it.
- `VehicleLen` is the rounded maximum non-null axle `Distance` (`ComputeVehicleLength`), where distances were calculated from speed and axle times. It is stored/displayed but is **not** used by `Classify`.
- `VehicleViolationEvaluator` applies calibration, classification, compliance assessment, and `Allowed` in one place.

References: `MainForm.cs:743-786`, `Domain/Services/VehicleClassifier.cs:53-67`

### 2.4 Calibration, classification, and persistence

`VehicleViolationEvaluator.Evaluate` does the following in order:

1. `effectiveWeightKg = VehicleWeightCalibration.Apply(vehicle.TotalWeight, weightAlpha)`
2. `vehicle.VehicleClass = VehicleClassifier.Classify(vehicle, settings, effectiveWeightKg)`
3. `assessment = compliance.Assess(vehicle.VehicleClass, vehicle.Speed, effectiveWeightKg)`
4. Copies `TotalOverWeight`, `MaxAllowedWeightForClass`, `MaxAllowedSpeedForClass`, and formatted `CrimeCodes` onto the DTO.
5. Sets `vehicle.Allowed = plateRead && assessment.IsCompliant`.

`SqlRepository.SaveAsync` applies the **same** `VehicleWeightCalibration.Apply(v.TotalWeight, weightAlpha)` when writing `Vehicles.TotalWeight`, so the stored gross weight, class, limits, overweight, and crime codes all describe the same calibrated weight. It stores the evaluated fields on `Vehicles`, creates `Axles`, and inserts a `CameraPhotos` row in a single transaction.

References:

- `Domain/Services/VehicleViolationEvaluator.cs:16-42`
- `Infrastructure/Persistence/SqlRepository.cs:314-437`
- `MainForm.cs:700-714`

---

## 3. Classification rules

`VehicleClassifier.Classify` implementation (`Domain/Services/VehicleClassifier.cs:30-47`):

```csharp
var axleCount = vehicle.AxleCount ?? vehicle.Axles.Count;
var weight = effectiveWeightKg ?? vehicle.TotalWeight ?? 0;

return axleCount switch
{
    1 => weight <= settings.PickupMaxWeight ? 1 : 2,
    2 => weight switch
    {
        var w when w <= settings.SedanMaxWeight => 1,
        var w when w <= settings.PickupMaxWeight => 2,
        var w when w <= settings.LightTruckMaxWeight => 3,
        _ => 4
    },
    3 => weight <= settings.Truck3MaxWeight ? 7 : 8,
    4 => weight <= settings.Truck4MaxWeight ? 9 : 10,
    5 => 12,
    _ => 14
};
```

### 3.1 Decision table

All comparisons are inclusive on the upper bound (`<=`). Crossing a boundary by any amount moves to the next class.

| Effective axle count | Calibrated gross weight (`weight`) | Class |
|---:|---|---:|
| 1 | `<= PickupMaxWeight` (default `3500`) | 1 |
| 1 | `> PickupMaxWeight` | 2 |
| 2 | `<= SedanMaxWeight` (default `1500`) | 1 |
| 2 | `> SedanMaxWeight` and `<= PickupMaxWeight` (default `3500`) | 2 |
| 2 | `> PickupMaxWeight` and `<= LightTruckMaxWeight` (default `6000`) | 3 |
| 2 | `> LightTruckMaxWeight` | 4 |
| 3 | `<= Truck3MaxWeight` (default `18000`) | 7 |
| 3 | `> Truck3MaxWeight` | 8 |
| 4 | `<= Truck4MaxWeight` (default `24000`) | 9 |
| 4 | `> Truck4MaxWeight` | 10 |
| 5 | any weight | 12 |
| Any other value (`0`, negative, `6`, `7`, ... > 6) | any weight | 14 |

Weight is only consulted for axle counts 1–4. For 5 axles the result is always class 12, and for any other non-listed count (including 6+) it is always class 14.

### 3.2 14-class taxonomy and configured limits

Class names mirror the 14-class `CarClass13` taxonomy used by the central Rahdari/ITS service (`VehicleClassifier.cs` summary and `RmtoSync/Its/VehicleClass14Catalog.cs`). The per-class maximum weights below are the defaults in `VehicleClassificationSettings.MaxAllowedWeightByClass` and in the Demo `appsettings.json`. They are **weight-violation limits**, not classification thresholds.

| Class | Name | Kind | Default `MaxAllowedWeightByClass` (kg) | Produced by current classifier? |
|---:|---|---|---:|---|
| 1 | Sedan / سواری | Light | 2200 | Yes |
| 2 | Pickup / وانت | Light | 3500 | Yes |
| 3 | 2-axle light truck / کامیون ۲محور سبک | Light | 6000 | Yes |
| 4 | 2-axle heavy truck / کامیون ۲محور سنگین | Heavy | 10000 | Yes |
| 5 | 2-axle bus / اتوبوس ۲محور | Heavy | 15000 | No |
| 6 | 3-axle bus / اتوبوس ۳محور | Heavy | 23000 | No |
| 7 | 3-axle truck / کامیون ۳محور | Heavy | 18000 | Yes |
| 8 | 3-axle trailer / تریلر ۳محور | Heavy | 23000 | Yes |
| 9 | 4-axle truck / کامیون ۴محور | Heavy | 24000 | Yes |
| 10 | 4-axle, 12-wheel trailer / تریلر ۴محور ۱۲چرخ | Heavy | 27000 | Yes |
| 11 | 4-axle, 14-wheel trailer / تریلر ۴محور ۱۴چرخ | Heavy | 30000 | No |
| 12 | 5-axle, 12-wheel trailer / تریلر ۵محور ۱۲چرخ | Heavy | 32000 | Yes |
| 13 | 5-axle, 18-wheel trailer / تریلر ۵محور ۱۸چرخ | Heavy | 38000 | No |
| 14 | 6-axle trailer / تریلر ۶محور | Heavy | 40000 | Yes |

Class 12 is also produced for a declared 5-axle vehicle with any weight; class 14 is produced for 6+ or otherwise unlisted counts, including 6-axle vehicles.

### 3.3 Threshold settings

`ApplicationLayer/Configuration/VehicleClassificationSettings.cs` defaults (committed `appsettings.json` values match):

| Setting | Default | Used for |
|---|---:|---|
| `SedanMaxWeight` | 1500 kg | 2-axle upper bound for class 1 |
| `PickupMaxWeight` | 3500 kg | 1-axle upper bound for class 1; 2-axle upper bound for class 2 |
| `LightTruckMaxWeight` | 6000 kg | 2-axle upper bound for class 3; above it is class 4 |
| `Truck3MaxWeight` | 18000 kg | 3-axle split between class 7 and class 8 |
| `Truck4MaxWeight` | 24000 kg | 4-axle split between class 9 and class 10 |
| `WeightViolationThresholdKg` | 44000 kg | Fallback per-class limit when a class is absent from `MaxAllowedWeightByClass` |
| `LightVehicleSpeedViolationThresholdKmh` | 110 km/h | Speed limit for classes `<= 3` |
| `HeavyVehicleSpeedViolationThresholdKmh` | 100 km/h | Speed limit for classes `> 3` |
| `CrimeCodeSpeedViolation` | 2056 | Speed crime code |
| `CrimeCodeWeightViolation` | 2020 | Weight crime code |
| `MaxAllowedWeightByClass` | 14-entry dictionary | Per-class weight limits (table above) |

---

## 4. Raw weight vs calibrated weight

### 4.1 Calibration formula

`VehicleWeightCalibration.Apply`:

```csharp
public static double? Apply(double? rawWeightKg, decimal alpha)
{
    if (rawWeightKg is not { } raw)
        return null;

    return (int)Math.Round((decimal)raw * alpha);
}
```

- `WeightSettings:Alpha` defaults to `1.5m` and is also `1.5` in the committed Demo `appsettings.json`.
- The result is rounded to an integer using `Math.Round(decimal)` and cast to `int`, then returned as `double?`.
- Null raw weight remains `null`.
- `VehicleViolationEvaluator` applies the calibration once and passes that calibrated value into `Classify` and then `Assess`.
- `SqlRepository.SaveAsync` calls the same helper again for `Vehicles.TotalWeight`, so storage and evaluation agree.

### 4.2 What is calibrated and where

| Value | Stored/used behavior |
|---|---|
| `Vehicles.TotalWeight` | `VehicleWeightCalibration.Apply(v.TotalWeight, weightAlpha)` during `SaveAsync`. |
| Classification weight | Same calibrated value passed into `Classify` by `VehicleViolationEvaluator`. |
| Compliance weight / `TotalOverWeight` / weight crime code | Same calibrated value passed into `Assess`. |
| `Axles.Weight` | Stored as `(int)Math.Round((decimal)a.Weight.Value * weightAlpha)` in `SaveAsync`. It is **not** individually inspected by `Classify`. |
| `Axles.Distance` / `LengthToNext` | Multiplied by `axleAlpha` (`AxleSettings:Alpha`, default `1.0`) in `SaveAsync`; `0` becomes `null`. |
| `VehicleLen` | Computed before evaluation from computed axle distances (`VehicleClassifier.ComputeVehicleLength`); not a classifier input. |

> **Implementation nuance:** `SaveAsync` receives `axleAlpha` and `weightAlpha`. In the current source, axle **weights** use `weightAlpha`, while axle **distances** use `axleAlpha`. The `AxleSettings:Alpha` value therefore affects stored distances, not stored axle weights. This README documents the source behavior as-is.

Raw `TotalWeight` comes from summing the six parsed axle weights in `VehicleParser`. Consequently, changing `WeightSettings:Alpha` changes the effective gross weight used for class boundaries, limits, overweight, and persisted total. The derived raw-weight examples in tests show why this matters: raw `2626` kg on 2 axles would be class 2, but calibrated `3939` kg is class 3; raw `10170` kg on 2 axles would be class 4 only after calibration to `15255` kg.

References: `Domain/Services/VehicleWeightCalibration.cs`, `ApplicationLayer/Parsing/VehicleParser.cs:31-32`, `Infrastructure/Persistence/SqlRepository.cs:357-389`, `MainForm.cs:383-384`, `MainForm.cs:1577-1606`

---

## 5. Boundary and worked examples

### 5.1 Exact classification boundaries

The following cases are covered by `VehicleViolationCalculationTests.Classify_UsesExactBoundaries`:

| Axles | Calibrated gross weight (kg) | Class |
|---:|---:|---:|
| 2 | 1500 | 1 |
| 2 | 1500.01 | 2 |
| 2 | 3500 | 2 |
| 2 | 3500.01 | 3 |
| 2 | 6000 | 3 |
| 2 | 6000.01 | 4 |
| 3 | 18000 | 7 |
| 3 | 18000.01 | 8 |
| 4 | 24000 | 9 |
| 4 | 24000.01 | 10 |
| 5 | 34996 | 12 |
| 6 | 44720 | 14 |

Additional classifier behaviors:

- 1 axle at or below 3500 kg → class 1; above 3500 kg → class 2.
- 5 axles is class 12 regardless of weight.
- 0, negative, 6, or greater than 6 axles falls into the switch default → class 14.
- `Classify_WithoutOverrideKeepsRawWeightForCompatibility`: if `effectiveWeightKg` is omitted, `Classify` uses `vehicle.TotalWeight` (or `0` if null) for backward compatibility. Production evaluation always supplies the calibrated value.

### 5.2 End-to-end examples with default `alpha = 1.5`

| Scene | Raw total (kg) | Calibrated total (kg) | Class | Limit (kg) | 110% heavy threshold (kg) | Speed (km/h) | Result |
|---|---:|---:|---:|---:|---:|---:|---|
| 2 axles, raw `2626` | 2626 | 3939 | 3 | 6000 | n/a (light: strict `> 6000`) | 80 | No violations; `TotalOverWeight=0`; `CrimeCodes=null`; `Allowed=true` if plate read |
| 2 axles, raw `10170`, speeding | 10170 | 15255 | 4 | 10000 | 11000 | 120 | Speed and weight violations; `TotalOverWeight=5255`; `CrimeCodes="2056,2020"` |
| 5 axles, raw `24000` | 24000 | 36000 | 12 | 32000 | 35200 | 70 | Weight violation only; `TotalOverWeight=4000`; `CrimeCodes="2020"` |
| 2 axles, class 4 at exact 110% | — | 11000 | 4 | 10000 | 11000 | 80 | `TotalOverWeight=1000`, but **no** weight violation because `11000 > 11000` is false; `CrimeCodes=null`; compliant |
| 2 axles, class 4 at 110% + 1 kg | — | 11001 | 4 | 10000 | 11000 | 80 | Weight violation; `CrimeCodes="2020"` |

For the unread-plate case (`plateRead=false`), `Allowed` is `false` even when both speed and weight are compliant. For an unread-plate pass, the class, limits, `TotalOverWeight`, and crime codes are still calculated.

---

## 6. Weight-violation calculation (separate from classification)

Once `VehicleClass` is known, `VehicleComplianceService.Assess` calculates:

### 6.1 Limits

- **Weight limit:** `GetMaxAllowedWeightForClass(cls)` looks up `MaxAllowedWeightByClass[cls]`. If the class key is missing, it falls back to `WeightViolationThresholdKg` (`44000` by default).
- **Speed limit:** classes `<= 3` are light and use `LightVehicleSpeedViolationThresholdKmh` (`110` default); classes `> 3` are heavy and use `HeavyVehicleSpeedViolationThresholdKmh` (`100` default).
- If `vehicleClass` is `null` inside `Assess`, it defaults to `LightVehicleClassMax` = class `3`. (In normal capture `Evaluate` passes the non-null class from the classifier. If a null class ever reaches `Evaluate`, note that `Assess` uses class 3 while `Evaluate` does not overwrite `vehicle.VehicleClass` with the fallback value.)
- Null speed and null weight are treated as `0` for assessment.

### 6.2 Overweight and violation rules

| Field / rule | Formula / condition |
|---|---|
| `TotalOverWeight` | `Math.Max(0, weight - maxAllowedWeightForClass)` (kg). This is calculated for every pass, even when it does not meet the violation rule. |
| Speed violation | `speed > maxAllowedSpeedForClass` (strictly greater). |
| Weight violation, classes **4–14** (heavy) | `weight > maxAllowedWeightForClass * 1.10m` (strictly greater than 110%). Exactly 110% is **not** a violation. |
| Weight violation, classes **1–3** and any other class outside 4–14 | `weight > maxAllowedWeightForClass` (strictly greater). |
| `CrimeCodes` order | Speed code first (`2056` default), then weight code (`2020` default). Stored as comma-separated text, or `null` when there are no codes. |
| `Allowed` | `plateRead && !SpeedViolation && !WeightViolation`. |
| Invalid crime code | If a triggered violation has a configured code `<= 0`, `Assess` throws `InvalidOperationException` instead of persisting `0`. |

References: `Domain/Services/VehicleComplianceService.cs:85-190`, `Domain/Services/VehicleViolationEvaluator.cs:30-40`

### 6.3 Violation examples and boundaries

- Speed: class 1 at exactly `110` km/h is compliant; at `110.1` km/h it gets the speed code. Class 4 at exactly `100` km/h is compliant; class 4 at `100.1` (heavy limit) gets the speed code.
- Light weight: class 1 at `2200` kg is compliant; at `2200.1` kg it gets the weight code.
- Heavy weight: class 4 at `11000` kg (exactly `10000 * 110%`) is compliant; at `11000.1` kg it gets the weight code.
- Buses: class 5 (`limit 15000`, 110% = `16500`) and class 6 (`limit 23000`, 110% = `25300`) follow the heavy rule even though buses cannot currently be produced by the Demo classifier. These limits/rules are tested directly against `VehicleComplianceService`.
- Unknown classes `0` and `15` fall back to `44000` kg and the strict `> 44000` lightweight rule; both are covered by `WeightViolationRuleTests`.
- `TotalOverWeight` can be positive without a weight violation on a heavy class. Do not infer `WeightViolation` from `TotalOverWeight > 0` alone.

### 6.4 Other fields populated in the same step

`PopulateComprehensiveFieldsAsync` also sets, outside the classifier:

- `PlateReadStatus` (`1`/`0`), `PlateConfidence`, `PlateReadAt`.
- `WrongDirection = plate.Direction != 0 && plate.Direction != ExpectedDirection` (default expected `1`); this does not affect `Allowed`.
- `SpeedType = Speed > 0 ? SpeedTypeInstant (1) : SpeedTypeNone (0)`.
- Latitude/longitude from the geolocation service when not already set.

References: `MainForm.cs:747-780`, `VehicleClassificationSettings.cs:10-38`

---

## 7. Exceptions, fallbacks, and failure behavior

| Situation | Verified behavior |
|---|---|
| `vehicle == null` or `settings == null` in `VehicleClassifier.Classify` | Returns `null`. In `VehicleComplianceService.Assess`, a null class is treated as class `3` for limit/rule lookup; `Evaluate` itself requires non-null `vehicle` and `compliance` (throws `ArgumentNullException`). |
| Null calibrated weight | `VehicleWeightCalibration.Apply(null, alpha)` returns `null`; `Classify` falls back to `vehicle.TotalWeight ?? 0`; `Assess` treats null weight as `0`. |
| `VehicleDto.AxleCount` is null | Classifier uses `vehicle.Axles.Count`. The serial parser sets `AxleCount` with `int.Parse` and always creates six axle entries, so a DTO with a null `AxleCount` and those six entries would fall to `6` axles → class `14`. |
| Serial parser always adds six axle DTOs | Even when `parts[5]` declares fewer than six, the classifier uses the non-null `AxleCount` first; the extra parsed axle weights still contribute to raw `TotalWeight` via `Axles.Sum`. |
| Malformed/short/non-numeric serial frame | `VehicleParser.Parse` throws (`IndexOutOfRangeException`/`FormatException`); the outer `HandleSerialData` catch logs the error and no evaluation or persistence occurs for that frame. |
| No image or no plate | Evaluation still runs with `plateRead=false`; record is still persisted when `SaveAsync` succeeds. `PlateReadStatus=0`, `Allowed=false` even if compliant. |
| Evaluation throws (for example, triggered violation with non-positive configured crime code) | `PopulateComprehensiveFieldsAsync` catches and logs a warning. `SaveAsync` is still called, so the pass may be persisted with partially populated fields alongside the calibrated weight/axles. Fields assigned before the failure remain set (for example `VehicleClass` is already set when `Assess` throws on a bad crime code), while later fields remain at defaults (`Allowed=null`, `CrimeCodes=null`, limit/overweight `0`). |
| Database save fails | `SaveAsync` rolls back its transaction and rethrows; `HandleSerialData` logs the failure and continues processing later frames. |
| Settings changed in UI | `VehicleClassificationSettingsForm` saves editable keys to `AppContext.BaseDirectory/appsettings.json`, reloads `_classificationSettings`, and calls `_complianceService.UpdateSettings`. Existing rows are not recalculated; the new rules apply to subsequent records. |
| `MaxAllowedWeightByClass` missing a class | Falls back to `WeightViolationThresholdKg` (`44000` default), not zero. |
| `CrimeCodes` formatting | No violations → `null`; otherwise comma-separated IDs with speed before weight, e.g. `"2056"`, `"2020"`, `"2056,2020"`. |

References: `VehicleClassifier.cs:27-31`, `VehicleComplianceService.cs:143-160`, `VehicleViolationEvaluator.cs:23-40`, `MainForm.cs:654-733`, `MainForm.cs:743-785`, `MainForm.cs:1613-1671`, `SqlRepository.cs:321-436`

---

## 8. Downstream consumption and Rahdari mapping

The Demo project is the producer of `Vehicles.VehicleClass`; it does **not** directly assign `CarClass13` or Rahdari `vEHICLECLASS`.

- The database view `dbo.vw_CameraFullData` exposes `v.VehicleClass AS CarClass13` (and `v.PlateConfidence AS OcrScore`), so the stored Demo class appears as `CarClass13` to downstream readers. See `Database/AlignCameraPhotoSchema.sql` view definition and the Demo migrations that maintain the view.
- `RmtoSync` resolves the class from `CarClass13` first, then `VehicleClass`. If neither is a valid `1..14`:
  - when `Rahdari:AnprOnlyStation` is `true`, it uses `Rahdari:DefaultCarClass13` (default `1`);
  - otherwise it throws `RahdariSendException` (invalid car classification) rather than guessing on a full-station record.
- It maps the 14-class code to the two-value `vEHICLECLASS` field: classes `1–3` → light (`1`), classes `4–14` → heavy (`2`). It also sends `CarClass13`; `CarClass15` is populated for heavy classes (`IsHeavy`) and left null for light classes.
- Speed/weight violation codes from `Vehicles.CrimeCodes` are used downstream by `RmtoSync` in the TTO payload; the mapping and send behavior are owned by `RmtoSync`, not this Demo project.

References: `RmtoSync/Services/TtoPayloadFactory.cs:42-98`, `RmtoSync/Services/TtoPayloadFactory.cs:138-162`, `RmtoSync/Its/VehicleClass14Catalog.cs:22-50`

---

## 9. Configuration and tests

### 9.1 Configuration

- Demo loads `appsettings.json` from `AppContext.BaseDirectory` (`Program.cs:30-33`). The project copies its `appsettings.json` to output (`CopyToOutputDirectory=Always`).
- Classification settings are bound from the `VehicleClassification` section (`Program.cs:134-141`):
  - initial thresholds and limit dictionary from JSON;
  - the `VehicleClassificationSettingsForm` edits the five classification thresholds, expected direction, minimum confidence, and per-class maximum weights; the save handler preserves unedited keys (such as speed thresholds and crime codes) and writes the deployed output `appsettings.json`.
- Runtime settings changes affect subsequent records after `UpdateSettings`; they do not rewrite historical rows. `Database/RecalculateCrimeCodes.sql` exists for controlled historical recalculation and defaults to dry-run.
  - **Before using that script, review its weight rule:** the current script still embeds an extra bus floor (`classes 5–6` also require `TotalWeight > 20,000 kg`) that is no longer present in `VehicleComplianceService`. Current C# behavior applies the same strict `> 110%` rule to all classes `4–14`, including buses; tests explicitly assert the old 20,000 kg floor is gone.
- Do not copy real database/camera credentials from configuration files into documentation or source comments. Use placeholders and secure deployment configuration.

### 9.2 Automated tests

`VehicleWeightMeasurementSystemDemo.Tests` exists on disk but is **not listed in `VehicleWeightMeasurementSystemDemo.slnx`**; run its project path explicitly:

```powershell
dotnet test VehicleWeightMeasurementSystemDemo.Tests/VehicleWeightMeasurementSystemDemo.Tests.csproj
```

Most relevant test files:

- `VehicleWeightMeasurementSystemDemo.Tests/VehicleViolationCalculationTests.cs` — calibration rounding, calibrated-weight classification, exact class boundaries, calibrated violation codes, reclassification speed-limit effect, `Allowed`, invalid crime codes, settings reload, config binding.
- `VehicleWeightMeasurementSystemDemo.Tests/WeightViolationRuleTests.cs` — heavy 110% threshold (bus classes included), light strict-threshold rule, unknown classes, code ordering.
- `VehicleWeightMeasurementSystemDemo.Tests/VehicleComplianceServiceTests.cs` — direct compliance service rules.
- `VehicleWeightMeasurementSystemDemo.Tests/CrimeCodePersistenceTests.cs` — crime-code persistence behavior.

---

## 10. Code reference map

| Concern | Source |
|---|---|
| Parse raw serial frame; sum six axle weights | `VehicleWeightMeasurementSystemDemo/ApplicationLayer/Parsing/VehicleParser.cs:13-55` |
| Calculate per-axle distances | `VehicleWeightMeasurementSystemDemo/Domain/Services/DistanceCalculator.cs:10-22` |
| Classify by axle count + calibrated weight | `VehicleWeightMeasurementSystemDemo/Domain/Services/VehicleClassifier.cs:22-48` |
| Compute `VehicleLen` | `VehicleWeightMeasurementSystemDemo/Domain/Services/VehicleClassifier.cs:53-67` |
| Apply `WeightSettings:Alpha` and round | `VehicleWeightMeasurementSystemDemo/Domain/Services/VehicleWeightCalibration.cs:20-26` |
| Classification + compliance orchestration | `VehicleWeightMeasurementSystemDemo/Domain/Services/VehicleViolationEvaluator.cs:16-42` |
| Per-class limits, 110% rule, speed rule, crime codes | `VehicleWeightMeasurementSystemDemo/Domain/Services/VehicleComplianceService.cs:68-190` |
| Defaults and per-class limit dictionary | `VehicleWeightMeasurementSystemDemo/ApplicationLayer/Configuration/VehicleClassificationSettings.cs:7-61` |
| Serial handler and comprehensive-field population | `VehicleWeightMeasurementSystemDemo/MainForm.cs:643-786` |
| Settings reload / compliance update | `VehicleWeightMeasurementSystemDemo/MainForm.cs:1613-1671` |
| Transactional persistence | `VehicleWeightMeasurementSystemDemo/Infrastructure/Persistence/SqlRepository.cs:314-437` |
| Startup migrations / DI binding | `VehicleWeightMeasurementSystemDemo/Program.cs:25-166` |
| Downstream class resolution and Rahdari mapping | `RmtoSync/Services/TtoPayloadFactory.cs:42-162`, `RmtoSync/Its/VehicleClass14Catalog.cs:22-50` |
| Database view / schema alignment | `Database/AlignCameraPhotoSchema.sql` |
