namespace HubData.Application.Abstractions;

public interface ISystemClock
{
    DateTimeOffset UtcNow { get; }
}

public abstract class SystemClockBase : ISystemClock
{
    public abstract DateTimeOffset UtcNow { get; }
}
