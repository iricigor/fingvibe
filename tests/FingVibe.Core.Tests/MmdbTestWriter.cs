using System.IO.Compression;
using System.Text;

namespace FingVibe.Core.Tests;

/// <summary>Writes a minimal valid IPv4 MaxMind DB in which every address maps to one record.</summary>
internal static class MmdbTestWriter
{
    public static byte[] Create(string databaseType, IDictionary<string, object> record, DateTimeOffset? built = null)
    {
        var output = new MemoryStream();
        // One search-tree node (24-bit records); both branches point at the first data record (node_count + 16).
        output.Write([0, 0, 17, 0, 0, 17]);
        output.Write(new byte[16]);
        Encode(output, record);
        output.Write([0xAB, 0xCD, 0xEF]);
        output.Write(Encoding.ASCII.GetBytes("MaxMind.com"));
        Encode(output, new Dictionary<string, object>
        {
            ["binary_format_major_version"] = (ushort)2,
            ["binary_format_minor_version"] = (ushort)0,
            ["build_epoch"] = (ulong)(built ?? DateTimeOffset.UnixEpoch.AddYears(56)).ToUnixTimeSeconds(),
            ["database_type"] = databaseType,
            ["description"] = new Dictionary<string, object> { ["en"] = "FingVibe test database" },
            ["ip_version"] = (ushort)4,
            ["languages"] = new object[] { "en" },
            ["node_count"] = 1u,
            ["record_size"] = (ushort)24
        });
        return output.ToArray();
    }

    public static byte[] Gzip(byte[] data)
    {
        var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Fastest, leaveOpen: true)) gzip.Write(data);
        return output.ToArray();
    }

    public static Dictionary<string, object> City(string city, double latitude, double longitude) => new()
    {
        ["city"] = new Dictionary<string, object> { ["names"] = new Dictionary<string, object> { ["en"] = city } },
        ["country"] = new Dictionary<string, object>
        {
            ["iso_code"] = "CZ",
            ["names"] = new Dictionary<string, object> { ["en"] = "Czechia" }
        },
        ["location"] = new Dictionary<string, object> { ["latitude"] = latitude, ["longitude"] = longitude }
    };

    public static Dictionary<string, object> Asn(uint number, string organization) => new()
    {
        ["autonomous_system_number"] = number,
        ["autonomous_system_organization"] = organization
    };

    private static void Encode(Stream output, object value)
    {
        switch (value)
        {
            case string text:
                var bytes = Encoding.UTF8.GetBytes(text);
                Control(output, 2, bytes.Length);
                output.Write(bytes);
                break;
            case double number:
                Control(output, 3, 8);
                var raw = BitConverter.GetBytes(number);
                if (BitConverter.IsLittleEndian) Array.Reverse(raw);
                output.Write(raw);
                break;
            case ushort number:
                Unsigned(output, 5, number);
                break;
            case uint number:
                Unsigned(output, 6, number);
                break;
            case ulong number:
                Unsigned(output, 9, number);
                break;
            case IDictionary<string, object> map:
                Control(output, 7, map.Count);
                foreach (var (key, item) in map)
                {
                    Encode(output, key);
                    Encode(output, item);
                }
                break;
            case object[] array:
                Control(output, 11, array.Length);
                foreach (var item in array) Encode(output, item);
                break;
            default:
                throw new NotSupportedException(value.GetType().Name);
        }
    }

    private static void Unsigned(Stream output, int type, ulong value)
    {
        var bytes = new List<byte>();
        for (var remaining = value; remaining > 0; remaining >>= 8) bytes.Insert(0, (byte)remaining);
        Control(output, type, bytes.Count);
        output.Write(bytes.ToArray());
    }

    private static void Control(Stream output, int type, int size)
    {
        if (size >= 285) throw new NotSupportedException("Test values must be shorter than 285 bytes.");
        var sizeBits = size < 29 ? size : 29;
        output.WriteByte((byte)((type <= 7 ? type : 0) << 5 | sizeBits));
        if (type > 7) output.WriteByte((byte)(type - 7));
        if (size >= 29) output.WriteByte((byte)(size - 29));
    }
}
