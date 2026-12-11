using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using HiveP.Api.Auth;
using HiveP.Api.Hubs;
using HiveP.Application.DTOs;
using HiveP.Application.Interfaces;
using HiveP.BLL.Services;
using HiveP.DAL.Repositories;
using HiveP.Domain.Entities;
using HiveP.Domain.Enums;
using HiveP.Infrastructure.AI;
using HiveP.Infrastructure.Auth;
using HiveP.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddCors(opt => opt.AddDefaultPolicy(p =>
    p.WithOrigins("http://localhost:5173", "http://localhost:3000", "http://192.168.0.40:5150", "http://192.168.0.40")
     .AllowAnyHeader()
     .AllowAnyMethod()
     .AllowCredentials()));
builder.Services.AddAuthentication("HiveJwt")
    .AddScheme<AuthenticationSchemeOptions, HiveJwtAuthHandler>("HiveJwt", _ => { });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(opt =>
{
    opt.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    opt.AddPolicy("SensitiveLimiter", httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var key = $"{ip}:{httpContext.Request.Path}";
        return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
    opt.AddPolicy("McpLimiter", httpContext =>
    {
        var ip = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 60,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    });
});
builder.Services.AddSignalR();

var useSqlServer = builder.Configuration.GetValue<bool>("UseSqlServer");
var usePostgres = builder.Configuration.GetValue<bool>("UsePostgres");
if (useSqlServer || usePostgres)
{
    var conn = builder.Configuration.GetConnectionString("DefaultConnection");
    if (string.IsNullOrWhiteSpace(conn))
        conn = Environment.GetEnvironmentVariable("HIVEP_DB_CONNECTION");
    if (string.IsNullOrWhiteSpace(conn))
        throw new InvalidOperationException("Database connection string must be configured via ConnectionStrings:DefaultConnection or HIVEP_DB_CONNECTION.");

    builder.Services.AddDbContext<HivePDbContext>(opt =>
    {
        if (useSqlServer) opt.UseSqlServer(conn);
        else opt.UseNpgsql(conn);
    });
    builder.Services.AddSingleton(_ => new StoredProcRepository(conn, useSqlServer));
    builder.Services.AddSingleton(_ => new PermissionDalRepository(conn, useSqlServer));
    builder.Services.AddScoped<PostgresChatStore>();
    builder.Services.AddScoped<IChatStore>(sp => sp.GetRequiredService<PostgresChatStore>());
    builder.Services.AddScoped<ITaskStore>(sp => sp.GetRequiredService<PostgresChatStore>());
    builder.Services.AddScoped<IAgentStore>(sp => sp.GetRequiredService<PostgresChatStore>());
    builder.Services.AddScoped<IAccessKeyStore>(sp => sp.GetRequiredService<PostgresChatStore>());
}
else
{
    builder.Services.AddSingleton<InMemoryChatStore>();
    builder.Services.AddSingleton<IChatStore>(sp => sp.GetRequiredService<InMemoryChatStore>());
    builder.Services.AddSingleton<ITaskStore>(sp => sp.GetRequiredService<InMemoryChatStore>());
    builder.Services.AddSingleton<IAgentStore>(sp => sp.GetRequiredService<InMemoryChatStore>());
    builder.Services.AddSingleton<IAccessKeyStore>(sp => sp.GetRequiredService<InMemoryChatStore>());
    builder.Services.AddSingleton<IMcpToolStore>(sp => sp.GetRequiredService<InMemoryChatStore>());
    builder.Services.AddSingleton<IConnectorStore>(sp => sp.GetRequiredService<InMemoryChatStore>());
}

var jwtSecret = builder.Configuration["Jwt:Secret"] ?? Environment.GetEnvironmentVariable("HIVEP_JWT_SECRET");
if (string.IsNullOrWhiteSpace(jwtSecret) || Encoding.UTF8.GetByteCount(jwtSecret) < 32)
{
    if (!builder.Environment.IsDevelopment())
        throw new InvalidOperationException("HIVEP_JWT_SECRET (at least 32 bytes) must be set outside Development.");
    jwtSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
}
builder.Services.AddSingleton<IJwtTokenService>(_ => new JwtTokenService(jwtSecret));
builder.Services.AddSingleton<PasswordHasherService>();
builder.Services.AddScoped<PermissionBllService>();
builder.Services.AddScoped<IScopeEnforcer>(sp => new ScopeEnforcer(
    sp.GetRequiredService<PermissionBllService>(),
    sp.GetService<PermissionDalRepository>(),
    sp.GetService<McpToolBllService>(),
    // The permissive InMemory baseline is Development-demo only; any real
    // deployment without a permission DAL fails closed (default-deny).
    allowInMemoryBaseline: builder.Environment.IsDevelopment() && !(useSqlServer || usePostgres)));
builder.Services.AddScoped<IRealtimeNotifier, SignalRRealtimeNotifier>();
builder.Services.AddScoped<BobAgentService>();
builder.Services.AddScoped<IAgentService>(sp => sp.GetRequiredService<BobAgentService>());
builder.Services.AddScoped<IAgentService, GeminiAgentService>();
builder.Services.AddScoped<ChatBllService>();
builder.Services.AddScoped<TaskBllService>();
builder.Services.AddScoped<AgentBllService>();
builder.Services.AddScoped<AccessKeyBllService>();
builder.Services.AddSingleton(new ToolsMcpSettings(builder.Configuration.GetValue<bool>("ToolsMcp:AllowPrivateEndpoints")));
builder.Services.AddScoped<McpToolBllService>();
builder.Services.AddScoped<McpRuntimeService>();
builder.Services.AddScoped<IMcpRuntimeService>(sp => sp.GetRequiredService<McpRuntimeService>());
builder.Services.AddDataProtection();
builder.Services.AddSingleton<IConnectorSecretProtector, DataProtectionConnectorSecretProtector>();
builder.Services.AddSingleton<IAccessKeySecretProtector, AesAccessKeySecretProtector>();
builder.Services.AddSingleton(new ConnectorSettings(builder.Configuration.GetValue<bool>("Connectors:AllowPrivateEndpoints")));
builder.Services.AddScoped<ConnectorBllService>();

var app = builder.Build();

// Security headers (applied to every response, including static files).
app.Use(async (ctx, next) =>
{
    var headers = ctx.Response.Headers;
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    headers["Content-Security-Policy"] =
        "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com; img-src 'self' data: blob:; " +
        "connect-src 'self' ws: wss:; frame-ancestors 'none'; base-uri 'self'";
    await next();
});
app.UseCors();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapControllers();

static int? ResolveUserId(HttpContext ctx, IJwtTokenService jwt)
{
    var auth = ctx.Request.Headers.Authorization.ToString();
    var token = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
        ? auth["Bearer ".Length..].Trim()
        : (ctx.Request.Path.StartsWithSegments("/hubs") ? (ctx.Request.Cookies["hivep_hub_token"] ?? "") : "");
    return string.IsNullOrWhiteSpace(token) ? null : jwt.ValidateToken(token);
}

// Chat moderation (delete messages / clear history / add members / delete chat)
// requires the chat Owner/Admin role or a global Admin — plain membership is not enough.
static async Task<bool> CanModerateChatAsync(IChatStore store, IScopeEnforcer enforcer, int chatId, int uid)
{
    if (await enforcer.IsAdminAsync(uid)) return true;
    var chat = await store.GetChatAsync(chatId);
    var role = chat?.Members.FirstOrDefault(m => m.UserId == uid)?.Role;
    return role is ChatMemberRole.Owner or ChatMemberRole.Admin;
}

static void AppendHubAuthCookie(HttpContext ctx, string token)
{
    ctx.Response.Cookies.Append("hivep_hub_token", token, new CookieOptions
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Secure = ctx.Request.IsHttps,
        Path = "/",
        IsEssential = true,
        MaxAge = TimeSpan.FromHours(12)
    });
}

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "AFISOL.HiveP.Api", storage = useSqlServer ? "SQLServer" : usePostgres ? "PostgreSQL" : "InMemory" }));

if (useSqlServer || usePostgres)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<HivePDbContext>();
    await db.Database.CanConnectAsync();
    var pgStore = scope.ServiceProvider.GetRequiredService<PostgresChatStore>();
    await pgStore.SeedDefaultsAsync();
    // Dev-only convenience: never seed a shared password outside Development.
    var seedPwd = builder.Environment.IsDevelopment()
        ? Environment.GetEnvironmentVariable("HIVEP_SEED_DEV_PASSWORD")
        : null;
    if (!string.IsNullOrWhiteSpace(seedPwd))
    {
        var permBll = scope.ServiceProvider.GetRequiredService<PermissionBllService>();
        await permBll.EnsureDefaultPasswordsAsync(seedPwd);
    }
}

// Auth (E1, E2: password-verified login & forced Developer role on registration)
app.MapPost("/api/auth/register", async (RegisterRequest req, HttpContext ctx, PermissionBllService permBll, IJwtTokenService jwt) =>
{
    if (!usePostgres && !useSqlServer) return Results.BadRequest(new { error = "Registration requires SQL Server or PostgreSQL mode." });
    try
    {
        var user = await permBll.RegisterDeveloperAsync(req.Username, req.DisplayName, req.Email, req.Password ?? string.Empty);
        if (user is null) return Results.Conflict(new { error = "Email already exists." });
        var token = jwt.IssueToken(user);
        AppendHubAuthCookie(ctx, token);
        return Results.Created($"/api/users/{user.Id}", new { token, user });
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
}).RequireRateLimiting("SensitiveLimiter");

app.MapPost("/api/auth/login", async (LoginRequest req, HttpContext ctx, PermissionBllService permBll, IJwtTokenService jwt) =>
{
    var user = await permBll.AuthenticateUserAsync(req.Email, req.Password ?? string.Empty);
    if (user is null) return Results.Unauthorized();
    var token = jwt.IssueToken(user);
    AppendHubAuthCookie(ctx, token);
    return Results.Ok(new { token, user });
}).RequireRateLimiting("SensitiveLimiter");

app.MapPost("/api/auth/hub-cookie", (HttpContext ctx, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    var raw = ctx.Request.Headers.Authorization.ToString();
    var token = raw.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? raw["Bearer ".Length..].Trim() : "";
    if (string.IsNullOrWhiteSpace(token)) return Results.Unauthorized();
    AppendHubAuthCookie(ctx, token);
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/auth/logout", (HttpContext ctx, IJwtTokenService jwt) =>
{
    // Revoke the presented bearer token server-side (it is otherwise valid
    // until its 12h exp even after "logout"), then drop the hub cookie.
    var auth = ctx.Request.Headers.Authorization.ToString();
    if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        jwt.RevokeToken(auth["Bearer ".Length..].Trim());
    jwt.RevokeToken(ctx.Request.Cookies["hivep_hub_token"] ?? string.Empty);
    ctx.Response.Cookies.Delete("hivep_hub_token", new CookieOptions { Path = "/" });
    return Results.Ok(new { ok = true });
});

// Users search (E13: minimal directory; hide emails from non-admins except self)
app.MapGet("/api/users/search", async (string? q, HttpContext ctx, IChatStore store, IScopeEnforcer enforcer, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    var isAdmin = await enforcer.IsAdminAsync(uid.Value);
    var users = await store.SearchUsersAsync(q ?? string.Empty);
    var projected = users.Select(u => new
    {
        u.Id,
        u.Username,
        u.DisplayName,
        Email = (isAdmin || u.Id == uid.Value || u.IsAgent) ? u.Email : string.Empty,
        u.Status,
        u.Role,
        u.IsAgent,
        u.AgentKind
    });
    return Results.Ok(projected);
});

// Chats
app.MapGet("/api/chats", async (HttpContext ctx, IChatStore store, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    return Results.Ok(await store.GetUserChatsAsync(uid.Value));
});

app.MapPost("/api/chats", async (CreateChatRequest req, HttpContext ctx, IChatStore store, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    var chat = await store.CreateChatAsync(req.Type, req.Name, uid.Value, req.MemberIds);
    return Results.Created($"/api/chats/{chat.Id}", chat);
});

app.MapGet("/api/chats/{id:int}", async (int id, HttpContext ctx, IChatStore store, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    if (!await store.IsMemberAsync(id, uid.Value)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    var chat = await store.GetChatAsync(id);
    return chat is null ? Results.NotFound() : Results.Ok(chat);
});

app.MapPost("/api/chats/{id:int}/members", async (int id, AddMemberRequest req, HttpContext ctx, IChatStore store, IScopeEnforcer enforcer, IJwtTokenService jwt, IHubContext<ChatHub> hub) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    if (!await store.IsMemberAsync(id, uid.Value)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (!await CanModerateChatAsync(store, enforcer, id, uid.Value))
        return Results.Json(new { error = "Only the chat owner/admin can add members." }, statusCode: StatusCodes.Status403Forbidden);
    if (await store.GetUserAsync(req.UserId) is null)
        return Results.BadRequest(new { error = $"User {req.UserId} does not exist." });
    await store.AddMemberAsync(id, req.UserId);
    await hub.Clients.Group($"chat:{id}").SendAsync("MemberChanged", new { chatId = id, userId = req.UserId, action = "Added" });
    return Results.Ok(new { ok = true });
});

app.MapGet("/api/chats/{id:int}/messages", async (int id, long? before, long? after, int? limit, HttpContext ctx, IChatStore store, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    if (!await store.IsMemberAsync(id, uid.Value)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    // ?after=<sequence> returns only newer messages (used by the HiveP CLI to stay in sync with the web chat)
    if (after.HasValue) return Results.Ok(await store.GetMessagesAfterSequenceAsync(id, after.Value));
    return Results.Ok(await store.GetMessagesAsync(id, before, limit ?? 50));
});

app.MapDelete("/api/chats/{id:int}/messages", async (int id, HttpContext ctx, IChatStore store, IScopeEnforcer enforcer, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    if (!await store.IsMemberAsync(id, uid.Value)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (!await CanModerateChatAsync(store, enforcer, id, uid.Value))
        return Results.Json(new { error = "Only the chat owner/admin can clear chat history." }, statusCode: StatusCodes.Status403Forbidden);
    await store.ClearChatMessagesAsync(id);
    return Results.Ok(new { ok = true });
});

app.MapDelete("/api/chats/{id:int}", async (int id, HttpContext ctx, IChatStore store, IScopeEnforcer enforcer, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    var existing = await store.GetChatAsync(id);
    if (existing is null) return Results.Ok(new { ok = true });
    if (!await store.IsMemberAsync(id, uid.Value)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (!await CanModerateChatAsync(store, enforcer, id, uid.Value))
        return Results.Json(new { error = "Only the chat owner/admin can delete this chat." }, statusCode: StatusCodes.Status403Forbidden);
    await store.DeleteChatAsync(id);
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/chats/{id:int}/messages", async (int id, PostMessageRequest req, HttpContext ctx, IChatStore store, IScopeEnforcer enforcer, IEnumerable<IAgentService> agentServices, IJwtTokenService jwt, IHubContext<ChatHub> hub) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    if (!await store.IsMemberAsync(id, uid.Value)) return Results.StatusCode(StatusCodes.Status403Forbidden);

    int? safeReplyToId = req.ReplyToMessageId;
    if (safeReplyToId.HasValue)
    {
        var parent = await store.GetMessageDtoAsync(safeReplyToId.Value);
        if (parent is null || parent.ChatId != id)
            safeReplyToId = null;
    }

    var msg = await store.AddMessageAsync(id, uid.Value, req.Content, safeReplyToId);
    var dto = (await store.GetMessageDtoAsync(msg.Id))!;
    await hub.Clients.Group($"chat:{id}").SendAsync("ReceiveMessage", dto);

    var members = await store.GetChatMembersAsync(id);
    var agentUser = members.FirstOrDefault(m => m.IsAgent && m.AgentKind == AgentKind.Gemini)
        ?? members.FirstOrDefault(m => m.IsAgent);
    MessageDto? agentDto = null;
    if (agentUser is not null)
    {
        var kind = agentUser.AgentKind ?? AgentKind.Bob;
        var agentService = agentServices.FirstOrDefault(s => s.Kind == kind) ?? agentServices.First(s => s.Kind == AgentKind.Bob);

        var scopeCheck = await enforcer.EnforceAgentPromptAsync(uid.Value, agentUser.DisplayName, req.Content);
        string replyText;
        if (!scopeCheck.IsAllowed)
        {
            replyText = $"{agentUser.DisplayName}: {scopeCheck.BlockedResponse}";
        }
        else
        {
            var recent = await store.GetMessagesAsync(id, limit: 20);
            var agentReply = await agentService.ReplyAsync(new AgentContext(id, msg.Id, req.Content, recent, safeReplyToId, uid.Value, dto.SenderName, agentUser.Id, agentUser.DisplayName, kind, uid.Value));
            replyText = agentReply.Content;
        }

        var agentMsg = await store.AddMessageAsync(id, agentUser.Id, replyText, safeReplyToId ?? msg.Id);
        agentDto = (await store.GetMessageDtoAsync(agentMsg.Id))!;
        await hub.Clients.Group($"chat:{id}").SendAsync("ReceiveMessage", agentDto);
    }

    return Results.Ok(new { message = dto, agentReply = agentDto });
});

app.MapGet("/api/attachments/{attachmentId:int}", async (int attachmentId, HttpContext ctx, IChatStore store, IScopeEnforcer enforcer, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();

    var chatId = await store.GetChatIdForAttachmentAsync(attachmentId);
    if (chatId is null) return Results.NotFound();
    if (!await store.IsMemberAsync(chatId.Value, uid.Value)) return Results.StatusCode(StatusCodes.Status403Forbidden);

    var att = await store.GetAttachmentAsync(attachmentId);
    if (att is null || !File.Exists(att.StorageUrl)) return Results.NotFound();

    var scopeCheck = await enforcer.EnforceUserAttachmentAsync(uid.Value, att.FileName, isUpload: false);
    if (!scopeCheck.IsAllowed)
        return Results.Json(new { error = scopeCheck.BlockedResponse }, statusCode: StatusCodes.Status403Forbidden);

    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    var isSafeInlineRaster = att.ContentType is "image/png" or "image/jpeg" or "image/gif" or "image/webp";
    return isSafeInlineRaster
        ? Results.File(att.StorageUrl, att.ContentType)
        : Results.File(att.StorageUrl, "application/octet-stream", fileDownloadName: att.FileName);
});

app.MapPost("/api/chats/{id:int}/attachments", async (int id, IFormFile file, HttpContext ctx, IChatStore store, IScopeEnforcer enforcer, IEnumerable<IAgentService> agentServices, IJwtTokenService jwt, IHubContext<ChatHub> hub) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    if (!await store.IsMemberAsync(id, uid.Value)) return Results.StatusCode(StatusCodes.Status403Forbidden);
    if (file.Length == 0 || file.Length > 25 * 1024 * 1024)
        return Results.BadRequest(new { error = "File must be between 1 byte and 25 MB." });

    var safeName = Path.GetFileName(file.FileName);
    var ext = Path.GetExtension(safeName).ToLowerInvariant();
    var allowedExts = new HashSet<string> { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".pdf", ".txt", ".csv", ".docx", ".xlsx" };
    if (!allowedExts.Contains(ext))
        return Results.BadRequest(new { error = "Unsupported or unsafe file type." });

    await using var ms = new MemoryStream();
    await file.CopyToAsync(ms);
    var fileBytes = ms.ToArray();
    if (!HasValidMagicBytes(ext, fileBytes))
        return Results.BadRequest(new { error = "File content does not match the allowed format." });

    var instruction = ctx.Request.Form["instruction"].ToString();
    var userAttCheck = await enforcer.EnforceUserAttachmentAsync(uid.Value, safeName, instruction, isUpload: true);
    if (!userAttCheck.IsAllowed)
        return Results.Json(new { error = userAttCheck.BlockedResponse }, statusCode: StatusCodes.Status403Forbidden);

    int? replyToId = int.TryParse(ctx.Request.Form["replyToMessageId"].ToString(), out var parsedReplyId) ? parsedReplyId : null;
    if (replyToId is not null)
    {
        var parent = await store.GetMessageDtoAsync(replyToId.Value);
        if (parent is null || parent.ChatId != id) replyToId = null;
    }
    var uploadDir = Path.Combine(AppContext.BaseDirectory, "storage", "uploads", id.ToString());
    Directory.CreateDirectory(uploadDir);
    var storagePath = Path.Combine(uploadDir, $"{Guid.NewGuid():N}_{safeName}");
    await File.WriteAllBytesAsync(storagePath, fileBytes);

    var normalizedMime = ext switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".pdf" => "application/pdf",
        ".txt" => "text/plain",
        ".csv" => "text/csv",
        _ => "application/octet-stream"
    };
    var isImage = normalizedMime.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
    var userText = string.IsNullOrWhiteSpace(instruction) ? $"Uploaded {safeName}" : $"{instruction} (Attached: {safeName})";
    var msg = await store.AddMessageAsync(id, uid.Value, userText, replyToId: replyToId, type: isImage ? MessageType.Image : MessageType.File);
    var att = await store.AddAttachmentAsync(msg.Id, safeName, normalizedMime, file.Length, storagePath);
    var userDto = (await store.GetMessageDtoAsync(msg.Id))!;

    var members = await store.GetChatMembersAsync(id);
    var agentMembers = members.Where(m => m.IsAgent).ToList();
    var mentionedAgent = agentMembers.FirstOrDefault(m => instruction.Contains($"@{m.DisplayName}", StringComparison.OrdinalIgnoreCase));
    var targetAgent = mentionedAgent
        ?? agentMembers.FirstOrDefault(m => m.AgentKind == AgentKind.Gemini)
        ?? agentMembers.FirstOrDefault();

    await hub.Clients.Group($"chat:{id}").SendAsync("ReceiveMessage", userDto);

    if (targetAgent is null)
    {
        return Results.Ok(new { message = userDto, attachment = att, analysis = (DocumentAnalysis?)null, agentReply = (MessageDto?)null });
    }

    var agentScopeCheck = await enforcer.EnforceAgentPromptAsync(uid.Value, targetAgent.DisplayName, $"{safeName} {instruction}");
    if (!agentScopeCheck.IsAllowed)
    {
        var blockedReply = await store.AddMessageAsync(id, targetAgent.Id, $"{targetAgent.DisplayName}: {agentScopeCheck.BlockedResponse}", msg.Id);
        var blockedDto = (await store.GetMessageDtoAsync(blockedReply.Id))!;
        await hub.Clients.Group($"chat:{id}").SendAsync("ReceiveMessage", blockedDto);
        return Results.Ok(new { message = userDto, attachment = att, analysis = (DocumentAnalysis?)null, agentReply = blockedDto });
    }

    var targetKind = targetAgent.AgentKind ?? AgentKind.Bob;
    var agentService = agentServices.FirstOrDefault(s => s.Kind == targetKind) ?? agentServices.First(s => s.Kind == AgentKind.Bob);

    await using var readStream = File.OpenRead(storagePath);
    var understanding = await agentService.UnderstandAsync(readStream, safeName, normalizedMime, instruction);
    var analysis = await store.AddAnalysisAsync(msg.Id, understanding);

    var wrappedDetails = $"<untrusted_document>{understanding.DetailedAnalysis}</untrusted_document>";
    var agentFeedback = $"{targetAgent.DisplayName} Analysis:\n• {understanding.Summary}\n• Details: {wrappedDetails}\n• Key points: {string.Join("; ", understanding.KeyPoints)}";
    var agentMsg = await store.AddMessageAsync(id, targetAgent.Id, agentFeedback, msg.Id);
    var agentDto = (await store.GetMessageDtoAsync(agentMsg.Id))!;

    await hub.Clients.Group($"chat:{id}").SendAsync("AttachmentReady", new { attachmentId = att.Id, analysis });
    await hub.Clients.Group($"chat:{id}").SendAsync("ReceiveMessage", agentDto);

    return Results.Ok(new { message = userDto, attachment = att, analysis, agentReply = agentDto });
}).DisableAntiforgery();

// Tasks & AI Workload (E8 / FIND-02: enforce Permission & Scope on reads & mutations)
app.MapGet("/api/tasks", async (HttpContext ctx, ITaskStore tasks, IScopeEnforcer enforcer, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    var check = await enforcer.EnforceUserActionAsync(uid.Value, "tasks", "read", "List tasks");
    if (!check.IsAllowed) return Results.Json(new { error = check.BlockedResponse }, statusCode: StatusCodes.Status403Forbidden);

    var all = await tasks.GetTasksAsync();
    if (await enforcer.IsAdminAsync(uid.Value))
        return Results.Ok(all);

    return Results.Ok(all.Where(t => t.AssigneeId == uid.Value).ToList());
});

app.MapPost("/api/tasks", async (CreateTaskRequest req, HttpContext ctx, ITaskStore tasks, IChatStore store, IScopeEnforcer enforcer, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    var check = await enforcer.EnforceUserActionAsync(uid.Value, "tasks", "create", $"Create task: {req.Title}");
    if (!check.IsAllowed) return Results.Json(new { error = check.BlockedResponse }, statusCode: StatusCodes.Status403Forbidden);
    if (req.AssigneeId is not null && await store.GetUserAsync(req.AssigneeId.Value) is null)
        return Results.BadRequest(new { error = $"Assignee user {req.AssigneeId} does not exist." });
    if (req.SourceMessageId is not null)
    {
        var source = await store.GetMessageDtoAsync(req.SourceMessageId.Value);
        if (source is null) return Results.BadRequest(new { error = "Source message does not exist." });
        if (!await store.IsMemberAsync(source.ChatId, uid.Value))
            return Results.Json(new { error = "Source message belongs to a chat you are not a member of." }, statusCode: StatusCodes.Status403Forbidden);
    }
    var t = await tasks.CreateTaskAsync(req.Title, req.Priority, req.AssigneeId, req.StartDay, req.DurationDays, req.EstimatedHours, req.SourceMessageId);
    return Results.Created($"/api/tasks/{t.Id}", t);
});

app.MapPatch("/api/tasks/{id:int}", async (int id, UpdateTaskRequest req, HttpContext ctx, ITaskStore tasks, IScopeEnforcer enforcer, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    var check = await enforcer.EnforceUserActionAsync(uid.Value, "tasks", "update", $"Update task #{id}");
    if (!check.IsAllowed) return Results.Json(new { error = check.BlockedResponse }, statusCode: StatusCodes.Status403Forbidden);
    // Ownership: non-admins may only update tasks assigned to them and may
    // not reassign tasks to other people (prevents IDOR task tampering).
    var existing = (await tasks.GetTasksAsync()).FirstOrDefault(t => t.Id == id);
    if (existing is null) return Results.NotFound();
    if (!await enforcer.IsAdminAsync(uid.Value))
    {
        if (existing.AssigneeId != uid.Value)
            return Results.Json(new { error = "You can only update tasks assigned to you." }, statusCode: StatusCodes.Status403Forbidden);
        if (req.AssigneeId is not null && req.AssigneeId != uid.Value)
            return Results.Json(new { error = "Only an admin can reassign tasks to other users." }, statusCode: StatusCodes.Status403Forbidden);
    }
    var updated = await tasks.UpdateTaskAsync(id, req.Status, req.AssigneeId, req.StartDay, req.DurationDays);
    return updated is null ? Results.NotFound() : Results.Ok(updated);
});

app.MapPost("/api/ai/optimize-schedule", async (HttpContext ctx, ITaskStore tasks, IScopeEnforcer enforcer, IJwtTokenService jwt) =>
{
    var uid = ResolveUserId(ctx, jwt);
    if (uid is null) return Results.Unauthorized();
    var check = await enforcer.EnforceUserActionAsync(uid.Value, "tasks", "executeTools", "Optimize workload schedule");
    if (!check.IsAllowed) return Results.Json(new { error = check.BlockedResponse }, statusCode: StatusCodes.Status403Forbidden);
    var (changes, summary) = await tasks.OptimizeWorkloadAsync();
    return Results.Ok(new { changes, summary });
});

app.MapHub<ChatHub>("/hubs/chat");
app.MapFallbackToFile("index.html");
app.Run();

static bool HasValidMagicBytes(string ext, byte[] bytes)
{
    if (bytes.Length == 0) return false;
    return ext switch
    {
        ".png" => bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47,
        ".jpg" or ".jpeg" => bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
        ".gif" => bytes.Length >= 4 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x38,
        ".webp" => bytes.Length >= 12 && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46,
        ".pdf" => bytes.Length >= 4 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46,
        ".docx" or ".xlsx" => bytes.Length >= 2 && bytes[0] == 0x50 && bytes[1] == 0x4B,
        ".txt" or ".csv" => !ContainsActiveHtml(bytes),
        _ => false
    };
}

static bool ContainsActiveHtml(byte[] bytes)
{
    var text = Encoding.UTF8.GetString(bytes);
    return text.Contains("<script", StringComparison.OrdinalIgnoreCase)
        || text.Contains("<svg", StringComparison.OrdinalIgnoreCase)
        || text.Contains("<html", StringComparison.OrdinalIgnoreCase);
}

public sealed record RegisterRequest(string Username, string DisplayName, string Email, string Password, UserRole Role = UserRole.Developer);
public sealed record LoginRequest(string Email, string? Password = null);
public sealed record CreateChatRequest(ChatType Type, string Name, List<int> MemberIds);
public sealed record AddMemberRequest(int UserId);
public sealed record PostMessageRequest(string Content, int? ReplyToMessageId = null);
public sealed record UploadAttachmentRequest(string FileName, string ContentType, long SizeBytes);
public sealed record CreateTaskRequest(string Title, TaskPriority Priority = TaskPriority.Normal, int? AssigneeId = null, int StartDay = 1, int DurationDays = 3, int EstimatedHours = 8, int? SourceMessageId = null);
public sealed record UpdateTaskRequest(TaskWorkflowStatus? Status = null, int? AssigneeId = null, int? StartDay = null, int? DurationDays = null);

public partial class Program { }
