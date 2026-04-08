namespace SimpleXrayClient;

/// <summary>
/// Разбор стандартной share-ссылки vless:// (как в V2RayTun / v2rayNG).
/// </summary>
public sealed class VlessLinkParseResult
{
    public required string Uuid { get; init; }
    public required string Address { get; init; }
    public required int Port { get; init; }
    public string Encryption { get; init; } = "none";
    public string Flow { get; init; } = "";
    public string Security { get; init; } = "none";
    public string Network { get; init; } = "tcp";
    public string Path { get; init; } = "/";
    public string? Host { get; init; }
    public string? Mode { get; init; }
    public string? Sni { get; init; }
    public string? Fingerprint { get; init; }
    public string? PublicKey { get; init; }
    public string? ShortId { get; init; }
    public string? SpiderX { get; init; }
    public string? Remarks { get; init; }

    public static bool TryParse(string raw, out VlessLinkParseResult? result, out string? error)
    {
        result = null;
        error = null;
        raw = raw.Trim();
        if (raw.Length == 0)
        {
            error = "Пустая строка.";
            return false;
        }

        if (!raw.StartsWith("vless://", StringComparison.OrdinalIgnoreCase))
        {
            error = "Ожидается ссылка, начинающаяся с vless://";
            return false;
        }

        var s = raw[8..];
        string? remarks = null;
        var hashIdx = s.IndexOf('#');
        if (hashIdx >= 0)
        {
            remarks = Uri.UnescapeDataString(s[(hashIdx + 1)..]);
            s = s[..hashIdx];
        }

        var qIdx = s.IndexOf('?');
        var query = qIdx >= 0 ? s[(qIdx + 1)..] : "";
        if (qIdx >= 0)
            s = s[..qIdx];

        var at = s.LastIndexOf('@');
        if (at <= 0 || at >= s.Length - 1)
        {
            error = "Неверный формат: ожидается uuid@хост:порт";
            return false;
        }

        var uuid = s[..at];
        if (uuid.Length == 0)
        {
            error = "Пустой UUID.";
            return false;
        }

        var hostPort = s[(at + 1)..];
        if (!TryParseHostPort(hostPort, out var address, out var port, out var hostErr))
        {
            error = hostErr;
            return false;
        }

        var qd = ParseQuery(query);

        string Get(string key) => qd.TryGetValue(key, out var v) ? v : "";

        var security = Get("security");
        if (string.IsNullOrEmpty(security))
            security = "none";

        var net = Get("type");
        if (string.IsNullOrEmpty(net))
            net = "tcp";

        var path = Get("path");
        if (string.IsNullOrEmpty(path))
            path = "/";

        result = new VlessLinkParseResult
        {
            Uuid = uuid,
            Address = address,
            Port = port,
            Encryption = string.IsNullOrEmpty(Get("encryption")) ? "none" : Get("encryption"),
            Flow = Get("flow"),
            Security = security,
            Network = net,
            Path = path,
            Host = NullIfEmpty(Get("host")),
            Mode = NullIfEmpty(Get("mode")),
            Sni = NullIfEmpty(Get("sni")),
            Fingerprint = NullIfEmpty(Get("fp")),
            PublicKey = NullIfEmpty(Get("pbk")),
            ShortId = NullIfEmpty(Get("sid")),
            SpiderX = NullIfEmpty(Get("spx")),
            Remarks = remarks
        };

        return true;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq < 0)
            {
                d[Uri.UnescapeDataString(part)] = "";
                continue;
            }

            var k = Uri.UnescapeDataString(part[..eq]);
            var v = Uri.UnescapeDataString(part[(eq + 1)..]);
            d[k] = v;
        }

        return d;
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s;

    private static bool TryParseHostPort(string hostPort, out string address, out int port, out string? error)
    {
        address = "";
        port = 443;
        error = null;

        hostPort = hostPort.Trim();
        if (hostPort.Length == 0)
        {
            error = "Пустой адрес сервера.";
            return false;
        }

        if (hostPort[0] == '[')
        {
            var close = hostPort.IndexOf(']', 1);
            if (close < 0)
            {
                error = "Неверный IPv6 в адресе.";
                return false;
            }

            address = hostPort[1..close];
            if (close + 1 < hostPort.Length && hostPort[close + 1] == ':')
            {
                var ps = hostPort[(close + 2)..];
                if (!int.TryParse(ps, out port) || port is < 1 or > 65535)
                {
                    error = "Неверный порт.";
                    return false;
                }
            }

            return true;
        }

        var lastColon = hostPort.LastIndexOf(':');
        if (lastColon > 0 && lastColon < hostPort.Length - 1)
        {
            var tail = hostPort[(lastColon + 1)..];
            if (int.TryParse(tail, out var p) && p is >= 1 and <= 65535)
            {
                address = hostPort[..lastColon];
                port = p;
                return true;
            }
        }

        address = hostPort;
        return true;
    }
}
