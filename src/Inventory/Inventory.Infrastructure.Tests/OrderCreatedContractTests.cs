using System.Text.Json;
using Json.Schema;

namespace Inventory.Infrastructure.Tests;

// docs/06-api-and-event-conventions.md: "потребитель тестируется на образцах
// схемы" - proves OrderCreatedEventParserTests' hand-written sample payload
// is itself a contract-valid order.created message, not just something
// OrderCreatedEventParser happens to be lenient enough to accept.
public sealed class OrderCreatedContractTests
{
    private static readonly JsonSchema Schema = JsonSchema.FromText(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Contracts", "order.created.v1.json")));

    [Fact]
    public void ParserSamplePayload_MatchesTheOrderCreatedSchema()
    {
        using var payloadDocument = JsonDocument.Parse(OrderCreatedEventParserTests.Payload);
        var result = Schema.Evaluate(payloadDocument.RootElement, new EvaluationOptions { RequireFormatValidation = true });

        result.IsValid.ShouldBeTrue(string.Join("; ", (result.Details ?? []).SelectMany(d => d.Errors?.Values ?? Enumerable.Empty<string>())));
    }
}
