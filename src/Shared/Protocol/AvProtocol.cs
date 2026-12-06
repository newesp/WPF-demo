namespace SmartRoomControl.Shared.Protocol;

public enum AvFrameKind
{
    Ok,
    Err,
    Evt,
    Unknown
}

/// <summary>
/// Parsed line-delimited ASCII frame exchanged with an AV hardware device.
/// </summary>
public sealed record AvFrame(
    AvFrameKind Kind,
    string RawLine,
    IReadOnlyDictionary<string, string> Fields,
    IReadOnlySet<string> Flags,
    string? ErrorReason)
{
    public string? GetField(string key) =>
        Fields.TryGetValue(key, out var value) ? value : null;

    public bool HasFlag(string flag) => Flags.Contains(flag);
}

/// <summary>
/// Parser and helper constants for the newline-delimited Extron/Biamp-style ASCII protocol.
/// </summary>
public static class AvProtocol
{
    public const int OverheatThresholdC = 70;

    public static AvFrame Parse(string? line)
    {
        var trimmed = (line ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return new AvFrame(
                AvFrameKind.Unknown,
                trimmed,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
                new HashSet<string>(StringComparer.OrdinalIgnoreCase),
                null);
        }

        var tokens = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var prefix = tokens[0].ToUpperInvariant();
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (prefix == "ERR")
        {
            var reason = tokens.Length > 1 ? string.Join(' ', tokens.Skip(1)) : "UNKNOWN_ERROR";
            return new AvFrame(AvFrameKind.Err, trimmed, fields, flags, reason);
        }

        var kind = prefix switch
        {
            "OK" => AvFrameKind.Ok,
            "EVT" => AvFrameKind.Evt,
            _ => AvFrameKind.Unknown
        };

        if (kind == AvFrameKind.Unknown)
        {
            return new AvFrame(AvFrameKind.Unknown, trimmed, fields, flags, null);
        }

        for (var i = 1; i < tokens.Length; i++)
        {
            var token = tokens[i];
            var eqIndex = token.IndexOf('=');
            if (eqIndex > 0 && eqIndex < token.Length - 1)
            {
                var key = token[..eqIndex];
                var value = token[(eqIndex + 1)..];
                fields[key] = value;
            }
            else
            {
                flags.Add(token);
            }
        }

        return new AvFrame(kind, trimmed, fields, flags, null);
    }

    public static bool TryParseTemperature(AvFrame frame, out int celsius)
    {
        celsius = 0;
        var raw = frame.GetField("TEMP");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var normalized = raw.TrimEnd('C', 'c');
        return int.TryParse(normalized, out celsius);
    }
}
