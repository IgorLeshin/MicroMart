using System.Diagnostics;

namespace BuildingBlocks.Observability.Tests;

public sealed class KafkaTraceContextTests : IDisposable
{
    private static readonly ActivitySource Source = new(nameof(KafkaTraceContextTests));
    private readonly ActivityListener listener;

    public KafkaTraceContextTests()
    {
        // ActivitySource.StartActivity returns null with nothing listening -
        // same reason BuildingBlocks.Observability itself only emits spans
        // once a service's OTel SDK has subscribed via AddSource.
        listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == nameof(KafkaTraceContextTests),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
    }

    public void Dispose() => listener.Dispose();

    [Fact]
    public void Inject_WithAnActiveActivity_SetsTheTraceParentHeaderToTheActivityId()
    {
        using var activity = Source.StartActivity("test");
        var headers = new Dictionary<string, string>();

        KafkaTraceContext.Inject(activity, (key, value) => headers[key] = value);

        headers[KafkaTraceContext.TraceParentHeaderName].ShouldBe(activity!.Id);
    }

    [Fact]
    public void Inject_WithNoActivity_SetsNoHeader()
    {
        var headers = new Dictionary<string, string>();

        KafkaTraceContext.Inject(null, (key, value) => headers[key] = value);

        headers.ShouldBeEmpty();
    }

    [Fact]
    public void ExtractParentContext_WithAValidTraceParentHeader_ReturnsTheMatchingActivityContext()
    {
        using var activity = Source.StartActivity("test");
        var headers = new Dictionary<string, string> { [KafkaTraceContext.TraceParentHeaderName] = activity!.Id! };

        var context = KafkaTraceContext.ExtractParentContext(name => headers.GetValueOrDefault(name));

        context.ShouldNotBeNull();
        context.Value.TraceId.ShouldBe(activity.TraceId);
        context.Value.SpanId.ShouldBe(activity.SpanId);
    }

    [Fact]
    public void ExtractParentContext_WithNoHeader_ReturnsNull()
    {
        KafkaTraceContext.ExtractParentContext(_ => null).ShouldBeNull();
    }

    [Fact]
    public void ExtractParentContext_WithAMalformedHeader_ReturnsNull()
    {
        KafkaTraceContext.ExtractParentContext(_ => "not-a-traceparent").ShouldBeNull();
    }
}
