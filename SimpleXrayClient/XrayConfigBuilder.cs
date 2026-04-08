using System.Text.Json;
using System.Text.Json.Nodes;

namespace SimpleXrayClient;

/// <summary>
/// Сборка config.json для Xray: TUN + VLESS из результата парсинга ссылки.
/// </summary>
public static class XrayConfigBuilder
{
    public static string BuildJson(VlessLinkParseResult v, string physicalInterfaceName)
    {
        if (string.Equals(v.Security, "reality", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrEmpty(v.PublicKey))
            throw new InvalidOperationException("Для REALITY в ссылке должен быть параметр pbk (public key).");

        var stream = new JsonObject { ["network"] = v.Network };

        if (string.Equals(v.Network, "xhttp", StringComparison.OrdinalIgnoreCase))
        {
            var xh = new JsonObject { ["path"] = v.Path };
            if (!string.IsNullOrEmpty(v.Mode))
                xh["mode"] = v.Mode!;
            if (!string.IsNullOrEmpty(v.Host))
                xh["host"] = v.Host!;
            stream["xhttpSettings"] = xh;
        }

        var sec = v.Security.ToLowerInvariant();
        stream["security"] = sec;

        if (sec == "reality")
        {
            var rs = new JsonObject
            {
                ["serverName"] = v.Sni ?? "",
                ["publicKey"] = v.PublicKey ?? "",
                ["shortId"] = v.ShortId ?? "",
                ["spiderX"] = string.IsNullOrEmpty(v.SpiderX) ? "/" : v.SpiderX!
            };
            if (!string.IsNullOrEmpty(v.Fingerprint))
                rs["fingerprint"] = v.Fingerprint!;
            stream["realitySettings"] = rs;
        }
        else if (sec == "tls")
        {
            var ts = new JsonObject();
            if (!string.IsNullOrEmpty(v.Sni))
                ts["serverName"] = v.Sni!;
            if (!string.IsNullOrEmpty(v.Fingerprint))
                ts["fingerprint"] = v.Fingerprint!;
            stream["tlsSettings"] = ts;
        }

        var user = new JsonObject
        {
            ["id"] = v.Uuid,
            ["encryption"] = v.Encryption,
            ["flow"] = v.Flow ?? ""
        };

        var vless = new JsonObject
        {
            ["protocol"] = "vless",
            ["settings"] = new JsonObject
            {
                ["vnext"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["address"] = v.Address,
                        ["port"] = v.Port,
                        ["users"] = new JsonArray { user }
                    }
                }
            },
            ["streamSettings"] = stream,
            ["tag"] = "proxy"
        };

        var root = new JsonObject
        {
            ["log"] = new JsonObject { ["loglevel"] = "warning" },
            ["inbounds"] = new JsonArray
            {
                new JsonObject
                {
                    ["port"] = 0,
                    ["protocol"] = "tun",
                    ["settings"] = new JsonObject
                    {
                        ["name"] = "xray0",
                        ["MTU"] = 1492
                    },
                    ["tag"] = "tun-in"
                }
            },
            ["outbounds"] = new JsonArray
            {
                vless,
                new JsonObject
                {
                    ["protocol"] = "freedom",
                    ["tag"] = "direct",
                    ["streamSettings"] = new JsonObject
                    {
                        ["sockopt"] = new JsonObject
                        {
                            ["interface"] = physicalInterfaceName
                        }
                    }
                }
            },
            ["routing"] = new JsonObject
            {
                ["domainStrategy"] = "AsIs",
                ["rules"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["type"] = "field",
                        ["ip"] = new JsonArray { "geoip:private" },
                        ["outboundTag"] = "direct"
                    },
                    new JsonObject
                    {
                        ["type"] = "field",
                        ["network"] = "tcp,udp",
                        ["outboundTag"] = "proxy"
                    }
                }
            }
        };

        return root.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true
        });
    }
}
