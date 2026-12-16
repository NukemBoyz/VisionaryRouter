using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace VisionaryRouter.Desktop;

// The connection to the routing engine: finding or starting it, signing in, and the HTTP
// calls every page uses.
public sealed partial class RouterWindow
{
    const int DefaultPort = 8088;

    readonly HttpMessageHandler? handler;
    HttpClient http;
    Process? owned;

    HttpClient NewClient(Uri? address)
    {
        var client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = address;
        client.Timeout = TimeSpan.FromMinutes(10);
        return client;
    }

    void SetPort()
    {
        var uri = new Uri($"http://localhost:{(handler is null ? ReadPort() : DefaultPort)}");
        if (http.BaseAddress == uri) return;
        var authorization = http.DefaultRequestHeaders.Authorization;
        http.Dispose();
        http = NewClient(uri);
        http.DefaultRequestHeaders.Authorization = authorization;
    }

    /// <summary>The port the engine last started on, read from its database; 8088 when unknown.</summary>
    static int ReadPort()
    {
        foreach (var root in new[] { Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.LocalApplicationData })
        {
            var file = Path.Combine(Environment.GetFolderPath(root), "VisionaryRouter", "router.db");
            if (!File.Exists(file)) continue;
            try
            {
                using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Mode = SqliteOpenMode.ReadOnly }.ToString());
                db.Open();
                using var command = db.CreateCommand();
                command.CommandText = "SELECT Value FROM Settings WHERE Key='ActiveWebPort'";
                if (int.TryParse(command.ExecuteScalar()?.ToString(), out var port) && port >= 1024 && port <= 65535) return port;
            }
            catch (SqliteException) { }
        }
        return DefaultPort;
    }

    /// <summary>Uses an engine that is already running, or starts the bundled one.</summary>
    async Task Connect()
    {
        if (await Reach(mustBeOurs: true)) return;

        var path = Path.Combine(AppContext.BaseDirectory, "server", "VisionaryRouter.exe");
        if (!File.Exists(path)) throw new IOException("The routing engine is missing from the server folder.");
        owned = Process.Start(new ProcessStartInfo(path, "--Router:OpenBrowserOnStart=false --Router:DesktopOnly=true")
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(path)!
        });
        for (var attempt = 0; attempt < 40; attempt++)
        {
            await Task.Delay(250);
            if (await Reach(mustBeOurs: false)) return;
        }
        throw new IOException($"The routing engine did not start on localhost:{DefaultPort}. Check the port in Settings, then reconnect.");
    }

    /// <summary>
    /// Asks the engine for its status. True when it answered, after asking for the password if
    /// it wants one; false when nothing usable is listening yet.
    /// </summary>
    /// <param name="mustBeOurs">Fail, rather than wait, when another application answers on the port.</param>
    async Task<bool> Reach(bool mustBeOurs)
    {
        try
        {
            SetPort();
            using var response = await http.GetAsync("/api/system/status");
            if (response.StatusCode == HttpStatusCode.Unauthorized) { Login(); return true; }
            if (!response.IsSuccessStatusCode) return false;
            if (!mustBeOurs) return true;
            using var identity = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (!identity.RootElement.TryGetProperty("deviceCount", out _)) throw new IOException("The configured port is used by another application.");
            return true;
        }
        catch (HttpRequestException) { return false; }
    }

    internal void Login()
    {
        var (window, body, footer) = Ui.Dialog(this, "Sign in", 340);
        var hint = Ui.Muted("This routing engine is protected by an administrator password.");
        hint.Margin = new System.Windows.Thickness(0, 0, 0, 10);
        body.Children.Add(hint);
        body.Children.Add(Ui.FieldLabel("Administrator password"));
        var password = new System.Windows.Controls.PasswordBox();
        body.Children.Add(password);
        var signIn = Ui.FooterButton(footer, "Sign in", () =>
        {
            http.DefaultRequestHeaders.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("admin:" + password.Password)));
            window.Close();
        }, "Primary");
        signIn.IsDefault = true;
        window.Loaded += (_, _) => password.Focus();
        Ui.ShowModal(window);
    }

    /// <summary>Reads the device list and redraws when it changed. The timer calls this every few seconds.</summary>
    async Task Refresh()
    {
        if (refreshing || busy) return;
        refreshing = true;
        try
        {
            var next = await http.GetFromJsonAsync<List<Device>>("/api/devices") ?? [];
            var signature = JsonSerializer.Serialize(next);
            if (signature == lastSnapshot && connected) return;
            lastSnapshot = signature;
            if (!connected && status.Text.StartsWith("Connection lost", StringComparison.Ordinal)) SetStatus(null);
            connected = true;
            devices = next;
            foreach (var decoder in devices.Where(d => d.IsDecoder && !string.IsNullOrWhiteSpace(d.AssignedEncoderIp)))
                decoder.AssignedSourceName = devices.FirstOrDefault(e => e.IsEncoder && e.IpAddress == decoder.AssignedEncoderIp)?.Name;
            selected.RemoveWhere(id => !devices.Any(d => d.Id == id && d.Enabled));
            if (!devices.Any(d => d.Id == source && d.Enabled)) source = null;
            Render();
        }
        catch (Exception e)
        {
            connected = false;
            SetStatus("Connection lost: " + e.Message, "Bad");
            Render();
        }
        finally { refreshing = false; }
    }

    /// <summary>Reads the device list and redraws even when nothing seems to have changed.</summary>
    async Task RefreshNow()
    {
        lastSnapshot = "";
        await Refresh();
    }

    /// <summary>
    /// Runs one engine operation with the UI locked. A failure is shown in a dialog, or on the
    /// Route page's status line when <paramref name="quiet"/> is set.
    /// </summary>
    async Task Run(Func<Task> action, bool quiet = false)
    {
        if (busy) return;
        busy = true;
        Render();
        try { await action(); }
        catch (Exception e)
        {
            if (quiet) SetStatus(e.Message, "Bad");
            else Ui.Notice(this, "That did not work", e.Message, "Bad");
        }
        finally
        {
            busy = false;
            await RefreshNow();
            Render();
        }
    }

    async Task<JsonElement> Post(string path, object value)
    {
        using var response = await http.PostAsJsonAsync(path, value);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new Exception(ErrorText(text));
        return JsonSerializer.Deserialize<JsonElement>(text);
    }

    async Task Send(HttpMethod method, string path, object? body = null)
    {
        using var message = new HttpRequestMessage(method, path);
        if (body != null) message.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(message);
        if (!response.IsSuccessStatusCode) throw new Exception(ErrorText(await response.Content.ReadAsStringAsync()));
    }

    /// <summary>The engine's own words for a refused request, when it gave any.</summary>
    static string ErrorText(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                return error.GetString()!;
        }
        catch (JsonException) { }
        return string.IsNullOrWhiteSpace(body) ? "The routing engine refused the request." : body;
    }

    /// <summary>A property of an engine reply as text; null when it is missing or null.</summary>
    static string? Value(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
            ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString()
            : null;

    /// <summary>A whole-number property of an engine reply; 0 when it is missing.</summary>
    static int Count(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.TryGetInt32(out var count) ? count : 0;
}
