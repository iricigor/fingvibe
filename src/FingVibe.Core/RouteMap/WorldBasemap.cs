using System.Globalization;

namespace FingVibe.Core.RouteMap;

public sealed record BasemapCountry(string Name, double LabelLatitude, double LabelLongitude,
    IReadOnlyList<IReadOnlyList<(double Latitude, double Longitude)>> Rings);

/// <summary>
/// Reads the bundled country outlines: "C name, label lon×100, label lat×100" lines followed by "R" rings whose
/// first lon/lat×100 pair is absolute and the rest are deltas.
/// </summary>
public static class WorldBasemap
{
    public static IReadOnlyList<BasemapCountry> Parse(TextReader reader)
    {
        var countries = new List<BasemapCountry>();
        string? name = null;
        double labelLatitude = 0, labelLongitude = 0;
        List<IReadOnlyList<(double, double)>>? rings = null;
        void Flush()
        {
            if (name is not null && rings is not null) countries.Add(new(name, labelLatitude, labelLongitude, rings));
        }

        var lineNumber = 0;
        while (reader.ReadLine() is { } line)
        {
            lineNumber++;
            if (line.Length == 0 || line[0] == '#') continue;
            if (line.StartsWith("C ", StringComparison.Ordinal))
            {
                Flush();
                var fields = line[2..].Split('\t');
                if (fields.Length != 3) throw new InvalidDataException($"Invalid basemap country on line {lineNumber}.");
                name = fields[0];
                labelLongitude = int.Parse(fields[1], CultureInfo.InvariantCulture) / 100.0;
                labelLatitude = int.Parse(fields[2], CultureInfo.InvariantCulture) / 100.0;
                rings = [];
            }
            else if (line.StartsWith("R ", StringComparison.Ordinal) && rings is not null)
            {
                var values = line[2..].Split(' ');
                if (values.Length < 6 || values.Length % 2 != 0)
                    throw new InvalidDataException($"Invalid basemap ring on line {lineNumber}.");
                var ring = new List<(double, double)>(values.Length / 2);
                int x = 0, y = 0;
                for (var index = 0; index < values.Length; index += 2)
                {
                    x += int.Parse(values[index], CultureInfo.InvariantCulture);
                    y += int.Parse(values[index + 1], CultureInfo.InvariantCulture);
                    ring.Add((y / 100.0, x / 100.0));
                }
                rings.Add(ring);
            }
            else
            {
                throw new InvalidDataException($"Unexpected basemap content on line {lineNumber}.");
            }
        }
        Flush();
        return countries;
    }
}
