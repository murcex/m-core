namespace Murcex.Orbital.Logging;

public sealed class KBlock : IKBlock
{
    private readonly Action<string, string> _injector;
    private bool _stopped;

    internal KBlock(string name, Action<string, string> injector)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("A block name is required.", nameof(name));
        }

        _injector = injector ?? throw new ArgumentNullException(nameof(injector));
        Tag = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        _injector("B", $"{Tag}${name}");
    }

    public string Tag { get; }

    public void Stop()
    {
        if (_stopped)
        {
            return;
        }

        _injector("SB", Tag);
        _stopped = true;
    }

    public void Dispose()
    {
        Stop();
        GC.SuppressFinalize(this);
    }
}
