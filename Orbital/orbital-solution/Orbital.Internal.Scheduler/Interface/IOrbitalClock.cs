namespace Murcex.Orbital.Scheduler.Interface;

public interface IOrbitalClock
{
    DateTimeOffset UtcNow { get; }
}
