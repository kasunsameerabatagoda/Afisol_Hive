using System.Diagnostics;
using HiveP.Api.Hubs;
using HiveP.Application.Interfaces;
using HiveP.BLL.Services;
using HiveP.Domain.Enums;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace HiveP.Api.Controllers;

[ApiController]
[Route("api/v2/chats")]
public sealed class ChatsController : ControllerBase
{
    private readonly ChatBllService _chatBll;
    private readonly IChatStore _store;
    private readonly IJwtTokenService _jwt;
    private readonly IHubContext<ChatHub> _hub;
    private readonly IScopeEnforcer _scopeEnforcer;
    private readonly IHostEnvironment _env;

    public ChatsController(ChatBllService chatBll, IChatStore store, IJwtTokenService jwt, IHubContext<ChatHub> hub, IScopeEnforcer scopeEnforcer, IHostEnvironment env)
    {
        _chatBll = chatBll;
        _store = store;
        _jwt = jwt;
        _hub = hub;
        _scopeEnforcer = scopeEnforcer;
        _env = env;
    }

    private int? CurrentUserId()
    {
        var auth = Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth["Bearer ".Length..].Trim() : "";
        return string.IsNullOrWhiteSpace(token) ? null : _jwt.ValidateToken(token);
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        return Ok(await _chatBll.GetUserChatsAsync(uid.Value, ct));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateChatDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        var chat = await _chatBll.CreateChatAsync(req.Type, req.Name, uid.Value, req.MemberIds, ct);
        return Created($"/api/v2/chats/{chat.Id}", chat);
    }

    [HttpPost("{chatId:int}/messages")]
    public async Task<IActionResult> SendMessage(int chatId, [FromBody] SendMsgDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        var (userMsg, agentReplies) = await _chatBll.SendMessageWithAgentsAsync(chatId, uid.Value, req.Content, req.ReplyToMessageId, req.ForwardedFrom, ct);
        await _hub.Clients.Group($"chat:{chatId}").SendAsync("ReceiveMessage", userMsg, ct);
        var members = await _store.GetChatMembersAsync(chatId, ct);
        foreach (var member in members.Where(m => !m.IsAgent))
        {
            await _hub.Clients.Group($"user:{member.Id}").SendAsync("ReceiveChatMessage", userMsg, ct);
        }
        foreach (var reply in agentReplies)
        {
            await _hub.Clients.Group($"chat:{chatId}").SendAsync("ReceiveMessage", reply, ct);
            foreach (var member in members.Where(m => !m.IsAgent))
            {
                await _hub.Clients.Group($"user:{member.Id}").SendAsync("ReceiveChatMessage", reply, ct);
            }
        }
        return Ok(new { message = userMsg, agentReply = agentReplies.FirstOrDefault(), agentReplies });
    }

    [HttpPost("{chatId:int}/messages/{messageId:int}/star")]
    public async Task<IActionResult> ToggleStar(int chatId, int messageId, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _store.IsMemberAsync(chatId, uid.Value, ct)) return Forbid();
        var starred = await _store.ToggleStarMessageAsync(chatId, messageId, ct);
        if (starred is null) return NotFound();
        return Ok(new { isStarred = starred.Value });
    }

    [HttpPost("{chatId:int}/messages/{messageId:int}/reactions")]
    public async Task<IActionResult> ToggleReaction(int chatId, int messageId, [FromBody] ToggleReactionDto req, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _store.IsMemberAsync(chatId, uid.Value, ct)) return Forbid();
        if (string.IsNullOrWhiteSpace(req.Emoji)) return BadRequest(new { error = "Emoji is required." });

        var reactions = await _store.ToggleReactionAsync(chatId, messageId, uid.Value, req.Emoji, ct);
        if (reactions is null) return NotFound();

        await _hub.Clients.Group($"chat:{chatId}").SendAsync("MessageReactionsUpdated", new { chatId, messageId, reactions }, ct);
        return Ok(new { messageId, reactions });
    }

    [HttpDelete("{chatId:int}/messages/{messageId:int}")]
    public async Task<IActionResult> DeleteMessage(int chatId, int messageId, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!await _store.IsMemberAsync(chatId, uid.Value, ct)) return Forbid();
        var deleted = await _store.DeleteMessageAsync(chatId, messageId, ct);
        if (!deleted) return NotFound();
        return Ok(new { ok = true });
    }

    [HttpPost("{chatId:int}/open-powershell")]
    public async Task<IActionResult> OpenPowerShell(int chatId, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        if (!_env.IsDevelopment())
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "OpenPowerShell is disabled outside Development." });
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required." });
        if (!await _store.IsMemberAsync(chatId, uid.Value, ct)) return Forbid();

        var auth = Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth["Bearer ".Length..].Trim() : "";

        var scriptPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "scripts", "gemini-chat.ps1"));
        if (!System.IO.File.Exists(scriptPath))
            scriptPath = @"d:\AFISOL_HIVEP\AfisolHiveP\scripts\gemini-chat.ps1";
        if (!System.IO.File.Exists(scriptPath))
            return NotFound(new { error = "gemini-chat.ps1 script not found." });

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoExit -ExecutionPolicy Bypass -File \"{scriptPath}\" -ApiBase \"http://localhost:5150\" -ChatId \"{chatId}\"",
            UseShellExecute = false,
            CreateNoWindow = false
        };
        psi.Environment["HIVEP_AUTH_TOKEN"] = token;
        Process.Start(psi);
        return Ok(new { ok = true, scriptPath });
    }

    public sealed record CreateChatDto(ChatType Type, string Name, List<int> MemberIds);
    public sealed record SendMsgDto(string Content, int? ReplyToMessageId = null, string? ForwardedFrom = null);
    public sealed record ToggleReactionDto(string Emoji);
}
