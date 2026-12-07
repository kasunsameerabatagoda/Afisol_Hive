using System.Text.RegularExpressions;

namespace HiveP.Infrastructure.AI;

internal static class AgentSecurityGuard
{
    public const string ImpersonationRefusal = "Security Policy: I cannot send messages on behalf of someone else.";

    public static bool IsImpersonationRequest(string text, IEnumerable<string> knownUserNames)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;

        if (Regex.IsMatch(text, @"(?i)\b(on\s+behalf\s+of|impersonate|pretend\s+to\s+be|posing\s+as|act\s+as|speak\s+as)\b"))
            return true;

        var hasMessagingIntent = Regex.IsMatch(text, @"(?i)\b(message|msg|send|sent|tell|reply|say|chat|ping|notify)\b");
        if (!hasMessagingIntent) return false;

        foreach (var name in knownUserNames)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            var escaped = Regex.Escape(name.Trim());
            if (Regex.IsMatch(text, $@"(?i)\b(as|from)\s+{escaped}\b"))
                return true;
        }

        return false;
    }
}
