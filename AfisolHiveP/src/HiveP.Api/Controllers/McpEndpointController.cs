using System.Text;
using System.Text.Json;
using HiveP.BLL.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HiveP.Api.Controllers;

/// <summary>
/// Built-in AFISOL Hive MCP Server endpoint (JSON-RPC 2.0 over Streamable HTTP) for A2A &amp; ERP tool access.
/// </summary>
[ApiController]
[Route("mcp")]
[EnableRateLimiting("McpLimiter")]
public sealed class McpEndpointController : ControllerBase
{
    private const int MaxRequestBytes = 65536; // 64 KB

    private readonly McpRuntimeService _runtime;

    public McpEndpointController(McpRuntimeService runtime)
    {
        _runtime = runtime;
    }

    [HttpPost]
    public async Task<IActionResult> HandleJsonRpc(CancellationToken ct)
    {
        if (Request.ContentLength is > MaxRequestBytes)
            return StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = "MCP payload exceeds 64 KB limit." });

        var authHeader = Request.Headers.Authorization.ToString();
        var bearerToken = authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authHeader["Bearer ".Length..].Trim()
            : string.Empty;

        var authContext = await _runtime.AuthenticateMcpBearerAsync(bearerToken, ct);
        if (authContext is null)
            return Unauthorized(new { error = "Invalid, revoked, or expired MCP Bearer token." });

        string rawBody;
        try
        {
            var (tooLarge, bodyText) = await ReadBoundedRequestBodyAsync(Request.Body, MaxRequestBytes, ct);
            if (tooLarge)
                return StatusCode(StatusCodes.Status413PayloadTooLarge, new { error = "MCP payload exceeds 64 KB limit." });
            rawBody = bodyText;
        }
        catch (OperationCanceledException)
        {
            return BadRequest(new { error = "Request body read cancelled." });
        }

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return BadRequest(JsonRpcError(null, -32700, "Parse error: invalid JSON."));
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return BadRequest(JsonRpcError(null, -32600, "Invalid Request: expected JSON object."));

            object? idValue = ExtractRpcId(root);

            if (!root.TryGetProperty("jsonrpc", out var rpcVer) ||
                rpcVer.ValueKind != JsonValueKind.String ||
                !string.Equals(rpcVer.GetString(), "2.0", StringComparison.Ordinal))
            {
                return BadRequest(JsonRpcError(idValue, -32600, "Invalid Request: jsonrpc must be '2.0'."));
            }

            if (!root.TryGetProperty("method", out var methodProp) || methodProp.ValueKind != JsonValueKind.String)
                return BadRequest(JsonRpcError(idValue, -32600, "Invalid Request: method is required."));

            var method = methodProp.GetString()?.Trim() ?? string.Empty;
            root.TryGetProperty("params", out var paramsProp);

            switch (method)
            {
                case "initialize":
                    return Ok(new
                    {
                        jsonrpc = "2.0",
                        id = idValue,
                        result = new
                        {
                            protocolVersion = "2025-03-26",
                            capabilities = new
                            {
                                tools = new { }
                            },
                            serverInfo = new
                            {
                                name = "afisol-hive-mcp",
                                version = "1.0.0"
                            }
                        }
                    });

                case "ping":
                    return Ok(new
                    {
                        jsonrpc = "2.0",
                        id = idValue,
                        result = new { }
                    });

                case "notifications/initialized":
                    return Accepted();

                case "tools/list":
                    return Ok(new
                    {
                        jsonrpc = "2.0",
                        id = idValue,
                        result = new
                        {
                            tools = BuildHiveToolSchemas()
                        }
                    });

                case "tools/call":
                {
                    if (paramsProp.ValueKind != JsonValueKind.Object ||
                        !paramsProp.TryGetProperty("name", out var toolNameProp) ||
                        toolNameProp.ValueKind != JsonValueKind.String)
                    {
                        return BadRequest(JsonRpcError(idValue, -32602, "Invalid params: 'name' is required."));
                    }

                    var toolName = toolNameProp.GetString()?.Trim() ?? string.Empty;
                    JsonElement arguments;
                    if (paramsProp.TryGetProperty("arguments", out var argsProp) && argsProp.ValueKind == JsonValueKind.Object)
                    {
                        arguments = argsProp.Clone();
                    }
                    else
                    {
                        using var emptyArgs = JsonDocument.Parse("{}");
                        arguments = emptyArgs.RootElement.Clone();
                    }

                    var execResult = await _runtime.ExecuteInboundHiveToolAsync(authContext, toolName, arguments, ct);
                    var isError = !execResult.IsAllowed || !execResult.IsSuccess;
                    var text = isError
                        ? (execResult.ErrorMessage ?? execResult.Content)
                        : execResult.Content;

                    return Ok(new
                    {
                        jsonrpc = "2.0",
                        id = idValue,
                        result = new
                        {
                            content = new[]
                            {
                                new { type = "text", text }
                            },
                            isError
                        }
                    });
                }

                default:
                    return Ok(JsonRpcError(idValue, -32601, $"Method not found: {method}"));
            }
        }
    }

    private static async Task<(bool TooLarge, string Body)> ReadBoundedRequestBodyAsync(Stream body, int maxBytes, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[4096];
        int total = 0;
        while (true)
        {
            var read = await body.ReadAsync(buffer, ct);
            if (read <= 0) break;
            total += read;
            if (total > maxBytes)
                return (true, string.Empty);
            ms.Write(buffer, 0, read);
        }
        return (false, Encoding.UTF8.GetString(ms.ToArray()));
    }

    private static object? ExtractRpcId(JsonElement root)
    {
        if (!root.TryGetProperty("id", out var idProp)) return null;
        return idProp.ValueKind switch
        {
            JsonValueKind.Number => idProp.TryGetInt64(out var l) ? l : idProp.GetDouble(),
            JsonValueKind.String => idProp.GetString(),
            _ => null
        };
    }

    private static object JsonRpcError(object? id, int code, string message) => new
    {
        jsonrpc = "2.0",
        id,
        error = new { code, message }
    };

    private static object[] BuildHiveToolSchemas() => new object[]
    {
        new
        {
            name = "hive_list_agents",
            description = "List enabled AFISOL Hive AI agents available for collaboration.",
            inputSchema = new
            {
                type = "object",
                properties = new { }
            }
        },
        new
        {
            name = "hive_send_agent_message",
            description = "Send a message to another AFISOL Hive AI agent (A2A) and receive its reply.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    target_agent_name = new { type = "string", description = "Target enabled AFISOL Hive AI agent name." },
                    message = new { type = "string", description = "Prompt or task message to send to the target agent." }
                },
                required = new[] { "target_agent_name", "message" }
            }
        },
        new
        {
            name = "hive_list_tasks",
            description = "List AFISOL Hive ERP project tasks with optional status or assignee filter.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    status = new { type = "string", description = "Optional workflow status: Open, InProgress, Review, Done." },
                    assignee_name = new { type = "string", description = "Optional assignee display name." }
                }
            }
        },
        new
        {
            name = "hive_create_task",
            description = "Create a new ERP project task in AFISOL Hive.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    title = new { type = "string", description = "Task title." },
                    priority = new { type = "string", description = "Optional priority: Low, Normal, High." },
                    assignee_name = new { type = "string", description = "Optional assignee display name." }
                },
                required = new[] { "title" }
            }
        },
        new
        {
            name = "hive_update_task",
            description = "Update an existing ERP project task status in AFISOL Hive.",
            inputSchema = new
            {
                type = "object",
                properties = new
                {
                    task_id = new { type = "integer", description = "Task ID." },
                    task_title = new { type = "string", description = "Task title substring if task_id is omitted." },
                    status = new { type = "string", description = "New workflow status: Open, InProgress, Review, Done." }
                }
            }
        }
    };
}
