using RmtoSync.Configuration;
using RmtoSync.Data;
using RmtoSync.Its;
using RmtoSync.Models;
using RmtoSync.Utilities;

namespace RmtoSync.Services;

public static class TtoPayloadFactory
{
    public static TtoPayload Create(CameraPhotoRecord photo, RahdariOptions options)
    {
        var payload = CreateCore(photo, options);
        return ApplyOutboundFlags(payload, photo, options);
    }

    private static TtoPayload ApplyOutboundFlags(TtoPayload payload, CameraPhotoRecord photo, RahdariOptions options)
    {
        var batchDeferredImages = options.UseBatchSend &&
                                  options.SendImagesSeparately &&
                                  !payload.RequiresSingleSend;

        payload.HasImage = !batchDeferredImages;
        payload.PassInfoId = photo.TerminalTtoRegistered == true
            ? photo.TerminalPassInfoId ?? photo.PassInfoId
            : null;

        return payload;
    }

    /// <summary>
    /// Builds the outbound TTOInfo payload from the actual source record. ANPR-only
    /// configuration only supplies a configured default classification when the source
    /// has no class; it must never overwrite a real heavy/violation classification,
    /// crime codes, axle/WIM data, or allowed flag.
    /// </summary>
    private static TtoPayload CreateCore(CameraPhotoRecord photo, RahdariOptions options)
    {
        var plate = PlatePayloadEncoder.Encode(photo);
        var (passDateTime, receiveDateTime) = NormalizePassAndReceiveDates(photo.PassDatetime, photo.ImportedAt);

        var classificationIssue = (string?)null;
        var fallbackClass13 = options.AnprOnlyStation ? options.DefaultCarClass13 : 0;
        var carClass13 = ResolveCarClass13(photo, fallbackClass13, ref classificationIssue);
        if (carClass13 == 0)
        {
            throw new RahdariSendException(
                photo.PhotoId,
                $"Invalid vehicle classification: {classificationIssue} (ITS {ItsErrorCodes.AddTto.InvalidCarClass})",
                ItsErrorCodes.AddTto.InvalidCarClass);
        }

        var vehicleClass = VehicleClass14Catalog.ToRmtoVehicleClass(carClass13);

        // Speed handling is shared by ANPR and full stations: zero/NULL means "not
        // measured" in ITS and is replaced with DefaultSpeed so speedType stays valid.
        var rawSpeed = photo.VehicleSpeed ?? 0;
        var rawAverageSpeed = photo.AverageSpeed ?? 0;
        var speedType = ResolveSpeedType(rawSpeed, rawAverageSpeed, photo.SpeedType);
        var (speed, averageSpeed, normalizedSpeedType) = NormalizeSpeedFields(
            rawSpeed,
            rawAverageSpeed,
            speedType,
            photo.PreviousDeviceCode ?? 0,
            options);

        var weight = photo.TotalWeight ?? 0;
        var axles = photo.TotalAxles ?? (weight > 0 ? (byte)2 : (byte)0);
        var crimes = ParseCrimeCodes(photo.CrimeCodes);
        var allowed = photo.Allowed is { } isAllowed
            ? (isAllowed ? TtoFieldValues.Allowed.Permitted : TtoFieldValues.Allowed.Violation)
            : ResolveAllowed(speed, weight, crimes, options);

        if (allowed == TtoFieldValues.Allowed.Violation && crimes.Count == 0)
        {
            throw new RahdariSendException(
                photo.PhotoId,
                $"PhotoId={photo.PhotoId}: violation traffic requires crime code(s) (ITS {ItsErrorCodes.AddTto.MissingCrimeCode})",
                ItsErrorCodes.AddTto.MissingCrimeCode);
        }

        return new TtoPayload
        {
            ReferenceNo = photo.PhotoId,
            DeviceCode = options.DeviceCode,
            SystemCode = options.SystemCode,
            CompanyCode = options.CompanyCode,
            PassDateTime = passDateTime,
            ReceiveDateTime = receiveDateTime,
            Plate = plate,
            LineNumber = photo.LineNumber,
            VehicleSpeed = speed,
            AverageSpeed = averageSpeed,
            Allowed = allowed,
            VehicleClass = vehicleClass,
            WrongDirection = ToWrongDirection(photo.WrongDirection),
            CarClass13 = carClass13,
            CarClass15 = VehicleClass14Catalog.IsHeavy(carClass13) ? carClass13 : null,
            ClassificationIssue = classificationIssue,
            SpeedType = normalizedSpeedType,
            Reserved7 = options.Reserved7,
            PreviousDeviceCode = photo.PreviousDeviceCode ?? 0,
            OcrScore = photo.OcrScore ?? ToScorePercent(photo.PlateConfidence),
            Longitude = photo.Longitude ?? options.StationLongitude,
            Latitude = photo.Latitude ?? options.StationLatitude,
            CrimeCodes = crimes,
            TotalAxles = axles,
            VehicleLen = photo.VehicleLen ?? 0,
            TotalWeight = weight,
            HeadGap = photo.HeadGap ?? 0,
            Gap = photo.Gap ?? 0,
            FirstToLastAxlesLen = photo.FirstToLastAxlesLen ?? 0,
            AxleWeights = BuildAxleWeights(photo),
            AxleLengths = BuildAxleLengths(photo),
            TotalWeightA = photo.TotalWeightA ?? photo.AxleWeight1 ?? 0,
            TotalWeightB = photo.TotalWeightB ?? photo.AxleWeight2 ?? 0,
            TotalWeightC = photo.TotalWeightC ?? SumAxleWeights(photo, 3),
            TotalOverWeight = photo.TotalOverWeight ?? 0
        };
    }

    /// <summary>ITS requires ReceiveDateTime &gt;= PassDateTime; camera clock may be ahead of import time.</summary>
    private static (DateTime Pass, DateTime Receive) NormalizePassAndReceiveDates(DateTime pass, DateTime receive) =>
        pass > receive ? (pass, pass) : (pass, receive);

    private static long ResolveAllowed(int speed, int weight, IReadOnlyList<long> crimes, RahdariOptions options)
    {
        if (crimes.Count > 0)
            return TtoFieldValues.Allowed.Violation;

        if (speed >= options.LightVehicleSpeedViolationThresholdKmh || weight >= options.WeightViolationThresholdKg)
            return TtoFieldValues.Allowed.Violation;

        return TtoFieldValues.Allowed.Permitted;
    }

    /// <summary>
    /// Resolve the 14-class code from the source row. <c>CarClass13</c> is the
    /// authoritative column; <c>VehicleClass</c> is kept as a fallback because the
    /// current database view aliases both to <c>Vehicles.VehicleClass</c>. A
    /// configured default is only used for ANPR-only records (where no WIM class
    /// exists); full-station records must never be guessed.
    /// </summary>
    private static int ResolveCarClass13(
        CameraPhotoRecord photo,
        int fallback,
        ref string? classificationIssue)
    {
        if (photo.CarClass13 is >= 1 and <= 14)
            return photo.CarClass13.Value;

        if (photo.VehicleClass is >= 1 and <= 14)
            return photo.VehicleClass.Value;

        if (fallback is >= 1 and <= 14)
            return fallback;

        classificationIssue =
            $"Vehicles.CarClass13/VehicleClass is missing or outside 1..14 " +
            $"(CarClass13={photo.CarClass13?.ToString() ?? "NULL"}, " +
            $"VehicleClass={photo.VehicleClass?.ToString() ?? "NULL"}); " +
            $"ITS vEHICLECLASS cannot be derived safely.";
        return 0;
    }

    private static long ResolveSpeedType(int speed, int avgSpeed, int? explicitType)
    {
        if (explicitType is >= 0 and <= 3)
            return explicitType.Value;

        return (speed, avgSpeed) switch
        {
            (> 0, > 0) => TtoFieldValues.SpeedType.InstantAndAverage,
            (> 0, 0) => TtoFieldValues.SpeedType.Instant,
            (0, > 0) => TtoFieldValues.SpeedType.Average,
            _ => TtoFieldValues.SpeedType.None
        };
    }

    /// <summary>
    /// Fills zero/NULL speeds with the configured default and keeps speedType consistent
    /// with the values actually being sent:
    /// average types are only kept when an average speed was really measured and a
    /// PreviousDeviceCode exists; otherwise the record is sent as instant speed (type 1),
    /// which never requires reserved10/PreviousDeviceCode and avoids ITS 116/124.
    /// </summary>
    private static (int Speed, int AvgSpeed, long SpeedType) NormalizeSpeedFields(
        int speed, int avgSpeed, long speedType, long previousDeviceCode, RahdariOptions options)
    {
        var hasMeasuredSpeed = speed > 0;
        var hasMeasuredAvg = avgSpeed > 0;
        var fallback = options.EffectiveDefaultSpeed;

        if (!hasMeasuredSpeed)
            speed = fallback;

        if (!hasMeasuredAvg)
            avgSpeed = fallback;

        var averageTypeRequested = speedType is
            TtoFieldValues.SpeedType.Average or TtoFieldValues.SpeedType.InstantAndAverage;

        if (averageTypeRequested && (!hasMeasuredAvg || previousDeviceCode <= 0))
            speedType = TtoFieldValues.SpeedType.Instant;
        else if (speedType == TtoFieldValues.SpeedType.None)
            speedType = TtoFieldValues.SpeedType.Instant;

        return (speed, avgSpeed, speedType);
    }

    private static IReadOnlyList<long> ParseCrimeCodes(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return Array.Empty<long>();

        return raw.Split(',', ';', ' ')
            .Select(p => p.Trim())
            .Where(p => long.TryParse(p, out _))
            .Select(long.Parse)
            .Distinct()
            .ToList();
    }

    private static decimal? ToScorePercent(double? confidence) =>
        confidence is > 0 and <= 1 ? Math.Round((decimal)(confidence.Value * 100), 2) : null;

    private static long ToWrongDirection(bool? wrongDirection) =>
        wrongDirection == true
            ? TtoFieldValues.WrongDirection.Opposite
            : TtoFieldValues.WrongDirection.Correct;

    private static long[] BuildAxleWeights(CameraPhotoRecord photo) =>
    [
        photo.AxleWeight1 ?? 0,
        photo.AxleWeight2 ?? 0,
        photo.AxleWeight3 ?? 0,
        photo.AxleWeight4 ?? 0,
        photo.AxleWeight5 ?? 0,
        photo.AxleWeight6 ?? 0,
        photo.AxleWeight7 ?? 0,
        photo.AxleWeight8 ?? 0,
        photo.AxleWeight9 ?? 0
    ];

    private static long[] BuildAxleLengths(CameraPhotoRecord photo) =>
    [
        photo.LengthAxles12 ?? 0,
        photo.LengthAxles23 ?? 0,
        photo.LengthAxles34 ?? 0,
        photo.LengthAxles45 ?? 0,
        photo.LengthAxles56 ?? 0,
        photo.LengthAxles67 ?? 0,
        photo.LengthAxles78 ?? 0,
        photo.LengthAxlesMoreThan8 ?? 0
    ];

    private static long SumAxleWeights(CameraPhotoRecord photo, int fromIndex)
    {
        var weights = BuildAxleWeights(photo);
        long sum = 0;
        for (var i = fromIndex; i < weights.Length; i++)
            sum += weights[i];
        return sum;
    }
}
