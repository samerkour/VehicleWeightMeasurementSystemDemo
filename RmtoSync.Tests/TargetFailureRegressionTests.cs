using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RmtoSync.Configuration;
using RmtoSync.Data;
using RmtoSync.Its;
using RmtoSync.Models;
using RmtoSync.Services;
using Xunit;

namespace RmtoSync.Tests;

/// <summary>
/// Regression coverage for the target log/photo failures:
/// 480205/571244 (AddImage 1013), 480119/568604 (ANPR heavy record),
/// 479122+479123/560132+560219 (undocumented code 150), and the timeout/network
/// family 480182/480183/480184/480185. The tests pin the key invariants:
/// RMTO codes are preserved, permanent rejections are isolated, timeouts are
/// transport failures rather than record failures, and payload/classification is
/// never overwritten with an invented default.
/// </summary>
public sealed class TargetFailureRegressionTests
{
    // ── 480205 / PhotoId 571244: AddImage 1013 «شناسه ارجاع نامعتبر» ──────────────────

    [Fact]
    public async Task AddImage_1013_on_571244_is_permanent_and_uses_photo_id_as_RefNo()
    {
        var response = """
                       <AddImageResponse xmlns="http://tempuri.org/">
                         <AddImageResult>
                           <ErrorCode>1013</ErrorCode>
                           <ErrorDesc>شناسه ارجاع نامعتبر</ErrorDesc>
                           <SysError>0</SysError>
                         </AddImageResult>
                       </AddImageResponse>
                       """;
        var handler = new ScriptedHandler((action, _) => action switch
        {
            "AddImage" => response,
            _ => throw new InvalidOperationException($"Unexpected SOAP action: {action}")
        });
        var client = CreateClient(handler, AnprOptions());

        var payload = TtoPayloadFactory.Create(
            Photo(571244, vehicleClass: 1, carClass13: 1, totalWeight: 0, axles: 2, allowed: true, crimeCodes: null),
            AnprOptions());

        var result = await client.SendImageAsync(payload, [1, 2, 3], [4, 5, 6], CancellationToken.None);

        Assert.Equal(ItsErrorCodes.AddImage.InvalidReference, result.ErrorCode);
        Assert.Equal("شناسه ارجاع نامعتبر", ItsErrorCodes.Describe(result.ErrorCode));
        Assert.False(RahdariTtoClient.IsImageSuccess(result));

        // The traffic record must be addressed by its own PhotoId/ReferenceNo.
        var request = XDocument.Parse(handler.Bodies["AddImage"]);
        var imageInfo = request.Descendants().Single(e => e.Name.LocalName == "image_info");
        Assert.Equal(
            "571244",
            imageInfo.Elements().Single(e => e.Name.LocalName == "RefNo").Value);

        var ex = Assert.Throws<RahdariSendException>(
            () => RahdariTtoClient.EnsureImageSuccess(571244, result));
        Assert.Equal(ItsErrorCodes.AddImage.InvalidReference, ex.ItsErrorCode);
        Assert.True(ex.IsPermanent);
        Assert.Contains("1013", ex.Message);
        Assert.Equal(SendFailureKind.Permanent, SendFailureClassifier.Classify(ex));

        var explained = RahdariResponseInterpreter.ExplainException(ex, "AddImage");
        Assert.Equal(ItsErrorCodes.AddImage.InvalidReference, explained.ErrorCode);
        Assert.Contains("1013", explained.Summary);
    }

    [Fact]
    public void AddImage_1014_and_TTO_101_are_success_codes_not_permanent_failures()
    {
        // 1014 = plate image already sent; 101 = duplicate TTO. Both mean the server
        // already has the data and must never be retried as a rejection.
        Assert.True(ItsErrorCodes.IsAddImageSuccess(0, 0));
        Assert.True(ItsErrorCodes.IsAddImageSuccess(ItsErrorCodes.AddImage.PlateAlreadySent, 0));
        Assert.False(ItsErrorCodes.IsAddImageSuccess(ItsErrorCodes.AddImage.PlateAlreadySent, 1));
        Assert.False(ItsErrorCodes.IsAddImageSuccess(ItsErrorCodes.AddImage.InvalidReference, 0));
        Assert.False(ItsErrorCodes.IsPermanentAddImageValidation(ItsErrorCodes.AddImage.PlateAlreadySent));
        Assert.False(ItsErrorCodes.IsPermanentAddImageValidation(ItsErrorCodes.AddImage.InvalidCredentials));
        Assert.False(ItsErrorCodes.IsPermanentAddImageValidation(ItsErrorCodes.AddImage.UserBlocked));

        RahdariTtoClient.EnsureImageSuccess(
            571243, new AddImageResult(ItsErrorCodes.AddImage.PlateAlreadySent, "already sent", 0));

        Assert.True(RahdariTtoClient.IsTtoSuccess(ItsErrorCodes.AddTto.Duplicate));
        RahdariTtoClient.EnsureTtoSuccess(571243, ItsErrorCodes.AddTto.Duplicate);
        Assert.Equal(SendFailureKind.RetryableValidation, SendFailureClassifier.Classify(
            new RahdariSendException(1, "auth/credentials need operator action", ItsErrorCodes.AddImage.InvalidCredentials)));
    }

    // ── 479122 / 479123 (PhotoId 560132 / 560219): undocumented code 150 ─────────────

    [Fact]
    public async Task AddTtoBatch_code_150_on_560132_and_560219_is_preserved_and_not_invented()
    {
        Assert.Equal("کد خطا 150", ItsErrorCodes.Describe(150));
        Assert.False(ItsErrorCodes.IsPermanentTtoValidation(150));
        Assert.False(ItsErrorCodes.IsPermanentAddImageValidation(150));

        var handler = new ScriptedHandler((action, _) => action switch
        {
            "Login" => LoginOk("TOKEN"),
            "addTTOInfoBatch2" => BatchResponse(
                errorCode: 0,
                items: """
                       <InquiryInfo xmlns="http://schemas.datacontract.org/2004/07/TTOWS.Library.Models">
                         <REFERENCENO>560132</REFERENCENO>
                         <VALIDATIONCODE>150</VALIDATIONCODE>
                       </InquiryInfo>
                       <InquiryInfo xmlns="http://schemas.datacontract.org/2004/07/TTOWS.Library.Models">
                         <REFERENCENO>560219</REFERENCENO>
                         <VALIDATIONCODE>150</VALIDATIONCODE>
                       </InquiryInfo>
                       <InquiryInfo xmlns="http://schemas.datacontract.org/2004/07/TTOWS.Library.Models">
                         <REFERENCENO>571000</REFERENCENO>
                         <VALIDATIONCODE>0</VALIDATIONCODE>
                       </InquiryInfo>
                       """),
            _ => throw new InvalidOperationException($"Unexpected SOAP action: {action}")
        });
        var client = CreateClient(handler, AnprOptions());

        var sent = new[]
        {
            TtoPayloadFactory.Create(Photo(560132, 1, 1, 0, 2, true, null), AnprOptions()),
            TtoPayloadFactory.Create(Photo(560219, 1, 1, 0, 2, true, null), AnprOptions()),
            TtoPayloadFactory.Create(Photo(571000, 1, 1, 0, 2, true, null), AnprOptions())
        };

        var batch = await client.SendBatchAsync(sent, CancellationToken.None);
        var outcomes = BatchOutcomeMapper.Map(sent, batch.Items);

        Assert.Equal(3, outcomes.Count);
        Assert.All(outcomes, o => Assert.False(o.IsUnconfirmed));
        Assert.Equal(150, outcomes.Single(o => o.PhotoId == 560132).Inquiry!.ValidationCode);
        Assert.Equal(150, outcomes.Single(o => o.PhotoId == 560219).Inquiry!.ValidationCode);
        Assert.Equal(0, outcomes.Single(o => o.PhotoId == 571000).Inquiry!.ValidationCode);

        foreach (var target in outcomes.Where(o => o.PhotoId is 560132 or 560219))
        {
            var ex = Assert.Throws<RahdariSendException>(
                () => RahdariTtoClient.EnsureTtoSuccess(target.PhotoId, target.Inquiry!.ValidationCode));

            Assert.Equal(150L, ex.ItsErrorCode);
            Assert.False(ex.IsPermanent);
            Assert.Contains("150", ex.Message);
            Assert.Equal(SendFailureKind.RetryableValidation, SendFailureClassifier.Classify(ex));

            var explained = RahdariResponseInterpreter.ExplainException(ex, "addTTOInfoBatch2");
            Assert.Equal(150L, explained.ErrorCode);
            Assert.Contains("150", explained.Summary);
        }

        // A successful sibling result is unaffected by the two failed records.
        RahdariTtoClient.EnsureTtoSuccess(571000, outcomes.Single(o => o.PhotoId == 571000).Inquiry!.ValidationCode);

        // AddTto single response carries the server description too; neither is dropped.
        var single = new AddTtoResult(150, "server-specific rejection", 0, 560132);
        var singleEx = Assert.Throws<RahdariSendException>(
            () => RahdariTtoClient.EnsureSuccess(560132, single));
        Assert.Equal(150L, singleEx.ItsErrorCode);
        Assert.Contains("150", singleEx.Message);
        Assert.Contains("server-specific rejection", singleEx.Message);
        Assert.False(singleEx.IsPermanent);
    }

    // ── 480119 / PhotoId 568604: ANPR heavy record must not be turned into a light stub ──

    [Fact]
    public async Task AnprHeavy_568604_preserves_class_weight_axles_and_permitted_flag()
    {
        var options = AnprOptions();
        var photo = Photo(
            photoId: 568604,
            vehicleClass: 9,
            carClass13: 9,
            totalWeight: 5265,
            axles: 4,
            allowed: true,
            crimeCodes: null,
            speed: 0,
            avgSpeed: 0);

        var plan = TtoSendRouter.Plan(photo, options);
        var payload = plan.Payload;

        Assert.Equal(TtoSendRouter.SendMode.SingleWithImages, plan.Mode);
        Assert.Equal(568604, payload.ReferenceNo);
        Assert.Equal(TtoFieldValues.VehicleClass.Heavy, payload.VehicleClass);
        Assert.Equal(9, payload.CarClass13);
        Assert.Equal(9, payload.CarClass15);
        Assert.True(payload.IsHeavy);
        Assert.True(payload.RequiresSingleSend);
        Assert.Equal(TtoFieldValues.Allowed.Permitted, payload.Allowed);
        Assert.Equal(5265, payload.TotalWeight);
        Assert.Equal(4, payload.TotalAxles);
        Assert.Empty(payload.CrimeCodes);
        Assert.Equal(TtoFieldValues.SpeedType.Instant, payload.SpeedType);

        var color = new byte[20 * 1024];
        var plate = new byte[2 * 1024];
        TtoPreSendValidator.Validate(payload, color, plate, requireImages: true);

        var handler = new ScriptedHandler((action, _) => action switch
        {
            "Login" => LoginOk("TOKEN"),
            "addTTOInfo" => AddTtoOkResponse(568604),
            _ => throw new InvalidOperationException($"Unexpected SOAP action: {action}")
        });
        var client = CreateClient(handler, options);

        await client.SendSingleAsync(payload, color, plate, CancellationToken.None);

        var info = TtoInfoElement(handler.Bodies["addTTOInfo"]);
        Assert.Equal("2", Value(info, "vEHICLECLASS"));
        Assert.Equal("9", Value(info, "cARCLASS13"));
        Assert.Equal("9", Value(info, "cARCLASS15"));
        Assert.Equal("5265", Value(info, "tOTALWEIGHT"));
        Assert.Equal("4", Value(info, "tOTALAXLES"));
        Assert.Equal("1", Value(info, "aLLOWED"));
        Assert.Equal("true", Value(info, "hasImage"));
        Assert.DoesNotContain(info.Descendants(), e => e.Name.LocalName == "Crime");
        Assert.Equal(Convert.ToBase64String(color), Value(info, "cOLORIMAGE"));
        Assert.Equal(Convert.ToBase64String(plate), Value(info, "pLATEIMAGE"));

        var names = info.Elements().Select(e => e.Name.LocalName).ToList();
        Assert.True(names.IndexOf("cARCLASS13") < names.IndexOf("cARCLASS15"));
        Assert.True(names.IndexOf("cARCLASS15") < names.IndexOf("cOLORIMAGE"));
    }

    [Theory]
    [InlineData(9, 2, 9)]
    [InlineData(4, 2, 4)]
    [InlineData(2, 1, 2)]
    [InlineData(1, 1, 1)]
    public void AnprStation_default_class_never_overwrites_a_real_source_class(
        int sourceClass, int expectedVehiclClass, int expectedCarClass13)
    {
        var options = AnprOptions(); // DefaultCarClass13 = 1
        var payload = TtoPayloadFactory.Create(
            Photo(568604, vehicleClass: sourceClass, carClass13: sourceClass, totalWeight: 5000, axles: 4,
                allowed: true, crimeCodes: null),
            options);

        Assert.Equal(expectedVehiclClass, payload.VehicleClass);
        Assert.Equal(expectedCarClass13, payload.CarClass13);
        Assert.Equal(
            expectedVehiclClass == 2 ? expectedCarClass13 : null,
            payload.CarClass15);
    }

    [Fact]
    public void AnprStation_default_class_only_fills_missing_classification()
    {
        var options = AnprOptions(); // DefaultCarClass13 = 1
        var payload = TtoPayloadFactory.Create(
            Photo(568604, vehicleClass: null, carClass13: null, totalWeight: 5000, axles: 0,
                allowed: true, crimeCodes: null),
            options);

        Assert.Equal(1, payload.CarClass13);
        Assert.Equal(TtoFieldValues.VehicleClass.Light, payload.VehicleClass);
        Assert.Null(payload.ClassificationIssue);
    }

    [Fact]
    public void Anpr_violation_without_crime_code_is_rejected_and_never_sent_with_invented_code()
    {
        var photo = Photo(
            568604, vehicleClass: 9, carClass13: 9, totalWeight: 5265, axles: 4,
            allowed: false, crimeCodes: null);

        var ex = Assert.Throws<RahdariSendException>(
            () => TtoPayloadFactory.Create(photo, AnprOptions()));

        Assert.Equal(ItsErrorCodes.AddTto.MissingCrimeCode, ex.ItsErrorCode);
        Assert.True(ex.IsPermanent);
        Assert.Equal(SendFailureKind.Permanent, SendFailureClassifier.Classify(ex));
    }

    [Fact]
    public void Anpr_violation_with_explicit_crime_code_preserves_allowed_and_code()
    {
        var photo = Photo(
            568604, vehicleClass: 9, carClass13: 9, totalWeight: 5265, axles: 4,
            allowed: false, crimeCodes: $"{ItsCrimeCodes.SpeedViolation},{ItsCrimeCodes.WeightViolation}");

        var payload = TtoPayloadFactory.Create(photo, AnprOptions());

        Assert.Equal(TtoFieldValues.Allowed.Violation, payload.Allowed);
        Assert.Equal(new[] { ItsCrimeCodes.SpeedViolation, ItsCrimeCodes.WeightViolation }, payload.CrimeCodes);
        Assert.True(payload.RequiresSingleSend);
        TtoPreSendValidator.Validate(payload, new byte[20 * 1024], new byte[2 * 1024], requireImages: true);
    }

    // ── Pre-send validation: missing fields, crime codes, images ─────────────────────

    [Fact]
    public void PreSendValidator_maps_missing_fields_crime_codes_and_images_to_ITS_codes()
    {
        var colorOk = new byte[20 * 1024];
        var plateOk = new byte[2 * 1024];
        var heavy = Payload(
            vehicleClass: TtoFieldValues.VehicleClass.Heavy,
            carClass13: 9,
            carClass15: 9,
            totalWeight: 5265,
            totalAxles: 4);

        static void AssertCode(
            string name,
            long expected,
            TtoPayload payload,
            byte[]? color = null,
            byte[]? plate = null,
            bool requireImages = false)
        {
            var ex = Assert.Throws<RahdariSendException>(
                () => TtoPreSendValidator.Validate(payload, color, plate, requireImages));
            Assert.True(
                expected == ex.ItsErrorCode,
                $"{name}: expected ITS {expected}, got {ex.ItsErrorCode?.ToString() ?? "NULL"} ({ex.Message})");
            Assert.True(ex.IsPermanent, $"{name}: code {expected} must be permanent");
            Assert.Equal(SendFailureKind.Permanent, SendFailureClassifier.Classify(ex));
        }

        AssertCode("zero reference", ItsErrorCodes.AddTto.NullReferenceNo, Payload(referenceNo: 0));
        AssertCode("future pass", ItsErrorCodes.AddTto.PassInFuture,
            Payload(pass: DateTime.Now.AddMinutes(10), receive: DateTime.Now.AddMinutes(-10)));
        AssertCode("future receive", ItsErrorCodes.AddTto.ReceiveInFuture,
            Payload(pass: DateTime.Now.AddMinutes(-10), receive: DateTime.Now.AddMinutes(10)));
        AssertCode("pass after receive", ItsErrorCodes.AddTto.PassAfterReceive,
            Payload(pass: DateTime.Now.AddHours(-1), receive: DateTime.Now.AddHours(-2)));
        AssertCode("older than 30 days", ItsErrorCodes.AddTto.DataExpired,
            Payload(pass: DateTime.Now.AddDays(-31), receive: DateTime.Now.AddDays(-31)));
        AssertCode("invalid vEHICLECLASS", ItsErrorCodes.AddTto.InvalidCarClass,
            Payload(vehicleClass: 9));
        AssertCode("invalid cARCLASS13", ItsErrorCodes.AddTto.InvalidCarClass,
            Payload(carClass13: 15));
        AssertCode("heavy missing cARCLASS15", ItsErrorCodes.AddTto.InvalidCarClassForWim,
            Payload(vehicleClass: TtoFieldValues.VehicleClass.Heavy, carClass13: 9, carClass15: null));
        AssertCode("violation without crime code", ItsErrorCodes.AddTto.MissingCrimeCode,
            Payload(allowed: TtoFieldValues.Allowed.Violation, crimes: Array.Empty<long>()));
        AssertCode("permitted with crime code", ItsErrorCodes.AddTto.PermittedWithCrime,
            Payload(allowed: TtoFieldValues.Allowed.Permitted, crimes: new[] { ItsCrimeCodes.SpeedViolation }));
        AssertCode("instant speed zero", ItsErrorCodes.AddTto.InvalidSpeedType,
            Payload(speedType: TtoFieldValues.SpeedType.Instant, speed: 0));
        AssertCode("average speed zero", ItsErrorCodes.AddTto.AverageSpeedError,
            Payload(speedType: TtoFieldValues.SpeedType.Average, speed: 60, avgSpeed: 0, previousDeviceCode: 555));
        AssertCode("average speed without previous device", ItsErrorCodes.AddTto.InvalidSpeedType,
            Payload(speedType: TtoFieldValues.SpeedType.Average, speed: 60, avgSpeed: 60, previousDeviceCode: 0));
        AssertCode("heavy without images flag", ItsErrorCodes.AddTto.HeavyOrViolationMissingImage,
            heavy, colorOk, plateOk, requireImages: false);
        AssertCode("heavy missing color image", ItsErrorCodes.AddTto.HeavyOrViolationMissingImage,
            heavy, color: null, plate: plateOk, requireImages: true);
        AssertCode("heavy missing plate image", ItsErrorCodes.AddTto.HeavyOrViolationMissingImage,
            heavy, color: colorOk, plate: null, requireImages: true);
        AssertCode("color image smaller than 15 KB", ItsErrorCodes.AddTto.ImageTooSmall,
            Payload(), color: new byte[10 * 1024], plate: plateOk, requireImages: true);
        AssertCode("color image larger than 300 KB", ItsErrorCodes.AddTto.ColorImageTooLarge,
            Payload(), color: new byte[301 * 1024], plate: plateOk, requireImages: true);
        AssertCode("plate image smaller than 1 KB", ItsErrorCodes.AddTto.ImageTooSmall,
            Payload(), color: colorOk, plate: new byte[512], requireImages: true);
        AssertCode("plate image larger than 50 KB", ItsErrorCodes.AddTto.PlateImageTooLarge,
            Payload(), color: colorOk, plate: new byte[51 * 1024], requireImages: true);

        // Valid light and heavy payloads pass the same validator.
        TtoPreSendValidator.Validate(Payload(), colorOk, plateOk, requireImages: true);
        TtoPreSendValidator.Validate(heavy, colorOk, plateOk, requireImages: true);
    }

    // ── Timeout / network classification (480182/480183/480184/480185) ──────────────

    [Fact]
    public async Task Timeout_and_network_exceptions_are_transport_failures_not_permanent()
    {
        Assert.Equal(SendFailureKind.RetryableTransport, SendFailureClassifier.Classify(
            new TaskCanceledException("HTTP timeout after 60s")));
        Assert.Equal(SendFailureKind.RetryableTransport, SendFailureClassifier.Classify(
            new OperationCanceledException("per-record timeout")));
        Assert.Equal(SendFailureKind.RetryableTransport, SendFailureClassifier.Classify(
            new TimeoutException("timed out")));
        Assert.Equal(SendFailureKind.RetryableTransport, SendFailureClassifier.Classify(
            new HttpRequestException("network error", new SocketException((int)SocketError.TimedOut))));
        Assert.Equal(SendFailureKind.RetryableTransport, SendFailureClassifier.Classify(
            new HttpRequestException("connection refused", new SocketException(10060))));
        Assert.Equal(SendFailureKind.RetryableTransport, SendFailureClassifier.Classify(
            new SocketException(10060)));
        Assert.Equal(SendFailureKind.RetryableTransport, SendFailureClassifier.Classify(
            new IOException("connection reset")));
        Assert.Equal(SendFailureKind.Permanent, SendFailureClassifier.Classify(
            new FileNotFoundException("overview missing", @"C:\missing.jpg")));
        Assert.Equal(SendFailureKind.Permanent, SendFailureClassifier.Classify(
            new DirectoryNotFoundException()));
        Assert.Equal(SendFailureKind.Permanent, SendFailureClassifier.Classify(
            new RahdariSendException(571244, "AddImage rejected", ItsErrorCodes.AddImage.InvalidReference)));
        Assert.Equal(SendFailureKind.RetryableValidation, SendFailureClassifier.Classify(
            new RahdariSendException(560132, "unknown code", 150)));
        Assert.Equal(SendFailureKind.RetryableValidation, SendFailureClassifier.Classify(
            new RahdariSendException(571000, "generic send failure")));

        var attempts = 0;
        var handler = new ScriptedHandler((action, _) =>
        {
            if (action != "AddImage")
                throw new InvalidOperationException($"Unexpected SOAP action: {action}");

            attempts++;
            if (attempts == 1)
                throw new TaskCanceledException("simulated 60s timeout");

            throw new HttpRequestException("connection failed", new SocketException(10060));
        });
        var client = CreateClient(handler, AnprOptions());
        var payload = TtoPayloadFactory.Create(
            Photo(568878, 1, 1, 0, 2, true, null), AnprOptions());

        var timeout = await Assert.ThrowsAsync<TaskCanceledException>(
            () => client.SendImageAsync(payload, [1], [2], CancellationToken.None));
        Assert.Equal(SendFailureKind.RetryableTransport, SendFailureClassifier.Classify(timeout));

        var network = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.SendImageAsync(payload, [1], [2], CancellationToken.None));
        Assert.Equal(SendFailureKind.RetryableTransport, SendFailureClassifier.Classify(network));
        Assert.Equal(2, attempts);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────────────

    private static RahdariOptions AnprOptions() => new()
    {
        ServiceUrl = "http://localhost/rahnari",
        AnprOnlyStation = true,
        UseBatchSend = true,
        SendImagesSeparately = true,
        DefaultCarClass13 = VehicleClass14Catalog.DefaultWhenUnknown,
        DefaultVehicleClass = TtoFieldValues.VehicleClass.Light,
        DefaultSpeed = 60,
        ImageAttachWindowHours = 24,
        LightVehicleSpeedViolationThresholdKmh = 110,
        HeavyVehicleSpeedViolationThresholdKmh = 100,
        WeightViolationThresholdKg = 44000
    };

    private static CameraPhotoRecord Photo(
        long photoId,
        int? vehicleClass,
        int? carClass13,
        int? totalWeight,
        byte? axles,
        bool? allowed,
        string? crimeCodes,
        int? speed = 40,
        int? avgSpeed = 40) => new()
    {
        PhotoId = photoId,
        LineId = 3,
        LineCode = "Line3",
        FullPath = $@"C:\nonexistent\{photoId}.jpg",
        FileName = $"{photoId}.jpg",
        CapturedAt = DateTime.Now.AddHours(-2),
        ImportedAt = DateTime.Now.AddHours(-2),
        PlateP1 = "18",
        PlateP2 = "س",
        PlateP3 = "244",
        PlateP4 = "11",
        PlateConfidence = 0.95,
        VehicleSpeed = speed,
        AverageSpeed = avgSpeed,
        TotalWeight = totalWeight,
        TotalAxles = axles,
        VehicleClass = vehicleClass is null ? null : (byte)vehicleClass.Value,
        CarClass13 = carClass13 is null ? null : (byte)carClass13.Value,
        Allowed = allowed,
        CrimeCodes = crimeCodes,
        SpeedType = speed > 0 ? 1 : null
    };

    private static TtoPayload Payload(
        long referenceNo = 571000,
        DateTime? pass = null,
        DateTime? receive = null,
        long allowed = TtoFieldValues.Allowed.Permitted,
        long vehicleClass = TtoFieldValues.VehicleClass.Light,
        int carClass13 = 1,
        int? carClass15 = null,
        long speedType = TtoFieldValues.SpeedType.Instant,
        long speed = 60,
        long avgSpeed = 60,
        long previousDeviceCode = 0,
        IReadOnlyList<long>? crimes = null,
        long totalWeight = 0,
        long totalAxles = 2) => new()
    {
        ReferenceNo = referenceNo,
        DeviceCode = 16953126,
        SystemCode = 202,
        CompanyCode = 207,
        PassDateTime = pass ?? DateTime.Now.AddHours(-1),
        ReceiveDateTime = receive ?? DateTime.Now.AddHours(-1),
        Plate = new PlateTransmissionPayload
        {
            VehiclePlate = 181524411,
            RfidNumber = null,
            Lpf = 1,
            Slpf = 1
        },
        LineNumber = 3,
        VehicleSpeed = speed,
        AverageSpeed = avgSpeed,
        Allowed = allowed,
        VehicleClass = vehicleClass,
        CarClass13 = carClass13,
        CarClass15 = carClass15,
        WrongDirection = TtoFieldValues.WrongDirection.Correct,
        SpeedType = speedType,
        Reserved7 = "607057",
        PreviousDeviceCode = previousDeviceCode,
        CrimeCodes = crimes ?? Array.Empty<long>(),
        TotalAxles = totalAxles,
        TotalWeight = totalWeight
    };

    private static RahdariTtoClient CreateClient(HttpMessageHandler handler, RahdariOptions options) =>
        new(
            Options.Create(options),
            new SingleClientFactory(handler),
            new RahdariSyncStatus(),
            NullLogger<RahdariTtoClient>.Instance);

    private static XElement TtoInfoElement(string body) =>
        XDocument.Parse(body).Descendants().Single(e => e.Name.LocalName == "TTOInfo");

    private static string Value(XElement info, string name) =>
        info.Elements().Single(e => e.Name.LocalName == name).Value;

    private static string LoginOk(string token) =>
        $"""
         <LoginResponse xmlns="http://tempuri.org/">
           <LoginResult><Result>{token}</Result></LoginResult>
         </LoginResponse>
         """;

    private static string AddTtoOkResponse(long reference) =>
        $"""
         <addTTOInfoResponse xmlns="http://tempuri.org/">
           <addTTOInfoResult>
             <ErrorCode>0</ErrorCode>
             <ErrorDesc></ErrorDesc>
             <SysError>0</SysError>
             <Result>{reference}</Result>
           </addTTOInfoResult>
         </addTTOInfoResponse>
         """;

    private static string BatchResponse(long errorCode, string items) =>
        $"""
         <addTTOInfoBatch2Response xmlns="http://tempuri.org/">
           <addTTOInfoBatch2Result>
             <ErrorCode>{errorCode}</ErrorCode>
             <IsSuccessfull>{(errorCode == 0 ? "true" : "false")}</IsSuccessfull>
             <Result>{items}</Result>
           </addTTOInfoBatch2Result>
         </addTTOInfoBatch2Response>
         """;

    private sealed class SingleClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;

        public SingleClientFactory(HttpMessageHandler handler) => _client = new HttpClient(handler);

        public HttpClient CreateClient(string name) => _client;
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Func<string, string, string> _respond;

        public ScriptedHandler(Func<string, string, string> respond) => _respond = respond;

        public Dictionary<string, string> Bodies { get; } = new(StringComparer.OrdinalIgnoreCase);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var action = request.Headers.TryGetValues("SOAPAction", out var values)
                ? values.First().Trim('"')
                : string.Empty;
            var body = request.Content is null
                ? string.Empty
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Bodies[action] = body;

            var responseBody = _respond(action, body);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "text/xml")
            };
        }
    }
}
