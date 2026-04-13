using HubData.Application.Abstractions;

namespace HubData.Infrastructure.Time;

public sealed class SystemClock : SystemClockBase
{
    public override DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
