namespace Murcex.Orbital.Logging;

public static class KManager
{
    private static readonly object Sync = new();
    private static LocalKLogOptions? _options;
    private static string? _source;

    public static bool Initialized
    {
        get
        {
            lock (Sync)
            {
                return _options is not null && _source is not null;
            }
        }
    }

    public static void Configure(LocalKLogOptions options, string source)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.DirectoryPath))
        {
            throw new ArgumentException("A log directory path is required.", nameof(options));
        }

        if (string.IsNullOrWhiteSpace(source))
        {
            throw new ArgumentException("A source is required.", nameof(source));
        }

        var directoryPath = Path.GetFullPath(options.DirectoryPath);
        Directory.CreateDirectory(directoryPath);

        lock (Sync)
        {
            _options = new LocalKLogOptions { DirectoryPath = directoryPath };
            _source = source;
        }
    }

    public static KLog NewInstance(string function)
    {
        lock (Sync)
        {
            if (_options is null || _source is null)
            {
                throw new InvalidOperationException("Orbital logging has not been configured.");
            }

            return new KLog(_source, function, _options.DirectoryPath);
        }
    }

    public static void Critical(string data)
    {
        lock (Sync)
        {
            if (_options is null || _source is null)
            {
                throw new InvalidOperationException("Orbital logging has not been configured.");
            }

            var cleanData = string.IsNullOrEmpty(data)
                ? "Critical data IsNullOrEmpty"
                : data.Replace("\r\n", string.Empty).Replace("\n", string.Empty).Replace("\r", string.Empty);
            var timestamp = DateTime.UtcNow.ToString("o", System.Globalization.DateTimeFormatInfo.InvariantInfo);
            var fileTimestamp = DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ", System.Globalization.CultureInfo.InvariantCulture);
            var filePath = Path.Combine(_options.DirectoryPath, $"{Guid.NewGuid():N}-{fileTimestamp}.txt");
            File.WriteAllText(
                filePath,
                $"{timestamp},C,{_source}${cleanData}{Environment.NewLine}",
                new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }
}
