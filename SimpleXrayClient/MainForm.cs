using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SimpleXrayClient;

public sealed class MainForm : Form
{
    private readonly Button _toggleButton;
    private readonly Label _statusLabel;
    private readonly Label _hintLabel;
    private readonly Label _linkLabel;
    private readonly TextBox _linkUrl;
    private readonly Label _nicLabel;
    private readonly ComboBox _nicCombo;
    private Process? _xrayProcess;
    private bool _connected;
    private bool _isConnecting;
    private int? _tunIfIndex;
    private string? _serverIp;

    public MainForm()
    {
        Text = "Simple Xray Client (TUN)";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(480, 360);

        _statusLabel = new Label
        {
            AutoSize = false,
            Location = new Point(16, 12),
            Size = new Size(448, 36),
            Text = "Статус: отключено"
        };

        _linkLabel = new Label
        {
            AutoSize = true,
            Location = new Point(16, 52),
            Text = "Строка подключения:"
        };

        _linkUrl = new TextBox
        {
            Location = new Point(16, 72),
            Size = new Size(448, 72),
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true,
            WordWrap = false,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        _nicLabel = new Label
        {
            AutoSize = true,
            Location = new Point(16, 154),
            Text = "Физический интернет (не TUN):"
        };

        _nicCombo = new ComboBox
        {
            Location = new Point(16, 174),
            Size = new Size(448, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        _hintLabel = new Label
        {
            AutoSize = false,
            Location = new Point(16, 208),
            Size = new Size(448, 88),
            Text =
                "Вставьте vless://… из приложения и нажмите «Подключить».\n" +
                "Рядом с программой: xray.exe, wintun.dll, geoip.dat (из архива Xray-windows-64).\n" +
                "Нужен запуск от имени администратора (TUN и маршруты)."
        };

        _toggleButton = new Button
        {
            Location = new Point(16, 304),
            Size = new Size(448, 36),
            Text = "Подключить",
            Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        _toggleButton.Click += async (_, _) => await ToggleAsync();

        Controls.Add(_statusLabel);
        Controls.Add(_linkLabel);
        Controls.Add(_linkUrl);
        Controls.Add(_nicLabel);
        Controls.Add(_nicCombo);
        Controls.Add(_hintLabel);
        Controls.Add(_toggleButton);

        Load += (_, _) => PopulateNicList();

        FormClosing += (_, _) =>
        {
            if (_connected)
                DisconnectInternal();
        };
    }

    private void UpdateUiState()
    {
        _toggleButton.Enabled = !_isConnecting;
        var allowEdit = !_connected && !_isConnecting;
        _linkUrl.Enabled = allowEdit;
        _nicCombo.Enabled = allowEdit;
    }

    private void PopulateNicList()
    {
        _nicCombo.Items.Clear();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces()
                     .Where(n => n.OperationalStatus == OperationalStatus.Up)
                     .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback))
        {
            var gw = ni.GetIPProperties().GatewayAddresses;
            if (gw.All(g => g.Address.AddressFamily != AddressFamily.InterNetwork))
                continue;
            _nicCombo.Items.Add(ni.Name);
        }

        if (_nicCombo.Items.Count == 0)
        {
            _statusLabel.Text = "Статус: не найден активный IPv4-интерфейс с шлюзом.";
            return;
        }

        var preferred = RouteHelper.PickPreferredInterface()?.Name;
        var idx = preferred != null ? _nicCombo.Items.IndexOf(preferred) : 0;
        _nicCombo.SelectedIndex = idx >= 0 ? idx : 0;
    }

    private async Task ToggleAsync()
    {
        if (_connected)
        {
            DisconnectInternal();
            return;
        }

        await ConnectAsync();
    }

    private static async Task<string?> ResolveIpv4ForRouteAsync(string hostOrIp)
    {
        if (IPAddress.TryParse(hostOrIp, out var ip))
        {
            if (ip.AddressFamily == AddressFamily.InterNetwork)
                return ip.ToString();
            return null;
        }

        try
        {
            var addrs = await Dns.GetHostAddressesAsync(hostOrIp).ConfigureAwait(false);
            return addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)?.ToString();
        }
        catch
        {
            return null;
        }
    }

    private async Task ConnectAsync()
    {
        _isConnecting = true;
        UpdateUiState();

        var baseDir = AppContext.BaseDirectory;
        var xrayPath = Path.Combine(baseDir, "xray.exe");
        var configPath = Path.Combine(baseDir, "config.json");

        try
        {
            if (!File.Exists(xrayPath))
            {
                MessageBox.Show(
                    "Не найден xray.exe в папке с программой.\n\n" +
                    "Скачайте Xray-windows-64.zip с релизов Xray-core и распакуйте xray.exe и wintun.dll сюда:\n" + baseDir,
                    "Simple Xray Client",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            if (!File.Exists(Path.Combine(baseDir, "wintun.dll")))
            {
                MessageBox.Show(
                    "Не найден wintun.dll рядом с xray.exe.\n" +
                    "Он входит в архив Xray-windows-64.zip — положите его в ту же папку.",
                    "Simple Xray Client",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            if (!File.Exists(Path.Combine(baseDir, "geoip.dat")))
            {
                MessageBox.Show(
                    "Не найден geoip.dat (нужен для правила geoip:private).\n" +
                    "Возьмите из того же архива Xray-windows-64.",
                    "Simple Xray Client",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            var linkText = _linkUrl.Text.Trim();
            if (string.IsNullOrEmpty(linkText))
            {
                MessageBox.Show("Вставьте строку подключения vless://…", "Simple Xray Client",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!VlessLinkParseResult.TryParse(linkText, out var parsed, out var parseErr) || parsed is null)
            {
                MessageBox.Show("Не удалось разобрать ссылку:\n" + (parseErr ?? "неизвестная ошибка"),
                    "Simple Xray Client", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (_nicCombo.SelectedItem is not string nicName || string.IsNullOrWhiteSpace(nicName))
            {
                MessageBox.Show("Выберите сетевой интерфейс (Wi‑Fi или Ethernet).", "Simple Xray Client",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string jsonForXray;
            try
            {
                jsonForXray = XrayConfigBuilder.BuildJson(parsed, nicName);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось собрать конфиг:\n" + ex.Message, "Simple Xray Client",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            try
            {
                await File.WriteAllTextAsync(configPath, jsonForXray).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Не удалось записать config.json:\n" + ex.Message, "Simple Xray Client",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            _statusLabel.Text = "Статус: определение IPv4 сервера для маршрута…";

            var routeTargetIp = await ResolveIpv4ForRouteAsync(parsed.Address).ConfigureAwait(true);
            if (string.IsNullOrEmpty(routeTargetIp))
            {
                MessageBox.Show(
                    "Не удалось получить IPv4 адрес сервера (нужен для маршрута до VPN).\n" +
                    "Попробуйте ссылку с IP вместо домена или проверьте DNS.",
                    "Simple Xray Client",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            var defRoute = RouteHelper.GetDefaultIpv4Route();
            if (defRoute is null)
            {
                MessageBox.Show(
                    "Не удалось определить шлюз по умолчанию (IPv4). Проверьте подключение к интернету.",
                    "Simple Xray Client",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            if (!RouteHelper.TryAddServerRoute(routeTargetIp, defRoute))
            {
                MessageBox.Show(
                    "Не удалось добавить маршрут до сервера VPN. Запустите программу от имени администратора.",
                    "Simple Xray Client",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = xrayPath,
                    Arguments = $"run -c \"{configPath}\"",
                    WorkingDirectory = baseDir,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
                p.Exited += (_, _) =>
                {
                    if (InvokeRequired)
                        BeginInvoke(OnXrayExited);
                    else
                        OnXrayExited();
                };

                p.Start();
                _xrayProcess = p;
            }
            catch (Exception ex)
            {
                RouteHelper.TryDeleteServerRoute(routeTargetIp);
                MessageBox.Show("Не удалось запустить xray:\n" + ex.Message, "Simple Xray Client",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            _statusLabel.Text = "Статус: ожидание адаптера Xray (Wintun)…";

            int? tunIdx = null;
            await Task.Run(() =>
            {
                tunIdx = RouteHelper.WaitForXrayTunIndex(TimeSpan.FromSeconds(25));
            }).ConfigureAwait(true);

            if (tunIdx is null)
            {
                TryKillXray();
                RouteHelper.TryDeleteServerRoute(routeTargetIp);
                MessageBox.Show(
                    "Не появился сетевой адаптер Xray/Wintun за отведённое время.\n" +
                    "Проверьте wintun.dll и версию xray (нужна поддержка TUN).",
                    "Simple Xray Client",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            if (!RouteHelper.TryAddSplitDefaultRoutes(tunIdx.Value))
            {
                TryKillXray();
                RouteHelper.TryDeleteServerRoute(routeTargetIp);
                MessageBox.Show(
                    "Не удалось добавить split-маршруты (0.0.0.0/1 и 128.0.0.0/1). Нужны права администратора.",
                    "Simple Xray Client",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            _connected = true;
            _tunIfIndex = tunIdx;
            _serverIp = routeTargetIp;
            _statusLabel.Text = "Статус: подключено (TUN + маршруты)";
            _toggleButton.Text = "Отключить";
        }
        finally
        {
            _isConnecting = false;
            UpdateUiState();
        }
    }

    private void OnXrayExited()
    {
        _connected = false;
        _xrayProcess?.Dispose();
        _xrayProcess = null;
        if (_tunIfIndex is { } idx)
            RouteHelper.TryDeleteSplitRoutes(idx);
        if (!string.IsNullOrEmpty(_serverIp))
            RouteHelper.TryDeleteServerRoute(_serverIp);
        _tunIfIndex = null;
        _serverIp = null;
        _statusLabel.Text = "Статус: отключено (xray завершился)";
        _toggleButton.Text = "Подключить";
        UpdateUiState();
    }

    private void DisconnectInternal()
    {
        if (_tunIfIndex is { } idx)
            RouteHelper.TryDeleteSplitRoutes(idx);

        TryKillXray();

        if (!string.IsNullOrEmpty(_serverIp))
            RouteHelper.TryDeleteServerRoute(_serverIp);

        _connected = false;
        _tunIfIndex = null;
        _serverIp = null;
        _statusLabel.Text = "Статус: отключено";
        _toggleButton.Text = "Подключить";
        UpdateUiState();
    }

    private void TryKillXray()
    {
        try
        {
            if (_xrayProcess is { HasExited: false })
            {
                _xrayProcess.Kill(entireProcessTree: true);
                _xrayProcess.Dispose();
            }
        }
        catch
        {
            /* ignore */
        }
        finally
        {
            _xrayProcess = null;
        }
    }
}
