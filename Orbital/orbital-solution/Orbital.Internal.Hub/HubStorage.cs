namespace Murcex.Orbital.Hub;

internal sealed record HubDirectories(
    string Root,
    string Upload,
    string Failed,
    string Log,
    string Inventory,
    string Content,
    string Snapshots,
    string Staging,
    string Current)
{
    public static HubDirectories Initialize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("A Hub root directory is required.", nameof(path));
        }

        try
        {
            var root = Path.GetFullPath(path);
            if (File.Exists(root))
            {
                throw new InvalidOperationException(
                    $"Hub root '{root}' is a file, not a directory.");
            }

            var upload = Path.Combine(root, "upload");
            var failed = Path.Combine(root, "failed");
            var log = Path.Combine(root, "log");
            var inventory = Path.Combine(root, "inventory");
            var content = Path.Combine(inventory, "content");
            var snapshots = Path.Combine(inventory, "snapshots");
            var staging = Path.Combine(inventory, "staging");
            var current = Path.Combine(inventory, "current.txt");

            foreach (var directory in new[]
                     { root, upload, failed, log, inventory, content, snapshots, staging })
            {
                Directory.CreateDirectory(directory);
            }

            return new HubDirectories(
                root,
                upload,
                failed,
                log,
                inventory,
                content,
                snapshots,
                staging,
                current);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException(
                $"Hub root path '{path}' is invalid.",
                exception);
        }
        catch (NotSupportedException exception)
        {
            throw new InvalidOperationException(
                $"Hub root path '{path}' is invalid.",
                exception);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new InvalidOperationException(
                $"Hub root '{path}' is not accessible.",
                exception);
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException(
                $"Hub root '{path}' could not be initialized.",
                exception);
        }
    }
}

internal static class HubIdentifier
{
    public static bool IsValid(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            value.Length > 64 ||
            !char.IsLetterOrDigit(value[0]))
        {
            return false;
        }

        return value.All(character =>
            character is >= 'A' and <= 'Z' ||
            character is >= 'a' and <= 'z' ||
            character is >= '0' and <= '9' ||
            character is '.' or '_' or '-');
    }

    public static void Require(string? value, string description)
    {
        if (!IsValid(value))
        {
            throw new InvalidOperationException(
                $"{description} '{value}' must contain 1-64 letters, digits, '.', '_' or '-' " +
                "and start with a letter or digit.");
        }
    }
}
