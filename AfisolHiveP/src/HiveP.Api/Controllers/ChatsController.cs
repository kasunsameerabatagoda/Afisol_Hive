using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using HiveP.Api.Hubs;
using HiveP.Application.Interfaces;
using HiveP.BLL.Services;
using HiveP.Domain.Enums;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace HiveP.Api.Controllers;

[ApiController]
[Authorize]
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

        // Only the sender, a chat Owner/Admin, or a global Admin may delete.
        var message = await _store.GetMessageDtoAsync(messageId, ct);
        if (message is null || message.ChatId != chatId) return NotFound();
        if (message.SenderId != uid.Value && !await IsChatModeratorAsync(chatId, uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "You can only delete your own messages." });

        var deleted = await _store.DeleteMessageAsync(chatId, messageId, ct);
        if (!deleted) return NotFound();
        return Ok(new { ok = true });
    }

    private async Task<bool> IsChatModeratorAsync(int chatId, int uid, CancellationToken ct)
    {
        if (await _scopeEnforcer.IsAdminAsync(uid, ct)) return true;
        var chat = await _store.GetChatAsync(chatId, ct);
        var role = chat?.Members.FirstOrDefault(m => m.UserId == uid)?.Role;
        return role is ChatMemberRole.Owner or ChatMemberRole.Admin;
    }

    [HttpPost("{chatId:int}/open-powershell")]
    public async Task<IActionResult> OpenPowerShell(int chatId, CancellationToken ct)
    {
        var uid = CurrentUserId();
        if (uid is null) return Unauthorized();
        var remoteIp = HttpContext.Connection.RemoteIpAddress;
        var localIp = HttpContext.Connection.LocalIpAddress;
        var isProxied = Request.Headers.ContainsKey("X-Forwarded-For") || Request.Headers.ContainsKey("X-Original-URL");
        var isLocalRequest = !isProxied && (remoteIp is null
            || IPAddress.IsLoopback(remoteIp)
            || (localIp is not null && remoteIp.Equals(localIp)));
        // Host-process spawning is never a "dev convenience": it always
        // requires a loopback request AND an Admin account, in every
        // environment. (Previously Development mode skipped both checks.)
        if (!isLocalRequest)
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Opening a local CLI window is only supported on the host machine." });
        if (!await _scopeEnforcer.IsAdminAsync(uid.Value, ct))
            return StatusCode(StatusCodes.Status403Forbidden, new { error = "Admin role required to open a local CLI window." });
        if (!await _store.IsMemberAsync(chatId, uid.Value, ct)) return Forbid();

        var auth = Request.Headers.Authorization.ToString();
        var token = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth["Bearer ".Length..].Trim() : "";
        var apiBase = ResolveApiBase();

        var hivepCandidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "hivep.exe"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "HiveP.Cli", "bin", "Debug", "net10.0", "hivep.exe")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "HiveP.Cli", "bin", "Release", "net10.0", "hivep.exe")),
            @"d:\AFISOL_HIVEP\AfisolHiveP\src\HiveP.Cli\bin\Debug\net10.0\hivep.exe"
        };
        var hivepExe = hivepCandidates.FirstOrDefault(System.IO.File.Exists);

        string? scriptPath = null;
        if (hivepExe is null)
        {
            scriptPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "scripts", "gemini-chat.ps1"));
            if (!System.IO.File.Exists(scriptPath))
                scriptPath = @"d:\AFISOL_HIVEP\AfisolHiveP\scripts\gemini-chat.ps1";
            if (!System.IO.File.Exists(scriptPath))
                return NotFound(new { error = "Neither hivep.exe nor gemini-chat.ps1 was found." });
        }

        if (!OperatingSystem.IsWindows())
            return StatusCode(StatusCodes.Status501NotImplemented, new { error = "Opening a local CLI window is only supported on Windows." });

        var conhostArgs = hivepExe is not null
            ? $"\"{hivepExe}\" chat {chatId}"
            : $"powershell.exe -NoExit -ExecutionPolicy Bypass -File \"{scriptPath}\" -ApiBase \"{apiBase}\" -ChatId \"{chatId}\"";
        var extraEnv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["HIVEP_AUTH_TOKEN"] = token,
            ["HIVEP_SERVER"] = apiBase
        };
        var pid = WindowsConsoleLauncher.LaunchVisible(conhostArgs, extraEnv);
        return Ok(new { ok = true, mode = hivepExe is not null ? "hivep-cli" : "powershell", target = hivepExe ?? scriptPath, apiBase, pid });
    }

    private string ResolveApiBase()
    {
        var addresses = HttpContext.RequestServices.GetService<IServer>()?.Features.Get<IServerAddressesFeature>()?.Addresses;
        if (addresses is { Count: > 0 })
        {
            var raw = addresses.FirstOrDefault(a => a.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) ?? addresses.First();
            raw = raw.Replace("://0.0.0.0", "://localhost", StringComparison.OrdinalIgnoreCase)
                     .Replace("://[::]", "://localhost", StringComparison.OrdinalIgnoreCase)
                     .Replace("://+", "://localhost", StringComparison.OrdinalIgnoreCase)
                     .Replace("://*", "://localhost", StringComparison.OrdinalIgnoreCase);
            return raw.TrimEnd('/');
        }
        return $"{Request.Scheme}://{Request.Host}";
    }

    public sealed record CreateChatDto(ChatType Type, string Name, List<int> MemberIds);
    public sealed record SendMsgDto(string Content, int? ReplyToMessageId = null, string? ForwardedFrom = null);
    public sealed record ToggleReactionDto(string Emoji);

    private static class WindowsConsoleLauncher
    {
        private const uint CreateNewConsole = 0x00000010;
        private const uint CreateUnicodeEnvironment = 0x00000400;
        private const int StartfUseShowWindow = 0x00000001;
        private const short SwShowNormal = 1;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb;
            public string? lpReserved;
            public string? lpDesktop;
            public string? lpTitle;
            public int dwX;
            public int dwY;
            public int dwXSize;
            public int dwYSize;
            public int dwXCountChars;
            public int dwYCountChars;
            public int dwFillAttribute;
            public int dwFlags;
            public short wShowWindow;
            public short cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput;
            public IntPtr hStdOutput;
            public IntPtr hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public int dwProcessId;
            public int dwThreadId;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateProcessW(
            string? lpApplicationName,
            StringBuilder lpCommandLine,
            IntPtr lpProcessAttributes,
            IntPtr lpThreadAttributes,
            bool bInheritHandles,
            uint dwCreationFlags,
            IntPtr lpEnvironment,
            string? lpCurrentDirectory,
            ref STARTUPINFO lpStartupInfo,
            out PROCESS_INFORMATION lpProcessInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        public static int LaunchVisible(string conhostArgs, IReadOnlyDictionary<string, string> extraEnv)
        {
            var envMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
            {
                if (entry.Key is string k && entry.Value is string v)
                    envMap[k] = v;
            }
            foreach (var kv in extraEnv)
                envMap[kv.Key] = kv.Value;

            var sbEnv = new StringBuilder();
            foreach (var kv in envMap)
                sbEnv.Append(kv.Key).Append('=').Append(kv.Value).Append('\0');
            sbEnv.Append('\0');

            var envBytes = Encoding.Unicode.GetBytes(sbEnv.ToString());
            var envPtr = Marshal.AllocHGlobal(envBytes.Length);
            try
            {
                Marshal.Copy(envBytes, 0, envPtr, envBytes.Length);
                var conhostPath = Path.Combine(Environment.SystemDirectory, "conhost.exe");
                var si = new STARTUPINFO
                {
                    cb = Marshal.SizeOf<STARTUPINFO>(),
                    lpDesktop = @"WinSta0\Default",
                    dwFlags = StartfUseShowWindow,
                    wShowWindow = SwShowNormal
                };
                var cmdLine = new StringBuilder($"\"{conhostPath}\" {conhostArgs}");
                if (!CreateProcessW(conhostPath, cmdLine, IntPtr.Zero, IntPtr.Zero, false, CreateNewConsole | CreateUnicodeEnvironment, envPtr, null, ref si, out var pi))
                {
                    si.lpDesktop = null;
                    cmdLine = new StringBuilder($"\"{conhostPath}\" {conhostArgs}");
                    if (!CreateProcessW(conhostPath, cmdLine, IntPtr.Zero, IntPtr.Zero, false, CreateNewConsole | CreateUnicodeEnvironment, envPtr, null, ref si, out pi))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to launch CLI console window.");
                }

                CloseHandle(pi.hThread);
                CloseHandle(pi.hProcess);
                return pi.dwProcessId;
            }
            finally
            {
                Marshal.FreeHGlobal(envPtr);
            }
        }
    }
}
