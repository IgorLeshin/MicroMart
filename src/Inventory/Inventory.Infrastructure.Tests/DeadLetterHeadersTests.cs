namespace Inventory.Infrastructure.Tests;

public sealed class DeadLetterHeadersTests
{
    [Fact]
    public void Build_IncludesOriginalTopicAttemptsAndFailureReasonType()
    {
        var error = new InvalidOperationException("some detail that must not leak verbatim");

        var headers = DeadLetterHeaders.Build("orders.order.v1", 5, error);

        headers[DeadLetterHeaders.OriginalTopicKey].ShouldBe("orders.order.v1");
        headers[DeadLetterHeaders.AttemptsKey].ShouldBe("5");
        headers[DeadLetterHeaders.FailureReasonKey].ShouldBe(nameof(InvalidOperationException));
    }

    // NFR-SEC-06: the exception's Message could echo back DB/user-supplied
    // content - only the exception type name is ever put in a header.
    [Fact]
    public void Build_DoesNotIncludeTheExceptionMessage()
    {
        var error = new InvalidOperationException("some detail that must not leak verbatim");

        var headers = DeadLetterHeaders.Build("orders.order.v1", 5, error);

        headers.Values.ShouldNotContain(error.Message);
    }
}
