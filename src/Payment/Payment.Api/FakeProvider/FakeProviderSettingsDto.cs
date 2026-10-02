namespace Payment.Api.FakeProvider;

// payment.openapi.yaml components.schemas.FakeProviderSettings. Nullable on
// input so a missing mode is a 400 with a message, not a binding failure.
public sealed record FakeProviderSettingsDto(string? Mode, double? FailureRate);
