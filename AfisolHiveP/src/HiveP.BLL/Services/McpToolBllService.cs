using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.DAL.Repositories;
using HiveP.Domain.Entities;

namespace HiveP.BLL.Services;

public sealed class McpToolBllService
{
    private static readonly HashSet<string> ValidTransports = new(StringComparer.Ordinal)
    {
        "Streamable HTTP", "SSE", "Stdio"
    };

    private static readonly HashSet<string> ValidModules = new(StringComparer.Ordinal)
    {
        "hr", "finance", "it", "marketing", "tasks", "chat_files"
    };

    private static readonly HashSet<string> ValidCapabilities = new(StringComparer.Ordinal)
    {
        "read", "create", "update", "executeTools", "accessFiles"
    };

    private static readonly HashSet<string> ValidPolicies = new(StringComparer.Ordinal)
    {
        "Auto-Execute if Scoped", "Require User Confirmation in Chat", "Read-Only Safe"
    };

    private static readonly HashSet<string> StdioExecutableAllowlist = new(StringComparer.OrdinalIgnoreCase)
    {
        "npx", "uvx", "node", "python", "python3"
    };

    private static readonly char[] ForbiddenShellChars =
    {
        ';', '|', '&', '$', '`', '>', '<', '\n', '\r', '\0'
    };

    private static readonly Regex ToolNameRegex = new(@"^[a-zA-Z0-9_\-\.]{1,100}$", RegexOptions.Compiled);

    private readonly StoredProcRepository? _spRepo;
    private readonly IMcpToolStore? _store;
    private readonly ToolsMcpSettings _settings;
    private readonly HttpClient? _httpClient;

    public McpToolBllService(
        StoredProcRepository? spRepo = null,
        IMcpToolStore? store = null,
        ToolsMcpSettings? settings = null,
        HttpClient? httpClient = null)
    {
        _spRepo = spRepo;
        _store = store;
        _settings = settings ?? new ToolsMcpSettings(false);
        _httpClient = httpClient;
    }

    public Task<IReadOnlyList<McpServerDefinition>> GetServersAsync(CancellationToken ct = default)
    {
        if (_spRepo is not null) return _spRepo.GetMcpServersAsync(ct);
        if (_store is not null) return _store.GetMcpServersAsync(ct);
        return Task.FromResult<IReadOnlyList<McpServerDefinition>>(Array.Empty<McpServerDefinition>());
    }

    public async Task<McpServerDefinition?> SaveServerAsync(McpServerDefinition server, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(server);

        var name = server.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Server Name is required.", nameof(server));
        if (name.Length > 150)
            throw new ArgumentException("Server Name cannot exceed 150 characters.", nameof(server));

        var transport = server.Transport?.Trim() ?? string.Empty;
        if (!ValidTransports.Contains(transport))
            throw new ArgumentException("Transport must be Streamable HTTP, SSE, or Stdio.", nameof(server));

        if (server.TimeoutSeconds < 5 || server.TimeoutSeconds > 120)
            throw new ArgumentException("TimeoutSeconds must be between 5 and 120 seconds.", nameof(server));

        var endpoint = server.EndpointOrCommand?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(endpoint))
            throw new ArgumentException("Endpoint URL or Stdio command is required.", nameof(server));

        if (string.Equals(transport, "Stdio", StringComparison.Ordinal))
        {
            ValidateStdioCommand(endpoint);
        }
        else
        {
            await ValidateHttpEndpointAsync(endpoint, resolveDns: true, ct);
        }

        var module = NormalizeModule(server.DefaultModule);
        var status = string.IsNullOrWhiteSpace(server.Status) ? "Disconnected" : server.Status.Trim();
        if (status is not ("Connected" or "Disconnected" or "Disabled"))
            throw new ArgumentException("Status must be Connected, Disconnected, or Disabled.", nameof(server));

        var clean = new McpServerDefinition
        {
            Id = server.Id,
            Name = name,
            Transport = transport,
            EndpointOrCommand = endpoint,
            AccessKeyId = server.AccessKeyId is > 0 ? server.AccessKeyId : null,
            DefaultModule = module,
            TimeoutSeconds = server.TimeoutSeconds,
            Status = status,
            Description = server.Description?.Trim() ?? string.Empty,
            AllowedAgentsCsv = server.AllowedAgentsCsv?.Trim() ?? string.Empty
        };

        if (_spRepo is not null) return await _spRepo.UpsertMcpServerAsync(clean, ct);
        if (_store is not null) return await _store.UpsertMcpServerAsync(clean, ct);
        return clean;
    }

    public async Task<McpServerTestSyncResult?> TestAndSyncServerAsync(int serverId, CancellationToken ct = default)
    {
        if (serverId <= 0)
            throw new ArgumentException("Server ID must be greater than zero.", nameof(serverId));

        var servers = await GetServersAsync(ct);
        var server = servers.FirstOrDefault(s => s.Id == serverId);
        if (server is null) return null;

        var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
        var tools = await GetToolsAsync(ct);
        var discoveredCount = tools.Count(t => t.ServerId == serverId);

        if (string.Equals(server.Transport, "Stdio", StringComparison.Ordinal))
        {
            try
            {
                ValidateStdioCommand(server.EndpointOrCommand);
                var health = "Stdio allowlist verified • Healthy";
                await UpdateServerHealthInternalAsync(serverId, "Connected", health, now, ct);
                return new McpServerTestSyncResult(serverId, "Connected", health, now, "Stdio executable validated safely.", discoveredCount);
            }
            catch (ArgumentException ex)
            {
                var health = $"Validation failed: {ex.Message}";
                await UpdateServerHealthInternalAsync(serverId, "Disconnected", health, now, ct);
                return new McpServerTestSyncResult(serverId, "Disconnected", health, now, ex.Message, discoveredCount);
            }
        }

        try
        {
            var uri = await ValidateHttpEndpointAsync(server.EndpointOrCommand, resolveDns: true, ct);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(server.TimeoutSeconds, 5, 120)));

            HttpResponseMessage response;
            if (_httpClient is not null)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, uri);
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
                response = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            }
            else
            {
                using var handler = CreateSsrfSafeHandler(_settings.AllowPrivateEndpoints);
                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(Math.Clamp(server.TimeoutSeconds, 5, 120)) };
                using var req = new HttpRequestMessage(HttpMethod.Get, uri);
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
                response = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            }

            using (response)
            {
                var statusCode = (int)response.StatusCode;
                if (statusCode >= 200 && statusCode < 500)
                {
                    var health = $"HTTP {statusCode} • Reachable";
                    await UpdateServerHealthInternalAsync(serverId, "Connected", health, now, ct);
                    return new McpServerTestSyncResult(serverId, "Connected", health, now, $"Endpoint responded with HTTP {statusCode}.", discoveredCount);
                }

                var errHealth = $"HTTP {statusCode} • Server error";
                await UpdateServerHealthInternalAsync(serverId, "Disconnected", errHealth, now, ct);
                return new McpServerTestSyncResult(serverId, "Disconnected", errHealth, now, $"Endpoint returned HTTP {statusCode}.", discoveredCount);
            }
        }
        catch (ArgumentException ex)
        {
            var health = $"Blocked by SSRF policy: {ex.Message}";
            await UpdateServerHealthInternalAsync(serverId, "Disconnected", health, now, ct);
            return new McpServerTestSyncResult(serverId, "Disconnected", health, now, ex.Message, discoveredCount);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var health = $"Timed out after {server.TimeoutSeconds}s";
            await UpdateServerHealthInternalAsync(serverId, "Disconnected", health, now, ct);
            return new McpServerTestSyncResult(serverId, "Disconnected", health, now, health, discoveredCount);
        }
        catch (Exception ex) when (ex is HttpRequestException or SocketException)
        {
            var health = $"Unreachable: {ex.Message}";
            await UpdateServerHealthInternalAsync(serverId, "Disconnected", health, now, ct);
            return new McpServerTestSyncResult(serverId, "Disconnected", health, now, ex.Message, discoveredCount);
        }
    }

    public Task<bool> DeleteServerAsync(int id, CancellationToken ct = default)
    {
        if (id <= 0)
            throw new ArgumentException("Server ID must be greater than zero.", nameof(id));
        if (_spRepo is not null) return _spRepo.DeleteMcpServerAsync(id, ct);
        if (_store is not null) return _store.DeleteMcpServerAsync(id, ct);
        return Task.FromResult(false);
    }

    public Task<IReadOnlyList<McpToolDefinition>> GetToolsAsync(CancellationToken ct = default)
    {
        if (_spRepo is not null) return _spRepo.GetMcpToolsAsync(ct);
        if (_store is not null) return _store.GetMcpToolsAsync(ct);
        return Task.FromResult<IReadOnlyList<McpToolDefinition>>(Array.Empty<McpToolDefinition>());
    }

    public async Task<McpToolDefinition?> SaveToolAsync(McpToolDefinition tool, IEnumerable<int>? agentIds = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tool);

        var toolName = tool.ToolName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(toolName) || !ToolNameRegex.IsMatch(toolName))
            throw new ArgumentException("Tool Name must be 1-100 characters using only letters, digits, '_', '-', or '.'.", nameof(tool));

        var moduleKey = NormalizeModule(tool.ModuleKey);
        var cap = tool.RequiredCapability?.Trim() ?? string.Empty;
        if (!ValidCapabilities.Contains(cap))
            throw new ArgumentException("RequiredCapability must be read, create, update, executeTools, or accessFiles.", nameof(tool));

        var policy = tool.ApprovalPolicy?.Trim() ?? string.Empty;
        if (!ValidPolicies.Contains(policy))
            throw new ArgumentException("Invalid ApprovalPolicy.", nameof(tool));

        var schemaJson = string.IsNullOrWhiteSpace(tool.InputSchemaJson) ? "{}" : tool.InputSchemaJson.Trim();
        try
        {
            using var doc = JsonDocument.Parse(schemaJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("InputSchemaJson must be a JSON object.", nameof(tool));
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"InputSchemaJson is not valid JSON: {ex.Message}", nameof(tool), ex);
        }

        var sourceType = string.IsNullOrWhiteSpace(tool.SourceType) ? "Custom Webhook Tool" : tool.SourceType.Trim();
        if (tool.Id > 0)
        {
            var existing = (await GetToolsAsync(ct)).FirstOrDefault(t => t.Id == tool.Id);
            if (existing is null) return null;
            if (existing.IsSystemTool)
            {
                if (!string.Equals(sourceType, "Built-in ERP", StringComparison.Ordinal))
                    throw new ArgumentException("Built-in ERP system tool source type cannot be changed.", nameof(tool));
                toolName = existing.ToolName;
                sourceType = "Built-in ERP";
            }
        }

        var clean = new McpToolDefinition
        {
            Id = tool.Id,
            ServerId = tool.ServerId is > 0 ? tool.ServerId : null,
            ToolName = toolName,
            SourceType = sourceType,
            SourceName = string.IsNullOrWhiteSpace(tool.SourceName) ? sourceType : tool.SourceName.Trim(),
            ModuleKey = moduleKey,
            RequiredCapability = cap,
            ApprovalPolicy = policy,
            InputSchemaJson = schemaJson,
            Description = tool.Description?.Trim() ?? string.Empty,
            Enabled = tool.Enabled
        };

        McpToolDefinition? saved;
        if (_spRepo is not null)
        {
            saved = await _spRepo.UpsertMcpToolAsync(clean, ct);
            if (saved is not null && agentIds is not null)
            {
                await _spRepo.SetToolAgentBindingsAsync(saved.Id, agentIds, ct);
                saved = (await _spRepo.GetMcpToolsAsync(ct)).FirstOrDefault(t => t.Id == saved.Id) ?? saved;
            }
        }
        else if (_store is not null)
        {
            saved = await _store.UpsertMcpToolAsync(clean, ct);
            if (saved is not null && agentIds is not null)
            {
                await _store.SetToolAgentBindingsAsync(saved.Id, agentIds, ct);
                saved = (await _store.GetMcpToolsAsync(ct)).FirstOrDefault(t => t.Id == saved.Id) ?? saved;
            }
        }
        else
        {
            saved = clean;
        }

        return saved;
    }

    public Task<bool> DeleteToolAsync(int id, CancellationToken ct = default)
    {
        if (id <= 0)
            throw new ArgumentException("Tool ID must be greater than zero.", nameof(id));
        if (_spRepo is not null) return _spRepo.DeleteMcpToolAsync(id, ct);
        if (_store is not null) return _store.DeleteMcpToolAsync(id, ct);
        return Task.FromResult(false);
    }

    internal bool AllowPrivateEndpoints => _settings.AllowPrivateEndpoints;

    internal static bool IsValidToolName(string? name)
        => !string.IsNullOrWhiteSpace(name) && ToolNameRegex.IsMatch(name.Trim());

    internal async Task<McpToolDefinition?> UpsertSyncedMcpToolAsync(
        int serverId,
        string sourceName,
        string toolName,
        string description,
        string inputSchemaJson,
        string defaultModule,
        string allowedAgentsCsv,
        CancellationToken ct = default)
    {
        if (!IsValidToolName(toolName))
            throw new ArgumentException("Tool Name must be 1-100 characters using only letters, digits, '_', '-', or '.'.", nameof(toolName));

        var module = NormalizeModule(defaultModule);
        var cleanSchema = string.IsNullOrWhiteSpace(inputSchemaJson) ? "{}" : inputSchemaJson.Trim();

        if (_spRepo is not null)
            return await _spRepo.UpsertSyncedMcpToolAsync(serverId, sourceName, toolName.Trim(), description, cleanSchema, module, allowedAgentsCsv, ct);
        if (_store is not null)
            return await _store.UpsertSyncedMcpToolAsync(serverId, sourceName, toolName.Trim(), description, cleanSchema, module, allowedAgentsCsv, ct);
        return null;
    }

    internal Task UpdateServerHealthInternalAsync(int id, string status, string health, string syncedAt, CancellationToken ct)
    {
        if (_spRepo is not null) return _spRepo.UpdateMcpServerHealthAsync(id, status, health, syncedAt, ct);
        if (_store is not null) return _store.UpdateMcpServerHealthAsync(id, status, health, syncedAt, ct);
        return Task.CompletedTask;
    }

    private static string NormalizeModule(string? raw)
    {
        var key = (raw ?? string.Empty).Trim();
        var normalized = key switch
        {
            "Tasks & Workload" => "tasks",
            "HR Module" => "hr",
            "Finance Module" => "finance",
            "IT Module" => "it",
            "Marketing Module" => "marketing",
            "Chat & Attachments" => "chat_files",
            _ => key
        };
        if (!ValidModules.Contains(normalized))
            throw new ArgumentException("Module must be one of: hr, finance, it, marketing, tasks, chat_files.");
        return normalized;
    }

    private static void ValidateStdioCommand(string command)
    {
        if (command.IndexOfAny(ForbiddenShellChars) >= 0)
            throw new ArgumentException("Stdio command contains forbidden shell metacharacters.");

        var tokens = command.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            throw new ArgumentException("Stdio command executable is required.");

        var exe = Path.GetFileName(tokens[0]);
        if (!StdioExecutableAllowlist.Contains(exe))
            throw new ArgumentException("Stdio executable must be one of the allowlisted runtimes: npx, uvx, node, python, python3.");
    }

    internal async Task<Uri> ValidateHttpEndpointAsync(string endpoint, bool resolveDns, CancellationToken ct)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("Endpoint URL must be a valid http:// or https:// URI.");
        }

        var host = uri.IdnHost.Trim().TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("Endpoint URL must include a valid host.");

        if (!_settings.AllowPrivateEndpoints)
        {
            if (host == "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal) || host == "ip6-localhost")
                throw new ArgumentException($"Unsafe or loopback host '{host}' is blocked by SSRF policy.");

            if (IPAddress.TryParse(host, out var literalIp))
            {
                if (IsUnsafeIp(literalIp))
                    throw new ArgumentException($"Unsafe, loopback, link-local, or private IP '{literalIp}' is blocked by SSRF policy.");
            }
            else if (resolveDns)
            {
                try
                {
                    var addrs = await Dns.GetHostAddressesAsync(host, ct);
                    foreach (var ip in addrs)
                    {
                        if (IsUnsafeIp(ip))
                            throw new ArgumentException($"Host '{host}' resolves to blocked IP '{ip}' (SSRF policy).");
                    }
                }
                catch (SocketException)
                {
                    // Host may be internal DNS not currently resolvable during save; TestAndSync verifies live connectivity.
                }
            }
        }

        return uri;
    }

    private static bool IsUnsafeIp(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6Loopback))
            return true;

        var bytes = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetwork && bytes.Length == 4)
        {
            // 0.0.0.0/8, 10.0.0.0/8, 127.0.0.0/8, 169.254.0.0/16, 172.16.0.0/12, 192.168.0.0/16, 100.64.0.0/10
            if (bytes[0] == 0 || bytes[0] == 10 || bytes[0] == 127) return true;
            if (bytes[0] == 169 && bytes[1] == 254) return true;
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true;
            if (bytes[0] == 192 && bytes[1] == 168) return true;
            if (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127) return true;
        }
        else if (ip.AddressFamily == AddressFamily.InterNetworkV6 && bytes.Length == 16)
        {
            // Link-local fe80::/10 or Unique Local fc00::/7
            if (bytes[0] == 0xfe && (bytes[1] & 0xc0) == 0x80) return true;
            if ((bytes[0] & 0xfe) == 0xfc) return true;
        }

        return false;
    }

    internal static SocketsHttpHandler CreateSsrfSafeHandler(bool allowPrivateEndpoints) => new()
    {
        AllowAutoRedirect = false,
        ConnectCallback = async (context, token) =>
        {
            var host = context.DnsEndPoint.Host;
            var addrs = await Dns.GetHostAddressesAsync(host, token);
            IPAddress? selected = null;
            foreach (var ip in addrs)
            {
                if (!allowPrivateEndpoints && IsUnsafeIp(ip))
                    throw new HttpRequestException($"Blocked SSRF connection to unsafe IP '{ip}'.");
                selected ??= ip;
            }
            if (selected is null)
                throw new SocketException((int)SocketError.HostNotFound);

            var socket = new Socket(selected.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(selected, context.DnsEndPoint.Port, token);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    };
}
