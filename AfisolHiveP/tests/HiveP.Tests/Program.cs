using System.Diagnostics;
using System.Text;
using HiveP.Application.DTOs;
using HiveP.Domain.Enums;
using HiveP.Infrastructure.AI;
using HiveP.Infrastructure.Auth;
using HiveP.Infrastructure.Persistence;

var store = new InMemoryChatStore();
var jwt = new JwtTokenService();
var bob = new BobAgentService(store, store);

// 1. JWT issue & validation
var jake = await store.GetUserByEmailAsync("jake@hivep.dev") ?? throw new Exception("Jake not found");
var token = jwt.IssueToken(jake);
Debug.Assert(jwt.ValidateToken(token) == InMemoryChatStore.JakeUserId, "JWT should validate Jake's ID");
Debug.Assert(jwt.ValidateToken(token + "tamper") is null, "Tampered JWT must fail");

// 2. Agent-as-User membership + monotonic sequence + gap replay
var chat = await store.CreateChatAsync(ChatType.Group, "Sprint 4", InMemoryChatStore.PriyaUserId, new[] { InMemoryChatStore.JakeUserId });
Debug.Assert(await store.IsMemberAsync(chat.Id, InMemoryChatStore.BobUserId), "BOB must automatically be a chat member");

var m1 = await store.AddMessageAsync(chat.Id, InMemoryChatStore.PriyaUserId, "First message");
var m2 = await store.AddMessageAsync(chat.Id, InMemoryChatStore.JakeUserId, "Second message");
var m3 = await store.AddMessageAsync(chat.Id, InMemoryChatStore.BobUserId, "BOB reply");
Debug.Assert(m1.Sequence == 1 && m2.Sequence == 2 && m3.Sequence == 3, "Sequences must be monotonic");

var replay = await store.GetMessagesAfterSequenceAsync(chat.Id, 1);
Debug.Assert(replay.Count == 2 && replay[0].Sequence == 2 && replay[1].Sequence == 3, "Reconnect gap replay failed");

// 3. Agent Tool Calling: create_task, get_task_details, update_task
var recent = await store.GetMessagesAsync(chat.Id);
var createReply = await bob.ReplyAsync(new AgentContext(chat.Id, m2.Id, "BOB create task Fix OAuth redirect for Jake high priority", recent));
Debug.Assert(createReply.Content.Contains("Created task") && createReply.Content.Contains("Jake"), $"Unexpected create reply: {createReply.Content}");

var listReply = await bob.ReplyAsync(new AgentContext(chat.Id, m2.Id, "BOB what tasks are open for Jake?", recent));
Debug.Assert(listReply.Content.Contains("Fix OAuth redirect"), $"Expected created task in list: {listReply.Content}");

var updateReply = await bob.ReplyAsync(new AgentContext(chat.Id, m2.Id, "BOB mark Fix OAuth redirect as done", recent));
Debug.Assert(updateReply.Content.Contains("Done"), $"Expected Done status: {updateReply.Content}");

// 3b. "open" alone must not trigger task listing
var cliReply = await bob.ReplyAsync(new AgentContext(chat.Id, m2.Id, "can you open cli chat", recent));
Debug.Assert(!cliReply.Content.Contains("Found") && cliReply.Content.Contains($"hivep chat {chat.Id}"), $"'open cli chat' must return the CLI command: {cliReply.Content}");

// 4. BOB Document & Image Analysis
var docBytes = Encoding.UTF8.GetBytes("Requirement 1: Add SSO login\nRequirement 2: Export PDF report");
using var docStream = new MemoryStream(docBytes);
var doc = await bob.UnderstandAsync(docStream, "requirements.md", "text/markdown");
Debug.Assert(doc.Summary.Contains("2 lines extracted"), $"Unexpected doc summary: {doc.Summary}");
Debug.Assert(doc.DetailedAnalysis.Contains("<untrusted_document>"), "Prompt-injection delimiter missing");

using var imgStream = new MemoryStream(new byte[] { 0x89, 0x50, 0x4E, 0x47 });
var img = await bob.UnderstandAsync(imgStream, "mockup.png", "image/png");
Debug.Assert(img.Summary.Contains("Image analysed: mockup.png"), $"Unexpected image summary: {img.Summary}");

// 5. AI Workload Optimizer
var (changes, summary) = await store.OptimizeWorkloadAsync();
Debug.Assert(changes.Count == 1, $"Expected 1 workload rebalance, got {changes.Count}");
Debug.Assert(summary.Contains("Mia"), "Expected overloaded task to move from Jake to Mia");

Console.WriteLine("ALL BOB AGENT & PHASE 2 TESTS PASSED!");
