using System.Text.Json;

namespace FingVibe.Core.Storage;

public sealed class SpeedTestPreferencesStore(string filePath)
{
    public bool LoadSkipDisclosure()
    {
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(filePath));
            if (json.RootElement.ValueKind != JsonValueKind.Object
                || !json.RootElement.TryGetProperty("skipDisclosure", out var skip)
                || skip.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("Speed-test preferences must contain a boolean skipDisclosure.");
            return skip.GetBoolean();
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Speed-test preferences are not valid JSON.", exception);
        }
    }

    public void SaveSkipDisclosure(bool skip)
    {
        var directory = Path.GetDirectoryName(filePath)
            ?? throw new ArgumentException("Speed-test preferences require a directory.", nameof(filePath));
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".{Path.GetFileName(filePath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new { skipDisclosure = skip }));
            File.Move(temporary, filePath, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
