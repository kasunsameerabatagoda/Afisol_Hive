using System.Text.RegularExpressions;
using HiveP.Application.DTOs;

namespace HiveP.Infrastructure.AI;

/// <summary>
/// Detects "open this chat in the CLI / terminal" requests and answers with the
/// HiveP terminal-client command that opens the same chat (shared with the web chat).
/// </summary>
public static class CliChatIntent
{
    private static readonly Regex Pattern = new(
        @"\b(open|launch|start|run|continue|move|switch)\b.*\b(cli|terminal|shell|console|command\s*line|cmd|powershell)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsMatch(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt)) return false;
        var text = prompt.Trim();
        // Never shadow explicit tool dispatch (/mcp, /tool, "run tool x").
        if (Regex.IsMatch(text, @"(^|\s)/(mcp|tool|task)\b|\brun\s+tool\b", RegexOptions.IgnoreCase)) return false;
        return Pattern.IsMatch(text);
    }

    public static AgentReply BuildReply(string agentLabel, int chatId) => new(
        Content:
            $"{agentLabel}: Run this in a terminal to open this chat in the HiveP CLI:\n" +
            $"hivep chat {chatId}\n" +
            "• First time: hivep login --server <HiveP URL>\n" +
            "• Messages sync live between the CLI and the web chat, so everyone here can keep chatting from either one.",
        Summary: $"CLI command for chat {chatId}",
        KeyPoints: new[] { $"Command: hivep chat {chatId}" },
        SuggestedActions: new[] { $"open_cli:{chatId}" },
        ModelUsed: "cli-intent-v1",
        TokensUsed: 0);
}
