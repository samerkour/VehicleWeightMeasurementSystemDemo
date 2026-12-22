using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using VehicleWeightMeasurementSystemDemo.Controls;
using VehicleWeightMeasurementSystemDemo.Domain.Entities;
using VehicleWeightMeasurementSystemDemo.Domain.Services;
using VehicleWeightMeasurementSystemDemo.Domain.Weighing;
using VehicleWeightMeasurementSystemDemo.Reports;
using static System.Windows.Forms.VisualStyles.VisualStyleElement;

namespace VehicleWeightMeasurementSystemDemo.Infrastructure.Persistence
{
    public class SqlRepository
    {
        private readonly IDbContextFactory<AppDbContext> _contextFactory;

        public SqlRepository(IDbContextFactory<AppDbContext> contextFactory)
        {
            _contextFactory = contextFactory;
        }


        private async Task<AppDbContext> CreateContextAsync()
        {
            return await _contextFactory.CreateDbContextAsync();
        }

        // 🔥 پروجکشن مشترک گزارش (یک‌بار تعریف، در همه‌ی کوئری‌ها استفاده می‌شود)
        private static readonly Expression<Func<VehicleEntity, VehicleReportDto>> VehicleReportSelector =
            x => new VehicleReportDto
            {
                Id = x.Id,
                Timestamp = x.Timestamp,
                PlateNumber = x.PlateNumber,
                LineName = x.Line.LineName,
                Speed = x.Speed,
                TotalWeight = x.TotalWeight,
                AxleCount = x.AxleCount,
                Overweight = x.TotalOverWeight > 0,

                ADC1 = x.ADC1,
                ADC2 = x.ADC2,
                ADC3 = x.ADC3,
                ADC4 = x.ADC4,

                AxleWeight1 = x.Axles.Where(a => a.AxleIndex == 1).Select(a => (double?)a.Weight).FirstOrDefault(),
                AxleWeight2 = x.Axles.Where(a => a.AxleIndex == 2).Select(a => (double?)a.Weight).FirstOrDefault(),
                AxleWeight3 = x.Axles.Where(a => a.AxleIndex == 3).Select(a => (double?)a.Weight).FirstOrDefault(),
                AxleWeight4 = x.Axles.Where(a => a.AxleIndex == 4).Select(a => (double?)a.Weight).FirstOrDefault(),
                AxleWeight5 = x.Axles.Where(a => a.AxleIndex == 5).Select(a => (double?)a.Weight).FirstOrDefault(),
                AxleWeight6 = x.Axles.Where(a => a.AxleIndex == 6).Select(a => (double?)a.Weight).FirstOrDefault(),

                Axle12 = x.Axles.Where(a => a.AxleIndex == 1).Select(a => (double?)Math.Round(a.Distance ?? 0, 2)).FirstOrDefault(),
                Axle23 = x.Axles.Where(a => a.AxleIndex == 2).Select(a => (double?)Math.Round(a.Distance ?? 0, 2)).FirstOrDefault(),
                Axle34 = x.Axles.Where(a => a.AxleIndex == 3).Select(a => (double?)Math.Round(a.Distance ?? 0, 2)).FirstOrDefault(),
                Axle45 = x.Axles.Where(a => a.AxleIndex == 4).Select(a => (double?)Math.Round(a.Distance ?? 0, 2)).FirstOrDefault(),
                Axle56 = x.Axles.Where(a => a.AxleIndex == 5).Select(a => (double?)Math.Round(a.Distance ?? 0, 2)).FirstOrDefault()
            };

        private static readonly MethodInfo StringReplaceMethod =
            typeof(string).GetMethod(nameof(string.Replace), new[] { typeof(string), typeof(string) })
            ?? throw new InvalidOperationException("String.Replace(string, string) was not found.");

        private static readonly MethodInfo StringContainsMethod =
            typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })
            ?? throw new InvalidOperationException("String.Contains(string) was not found.");

        private static readonly MethodInfo StringToLowerMethod =
            typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)
            ?? throw new InvalidOperationException("String.ToLower() was not found.");

        /// <summary>
        /// Builds the database-side normalized plate expression (digits, Arabic
        /// letter variants, invisible characters, whitespace/separators, lower
        /// case and Latin "iran" → Persian label) without changing stored data.
        /// </summary>
        private static Expression BuildNormalizedPlateExpression(Expression parameter)
        {
            Expression plate = Expression.Property(parameter, nameof(VehicleEntity.PlateNumber));
            plate = Expression.Coalesce(plate, Expression.Constant(string.Empty));

            foreach (var (oldValue, newValue) in IranianPlateHelper.SqlReplacements)
            {
                plate = Expression.Call(
                    plate,
                    StringReplaceMethod,
                    Expression.Constant(oldValue, typeof(string)),
                    Expression.Constant(newValue, typeof(string)));
            }

            plate = Expression.Call(plate, StringToLowerMethod);
            plate = Expression.Call(
                plate,
                StringReplaceMethod,
                Expression.Constant("iran", typeof(string)),
                Expression.Constant(IranianPlateHelper.IranLabel, typeof(string)));

            return plate;
        }

        private static Expression BuildPlateContainsExpression(Expression normalizedPlate, string normalizedTerm)
        {
            return Expression.Call(
                normalizedPlate,
                StringContainsMethod,
                Expression.Constant(normalizedTerm, typeof(string)));
        }

        /// <summary>
        /// Builds a translatable predicate that normalizes PlateNumber inside
        /// the database (digits, Arabic letter variants, invisible characters,
        /// whitespace/separators) and matches one canonical search term with
        /// Contains. This mirrors <see cref="IranianPlateHelper.NormalizeForComparison"/>
        /// without loading rows into memory and without changing stored data.
        /// </summary>
        private static Expression<Func<VehicleEntity, bool>> BuildPlatePredicate(string normalizedTerm)
        {
            var parameter = Expression.Parameter(typeof(VehicleEntity), "x");
            Expression normalizedPlate = BuildNormalizedPlateExpression(parameter);
            Expression contains = BuildPlateContainsExpression(normalizedPlate, normalizedTerm);
            return Expression.Lambda<Func<VehicleEntity, bool>>(contains, parameter);
        }

        /// <summary>
        /// Same database-side normalization as <see cref="BuildPlatePredicate"/>,
        /// OR-combined for the bounded query terms produced by
        /// <see cref="IranianPlateHelper.GetSearchTerms"/> (for example adjacent
        /// components entered in reverse order).
        /// </summary>
        private static Expression<Func<VehicleEntity, bool>> BuildPlatePredicateForTerms(
            IReadOnlyList<string> normalizedTerms)
        {
            var parameter = Expression.Parameter(typeof(VehicleEntity), "x");
            Expression normalizedPlate = BuildNormalizedPlateExpression(parameter);
            Expression? combined = null;

            foreach (string term in normalizedTerms)
            {
                if (string.IsNullOrEmpty(term))
                    continue;

                Expression contains = BuildPlateContainsExpression(normalizedPlate, term);
                combined = combined == null ? contains : Expression.OrElse(combined, contains);
            }

            combined ??= Expression.Constant(false);
            return Expression.Lambda<Func<VehicleEntity, bool>>(combined, parameter);
        }

        /// <summary>
        /// ساخت کوئری جستجو با فیلترها (بدون ماده‌سازی).
        /// همه‌ی فیلترهای فعال با AND ترکیب می‌شوند و فیلترهای خالی/انتخاب‌نشده نادیده گرفته می‌شوند.
        /// Context همراه کوئری برگردانده می‌شود تا تا پایان اجرای کوئری زنده بماند و Dispose شود.
        /// </summary>
        private async Task<(AppDbContext Context, IQueryable<VehicleEntity> Query)> BuildSearchQuery(
            DateTime? from, DateTime? to, int? lineId, string? plate,
            double? minWeight, double? maxWeight, bool overweight,
            bool includeToDateWholeDay = false)
        {
            if (from.HasValue && to.HasValue && from.Value > to.Value)
            {
                throw new ArgumentException(
                    "تاریخ/زمان شروع نمی‌تواند بعد از تاریخ/زمان پایان باشد.",
                    nameof(from));
            }

            var _context = await CreateContextAsync();
            var query = _context.Vehicles.AsNoTracking().AsQueryable();

            // 🔥 فیلتر بازه‌ی تاریخ — هر کران فقط وقتی مقدار دارد اعمال می‌شود
            if (from.HasValue)
            {
                var fromValue = from.Value;
                query = query.Where(x => x.Timestamp >= fromValue);
            }

            if (to.HasValue)
            {
                var toValue = to.Value;

                // A date-only upper bound (midnight) or an explicit calendar-day
                // search includes the whole ending day. Using a half-open upper
                // bound avoids losing records with non-zero time components and
                // avoids SQL datetime rounding at 23:59:59.9999999.
                if (includeToDateWholeDay || toValue.TimeOfDay == TimeSpan.Zero)
                {
                    if (toValue.Date == DateTime.MaxValue.Date)
                    {
                        query = query.Where(x => x.Timestamp <= DateTime.MaxValue);
                    }
                    else
                    {
                        var endExclusive = toValue.Date.AddDays(1);
                        query = query.Where(x => x.Timestamp < endExclusive);
                    }
                }
                else
                {
                    // Explicit non-zero time bounds keep exact inclusive semantics.
                    query = query.Where(x => x.Timestamp <= toValue);
                }
            }

            if (lineId.HasValue && lineId.Value != 0)
            {
                var lineIdValue = lineId.Value;
                query = query.Where(x => x.LineId == lineIdValue);
            }

            if (!string.IsNullOrWhiteSpace(plate))
            {
                IReadOnlyList<string> terms = IranianPlateHelper.GetSearchTerms(plate);
                if (terms.Count > 0)
                {
                    if (_context.Database.IsRelational())
                    {
                        // SQL Server (and other relational providers): normalize
                        // inside the database and match parameterized terms.
                        query = terms.Count == 1
                            ? query.Where(BuildPlatePredicate(terms[0]))
                            : query.Where(BuildPlatePredicateForTerms(terms));
                    }
                    else
                    {
                        // Non-relational providers (e.g. EF InMemory in tests)
                        // cannot translate the Replace chain; evaluate with the
                        // exact same normalization/term helper.
                        query = query.Where(x =>
                            IranianPlateHelper.MatchesNormalizedTerms(x.PlateNumber, terms));
                    }
                }
            }

            if (minWeight.HasValue && minWeight.Value != 0)
            {
                var minWeightValue = minWeight.Value;
                query = query.Where(x => x.TotalWeight >= minWeightValue);
            }

            if (maxWeight.HasValue && maxWeight.Value != 0)
            {
                var maxWeightValue = maxWeight.Value;
                query = query.Where(x => x.TotalWeight <= maxWeightValue);
            }

            if (overweight)
            {
                query = query.Where(x => x.TotalOverWeight > 0);
            }

            return (_context, query);
        }

        public async Task<(List<VehicleReportDto> Items, int TotalCount)> SearchPagedAsync(
            DateTime? from, DateTime? to, int? lineId, string? plate,
            double? minWeight, double? maxWeight, bool overweight,
            int page, int pageSize,
            bool includeToDateWholeDay = false)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 50;

            var (context, query) = await BuildSearchQuery(
                from, to, lineId, plate, minWeight, maxWeight, overweight,
                includeToDateWholeDay);

            await using var _ = context;

            var total = await query.CountAsync();

            var items = await query
                .OrderByDescending(x => x.Timestamp)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(VehicleReportSelector)
                .ToListAsync();

            return (items, total);
        }

        public async Task<List<int>> GetActiveLineIdsAsync()
        {
            await using var _context = await CreateContextAsync();

            return await _context.Lines
                .Where(l => l.IsActive)
                .Select(l => l.Id)
                .ToListAsync();
        }

        public async Task<(int HasPlateCount, int TotalCount)> GetRecordCountsAsync(DateTime? date = null)
        {
            await using var _context = await CreateContextAsync();

            var dayStart = (date ?? DateTime.Now).Date;
            var dayEnd = dayStart.AddDays(1);

            var total = await _context.Vehicles
                .CountAsync(v => v.Timestamp >= dayStart && v.Timestamp < dayEnd);
            var hasPlate = await _context.Vehicles
                .CountAsync(v => v.Timestamp >= dayStart && v.Timestamp < dayEnd &&
                                 v.PlateNumber != null &&
                                 v.PlateNumber != "");

            return (hasPlate, total);
        }

        public async Task SaveAsync(
            VehicleDto v,
            string imagePath,
            PlateResultDto plate,
            decimal axleAlpha = 1.0m,
            decimal weightAlpha = 1.5m)
        {
            await using var _context = await CreateContextAsync();

            using var trx = await _context.Database.BeginTransactionAsync();

            try
            {
                FileInfo file = null;

                if (!string.IsNullOrWhiteSpace(imagePath) && File.Exists(imagePath))
                    file = new FileInfo(imagePath);

                string plateNo = plate?.PlateNumber ?? "";

                // 🔥 Split plate into parts: format is {part3} ایران {part2} {letter} {part1}
                // e.g. "۱۱ ایران ۳۴۵ ب ۱۲" → part1="۱۲", part2="ب", part3="۳۴۵", part4="۱۱"
                string[] plateParts = new string?[4] { null, null, null, null };
                string[] tokens = plateNo
                    .Replace("\u200F", "")
                    .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                    .Where(t => t != "ایران")
                    .ToArray();
                if (tokens.Length == 4)
                {
                    // tokens[0]=part3(۱۱), tokens[1]=part2(۳۴۵), tokens[2]=letter(ب), tokens[3]=part1(۱۲)
                    plateParts = tokens;
                }

                var vehicle = new VehicleEntity
                {
                    Timestamp = v.Timestamp == default ? DateTime.Now : v.Timestamp,

                    PlateNumber = plateNo,
                    Speed = v.Speed,
                    LineId = v.LineId,

                    AxleCount = v.AxleCount,
                    TotalWeight = VehicleWeightCalibration.Apply(v.TotalWeight, weightAlpha),
                    AverageSpeed = v.Speed,

                    ADC1 = v.ADC1,
                    ADC2 = v.ADC2,
                    ADC3 = v.ADC3,
                    ADC4 = v.ADC4,

                    // 🔥 فیلدهای جامع (CarClass13 و هم‌خانواده)
                    PlateConfidence = v.PlateConfidence ?? plate?.Confidence,
                    PlateReadStatus = v.PlateReadStatus ?? (plate != null && !string.IsNullOrEmpty(plate.PlateNumber) ? 1 : 0),
                    PlateReadAt = v.PlateReadAt,
                    Allowed = v.Allowed,
                    WrongDirection = v.WrongDirection,
                    VehicleClass = v.VehicleClass,
                    Longitude = v.Longitude,
                    Latitude = v.Latitude,
                    VehicleLen = v.VehicleLen,
                    TotalOverWeight = v.TotalOverWeight,
                    MaxAllowedWeightForClass = v.MaxAllowedWeightForClass,
                    MaxAllowedSpeedForClass = v.MaxAllowedSpeedForClass,

                    SpeedType = v.SpeedType,
                    CrimeCodes = v.CrimeCodes,

                    Axles = v.Axles.Select(a => new AxleEntity
                    {
                        AxleIndex = a.AxleIndex,
                        Weight = a.Weight.HasValue ? (int)Math.Round((decimal)a.Weight.Value * weightAlpha) : 0,
                        TimeMs = a.TimeMs == 0 ? null : a.TimeMs,
                        Distance = a.Distance == 0 ? null : (double?)(a.Distance * (double)axleAlpha),
                        LengthToNext = a.Distance == 0 ? null : (double?)(a.Distance * (double)axleAlpha)
                    }).ToList()
                };

                // 🔥 Add CameraPhoto correctly (1-to-many)
                var photo = new CameraPhotosEntity
                {
                    FileName = file?.Name ?? "-",
                    FullPath = file?.FullName ?? "-",
                    RelativePath = file?.Name ?? "-",
                    FileSizeBytes = file?.Length ?? 0,

                    CapturedAt = file?.CreationTime ?? DateTime.Now,
                    ImportedAt = DateTime.Now,

                    // 🔥 Plate split SAFE (columns are NOT NULL → never pass null)
                    PlateP1 = plateParts[3] ?? "",
                    PlateP2 = plateParts[2] ?? "",
                    PlateP3 = plateParts[1] ?? "",
                    PlateP4 = plateParts[0] ?? "",

                    // 🔥 تصویر کراپ‌شده پلاک (C:\Temp\RahdariImages)
                    PlateFileName = plate?.PlateFileName,
                    PlateRelativePath = plate?.PlateRelativePath,
                    PlateFullPath = plate?.PlateFullPath,


                    TerminalSent = false,
                    TerminalTtoRegistered = false,
                    TerminalImageExpired = false,
                };

                // 🔥 Link properly
                vehicle.Photos.Add(photo);

                _context.Vehicles.Add(vehicle);

                await _context.SaveChangesAsync();
                await trx.CommitAsync();
            }
            catch (Exception)
            {
                await trx.RollbackAsync();

                //var msg = ex.InnerException?.Message ?? ex.Message;
                //MessageBox.Show(msg, "DB ERROR");

                throw;
            }
        }

        public async Task<string?> GetVehiclePhotoPathAsync(int vehicleId)
        {
            await using var _context = await CreateContextAsync();

            return await _context.CameraPhotos
                .Where(p => p.VehicleId == vehicleId)
                .OrderByDescending(p => p.Id)
                .Select(p => p.FullPath)
                .FirstOrDefaultAsync();
        }

        public async Task<string?> GetVehiclePlateImagePathAsync(int vehicleId)
        {
            await using var _context = await CreateContextAsync();

            return await _context.CameraPhotos
                .Where(p => p.VehicleId == vehicleId && p.PlateFullPath != null)
                .OrderByDescending(p => p.Id)
                .Select(p => p.PlateFullPath)
                .FirstOrDefaultAsync();
        }

        /// <summary>
        /// مسیر جدیدترین کراپ پلاک هر خودرو در «یک» کوئری (به‌جای N+1).
        /// </summary>
        public async Task<Dictionary<int, string>> GetVehiclePlateImagePathsAsync(
            IEnumerable<int> vehicleIds)
        {
            var ids = vehicleIds.Distinct().ToList();
            if (ids.Count == 0)
                return new Dictionary<int, string>();

            await using var _context = await CreateContextAsync();

            var rows = await _context.CameraPhotos
                .Where(p => p.VehicleId != null &&
                            p.PlateFullPath != null &&
                            ids.Contains(p.VehicleId.Value))
                .OrderByDescending(p => p.Id)
                .Select(p => new { VehicleId = p.VehicleId!.Value, Path = p.PlateFullPath! })
                .ToListAsync();

            // اولین ردیف هر خودرو = جدیدترین عکس
            var result = new Dictionary<int, string>(rows.Count);
            foreach (var row in rows)
                if (!result.ContainsKey(row.VehicleId))
                    result[row.VehicleId] = row.Path;

            return result;
        }

        /// <summary>
        /// مسیر عکس اصلی هر خودرو در «یک» کوئری (به‌جای N+1).
        /// </summary>
        public async Task<Dictionary<int, string>> GetVehiclePhotoPathsAsync(
            IEnumerable<int> vehicleIds)
        {
            var ids = vehicleIds.Distinct().ToList();
            if (ids.Count == 0)
                return new Dictionary<int, string>();

            await using var _context = await CreateContextAsync();

            var rows = await _context.CameraPhotos
                .Where(p => p.VehicleId != null &&
                            p.FullPath != null &&
                            ids.Contains(p.VehicleId.Value))
                .OrderByDescending(p => p.Id)
                .Select(p => new { VehicleId = p.VehicleId!.Value, Path = p.FullPath! })
                .ToListAsync();

            var result = new Dictionary<int, string>(rows.Count);
            foreach (var row in rows)
                if (!result.ContainsKey(row.VehicleId))
                    result[row.VehicleId] = row.Path;

            return result;
        }

        public async Task<(List<VehicleReportDto> Items, int TotalCount)> SearchAsync(
            DateTime? from,
            DateTime? to,
            int? lineId,
            string? plate,
            double? minWeight,
            double? maxWeight,
            bool overweight,
            int page = 1,
            int pageSize = 100,
            bool hasPlate = false,
            bool includeToDateWholeDay = false)
        {
            if (page < 1) page = 1;
            if (pageSize < 1) pageSize = 100;

            var (context, query) = await BuildSearchQuery(
                from, to, lineId, plate, minWeight, maxWeight, overweight,
                includeToDateWholeDay);

            await using var _ = context;

            if (hasPlate)
            {
                // همان شرط شمارش HasPlate در GetRecordCountsAsync
                query = query.Where(x => x.PlateNumber != null && x.PlateNumber != "");
            }

            var totalCount = await query.CountAsync();

            // 🔥 SQL Server 2019 → صفحه‌بندی سمت دیتابیس (OFFSET/FETCH)
            var items = await query
                .OrderByDescending(x => x.Timestamp)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(VehicleReportSelector)
                .ToListAsync();

            return (items, totalCount);
        }

    }
}
