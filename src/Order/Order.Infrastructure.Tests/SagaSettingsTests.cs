namespace Order.Infrastructure.Tests;

public class SagaSettingsTests
{
    [Theory]
    [InlineData(0, 15)]
    [InlineData(-60, 15)]
    [InlineData(300, 0)]
    public void AZeroOrNegativeValue_IsRejectedAtStartup(int timeoutSeconds, int sweepSeconds) =>
        Should.Throw<ArgumentOutOfRangeException>(() =>
            new SagaSettings(TimeSpan.FromSeconds(timeoutSeconds), TimeSpan.FromSeconds(sweepSeconds)));

    [Fact]
    public void TheDefaults_AreFiveMinutesAndFifteenSeconds()
    {
        SagaSettings.Default.Timeout.ShouldBe(TimeSpan.FromMinutes(5));
        SagaSettings.Default.SweepInterval.ShouldBe(TimeSpan.FromSeconds(15));
    }
}
