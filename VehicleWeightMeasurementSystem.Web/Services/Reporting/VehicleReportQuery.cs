using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using VehicleWeightMeasurementSystem.Web.Data;
using VehicleWeightMeasurementSystem.Web.Models.Reporting;

namespace VehicleWeightMeasurementSystem.Web.Services.Reporting;

public interface IVehicleReportQuery
{
    Task<VehicleReportPage> SearchAsync(
        VehicleReportQueryParameters parameters,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<VehicleReportRow>> GetExportRowsAsync(
        VehicleReportQueryParameters parameters,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<LineOption>> GetLinesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Read-only vehicle report queries. All filtering, sorting, counting and
/// pagination is performed by SQL Server through parameterized EF Core LINQ.
/// dbo.Lines is joined by its primary key, so no vehicle row is duplicated.
/// </summary>
public sealed class VehicleReportQuery : IVehicleReportQuery
{
    private static readonly MethodInfo StringReplaceMethod =
        typeof(string).GetMethod(nameof(string.Replace), new[] { typeof(string), typeof(string) })!;

    private static readonly MethodInfo StringToLowerMethod =
        typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;

    private static readonly MethodInfo StringContainsMethod =
        typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })!;

    private static readonly MethodInfo StringSubstringMethod =
        typeof(string).GetMethod(nameof(string.Substring), new[] { typeof(int), typeof(int) })!;

    private static readonly MethodInfo StringConcatMethod =
        typeof(string).GetMethod(nameof(string.Concat), new[] { typeof(string), typeof(string) })!;

    private static readonly StringComparer SqlStringComparer =
        CultureInfo.GetCultureInfo("ar-SA").CompareInfo.GetStringComparer(
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth);

    // Keep the SQL normalization equivalent to PersianPlateHelper and the
    // dashboard JavaScript. Only characters that can exist in the stored plate
    // column need replacing, because the query side is normalized in C#.
    private static readonly char[] InvisibleCharacters =
    {
        '\u061C', '\u200B', '\u200C', '\u200D', '\u200E', '\u200F',
        '\u202A', '\u202B', '\u202C', '\u202D', '\u202E',
        '\u2060', '\u2066', '\u2067', '\u2068', '\u2069', '\uFEFF',
        '\u0640', '\u064B', '\u064C', '\u064D', '\u064E', '\u064F',
        '\u0650', '\u0651', '\u0652', '\u0653', '\u0654', '\u0655',
        '\u0656', '\u0657', '\u0658', '\u0659', '\u065A', '\u065B',
        '\u065C', '\u065D', '\u065E', '\u065F', '\u0670'
    };

    private static readonly string[] WhitespaceStrings =
    {
        " ", "\t", "\r", "\n", "\u00A0", "\f", "\v",
        "-", "/", "\\", "|", "_", ".", ",", "\u060C", ";", "\u061B", ":", "\u066C",
        "\u00AD", "\u00B7", "\u2022", "\u2013", "\u2014"
    };

    private readonly IDbContextFactory<MonitoringDbContext> _contextFactory;
    private readonly ViolationCodeOptions _codes;
    private readonly ReportingOptions _options;

    public VehicleReportQuery(
        IDbContextFactory<MonitoringDbContext> contextFactory,
        IOptions<ViolationCodeOptions> codes,
        IOptions<ReportingOptions> options)
    {
        _contextFactory = contextFactory;
        _codes = codes.Value;
        _options = options.Value;
    }

    public async Task<VehicleReportPage> SearchAsync(
        VehicleReportQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        var (speedToken, weightToken) = GetViolationTokens();

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        ApplyCommandTimeout(db);

        var vehicles = ApplyFilters(
            db.Vehicles.AsNoTracking(),
            parameters.Filter,
            speedToken,
            weightToken);

        var totalCount = await vehicles.CountAsync(cancellationToken);
        var totalPages = totalCount == 0
            ? 0
            : (int)Math.Ceiling(totalCount / (double)parameters.PageSize);
        var page = totalPages == 0
            ? 1
            : Math.Min(Math.Max(1, parameters.Page), totalPages);

        var rows = new List<VehicleReportRow>();
        if (totalCount > 0)
        {
            var joined = JoinLines(vehicles, db);
            var ordered = ApplyOrdering(joined, parameters, speedToken, weightToken);

            rows = await ordered
                .Skip((page - 1) * parameters.PageSize)
                .Take(parameters.PageSize)
                .Select(x => new VehicleReportRow
                {
                    Id = x.Vehicle.Id,
                    Timestamp = x.Vehicle.Timestamp,
                    PlateNumber = x.Vehicle.PlateNumber,
                    LineName = x.LineName,
                    LineCode = x.LineCode,
                    Speed = x.Vehicle.Speed,
                    SpeedLimit = x.Vehicle.MaxAllowedSpeedForClass,
                    AverageSpeed = x.Vehicle.AverageSpeed,
                    GrossWeight = x.Vehicle.TotalWeight,
                    AllowedWeight = x.Vehicle.MaxAllowedWeightForClass,
                    OverWeight = x.Vehicle.TotalOverWeight,
                    AxleCount = x.Vehicle.AxleCount,
                    VehicleClass = x.Vehicle.VehicleClass,
                    CrimeCodes = x.Vehicle.CrimeCodes,
                    PlateConfidence = x.Vehicle.PlateConfidence
                })
                .ToListAsync(cancellationToken);

            EnrichRows(rows);
        }

        return new VehicleReportPage
        {
            Items = rows,
            TotalCount = totalCount,
            Page = page,
            PageSize = parameters.PageSize,
            TotalPages = totalPages,
            Sort = parameters.Sort,
            SortDir = parameters.Descending ? "desc" : "asc"
        };
    }

    public async Task<IReadOnlyList<VehicleReportRow>> GetExportRowsAsync(
        VehicleReportQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        var (speedToken, weightToken) = GetViolationTokens();

        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        ApplyCommandTimeout(db);
        var vehicles = ApplyFilters(
            db.Vehicles.AsNoTracking(),
            parameters.Filter,
            speedToken,
            weightToken);

        var maxExportRows = _options.MaxExportRows > 0 ? _options.MaxExportRows : 250_000;
        var fetchLimit = maxExportRows < int.MaxValue ? maxExportRows + 1 : maxExportRows;
        var joined = JoinLines(vehicles, db);

        // Export already materializes every matching row for ClosedXML. Fetch
        // without a SQL sort so SQL Server does not need a large sort memory
        // grant/tempdb work on slow storage, then sort in memory with the same
        // ordering rules used by the paged report query. Fetching up to
        // MaxExportRows + 1 rows also avoids a separate COUNT scan before the
        // real export scan on slow storage.
        var rows = await joined
            .Select(x => new VehicleReportRow
            {
                Id = x.Vehicle.Id,
                Timestamp = x.Vehicle.Timestamp,
                PlateNumber = x.Vehicle.PlateNumber,
                LineName = x.LineName,
                LineCode = x.LineCode,
                Speed = x.Vehicle.Speed,
                SpeedLimit = x.Vehicle.MaxAllowedSpeedForClass,
                AverageSpeed = x.Vehicle.AverageSpeed,
                GrossWeight = x.Vehicle.TotalWeight,
                AllowedWeight = x.Vehicle.MaxAllowedWeightForClass,
                OverWeight = x.Vehicle.TotalOverWeight,
                AxleCount = x.Vehicle.AxleCount,
                VehicleClass = x.Vehicle.VehicleClass,
                CrimeCodes = x.Vehicle.CrimeCodes,
                PlateConfidence = x.Vehicle.PlateConfidence
            })
            .Take(fetchLimit)
            .ToListAsync(cancellationToken);

        if (rows.Count > maxExportRows)
        {
            var totalCount = await vehicles.CountAsync(cancellationToken);
            var totalText = PersianDateHelper.ToPersianDigits(
                totalCount.ToString("N0", CultureInfo.InvariantCulture));
            var maxText = PersianDateHelper.ToPersianDigits(
                maxExportRows.ToString("N0", CultureInfo.InvariantCulture));
            throw new ReportValidationException(
                $"تعداد رکوردهای خروجی ({totalText}) بیشتر از حد مجاز ({maxText}) است؛ فیلترها را محدودتر کنید.");
        }

        if (rows.Count == 0)
        {
            return Array.Empty<VehicleReportRow>();
        }

        EnrichRows(rows);
        SortExportRows(rows, parameters);
        return rows;
    }

    public async Task<IReadOnlyList<LineOption>> GetLinesAsync(CancellationToken cancellationToken)
    {
        await using var db = await _contextFactory.CreateDbContextAsync(cancellationToken);
        ApplyCommandTimeout(db);
        return await db.Lines.AsNoTracking()
            .OrderBy(line => line.LineName)
            .ThenBy(line => line.Id)
            .Select(line => new LineOption
            {
                Id = line.Id,
                LineCode = line.LineCode,
                LineName = line.LineName,
                IsActive = line.IsActive
            })
            .ToListAsync(cancellationToken);
    }

    private (string SpeedToken, string WeightToken) GetViolationTokens() =>
        (_codes.CrimeCodeSpeedViolation.ToString(CultureInfo.InvariantCulture),
         _codes.CrimeCodeWeightViolation.ToString(CultureInfo.InvariantCulture));

    private void ApplyCommandTimeout(MonitoringDbContext db)
    {
        var seconds = _options.CommandTimeoutSeconds > 0 ? _options.CommandTimeoutSeconds : 180;
        db.Database.SetCommandTimeout(seconds);
    }

    private static void SortExportRows(
        List<VehicleReportRow> rows,
        VehicleReportQueryParameters parameters)
    {
        if (rows.Count < 2)
        {
            return;
        }

        Dictionary<VehicleReportRow, string>? plateSortKeys = null;
        if (parameters.Sort == "plate")
        {
            plateSortKeys = new Dictionary<VehicleReportRow, string>(
                rows.Count,
                ReferenceEqualityComparer.Instance);
            foreach (var row in rows)
            {
                plateSortKeys[row] = BuildPlateSortKey(row.PlateNumber);
            }
        }

        var descending = parameters.Descending;
        Comparison<VehicleReportRow> comparison = parameters.Sort switch
        {
            "plate" => (left, right) =>
                CompareSqlString(plateSortKeys![left], plateSortKeys[right]),
            "line" => (left, right) => CompareSqlString(left.LineName, right.LineName),
            "speed" => (left, right) => CompareNullable(left.Speed, right.Speed),
            "averageSpeed" => (left, right) => CompareNullable(left.AverageSpeed, right.AverageSpeed),
            "grossWeight" => (left, right) => CompareNullable(left.GrossWeight, right.GrossWeight),
            "allowedWeight" => (left, right) => CompareNullable(left.AllowedWeight, right.AllowedWeight),
            "overWeight" => (left, right) => left.OverWeight.CompareTo(right.OverWeight),
            "axleCount" => (left, right) => CompareNullable(left.AxleCount, right.AxleCount),
            "vehicleClass" => (left, right) => CompareNullable(left.VehicleClass, right.VehicleClass),
            "crimeCodes" => (left, right) => CompareSqlString(left.CrimeCodes, right.CrimeCodes),
            "violation" => (left, right) =>
                GetViolationRank(left).CompareTo(GetViolationRank(right)),
            _ => (left, right) => left.Timestamp.CompareTo(right.Timestamp)
        };

        rows.Sort((left, right) =>
        {
            var result = comparison(left, right);
            if (result == 0)
            {
                result = left.Id.CompareTo(right.Id);
            }

            return descending ? -result : result;
        });
    }

    private static int CompareNullable<T>(T? left, T? right)
        where T : struct, IComparable<T>
    {
        if (!left.HasValue)
        {
            return right.HasValue ? -1 : 0;
        }

        if (!right.HasValue)
        {
            return 1;
        }

        return left.Value.CompareTo(right.Value);
    }

    private static int CompareSqlString(string? left, string? right)
    {
        if (left is null)
        {
            return right is null ? 0 : -1;
        }

        if (right is null)
        {
            return 1;
        }

        return SqlStringComparer.Compare(left, right);
    }

    private static string BuildPlateSortKey(string? plateNumber)
    {
        var normalized = PersianPlateHelper.NormalizeSearchCharacters(plateNumber);
        if (normalized.Length == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(normalized.Length);
        foreach (var character in normalized)
        {
            if (character is ' ' or '\t' or '\r' or '\n' or '\u00A0' or '\f' or '\v')
            {
                continue;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    private static int GetViolationRank(VehicleReportRow row) =>
        (row.SpeedViolation ? 2 : 0) + (row.WeightViolation ? 1 : 0);

    private void EnrichRows(List<VehicleReportRow> rows)
    {
        foreach (var row in rows)
        {
            row.TimestampJalali = PersianDateHelper.FormatJalaliDateTime(
                row.Timestamp,
                includeSeconds: true,
                persianDigits: true);
            row.PlateDisplay = PersianPlateHelper.NormalizeDisplay(row.PlateNumber);
            row.SpeedViolation = ContainsCrimeCode(row.CrimeCodes, _codes.CrimeCodeSpeedViolation);
            row.WeightViolation = ContainsCrimeCode(row.CrimeCodes, _codes.CrimeCodeWeightViolation);
            row.ViolationStatus = row.SpeedViolation && row.WeightViolation
                ? "both"
                : row.SpeedViolation
                    ? "speed"
                    : row.WeightViolation
                        ? "weight"
                        : "none";
        }
    }

    private static IQueryable<VehicleRecord> ApplyFilters(
        IQueryable<VehicleRecord> query,
        VehicleReportFilter filter,
        string speedToken,
        string weightToken)
    {
        if (filter.FromInclusive is DateTime fromInclusive)
        {
            query = query.Where(vehicle => vehicle.Timestamp >= fromInclusive);
        }

        if (filter.ToExclusive is DateTime toExclusive)
        {
            query = query.Where(vehicle => vehicle.Timestamp < toExclusive);
        }

        if (filter.ToInclusive is DateTime toInclusive)
        {
            query = query.Where(vehicle => vehicle.Timestamp <= toInclusive);
        }

        if (filter.LineId is int lineId)
        {
            query = query.Where(vehicle => vehicle.LineId == lineId);
        }

        if (filter.HasPlate)
        {
            query = query.Where(BuildPlatePredicate(filter));
        }

        if (filter.MinGrossWeight is double minGrossWeight)
        {
            query = query.Where(vehicle => vehicle.TotalWeight >= minGrossWeight);
        }

        if (filter.MaxGrossWeight is double maxGrossWeight)
        {
            query = query.Where(vehicle => vehicle.TotalWeight <= maxGrossWeight);
        }

        if (filter.MinAllowedWeight is double minAllowedWeight)
        {
            query = query.Where(vehicle => vehicle.MaxAllowedWeightForClass >= minAllowedWeight);
        }

        if (filter.MaxAllowedWeight is double maxAllowedWeight)
        {
            query = query.Where(vehicle => vehicle.MaxAllowedWeightForClass <= maxAllowedWeight);
        }

        if (filter.MinOverWeight is double minOverWeight)
        {
            query = query.Where(vehicle => vehicle.TotalOverWeight >= minOverWeight);
        }

        if (filter.MaxOverWeight is double maxOverWeight)
        {
            query = query.Where(vehicle => vehicle.TotalOverWeight <= maxOverWeight);
        }

        if (filter.MinSpeed is double minSpeed)
        {
            query = query.Where(vehicle => vehicle.Speed >= minSpeed);
        }

        if (filter.MaxSpeed is double maxSpeed)
        {
            query = query.Where(vehicle => vehicle.Speed <= maxSpeed);
        }

        if (filter.MinAxleCount is int minAxleCount)
        {
            query = query.Where(vehicle => vehicle.AxleCount >= minAxleCount);
        }

        if (filter.MaxAxleCount is int maxAxleCount)
        {
            query = query.Where(vehicle => vehicle.AxleCount <= maxAxleCount);
        }

        if (filter.CrimeCodeTokens.Count > 0)
        {
            query = query.Where(BuildCrimeCodesPredicate(filter.CrimeCodeTokens));
        }

        if (filter.ViolationStatus != ViolationStatusFilter.All)
        {
            query = query.Where(BuildViolationPredicate(filter.ViolationStatus, speedToken, weightToken));
        }

        return query;
    }

    private static IQueryable<VehicleWithLine> JoinLines(
        IQueryable<VehicleRecord> vehicles,
        MonitoringDbContext db)
    {
        // Lines.Id is the primary key, so the left join is many-to-one and
        // can never duplicate a vehicle row.
        return from vehicle in vehicles
               join line in db.Lines.AsNoTracking()
                   on vehicle.LineId equals (int?)line.Id into lineJoin
               from line in lineJoin.DefaultIfEmpty()
               select new VehicleWithLine
               {
                   Vehicle = vehicle,
                   LineName = line != null ? line.LineName : null,
                   LineCode = line != null ? line.LineCode : null
               };
    }

    private static IOrderedQueryable<VehicleWithLine> ApplyOrdering(
        IQueryable<VehicleWithLine> query,
        VehicleReportQueryParameters parameters,
        string speedToken,
        string weightToken)
    {
        var descending = parameters.Descending;
        return parameters.Sort switch
        {
            "plate" => Order(query, BuildPlateSortExpression(), descending),
            "line" => Order(query, x => x.LineName, descending),
            "speed" => Order(query, x => x.Vehicle.Speed, descending),
            "averageSpeed" => Order(query, x => x.Vehicle.AverageSpeed, descending),
            "grossWeight" => Order(query, x => x.Vehicle.TotalWeight, descending),
            "allowedWeight" => Order(query, x => x.Vehicle.MaxAllowedWeightForClass, descending),
            "overWeight" => Order(query, x => x.Vehicle.TotalOverWeight, descending),
            "axleCount" => Order(query, x => x.Vehicle.AxleCount, descending),
            "vehicleClass" => Order(query, x => x.Vehicle.VehicleClass, descending),
            "crimeCodes" => Order(query, x => x.Vehicle.CrimeCodes, descending),
            "violation" => Order(
                query,
                BuildViolationSortExpression(speedToken, weightToken),
                descending),
            _ => Order(query, x => x.Vehicle.Timestamp, descending)
        };
    }

    private static IOrderedQueryable<VehicleWithLine> Order<TKey>(
        IQueryable<VehicleWithLine> query,
        Expression<Func<VehicleWithLine, TKey>> keySelector,
        bool descending)
    {
        // The unique primary key is always the tiebreaker, so ordering is
        // deterministic across pages and in Excel exports.
        return descending
            ? query.OrderByDescending(keySelector).ThenByDescending(x => x.Vehicle.Id)
            : query.OrderBy(keySelector).ThenBy(x => x.Vehicle.Id);
    }

    private static Expression<Func<VehicleRecord, bool>> BuildPlatePredicate(VehicleReportFilter filter)
    {
        var parameter = Expression.Parameter(typeof(VehicleRecord), "vehicle");
        Expression? body = null;

        if (filter.HasPlateSections)
        {
            var normalizedPlate = BuildNormalizedPlateBody(parameter);

            // Standard compact stored plate layout:
            // part1(0..1) + ایران(2..6) + part2(7..9) + letter(10) + part3(11..12).
            // Shorter/malformed plate values cannot match any populated section.
            body = Expression.GreaterThanOrEqual(
                Expression.Property(normalizedPlate, nameof(string.Length)),
                Expression.Constant(13));

            // Search inputs are intentionally swapped for the first and last
            // numeric sections: search Part1 matches stored Part3, and search
            // Part3 matches stored Part1. Letter and Part2 stay in place, and
            // this swap is applied only here when building the predicate.
            body = AddSectionCondition(body, normalizedPlate, filter.Part1, 11, 2);
            body = AddSectionCondition(body, normalizedPlate, filter.Letter, 10, 1);
            body = AddSectionCondition(body, normalizedPlate, filter.Part2, 7, 3);
            body = AddSectionCondition(body, normalizedPlate, filter.Part3, 0, 2);
        }

        // Legacy single-field query tokens remain supported when no section
        // field is populated. Each token must appear in the normalized plate.
        if (filter.PlateSearchTokens.Count > 0)
        {
            var normalizedTokensPlate = BuildNormalizedPlateBody(parameter);
            foreach (var token in filter.PlateSearchTokens)
            {
                if (string.IsNullOrEmpty(token))
                {
                    continue;
                }

                var condition = Expression.Call(
                    normalizedTokensPlate,
                    StringContainsMethod,
                    Expression.Constant(token));
                body = body is null ? condition : Expression.AndAlso(body, condition);
            }
        }

        body ??= Expression.Constant(true);
        return Expression.Lambda<Func<VehicleRecord, bool>>(body, parameter);
    }

    private static Expression AddSectionCondition(
        Expression body,
        Expression normalizedPlate,
        string value,
        int start,
        int length)
    {
        if (string.IsNullOrEmpty(value))
        {
            return body;
        }

        var section = Expression.Call(
            normalizedPlate,
            StringSubstringMethod,
            Expression.Constant(start),
            Expression.Constant(length));
        var condition = Expression.Call(
            section,
            StringContainsMethod,
            Expression.Constant(value));
        return Expression.AndAlso(body, condition);
    }

    private static Expression<Func<VehicleRecord, bool>> BuildCrimeCodesPredicate(
        IReadOnlyList<string> tokens)
    {
        var parameter = Expression.Parameter(typeof(VehicleRecord), "vehicle");
        Expression? body = null;

        foreach (var token in tokens)
        {
            var condition = BuildTokenContainsBody(parameter, token);
            body = body is null ? condition : Expression.AndAlso(body, condition);
        }

        body ??= Expression.Constant(true);
        return Expression.Lambda<Func<VehicleRecord, bool>>(body, parameter);
    }

    internal static Expression<Func<VehicleRecord, bool>> BuildViolationPredicate(
        ViolationStatusFilter status,
        string speedToken,
        string weightToken)
    {
        var parameter = Expression.Parameter(typeof(VehicleRecord), "vehicle");
        var speed = BuildTokenContainsBody(parameter, speedToken);
        var weight = BuildTokenContainsBody(parameter, weightToken);

        Expression body = status switch
        {
            ViolationStatusFilter.Speed => speed,
            ViolationStatusFilter.Weight => weight,
            ViolationStatusFilter.Both => Expression.AndAlso(speed, weight),
            ViolationStatusFilter.None => Expression.AndAlso(
                Expression.Not(speed),
                Expression.Not(weight)),
            _ => Expression.Constant(true)
        };

        return Expression.Lambda<Func<VehicleRecord, bool>>(body, parameter);
    }

    private static Expression<Func<VehicleWithLine, string>> BuildPlateSortExpression()
    {
        var parameter = Expression.Parameter(typeof(VehicleWithLine), "row");
        var vehicle = Expression.Property(parameter, nameof(VehicleWithLine.Vehicle));
        var body = BuildNormalizedPlateBody(vehicle);
        return Expression.Lambda<Func<VehicleWithLine, string>>(body, parameter);
    }

    private static Expression<Func<VehicleWithLine, int>> BuildViolationSortExpression(
        string speedToken,
        string weightToken)
    {
        var parameter = Expression.Parameter(typeof(VehicleWithLine), "row");
        var vehicle = Expression.Property(parameter, nameof(VehicleWithLine.Vehicle));
        var speed = BuildTokenContainsBody(vehicle, speedToken);
        var weight = BuildTokenContainsBody(vehicle, weightToken);

        var body = Expression.Add(
            Expression.Condition(speed, Expression.Constant(2), Expression.Constant(0)),
            Expression.Condition(weight, Expression.Constant(1), Expression.Constant(0)));

        return Expression.Lambda<Func<VehicleWithLine, int>>(body, parameter);
    }

    /// <summary>
    /// Builds the SQL-translatable normalization of PlateNumber to compact
    /// comparison form: invisible marks stripped, Persian/Arabic digits and
    /// letters unified, lowercase, "iran" mapped to "ایران", spaces removed.
    /// </summary>
    private static Expression BuildNormalizedPlateBody(Expression vehicle)
    {
        Expression body = Expression.Coalesce(
            Expression.Property(vehicle, nameof(VehicleRecord.PlateNumber)),
            Expression.Constant(string.Empty));

        foreach (var character in InvisibleCharacters)
        {
            body = ReplaceConstant(body, character.ToString(), string.Empty);
        }

        for (var digit = 0; digit < 10; digit++)
        {
            body = ReplaceConstant(body, ((char)('\u06F0' + digit)).ToString(),
                digit.ToString(CultureInfo.InvariantCulture));
            body = ReplaceConstant(body, ((char)('\u0660' + digit)).ToString(),
                digit.ToString(CultureInfo.InvariantCulture));
        }

        foreach (var (from, to) in PersianPlateHelper.CharacterNormalizations)
        {
            body = ReplaceConstant(body, from.ToString(), to.ToString());
        }

        body = Expression.Call(body, StringToLowerMethod);
        body = ReplaceConstant(body, "iran", "ایران");

        foreach (var whitespace in WhitespaceStrings)
        {
            body = ReplaceConstant(body, whitespace, string.Empty);
        }

        return body;
    }

    private static Expression BuildNormalizedCrimeCodesBody(Expression vehicle)
    {
        Expression body = Expression.Coalesce(
            Expression.Property(vehicle, nameof(VehicleRecord.CrimeCodes)),
            Expression.Constant(string.Empty));

        body = ReplaceConstant(body, " ", ",");
        body = ReplaceConstant(body, ";", ",");
        body = ReplaceConstant(body, "|", ",");

        body = Expression.Call(StringConcatMethod, Expression.Constant(","), body);
        body = Expression.Call(StringConcatMethod, body, Expression.Constant(","));
        return body;
    }

    private static Expression BuildTokenContainsBody(Expression vehicle, string token)
    {
        var normalizedCodes = BuildNormalizedCrimeCodesBody(vehicle);
        return Expression.Call(
            normalizedCodes,
            StringContainsMethod,
            Expression.Constant("," + token + ","));
    }

    private static Expression ReplaceConstant(Expression target, string oldValue, string newValue) =>
        Expression.Call(
            target,
            StringReplaceMethod,
            Expression.Constant(oldValue),
            Expression.Constant(newValue));

    private static bool ContainsCrimeCode(string? crimeCodes, long code)
    {
        if (string.IsNullOrWhiteSpace(crimeCodes))
        {
            return false;
        }

        foreach (var token in crimeCodes.Split(
                     new[] { ',', ';', '|', ' ' },
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) &&
                parsed == code)
            {
                return true;
            }
        }

        return false;
    }

    private sealed class VehicleWithLine
    {
        public VehicleRecord Vehicle { get; init; } = null!;

        public string? LineName { get; init; }

        public string? LineCode { get; init; }
    }
}
