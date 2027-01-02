using Murcex.Orbital.Scheduler.Interface;

namespace Murcex.Orbital.Service;

internal sealed class SystemOrbitalClock : IOrbitalClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
