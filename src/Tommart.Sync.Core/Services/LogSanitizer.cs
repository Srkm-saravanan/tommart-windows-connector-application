using System.Text.RegularExpressions;

namespace Tommart.Sync.Core.Services
{
    public static partial class LogSanitizer
    {
        [GeneratedRegex(@"(?i)(password|pwd)\s*=\s*[^;""'\r\n]+", RegexOptions.CultureInvariant)]
        private static partial Regex PasswordKvRegex();

        [GeneratedRegex(@"(?i)(user\s*id|uid|username)\s*=\s*[^;""'\r\n]+", RegexOptions.CultureInvariant)]
        private static partial Regex UserIdKvRegex();

        [GeneratedRegex(@"(?i)(server|data\s*source)\s*=\s*[^;""'\r\n]+", RegexOptions.CultureInvariant)]
        private static partial Regex ServerKvRegex();

        [GeneratedRegex(@"Bearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex BearerTokenRegex();

        [GeneratedRegex(@"-----BEGIN [A-Z ]+PRIVATE KEY-----[\s\S]*?-----END [A-Z ]+PRIVATE KEY-----", RegexOptions.CultureInvariant)]
        private static partial Regex PrivateKeyPemRegex();

        public static string Sanitize(string? message, int maxLength = 400)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return "";
            }

            string clean = message;
            clean = PrivateKeyPemRegex().Replace(clean, "[REDACTED_PRIVATE_KEY]");
            clean = PasswordKvRegex().Replace(clean, "$1=[REDACTED]");
            clean = UserIdKvRegex().Replace(clean, "$1=[REDACTED]");
            clean = ServerKvRegex().Replace(clean, "$1=[REDACTED]");
            clean = BearerTokenRegex().Replace(clean, "Bearer [REDACTED]");
            clean = clean.Replace('\r', ' ').Replace('\n', ' ').Trim();

            if (maxLength > 0 && clean.Length > maxLength)
            {
                return clean[..maxLength] + "...";
            }

            return clean;
        }
    }
}
