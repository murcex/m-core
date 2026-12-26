namespace Murcex.Orbital.Logging;

public interface IKBlock : IDisposable
{
    string Tag { get; }

    void Stop();
}
