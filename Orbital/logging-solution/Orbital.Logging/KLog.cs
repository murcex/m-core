using System.Globalization;
using System.Text;

namespace Murcex.Orbital.Logging;

public sealed class KLog : IKLog
{
    private readonly object _sync = new();
    private readonly string _source;
    private readonly string _directoryPath;
    private readonly StringBuilder _records = new();
    private int _errors;
    private bool _disposed;

    internal KLog(string source, string function, string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            throw new ArgumentException("A source is required.", nameof(source));
        }

        if (string.IsNullOrWhiteSpace(function))
        {
            throw new ArgumentException("A function is required.", nameof(function));
        }

        _source = source;
        _directoryPath = directoryPath;
        Inject("I", $"{source}${function}");
    }

    public IKBlock NewBlock(string name)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            return new KBlock(name, Inject);
        }
    }

    public void Trace(string data)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            Inject("T", data);
        }
    }

    public void Info(string data)
    {
        Trace(data);
    }

    public void Error(string data)
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            _errors++;
            Inject("E", data);
        }
    }

    public void Metric(string key, int value)
    {
        AddMetric(key, 1, value);
    }

    public void Metric(string key, double value)
    {
        AddMetric(key, 2, value);
    }

    public void Metric(string key, float value)
    {
        AddMetric(key, 3, value);
    }

    public void Metric(string key, bool value)
    {
        AddMetric(key, 4, value);
    }

    public void Metric(string key, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            value = "Value is IsNullOrEmpty";
        }

        AddMetric(key, 5, value);
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            Inject("SI", _errors > 0 ? "1" : "0");
            var filePath = CreateFilePath();
            File.WriteAllText(filePath, _records.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            _disposed = true;
        }

        GC.SuppressFinalize(this);
    }

    private void AddMetric(string key, int type, object value)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("A metric key is required.", nameof(key));
        }

        if (key.Contains('$'))
        {
            throw new ArgumentException("Metric keys cannot contain '$'.", nameof(key));
        }

        lock (_sync)
        {
            ThrowIfDisposed();
            Inject("M", $"{type}${key}${Convert.ToString(value, CultureInfo.InvariantCulture)}");
        }
    }

    private void Inject(string type, string? data)
    {
        var cleanData = string.IsNullOrEmpty(data)
            ? "Data IsNullOrEmpty"
            : Scrub(data);
        var timestamp = DateTime.UtcNow.ToString("o", DateTimeFormatInfo.InvariantInfo);
        _records.AppendLine($"{timestamp},{type},{cleanData}");
    }

    private string CreateFilePath()
    {
        var timestamp = DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ", CultureInfo.InvariantCulture);
        return Path.Combine(_directoryPath, $"{Guid.NewGuid():N}-{timestamp}.txt");
    }

    private static string Scrub(string data)
    {
        return data.Replace("\r\n", string.Empty)
            .Replace("\n", string.Empty)
            .Replace("\r", string.Empty);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }
}
