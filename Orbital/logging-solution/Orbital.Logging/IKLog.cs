namespace Murcex.Orbital.Logging;

public interface IKLog : IDisposable
{
    void Error(string data);

    void Info(string data);

    void Metric(string key, bool value);

    void Metric(string key, double value);

    void Metric(string key, float value);

    void Metric(string key, int value);

    void Metric(string key, string value);

    IKBlock NewBlock(string name);

    void Trace(string data);
}
