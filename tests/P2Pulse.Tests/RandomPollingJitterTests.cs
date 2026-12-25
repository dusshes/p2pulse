using P2Pulse.Worker.Scheduling;

namespace P2Pulse.Tests;

public sealed class RandomPollingJitterTests
{
    [Fact]
    public void NextOffset_ReturnsBothSigns_WithMagnitudeFromOneToThreeSeconds()
    {
        var jitter = new RandomPollingJitter();
        var offsets = Enumerable.Range(0, 2000)
            .Select(_ => jitter.NextOffset().TotalSeconds)
            .ToArray();

        Assert.All(offsets, seconds => Assert.True(
            seconds is (>= 1 and <= 3) or (<= -1 and >= -3),
            $"Unexpected jitter offset: {seconds} seconds."));
        Assert.Contains(offsets, seconds => seconds > 0);
        Assert.Contains(offsets, seconds => seconds < 0);
        Assert.Equal([1d, 2d, 3d], offsets.Select(Math.Abs).Distinct().Order().ToArray());
    }
}
