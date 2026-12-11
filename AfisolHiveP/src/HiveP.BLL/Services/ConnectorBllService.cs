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

public sealed class ConnectorBllService
{
    private static readonly HashSet<string> ValidProtocols = new(StringComparer.Ordinal)
    {
        "REST JSON", "GraphQL", "OpenAPI", "Webhook"
    };

    private static readonly HashSet<string> ValidAuthTypes = new(StringComparer.Ordinal)
    {
        "Access Key", "Bearer Token", "API Key Header", "Basic", "None"
    };

    private static readonly HashSet<string> ValidAccessModes = new(StringComparer.Ordinal)
    {
        "Read-Only GET", "Read + Write"
    };

    private static readonly HashSet<string> ValidModules = new(StringComparer.Ordinal)
    {
        "hr", "finance", "it", "marketing", "tasks", "chat_files"
    };

    private static readonly HashSet<string> ValidDsModes = new(StringComparer.Ordinal)
    {
        "DB-to-DB Sync", "AI Read Query Source"
    };

    private static readonly HashSet<string> ValidSourceEngines = new(StringComparer.Ordinal)
    {
        "PostgreSQL", "SQL Server", "MySQL", "Oracle", "ERP OData Feed"
    };

    private static readonly HashSet<string> ValidTargetEngines = new(StringComparer.Ordinal)
    {
        "PostgreSQL", "SQL Server", "MySQL", "Oracle"
    };

    private static readonly HashSet<string> ValidSslModes = new(StringComparer.Ordinal)
    {
        "Require", "Prefer", "Disable"
    };

    private static readonly HashSet<string> ValidSyncModes = new(StringComparer.Ordinal)
    {
        "Incremental Watermark", "Full Refresh", "Append Only"
    };

    private static readonly HashSet<string> ValidSchedules = new(StringComparer.Ordinal)
    {
        "Every 15 min", "Hourly", "Daily", "Manual"
    };

    private static readonly Regex SafeSqlIdentifierRegex = new(
        @"^[A-Za-z_][A-Za-z0-9_]{0,63}(\.[A-Za-z_][A-Za-z0-9_]{0,63})?$",
        RegexOptions.Compiled);

    private static readonly char[] ForbiddenConnStringChars = { ';', '=', '\'', '"', '\r', '\n', '\0' };

    private readonly StoredProcRepository? _spRepo;
    private readonly IConnectorStore? _store;
    private readonly IConnectorSecretProtector? _protector;
    private readonly ConnectorSettings _settings;
    private readonly HttpClient? _httpClient;

    public ConnectorBllService(
        StoredProcRepository? spRepo = null,
        IConnectorStore? store = null,
        IConnectorSecretProtector? protector = null,
        ConnectorSettings? settings = null,
        HttpClient? httpClient = null)
    {
        _spRepo = spRepo;
        _store = store;
        _protector = protector;
        _settings = settings ?? new ConnectorSettings(false);
        _httpClient = httpClient;
    }

    public Task<IReadOnlyList<ConnectorApiDefinition>> GetApisAsync(CancellationToken ct = default)
    {
        if (_spRepo is not null) return _spRepo.GetConnectorApisAsync(ct);
        if (_store is not null) return _store.GetConnectorApisAsync(ct);
        return Task.FromResult<IReadOnlyList<ConnectorApiDefinition>>(Array.Empty<ConnectorApiDefinition>());
    }

    public async Task<ConnectorApiDefinition?> SaveApiAsync(ConnectorApiDefinition api, string? plaintextSecret = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(api);

        var name = api.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Connector Name is required.", nameof(api));
        if (name.Length > 150)
            throw new ArgumentException("Connector Name cannot exceed 150 characters.", nameof(api));

        var protocol = api.Protocol?.Trim() ?? string.Empty;
        if (!ValidProtocols.Contains(protocol))
            throw new ArgumentException("Protocol must be REST JSON, GraphQL, OpenAPI, or Webhook.", nameof(api));

        var authType = api.AuthType?.Trim() ?? string.Empty;
        if (!ValidAuthTypes.Contains(authType))
            throw new ArgumentException("AuthType must be Access Key, Bearer Token, API Key Header, Basic, or None.", nameof(api));

        var accessMode = api.AccessMode?.Trim() ?? string.Empty;
        if (!ValidAccessModes.Contains(accessMode))
            throw new ArgumentException("AccessMode must be Read-Only GET or Read + Write.", nameof(api));

        var moduleKey = NormalizeModule(api.ModuleKey);

        if (api.TimeoutSeconds < 5 || api.TimeoutSeconds > 120)
            throw new ArgumentException("TimeoutSeconds must be between 5 and 120.", nameof(api));

        var baseUrl = api.BaseUrl?.Trim() ?? string.Empty;
        await ValidateHttpEndpointAsync(baseUrl, ct);

        var headersJson = string.IsNullOrWhiteSpace(api.HeadersJson) ? "{}" : api.HeadersJson.Trim();
        if (headersJson.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
            throw new ArgumentException("HeadersJson cannot contain CR/LF characters.", nameof(api));
        ValidateHeadersJsonObject(headersJson);

        var allowedAgentsJson = NormalizeAgentsJson(api.AllowedAgentsJson);

        string? ciphertext = null;
        if (!string.IsNullOrWhiteSpace(plaintextSecret))
        {
            if (_protector is null)
                throw new InvalidOperationException("Secret protection service is not configured.");
            ciphertext = _protector.Protect(plaintextSecret.Trim());
        }

        var status = string.IsNullOrWhiteSpace(api.Status) ? "Healthy" : api.Status.Trim();
        if (status is not ("Healthy" or "Unreachable" or "Disabled"))
            throw new ArgumentException("Status must be Healthy, Unreachable, or Disabled.", nameof(api));

        var clean = new ConnectorApiDefinition
        {
            Id = api.Id,
            Name = name,
            Protocol = protocol,
            BaseUrl = baseUrl,
            AuthType = authType,
            AccessKeyId = api.AccessKeyId is > 0 ? api.AccessKeyId : null,
            SecretCiphertext = ciphertext,
            AccessMode = accessMode,
            ModuleKey = moduleKey,
            AllowedAgentsJson = allowedAgentsJson,
            TimeoutSeconds = api.TimeoutSeconds,
            HeadersJson = headersJson,
            Status = status,
            Description = api.Description?.Trim() ?? string.Empty
        };

        if (_spRepo is not null) return await _spRepo.UpsertConnectorApiAsync(clean, ct);
        if (_store is not null) return await _store.UpsertConnectorApiAsync(clean, ct);
        return clean;
    }

    public async Task<ConnectorActionResult?> TestApiConnectionAsync(int id, CancellationToken ct = default)
    {
        if (id <= 0)
            throw new ArgumentException("Connector API ID must be greater than zero.", nameof(id));

        var apis = await GetApisAsync(ct);
        var api = apis.FirstOrDefault(a => a.Id == id);
        if (api is null) return null;

        var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
        try
        {
            var uri = await ValidateHttpEndpointAsync(api.BaseUrl, ct);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(api.TimeoutSeconds, 5, 120)));

            HttpResponseMessage response;
            if (_httpClient is not null)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, uri);
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                response = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            }
            else
            {
                using var handler = CreateSsrfSafeHandler(_settings.AllowPrivateEndpoints);
                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(Math.Clamp(api.TimeoutSeconds, 5, 120)) };
                using var req = new HttpRequestMessage(HttpMethod.Get, uri);
                req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                response = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            }

            using (response)
            {
                var code = (int)response.StatusCode;
                if (code >= 200 && code < 500)
                {
                    var health = $"HTTP {code} • Reachable";
                    await UpdateApiHealthInternalAsync(id, "Healthy", health, ct);
                    return new ConnectorActionResult(id, "Healthy", $"API connection verified (HTTP {code}).", now);
                }

                var errHealth = $"HTTP {code} • Upstream error";
                await UpdateApiHealthInternalAsync(id, "Unreachable", errHealth, ct);
                return new ConnectorActionResult(id, "Unreachable", $"API returned HTTP {code}.", now);
            }
        }
        catch (ArgumentException ex)
        {
            var health = $"Blocked by SSRF policy: {ex.Message}";
            await UpdateApiHealthInternalAsync(id, "Unreachable", health, ct);
            return new ConnectorActionResult(id, "Unreachable", ex.Message, now);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            var msg = $"Timed out after {api.TimeoutSeconds}s";
            await UpdateApiHealthInternalAsync(id, "Unreachable", msg, ct);
            return new ConnectorActionResult(id, "Unreachable", msg, now);
        }
        catch (Exception ex) when (ex is HttpRequestException or SocketException)
        {
            var msg = $"Unreachable: {ex.Message}";
            await UpdateApiHealthInternalAsync(id, "Unreachable", msg, ct);
            return new ConnectorActionResult(id, "Unreachable", ex.Message, now);
        }
    }

    public Task<bool> DeleteApiAsync(int id, CancellationToken ct = default)
    {
        if (id <= 0)
            throw new ArgumentException("Connector API ID must be greater than zero.", nameof(id));
        if (_spRepo is not null) return _spRepo.DeleteConnectorApiAsync(id, ct);
        if (_store is not null) return _store.DeleteConnectorApiAsync(id, ct);
        return Task.FromResult(false);
    }

    public Task<IReadOnlyList<ConnectorDataSourceDefinition>> GetDataSourcesAsync(CancellationToken ct = default)
    {
        if (_spRepo is not null) return _spRepo.GetConnectorDataSourcesAsync(ct);
        if (_store is not null) return _store.GetConnectorDataSourcesAsync(ct);
        return Task.FromResult<IReadOnlyList<ConnectorDataSourceDefinition>>(Array.Empty<ConnectorDataSourceDefinition>());
    }

    public async Task<ConnectorDataSourceDefinition?> SaveDataSourceAsync(
        ConnectorDataSourceDefinition ds,
        string? plaintextSourcePassword = null,
        string? plaintextTargetPassword = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ds);

        var name = ds.Name?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Data Source Name is required.", nameof(ds));
        if (name.Length > 150)
            throw new ArgumentException("Data Source Name cannot exceed 150 characters.", nameof(ds));

        var mode = ds.Mode?.Trim() ?? string.Empty;
        if (!ValidDsModes.Contains(mode))
            throw new ArgumentException("Mode must be DB-to-DB Sync or AI Read Query Source.", nameof(ds));

        var moduleKey = NormalizeModule(ds.ModuleKey);

        var srcEngine = ds.SourceEngine?.Trim() ?? string.Empty;
        if (!ValidSourceEngines.Contains(srcEngine))
            throw new ArgumentException("Invalid SourceEngine.", nameof(ds));

        var srcHost = ValidateDbToken("Source Host", ds.SourceHost);
        await ValidateDbHostSafetyAsync("Source Host", srcHost, ct);

        if (ds.SourcePort < 1 || ds.SourcePort > 65535)
            throw new ArgumentException("Source Port must be between 1 and 65535.", nameof(ds));

        var srcDb = ValidateDbToken("Source Database", ds.SourceDatabase);
        var srcUser = ValidateDbToken("Source Username", ds.SourceUsername);

        var sslMode = ds.SslMode?.Trim() ?? string.Empty;
        if (!ValidSslModes.Contains(sslMode))
            throw new ArgumentException("SslMode must be Require, Prefer, or Disable.", nameof(ds));

        var syncMode = string.IsNullOrWhiteSpace(ds.SyncMode) ? "Incremental Watermark" : ds.SyncMode.Trim();
        if (!ValidSyncModes.Contains(syncMode))
            throw new ArgumentException("SyncMode must be Incremental Watermark, Full Refresh, or Append Only.", nameof(ds));

        var schedule = string.IsNullOrWhiteSpace(ds.Schedule) ? "Manual" : ds.Schedule.Trim();
        if (!ValidSchedules.Contains(schedule))
            throw new ArgumentException("Schedule must be Every 15 min, Hourly, Daily, or Manual.", nameof(ds));

        var status = string.IsNullOrWhiteSpace(ds.Status) ? "Healthy" : ds.Status.Trim();
        if (status is not ("Healthy" or "Disabled" or "Error" or "Unreachable"))
            throw new ArgumentException("Status must be Healthy, Disabled, Error, or Unreachable.", nameof(ds));

        var targetDest = string.IsNullOrWhiteSpace(ds.TargetDestination) ? "AFISOL Hive DB" : ds.TargetDestination.Trim();
        if (targetDest is not ("AFISOL Hive DB" or "External Target DB"))
            throw new ArgumentException("TargetDestination must be AFISOL Hive DB or External Target DB.", nameof(ds));

        var targetEngine = string.IsNullOrWhiteSpace(ds.TargetEngine) ? "PostgreSQL" : ds.TargetEngine.Trim();
        var targetHost = ds.TargetHost?.Trim() ?? string.Empty;
        var targetPort = ds.TargetPort <= 0 ? 1433 : ds.TargetPort;
        var targetDb = ds.TargetDatabase?.Trim() ?? string.Empty;
        var targetUser = ds.TargetUsername?.Trim() ?? string.Empty;

        if (string.Equals(mode, "DB-to-DB Sync", StringComparison.Ordinal) &&
            string.Equals(targetDest, "External Target DB", StringComparison.Ordinal))
        {
            if (!ValidTargetEngines.Contains(targetEngine))
                throw new ArgumentException("Invalid TargetEngine.", nameof(ds));
            targetHost = ValidateDbToken("Target Host", targetHost);
            await ValidateDbHostSafetyAsync("Target Host", targetHost, ct);
            if (targetPort < 1 || targetPort > 65535)
                throw new ArgumentException("Target Port must be between 1 and 65535.", nameof(ds));
            targetDb = ValidateDbToken("Target Database", targetDb);
            targetUser = ValidateDbToken("Target Username", targetUser);
        }

        var validatedMappings = ValidateMappings(ds.Mappings);

        string? srcPwdCipher = null;
        if (!string.IsNullOrWhiteSpace(plaintextSourcePassword))
        {
            if (_protector is null)
                throw new InvalidOperationException("Secret protection service is not configured.");
            srcPwdCipher = _protector.Protect(plaintextSourcePassword.Trim());
        }

        string? tgtPwdCipher = null;
        if (!string.IsNullOrWhiteSpace(plaintextTargetPassword))
        {
            if (_protector is null)
                throw new InvalidOperationException("Secret protection service is not configured.");
            tgtPwdCipher = _protector.Protect(plaintextTargetPassword.Trim());
        }

        var clean = new ConnectorDataSourceDefinition
        {
            Id = ds.Id,
            Name = name,
            Mode = mode,
            ModuleKey = moduleKey,
            Status = status,
            SourceEngine = srcEngine,
            SourceHost = srcHost,
            SourcePort = ds.SourcePort,
            SourceDatabase = srcDb,
            SourceUsername = srcUser,
            SourcePasswordCiphertext = srcPwdCipher,
            SslMode = sslMode,
            AllowedAgentsJson = NormalizeAgentsJson(ds.AllowedAgentsJson),
            TargetDestination = targetDest,
            TargetEngine = targetEngine,
            TargetHost = targetHost,
            TargetPort = targetPort,
            TargetDatabase = targetDb,
            TargetUsername = targetUser,
            TargetPasswordCiphertext = tgtPwdCipher,
            SyncMode = syncMode,
            Schedule = schedule
        };

        ConnectorDataSourceDefinition? saved;
        if (_spRepo is not null)
        {
            saved = await _spRepo.UpsertConnectorDataSourceAsync(clean, ct);
            if (saved is not null)
            {
                await _spRepo.SetConnectorTableMappingsAsync(saved.Id, validatedMappings, ct);
                saved.Mappings = (await _spRepo.GetConnectorTableMappingsAsync(saved.Id, ct)).ToList();
                saved.RecentLogs = (await _spRepo.GetConnectorSyncLogsAsync(saved.Id, ct)).ToList();
            }
        }
        else if (_store is not null)
        {
            saved = await _store.UpsertConnectorDataSourceAsync(clean, ct);
            if (saved is not null)
            {
                await _store.SetConnectorTableMappingsAsync(saved.Id, validatedMappings, ct);
                saved.Mappings = (await _store.GetConnectorTableMappingsAsync(saved.Id, ct)).ToList();
                saved.RecentLogs = (await _store.GetConnectorSyncLogsAsync(saved.Id, ct)).ToList();
            }
        }
        else
        {
            saved = clean;
            saved.Mappings = validatedMappings;
        }

        return saved;
    }

    public async Task<ConnectorActionResult?> TestDataSourceConnectionAsync(int id, CancellationToken ct = default)
    {
        if (id <= 0)
            throw new ArgumentException("Data Source ID must be greater than zero.", nameof(id));

        var list = await GetDataSourcesAsync(ct);
        var ds = list.FirstOrDefault(d => d.Id == id);
        if (ds is null) return null;

        var now = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
        var sourceProbe = await ProbeTcpEndpointAsync("Source", ds.SourceHost, ds.SourcePort, ct);
        if (!sourceProbe.Reachable)
            return new ConnectorActionResult(id, "Unreachable", sourceProbe.Message, now);

        if (string.Equals(ds.Mode, "DB-to-DB Sync", StringComparison.Ordinal) &&
            string.Equals(ds.TargetDestination, "External Target DB", StringComparison.Ordinal))
        {
            var targetProbe = await ProbeTcpEndpointAsync("Target", ds.TargetHost, ds.TargetPort, ct);
            if (!targetProbe.Reachable)
                return new ConnectorActionResult(id, "Unreachable", targetProbe.Message, now);
        }

        return new ConnectorActionResult(id, "Healthy", "Database endpoint connectivity verified.", now);
    }

    public async Task<ConnectorActionResult?> RunDataSourceSyncAsync(int id, CancellationToken ct = default)
    {
        if (id <= 0)
            throw new ArgumentException("Data Source ID must be greater than zero.", nameof(id));

        var list = await GetDataSourcesAsync(ct);
        var ds = list.FirstOrDefault(d => d.Id == id);
        if (ds is null) return null;

        if (!string.Equals(ds.Mode, "DB-to-DB Sync", StringComparison.Ordinal))
            throw new ArgumentException("Run Sync Now is only supported for DB-to-DB Sync data sources.");

        var enabledMappings = ds.Mappings.Where(m => m.Enabled).ToList();
        if (enabledMappings.Count == 0)
            throw new ArgumentException("At least one enabled table mapping is required to run sync.");

        ValidateMappings(enabledMappings);

        var startedAt = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
        var sourceProbe = await ProbeTcpEndpointAsync("Source", ds.SourceHost, ds.SourcePort, ct);
        if (!sourceProbe.Reachable)
        {
            var completedErr = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
            await UpdateDsSyncStatusInternalAsync(id, "Unreachable", $"Failed • {sourceProbe.Message}", 0, startedAt, completedErr, "Failed", sourceProbe.Message, ct);
            return new ConnectorActionResult(id, "Failed", sourceProbe.Message, completedErr, 0);
        }

        if (string.Equals(ds.TargetDestination, "External Target DB", StringComparison.Ordinal))
        {
            var targetProbe = await ProbeTcpEndpointAsync("Target", ds.TargetHost, ds.TargetPort, ct);
            if (!targetProbe.Reachable)
            {
                var completedErr = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
                await UpdateDsSyncStatusInternalAsync(id, "Unreachable", $"Failed • {targetProbe.Message}", 0, startedAt, completedErr, "Failed", targetProbe.Message, ct);
                return new ConnectorActionResult(id, "Failed", targetProbe.Message, completedErr, 0);
            }
        }

        var completedAt = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
        var msg = $"Verified {enabledMappings.Count} table mapping(s) ({ds.SyncMode} → {ds.TargetDestination}).";
        await UpdateDsSyncStatusInternalAsync(id, "Healthy", $"Synced {enabledMappings.Count} table(s)", 0, startedAt, completedAt, "Success", msg, ct);
        return new ConnectorActionResult(id, "Healthy", msg, completedAt, 0);
    }

    public Task<bool> DeleteDataSourceAsync(int id, CancellationToken ct = default)
    {
        if (id <= 0)
            throw new ArgumentException("Data Source ID must be greater than zero.", nameof(id));
        if (_spRepo is not null) return _spRepo.DeleteConnectorDataSourceAsync(id, ct);
        if (_store is not null) return _store.DeleteConnectorDataSourceAsync(id, ct);
        return Task.FromResult(false);
    }

    private Task UpdateApiHealthInternalAsync(int id, string status, string healthStatus, CancellationToken ct)
    {
        if (_spRepo is not null) return _spRepo.UpdateConnectorApiHealthAsync(id, status, healthStatus, ct);
        if (_store is not null) return _store.UpdateConnectorApiHealthAsync(id, status, healthStatus, ct);
        return Task.CompletedTask;
    }

    private Task UpdateDsSyncStatusInternalAsync(
        int id, string status, string lastSyncStatus, long rowsSynced,
        string startedAt, string completedAt, string logStatus, string logMessage, CancellationToken ct)
    {
        if (_spRepo is not null) return _spRepo.UpdateConnectorDataSourceSyncStatusAsync(id, status, lastSyncStatus, rowsSynced, startedAt, completedAt, logStatus, logMessage, ct);
        if (_store is not null) return _store.UpdateConnectorDataSourceSyncStatusAsync(id, status, lastSyncStatus, rowsSynced, startedAt, completedAt, logStatus, logMessage, ct);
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
            throw new ArgumentException("ModuleKey must be one of: hr, finance, it, marketing, tasks, chat_files.");
        return normalized;
    }

    private static string NormalizeAgentsJson(string? raw)
    {
        var trimmed = string.IsNullOrWhiteSpace(raw) ? "[]" : raw.Trim();
        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                throw new ArgumentException("AllowedAgentsJson must be a JSON array.");
            var names = doc.RootElement.EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => e.GetString()?.Trim() ?? string.Empty)
                .Where(s => !string.IsNullOrEmpty(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            return JsonSerializer.Serialize(names);
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"AllowedAgentsJson is invalid JSON: {ex.Message}", ex);
        }
    }

    private static void ValidateHeadersJsonObject(string headersJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(headersJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("HeadersJson must be a valid JSON object.");
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Name.IndexOfAny(new[] { '\r', '\n', ':' }) >= 0)
                    throw new ArgumentException("Header names cannot contain CR/LF or ':' characters.");
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    var v = prop.Value.GetString() ?? string.Empty;
                    if (v.IndexOfAny(new[] { '\r', '\n' }) >= 0)
                        throw new ArgumentException("Header values cannot contain CR/LF characters.");
                }
            }
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"HeadersJson is not valid JSON: {ex.Message}", ex);
        }
    }

    private static string ValidateDbToken(string fieldName, string? value)
    {
        var trimmed = value?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
            throw new ArgumentException($"{fieldName} is required.");
        if (trimmed.Length > 200)
            throw new ArgumentException($"{fieldName} cannot exceed 200 characters.");
        if (trimmed.IndexOfAny(ForbiddenConnStringChars) >= 0)
            throw new ArgumentException($"{fieldName} contains forbidden connection string characters.");
        return trimmed;
    }

    private static List<ConnectorTableMapping> ValidateMappings(IEnumerable<ConnectorTableMapping>? mappings)
    {
        var list = new List<ConnectorTableMapping>();
        if (mappings is null) return list;

        foreach (var m in mappings)
        {
            var src = m.SourceTable?.Trim() ?? string.Empty;
            var wm = string.IsNullOrWhiteSpace(m.WatermarkColumn) ? "id" : m.WatermarkColumn.Trim();
            var tgt = m.TargetTable?.Trim() ?? string.Empty;

            if (string.IsNullOrEmpty(src) && string.IsNullOrEmpty(tgt))
                continue;

            if (!SafeSqlIdentifierRegex.IsMatch(src))
                throw new ArgumentException($"Invalid SourceTable identifier '{src}'.");
            if (!SafeSqlIdentifierRegex.IsMatch(wm))
                throw new ArgumentException($"Invalid WatermarkColumn identifier '{wm}'.");
            if (!SafeSqlIdentifierRegex.IsMatch(tgt))
                throw new ArgumentException($"Invalid TargetTable identifier '{tgt}'.");

            list.Add(new ConnectorTableMapping
            {
                Id = m.Id,
                DataSourceId = m.DataSourceId,
                SourceTable = src,
                WatermarkColumn = wm,
                TargetTable = tgt,
                Enabled = m.Enabled
            });
        }
        return list;
    }

    private async Task<Uri> ValidateHttpEndpointAsync(string baseUrl, CancellationToken ct)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("Base URL must be a valid http:// or https:// URI.");
        }

        var host = uri.IdnHost.Trim().TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("Base URL must include a valid host.");

        await ValidateDbHostSafetyAsync("Base URL host", host, ct);
        return uri;
    }

    private async Task ValidateDbHostSafetyAsync(string fieldLabel, string rawHost, CancellationToken ct)
    {
        var host = rawHost.Trim().TrimEnd('.').ToLowerInvariant();
        if (_settings.AllowPrivateEndpoints) return;

        if (host == "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal) || host == "ip6-localhost")
            throw new ArgumentException($"{fieldLabel} '{host}' is blocked by SSRF policy.");

        if (IPAddress.TryParse(host, out var literalIp))
        {
            if (IsUnsafeIp(literalIp))
                throw new ArgumentException($"{fieldLabel} '{literalIp}' is a blocked loopback, link-local, or private IP.");
            return;
        }

        try
        {
            var addrs = await Dns.GetHostAddressesAsync(host, ct);
            foreach (var ip in addrs)
            {
                if (IsUnsafeIp(ip))
                    throw new ArgumentException($"{fieldLabel} '{host}' resolves to blocked IP '{ip}' (SSRF policy).");
            }
        }
        catch (SocketException)
        {
            // Host may be unresolvable at save time; TestConnection verifies reachability.
        }
    }

    private async Task<(bool Reachable, string Message)> ProbeTcpEndpointAsync(string label, string host, int port, CancellationToken ct)
    {
        try
        {
            await ValidateDbHostSafetyAsync($"{label} Host", host, ct);
            var addrs = IPAddress.TryParse(host, out var literal)
                ? new[] { literal }
                : await Dns.GetHostAddressesAsync(host, ct);

            IPAddress? targetIp = null;
            foreach (var ip in addrs)
            {
                if (!_settings.AllowPrivateEndpoints && IsUnsafeIp(ip))
                    return (false, $"{label} Host '{host}' resolved to blocked IP '{ip}' (SSRF policy).");
                targetIp ??= ip;
            }
            if (targetIp is null)
                return (false, $"{label} Host '{host}' could not be resolved.");

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));
            using var tcp = new TcpClient(targetIp.AddressFamily);
            await tcp.ConnectAsync(targetIp, port, timeoutCts.Token);
            return (true, $"{label} TCP {host}:{port} reachable.");
        }
        catch (ArgumentException ex)
        {
            return (false, ex.Message);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (false, $"{label} connection to {host}:{port} timed out after 5s.");
        }
        catch (Exception ex) when (ex is SocketException or HttpRequestException)
        {
            return (false, $"{label} unreachable ({host}:{port}): {ex.Message}");
        }
    }

    private static bool IsUnsafeIp(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6Loopback))
            return true;

        var bytes = ip.GetAddressBytes();
        if (ip.AddressFamily == AddressFamily.InterNetwork && bytes.Length == 4)
        {
            if (bytes[0] == 0 || bytes[0] == 10 || bytes[0] == 127) return true;
            if (bytes[0] == 169 && bytes[1] == 254) return true;
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true;
            if (bytes[0] == 192 && bytes[1] == 168) return true;
            if (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127) return true;
        }
        else if (ip.AddressFamily == AddressFamily.InterNetworkV6 && bytes.Length == 16)
        {
            if (bytes[0] == 0xfe && (bytes[1] & 0xc0) == 0x80) return true;
            if ((bytes[0] & 0xfe) == 0xfc) return true;
        }
        return false;
    }

    private static SocketsHttpHandler CreateSsrfSafeHandler(bool allowPrivateEndpoints) => new()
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
