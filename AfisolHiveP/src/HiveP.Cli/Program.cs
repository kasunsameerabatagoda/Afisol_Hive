using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HiveP.Cli;

/// <summary>
/// HiveP terminal client. Uses the same REST API as the web app, so a chat opened here
/// stays in sync with the web chat: messages typed in either place appear in both.
///
///   hivep login [--server http://host:port] [--email you@x.com]
///   hivep chats
///   hivep chat &lt;chatId&gt;
///   hivep logout
/// </summary>
internal static class Program
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        try
        {
            var cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
            return cmd switch
            {
                "login" => await LoginAsync(args),
                "logout" => Logout(),
                "chats" => await ListChatsAsync(),
                "chat" => await ChatAsync(args),
                _ => Help()
            };
        }
        catch (CliException ex)
        {
            WriteColor(ex.Message, ConsoleColor.Red);
            PauseOnLaunchedError();
            return 1;
        }
        catch (HttpRequestException ex)
        {
            WriteColor($"Cannot reach HiveP server: {ex.Message}", ConsoleColor.Red);
            PauseOnLaunchedError();
            return 1;
        }
        catch (Exception ex)
        {
            WriteColor($"Unexpected error: {ex.Message}", ConsoleColor.Red);
            PauseOnLaunchedError();
            return 1;
        }
    }

    private static void PauseOnLaunchedError()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("HIVEP_AUTH_TOKEN")) && !Console.IsInputRedirected)
        {
            Console.WriteLine("Press any key to close...");
            try { Console.ReadKey(true); } catch { }
        }
    }

    private static int Help()
    {
        Console.WriteLine("""
            HiveP CLI - chat from your terminal (synced live with the web chat)

              hivep login [--server <url>] [--email <email>]   Sign in (saved to ~/.hivep/config.json)
              hivep chats                                     List your chats and their IDs
              hivep chat <chatId>                             Open a chat (type to send, /exit to quit)
              hivep logout                                    Remove saved credentials

            Tip: ask the agent in the web chat to "open cli chat" to get the command for that chat.
            """);
        return 0;
    }

    // ---------------- login / logout ----------------

    private static async Task<int> LoginAsync(string[] args)
    {
        var cfg = CliConfig.Load();
        var server = Option(args, "--server") ?? Environment.GetEnvironmentVariable("HIVEP_URL") ?? cfg.Server;
        if (string.IsNullOrWhiteSpace(server))
        {
            Console.Write("HiveP server URL (e.g. http://localhost:55878): ");
            server = Console.ReadLine()?.Trim();
        }
        if (string.IsNullOrWhiteSpace(server)) throw new CliException("Server URL is required.");
        server = server.TrimEnd('/');

        var email = Option(args, "--email");
        if (string.IsNullOrWhiteSpace(email))
        {
            Console.Write("Email: ");
            email = Console.ReadLine()?.Trim();
        }
        Console.Write("Password: ");
        var password = ReadPassword();

        using var http = new HttpClient { BaseAddress = new Uri(server + "/") };
        var resp = await http.PostAsJsonAsync("api/auth/login", new { email, password });
        if (resp.StatusCode == HttpStatusCode.TooManyRequests) throw new CliException("Too many login attempts. Wait a minute and try again.");
        if (!resp.IsSuccessStatusCode) throw new CliException("Login failed: invalid email or password.");

        var body = await resp.Content.ReadFromJsonAsync<LoginResponse>(Json) ?? throw new CliException("Unexpected login response.");
        cfg.Server = server;
        cfg.Token = body.Token;
        cfg.UserId = body.User?.Id ?? 0;
        cfg.DisplayName = body.User?.DisplayName ?? email;
        cfg.Save();
        WriteColor($"Signed in as {cfg.DisplayName} on {server}", ConsoleColor.Green);
        return 0;
    }

    private static int Logout()
    {
        var cfg = CliConfig.Load();
        cfg.Token = null;
        cfg.Save();
        Console.WriteLine("Signed out.");
        return 0;
    }

    // ---------------- chats ----------------

    private static async Task<int> ListChatsAsync()
    {
        var (cfg, http) = Client();
        using (http)
        {
            var chats = await GetAsync<List<JsonElement>>(http, "api/v2/chats") ?? new();
            if (chats.Count == 0) { Console.WriteLine("No chats yet."); return 0; }
            foreach (var c in chats)
            {
                var id = c.TryGetProperty("id", out var i) ? i.ToString() : "?";
                var name = c.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
                Console.WriteLine($"  {id,6}  {(string.IsNullOrWhiteSpace(name) ? "(direct chat)" : name)}");
            }
            Console.WriteLine($"\nOpen one with: hivep chat <id>");
        }
        return 0;
    }

    private static async Task<int> ChatAsync(string[] args)
    {
        if (args.Length < 2 || !int.TryParse(args[1], out var chatId))
            throw new CliException("Usage: hivep chat <chatId>");

        var (cfg, http) = Client();
        using (http)
        {
            var chat = await GetAsync<JsonElement>(http, $"api/chats/{chatId}");
            var chatName = chat.ValueKind == JsonValueKind.Object && chat.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            if (string.IsNullOrWhiteSpace(chatName))
            {
                try
                {
                    var v2Chats = await GetAsync<List<JsonElement>>(http, "api/v2/chats");
                    var matched = v2Chats?.FirstOrDefault(c => c.TryGetProperty("id", out var cid) && cid.TryGetInt32(out var idVal) && idVal == chatId);
                    if (matched is { ValueKind: JsonValueKind.Object } m && m.TryGetProperty("name", out var mn) && mn.ValueKind == JsonValueKind.String)
                        chatName = mn.GetString();
                }
                catch { /* optional projected name lookup */ }
            }

            try
            {
                Console.Title = $"AFISOL HiveP CLI - Chat {chatId}" + (string.IsNullOrWhiteSpace(chatName) ? "" : $" ({chatName})");
            }
            catch { }

            WriteColor($"── HiveP chat {chatId}{(string.IsNullOrWhiteSpace(chatName) ? "" : $" · {chatName}")} ── signed in as {cfg.DisplayName}", ConsoleColor.Cyan);
            WriteColor("Messages sync with the web chat. Type and press Enter to send. /exit to quit.", ConsoleColor.DarkGray);

            var printer = new MessagePrinter(cfg.UserId);
            var history = await GetAsync<List<CliMessage>>(http, $"api/chats/{chatId}/messages?limit=30") ?? new();
            foreach (var m in history) printer.Print(m);

            using var cts = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
            var poller = PollAsync(http, chatId, printer, cts.Token);

            printer.ShowPrompt();
            while (!cts.IsCancellationRequested)
            {
                var line = await Task.Run(Console.ReadLine);
                if (line is null) break;
                line = line.Trim().TrimStart('\uFEFF');
                if (line.Length == 0) { printer.ShowPrompt(); continue; }
                if (line is "/exit" or "/quit") break;
                if (line == "/help") { WriteColor("/exit  quit   ·   anything else is sent to the chat", ConsoleColor.DarkGray); printer.ShowPrompt(); continue; }

                // Hide the raw typed line; the echoed message is printed by the printer.
                if (!Console.IsInputRedirected && Console.CursorTop > 0)
                {
                    try { Console.SetCursorPosition(0, Console.CursorTop - 1); Console.Write(new string(' ', Math.Max(0, Console.WindowWidth - 1))); Console.SetCursorPosition(0, Console.CursorTop); } catch { /* not a real console */ }
                }

                var resp = await http.PostAsJsonAsync($"api/v2/chats/{chatId}/messages", new { content = line }, cts.Token);
                if (resp.IsSuccessStatusCode)
                {
                    var posted = await resp.Content.ReadFromJsonAsync<PostResponse>(Json, cts.Token);
                    if (posted?.Message is not null) printer.Print(posted.Message);
                    if (posted?.AgentReplies is { Count: > 0 })
                    {
                        foreach (var reply in posted.AgentReplies) printer.Print(reply);
                    }
                    else if (posted?.AgentReply is not null)
                    {
                        printer.Print(posted.AgentReply);
                    }
                }
                else
                {
                    WriteColor($"Send failed ({(int)resp.StatusCode}).", ConsoleColor.Red);
                }
                printer.ShowPrompt();
            }

            cts.Cancel();
            try { await poller; } catch (OperationCanceledException) { }
        }
        Console.WriteLine();
        return 0;
    }

    private static async Task PollAsync(HttpClient http, int chatId, MessagePrinter printer, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(1500, ct);
                var fresh = await GetAsync<List<CliMessage>>(http, $"api/chats/{chatId}/messages?after={printer.LastSequence}", ct);
                if (fresh is { Count: > 0 })
                {
                    var printedAny = false;
                    foreach (var m in fresh) printedAny |= printer.Print(m, fromPoll: true);
                    if (printedAny) printer.ShowPrompt();
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { /* transient network error: retry on next tick */ }
        }
    }

    // ---------------- helpers ----------------

    private static (CliConfig cfg, HttpClient http) Client()
    {
        CliConfig cfg;
        var envToken = Environment.GetEnvironmentVariable("HIVEP_AUTH_TOKEN");
        var envServer = Environment.GetEnvironmentVariable("HIVEP_SERVER") ?? Environment.GetEnvironmentVariable("HIVEP_URL");
        if (!string.IsNullOrWhiteSpace(envToken) && !string.IsNullOrWhiteSpace(envServer))
        {
            var (uid, displayName) = ReadJwtUser(envToken);
            cfg = new CliConfig
            {
                Server = envServer.TrimEnd('/'),
                Token = envToken.Trim(),
                UserId = uid,
                DisplayName = displayName
            };
        }
        else
        {
            cfg = CliConfig.Load();
        }

        if (string.IsNullOrWhiteSpace(cfg.Server) || string.IsNullOrWhiteSpace(cfg.Token))
            throw new CliException("Not signed in. Run: hivep login --server <HiveP URL>");
        var http = new HttpClient { BaseAddress = new Uri(cfg.Server.TrimEnd('/') + "/") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cfg.Token);
        return (cfg, http);
    }

    private static (int userId, string displayName) ReadJwtUser(string token)
    {
        try
        {
            var parts = token.Split('.');
            if (parts.Length >= 2)
            {
                var payload = parts[1].Replace('-', '+').Replace('_', '/');
                payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
                var bytes = Convert.FromBase64String(payload);
                using var doc = JsonDocument.Parse(bytes);
                var root = doc.RootElement;
                var uid = root.TryGetProperty("sub", out var subEl) && int.TryParse(subEl.GetString(), out var parsedId) ? parsedId : 0;
                var name = root.TryGetProperty("name", out var nameEl) && nameEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(nameEl.GetString())
                    ? nameEl.GetString()!
                    : "You";
                return (uid, name);
            }
        }
        catch { }
        return (0, "You");
    }

    private static async Task<T?> GetAsync<T>(HttpClient http, string url, CancellationToken ct = default)
    {
        var resp = await http.GetAsync(url, ct);
        if (resp.StatusCode == HttpStatusCode.Unauthorized) throw new CliException("Session expired. Run: hivep login");
        if (resp.StatusCode == HttpStatusCode.Forbidden) throw new CliException("You are not a member of this chat.");
        if (resp.StatusCode == HttpStatusCode.NotFound) throw new CliException("Chat not found.");
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<T>(Json, ct);
    }

    private static string? Option(string[] args, string name)
    {
        var idx = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return idx >= 0 && idx + 1 < args.Length ? args[idx + 1] : null;
    }

    private static string ReadPassword()
    {
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var buf = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace) { if (buf.Length > 0) { buf.Length--; Console.Write("\b \b"); } continue; }
            if (!char.IsControl(key.KeyChar)) { buf.Append(key.KeyChar); Console.Write('*'); }
        }
        Console.WriteLine();
        return buf.ToString();
    }

    internal static readonly object ConsoleLock = new();

    internal static void WriteColor(string text, ConsoleColor color)
    {
        lock (ConsoleLock)
        {
            var prev = Console.ForegroundColor;
            Console.ForegroundColor = color;
            Console.WriteLine(text);
            Console.ForegroundColor = prev;
        }
    }
}

internal sealed class MessagePrinter
{
    private readonly int _myUserId;
    private readonly HashSet<int> _seen = new();
    public long LastSequence { get; private set; }

    public MessagePrinter(int myUserId) => _myUserId = myUserId;

    /// <summary>Prints a message once (dedup by id). Returns true if it was printed.</summary>
    public bool Print(CliMessage m, bool fromPoll = false)
    {
        lock (Program.ConsoleLock)
        {
            if (m.Sequence > LastSequence) LastSequence = m.Sequence;
            if (!_seen.Add(m.Id)) return false;

            if (fromPoll) Console.Write("\r" + new string(' ', 2) + "\r"); // clear "> " prompt
            var prev = Console.ForegroundColor;
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.Write($"[{m.CreatedAt.ToLocalTime():HH:mm}] ");
            Console.ForegroundColor = m.SenderIsAgent ? ConsoleColor.Magenta : m.SenderId == _myUserId ? ConsoleColor.Green : ConsoleColor.Yellow;
            Console.Write(m.SenderId == _myUserId ? "You" : m.SenderName);
            Console.ForegroundColor = prev;
            var content = string.IsNullOrEmpty(m.Content) && m.Attachments is { Count: > 0 } ? "(attachment)" : m.Content;
            // Agent replies are prefixed with their own name ("Gemini: ..."); avoid printing it twice.
            if (m.SenderIsAgent && content.StartsWith(m.SenderName + ":", StringComparison.OrdinalIgnoreCase))
                content = content[(m.SenderName.Length + 1)..].TrimStart();
            Console.WriteLine(": " + content.Replace("\n", "\n    "));
            return true;
        }
    }

    public void ShowPrompt()
    {
        lock (Program.ConsoleLock) Console.Write("> ");
    }
}

internal sealed class CliMessage
{
    public int Id { get; set; }
    public int ChatId { get; set; }
    public int SenderId { get; set; }
    public string SenderName { get; set; } = "";
    public bool SenderIsAgent { get; set; }
    public string Content { get; set; } = "";
    public long Sequence { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<JsonElement>? Attachments { get; set; }
}

internal sealed record PostResponse(CliMessage? Message, CliMessage? AgentReply, List<CliMessage>? AgentReplies);
internal sealed record LoginUser(int Id, string? DisplayName);
internal sealed record LoginResponse(string Token, LoginUser? User);

internal sealed class CliException(string message) : Exception(message);

internal sealed class CliConfig
{
    public string? Server { get; set; }
    public string? Token { get; set; }
    public int UserId { get; set; }
    public string? DisplayName { get; set; }

    private static string Dir => Environment.GetEnvironmentVariable("HIVEP_CONFIG_DIR") is { Length: > 0 } custom
        ? custom
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".hivep");
    private static string FilePath => Path.Combine(Dir, "config.json");

    public static CliConfig Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<CliConfig>(File.ReadAllText(FilePath)) ?? new() : new(); }
        catch { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
