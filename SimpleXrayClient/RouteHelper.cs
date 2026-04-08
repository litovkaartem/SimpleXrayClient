using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;

namespace SimpleXrayClient;

/// <summary>
/// Статические маршруты Windows для TUN: маршрут до сервера через физический интерфейс
/// и split default (0.0.0.0/1 и 128.0.0.0/1) через адаптер Wintun — см. proxy/tun/README.md в Xray-core.
/// </summary>
internal static class RouteHelper
{
    public static DefaultRouteInfo? GetDefaultIpv4Route()
    {
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -NonInteractive -Command " +
                        "\"$r = Get-NetRoute -DestinationPrefix '0.0.0.0/0' -AddressFamily IPv4 -ErrorAction SilentlyContinue | " +
                        "Sort-Object RouteMetric | Select-Object -First 1; " +
                        "if ($null -eq $r) { exit 1 }; " +
                        "$r.NextHop; $r.InterfaceIndex\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8
        };

        using var p = Process.Start(psi);
        if (p is null)
            return null;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit(15000);
        if (p.ExitCode != 0)
            return null;

        var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2)
            return null;

        if (!IPAddress.TryParse(lines[0].Trim(), out _))
            return null;

        if (!int.TryParse(lines[1].Trim(), out var ifIndex))
            return null;

        return new DefaultRouteInfo(lines[0].Trim(), ifIndex);
    }

    public static int? WaitForXrayTunIndex(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            Thread.Sleep(400);
            var idx = QueryXrayTunIfIndex();
            if (idx.HasValue)
                return idx;
        }

        return null;
    }

    private static int? QueryXrayTunIfIndex()
    {
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -NonInteractive -Command " +
                        "\"$a = @(Get-NetAdapter -ErrorAction SilentlyContinue | " +
                        "Where-Object { $_.InterfaceDescription -like '*Xray*' -or $_.Name -like 'xray*' }); " +
                        "if ($a.Count -lt 1) { exit 1 }; $a[0].ifIndex\"",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8
        };

        using var p = Process.Start(psi);
        if (p is null)
            return null;
        var output = p.StandardOutput.ReadToEnd().Trim();
        p.WaitForExit(15000);
        if (p.ExitCode != 0 || string.IsNullOrEmpty(output))
            return null;

        return int.TryParse(output, out var idx) ? idx : null;
    }

    public static bool TryAddServerRoute(string serverIp, DefaultRouteInfo route)
    {
        return RunRoute(
            $"add {serverIp} mask 255.255.255.255 {route.NextHop} if {route.InterfaceIndex}");
    }

    public static void TryDeleteServerRoute(string serverIp)
    {
        RunRoute($"delete {serverIp}", ignoreErrors: true);
    }

    public static bool TryAddSplitDefaultRoutes(int tunIfIndex)
    {
        if (!RunRoute($"add 0.0.0.0 mask 128.0.0.0 0.0.0.0 if {tunIfIndex}"))
            return false;
        if (!RunRoute($"add 128.0.0.0 mask 128.0.0.0 0.0.0.0 if {tunIfIndex}"))
        {
            RunRoute($"delete 0.0.0.0 mask 128.0.0.0 if {tunIfIndex}", ignoreErrors: true);
            return false;
        }

        return true;
    }

    public static void TryDeleteSplitRoutes(int tunIfIndex)
    {
        RunRoute($"delete 0.0.0.0 mask 128.0.0.0 if {tunIfIndex}", ignoreErrors: true);
        RunRoute($"delete 128.0.0.0 mask 128.0.0.0 if {tunIfIndex}", ignoreErrors: true);
    }

    private static bool RunRoute(string arguments, bool ignoreErrors = false)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "route.exe",
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var p = Process.Start(psi);
        if (p is null)
            return false;
        p.WaitForExit(15000);
        if (p.ExitCode != 0 && !ignoreErrors)
            return false;
        return true;
    }

    public static NetworkInterface? PickPreferredInterface()
    {
        NetworkInterface? best = null;
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up)
                continue;
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;
            var ip = ni.GetIPProperties();
            if (ip.GatewayAddresses.Count == 0)
                continue;
            if (!ip.GatewayAddresses.Any(g => g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork))
                continue;
            best = ni;
            break;
        }

        return best;
    }
}

internal sealed record DefaultRouteInfo(string NextHop, int InterfaceIndex);
