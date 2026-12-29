using System.Net.Sockets;
using RmtoSync.Its;

namespace RmtoSync.Services;

public enum SendFailureKind
{
    /// <summary>
    /// Deterministic rejection/validation failure. Retrying the identical payload cannot
    /// succeed, so the record is marked failed/abandoned immediately (never sent).
    /// </summary>
    Permanent,

    /// <summary>
    /// Network/timeout/Socket failure. This says nothing about the record itself, so the
    /// attempt must not consume the retry budget or permanently abandon the record.
    /// </summary>
    RetryableTransport,

    /// <summary>
    /// A non-permanent (or undocumented) server/validation failure. It is retried up to
    /// MaxSendAttempts with the configured backoff, then abandoned as failed.
    /// </summary>
    RetryableValidation
}

public static class SendFailureClassifier
{
    public static SendFailureKind Classify(Exception ex)
    {
        ArgumentNullException.ThrowIfNull(ex);

        if (ex is RahdariSendException sendException)
        {
            if (sendException.ItsErrorCode is { } code)
            {
                if (ItsErrorCodes.IsPermanentTtoValidation(code) ||
                    ItsErrorCodes.IsPermanentAddImageValidation(code) ||
                    code == ItsErrorCodes.AddImage.SendWindowExpired)
                {
                    return SendFailureKind.Permanent;
                }
            }

            return SendFailureKind.RetryableValidation;
        }

        // Missing local image files are deterministic and require operator/data repair.
        if (ex is FileNotFoundException or DirectoryNotFoundException)
            return SendFailureKind.Permanent;

        // Timeouts raised by the per-record CancellationTokenSource surface as
        // OperationCanceledException/TaskCanceledException. Socket/IO/HTTP failures are
        // transport-level and say nothing about the validity of the record itself.
        if (ex is OperationCanceledException or TimeoutException or HttpRequestException
            or SocketException or IOException)
        {
            return SendFailureKind.RetryableTransport;
        }

        if (HasInner<SocketException>(ex) || HasInner<IOException>(ex))
            return SendFailureKind.RetryableTransport;

        return SendFailureKind.RetryableValidation;
    }

    private static bool HasInner<T>(Exception ex) where T : Exception
    {
        for (var current = ex.InnerException; current is not null; current = current.InnerException)
        {
            if (current is T)
                return true;
        }

        return false;
    }
}
