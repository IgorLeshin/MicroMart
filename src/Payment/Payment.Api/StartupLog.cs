namespace Payment.Api;

internal static partial class StartupLog
{
    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Fake provider runtime override is ON: any admin can switch charges to Decline/Timeout/Random " +
                  "via PUT /api/v1/fake-provider. Local environments only (FR-PAY-01).")]
    public static partial void FakeProviderOverrideEnabled(ILogger logger);
}
