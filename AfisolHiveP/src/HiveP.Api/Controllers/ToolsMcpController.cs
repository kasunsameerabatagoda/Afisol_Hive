using HiveP.Application.Interfaces;
using HiveP.BLL.Services;
using HiveP.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HiveP.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v2/tools-mcp")]
public sealed class ToolsMcpController : ControllerBase
{
    private readonly McpToolBllService _bll;
    private readonly McpRuntimeService _runtime;
    private readonly IScopeEnforcer _scopeEnforcer;
    private readonly IJwtTokenService _jwt;

    public ToolsMcpController(McpToolBllService bll, McpRuntimeService runtime, IScopeEnforcer scopeEnforcer, IJwtTokenService jwt)
    {
        _bll = bll;
        _runtime = runtime;
        _scopeEnforcer = scopeEnforcer;
        _jwt = jwt;
    }

    private int? CurrentUserId()
    {
        var auth = Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth["Bearer ".Length..].Trim() : "";
        return string.IsNullOrWhiteSpace(token) ? null : _jwt.ValidateToken(token);
    }

    [HttpGet("servers")]
    public async Task<IActionResult> GetServers(CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to view MCP servers." });
        return Ok(await _bll.GetServersAsync(ct));
    }

    [HttpPost("servers")]
    public async Task<IActionResult> CreateServer([FromBody] McpServerDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to create MCP servers." });
        try
        {
            var server = MapServerDto(0, req);
            var saved = await _bll.SaveServerAsync(server, ct);
            if (saved is null) return BadRequest(new { error = "Failed to register MCP server." });
            return Created($"/api/v2/tools-mcp/servers/{saved.Id}", saved);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPatch("servers/{id:int}")]
    public async Task<IActionResult> UpdateServer(int id, [FromBody] McpServerDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to update MCP servers." });
        if (id <= 0)
            return BadRequest(new { error = "MCP server ID must be greater than zero." });
        try
        {
            var server = MapServerDto(id, req);
            var saved = await _bll.SaveServerAsync(server, ct);
            return saved is null ? NotFound(new { error = "MCP server not found." }) : Ok(saved);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("servers/{id:int}/test-sync")]
    public async Task<IActionResult> TestAndSyncServer(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to test and sync MCP servers." });
        if (id <= 0)
            return BadRequest(new { error = "MCP server ID must be greater than zero." });
        try
        {
            var result = await _runtime.TestAndSyncServerAsync(id, ct);
            return result is null ? NotFound(new { error = "MCP server not found." }) : Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete("servers/{id:int}")]
    public async Task<IActionResult> DeleteServer(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to delete MCP servers." });
        if (id <= 0)
            return BadRequest(new { error = "MCP server ID must be greater than zero." });
        try
        {
            var deleted = await _bll.DeleteServerAsync(id, ct);
            return deleted ? Ok(new { ok = true }) : NotFound(new { error = "MCP server not found." });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("tools")]
    public async Task<IActionResult> GetTools(CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to view tools catalog." });
        return Ok(await _bll.GetToolsAsync(ct));
    }

    [HttpPost("tools")]
    public async Task<IActionResult> CreateTool([FromBody] McpToolDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to register tools." });
        try
        {
            var tool = MapToolDto(0, req);
            var saved = await _bll.SaveToolAsync(tool, req.AgentIds ?? Array.Empty<int>(), ct);
            if (saved is null) return BadRequest(new { error = "Failed to register tool." });
            return Created($"/api/v2/tools-mcp/tools/{saved.Id}", saved);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPatch("tools/{id:int}")]
    public async Task<IActionResult> UpdateTool(int id, [FromBody] McpToolDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to update tools." });
        if (id <= 0)
            return BadRequest(new { error = "Tool ID must be greater than zero." });
        try
        {
            var tool = MapToolDto(id, req);
            var saved = await _bll.SaveToolAsync(tool, req.AgentIds, ct);
            return saved is null ? NotFound(new { error = "Tool not found." }) : Ok(saved);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpDelete("tools/{id:int}")]
    public async Task<IActionResult> DeleteTool(int id, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to delete tools." });
        if (id <= 0)
            return BadRequest(new { error = "Tool ID must be greater than zero." });
        try
        {
            var deleted = await _bll.DeleteToolAsync(id, ct);
            return deleted ? Ok(new { ok = true }) : NotFound(new { error = "Tool not found." });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    private static McpServerDefinition MapServerDto(int id, McpServerDto req) => new()
    {
        Id = id,
        Name = req.Name ?? string.Empty,
        Transport = req.Transport ?? "Streamable HTTP",
        EndpointOrCommand = req.EndpointOrCommand ?? string.Empty,
        AccessKeyId = req.AccessKeyId,
        DefaultModule = req.DefaultModule ?? "tasks",
        TimeoutSeconds = req.TimeoutSeconds ?? 30,
        Status = req.Status ?? "Disconnected",
        Description = req.Description ?? string.Empty,
        AllowedAgentsCsv = req.AllowedAgentsCsv ?? string.Empty
    };

    private static McpToolDefinition MapToolDto(int id, McpToolDto req) => new()
    {
        Id = id,
        ServerId = req.ServerId,
        ToolName = req.ToolName ?? string.Empty,
        SourceType = req.SourceType ?? "Custom Webhook Tool",
        SourceName = req.SourceName ?? string.Empty,
        ModuleKey = req.ModuleKey ?? "tasks",
        RequiredCapability = req.RequiredCapability ?? "executeTools",
        ApprovalPolicy = req.ApprovalPolicy ?? "Require User Confirmation in Chat",
        InputSchemaJson = req.InputSchemaJson ?? "{}",
        Description = req.Description ?? string.Empty,
        Enabled = req.Enabled ?? true
    };

    public sealed record McpServerDto(
        string? Name,
        string? Transport,
        string? EndpointOrCommand,
        int? AccessKeyId,
        string? DefaultModule,
        int? TimeoutSeconds,
        string? Status,
        string? Description,
        string? AllowedAgentsCsv);

    public sealed record McpToolDto(
        int? ServerId,
        string? ToolName,
        string? SourceType,
        string? SourceName,
        string? ModuleKey,
        string? RequiredCapability,
        string? ApprovalPolicy,
        string? InputSchemaJson,
        string? Description,
        bool? Enabled,
        int[]? AgentIds);
}
