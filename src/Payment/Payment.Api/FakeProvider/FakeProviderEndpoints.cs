using Payment.Infrastructure.Provider;

namespace Payment.Api.FakeProvider;

public static class FakeProviderEndpoints
{
    // FR-PAY-01 runtime switch. Program.cs maps these only when
    // Payment:FakeProvider:AllowRuntimeOverride is true (local compose and
    // overlays/local); otherwise the path does not exist at all - 404, as
    // payment.openapi.yaml says. Admin-only either way.
    public static IEndpointRouteBuilder MapFakeProviderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/fake-provider").RequireAuthorization(AdminAuthorization.PolicyName);
        group.MapGet("/", GetSettings);
        group.MapPut("/", SetSettings);
        return app;
    }

    private static IResult GetSettings(FakeProviderSettingsStore store) => Results.Ok(ToDto(store.Current));

    // Applies from the next charge attempt on; an attempt already running
    // keeps the settings it read.
    private static IResult SetSettings(FakeProviderSettingsDto request, FakeProviderSettingsStore store)
    {
        if (!FakeProviderSettings.TryCreate(request.Mode, request.FailureRate ?? FakeProviderSettings.DefaultFailureRate, out var settings))
        {
            return Results.ValidationProblem(
                new Dictionary<string, string[]>
                {
                    ["mode"] = [$"'mode' must be one of: {string.Join(", ", Enum.GetNames<FakeProviderMode>())}."],
                    ["failureRate"] = ["'failureRate' must be between 0 and 1."],
                },
                extensions: new Dictionary<string, object?> { ["code"] = "payment.fake_provider.invalid_settings" });
        }

        store.Set(settings);
        return Results.Ok(ToDto(settings));
    }

    private static FakeProviderSettingsDto ToDto(FakeProviderSettings settings) => new(settings.Mode.ToString(), settings.FailureRate);
}
