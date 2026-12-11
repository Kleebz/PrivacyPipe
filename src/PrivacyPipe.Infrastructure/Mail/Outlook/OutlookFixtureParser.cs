using System.Globalization;
using System.Net.Mail;
using System.Text.Json;
using PrivacyPipe.Application.Mail;
using PrivacyPipe.Application.Outbox;

namespace PrivacyPipe.Infrastructure.Mail.Outlook;

internal static class OutlookFixtureParser
{
    internal static bool ValidCursor(MailCursor cursor)
    {
        string raw = cursor.Value;
        return raw is { Length: > 0 and <= 4096 } && !raw.Any(char.IsControl) &&
            Uri.TryCreate(raw, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
            uri.Host == "graph.microsoft.com" && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
            uri.Fragment.Length == 0 && uri.AbsolutePath == "/v1.0/me/mailFolders/inbox/messages/delta" &&
            uri.Query.Length > 1;
    }

    internal static OutlookFixturePage? ParsePage(string? json, MailboxId mailbox, int revision, MailCursor? previous)
    {
        try
        {
            using var doc = Parse(json);
            var root = doc.RootElement;
            bool hasNext = root.TryGetProperty("@odata.nextLink", out var next);
            bool hasDelta = root.TryGetProperty("@odata.deltaLink", out var delta);
            if (hasNext == hasDelta) return null;
            var cursor = new MailCursor((hasNext ? next : delta).GetString() ?? "");
            if (!ValidCursor(cursor)) return null;
            var value = root.GetProperty("value");
            if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > 50 ||
                (hasNext || value.GetArrayLength() > 0) && cursor == previous) return null;

            List<OutlookFixtureReply> messages = [];
            foreach (var msg in value.EnumerateArray())
            {
                string id = Token(msg.GetProperty("id"));
                if (msg.TryGetProperty("@removed", out var removed))
                {
                    if (removed.ValueKind != JsonValueKind.Object) return null;
                    continue; // tombstones cannot change case state
                }

                var headers = ReadHeaders(msg);
                string? inReplyTo = headers.GetValueOrDefault("In-Reply-To");
                string? correlation = headers.GetValueOrDefault("X-PrivacyPipe-Correlation");
                MailCorrelationId? correlationId = Guid.TryParseExact(correlation, "N", out var guid) && guid != Guid.Empty ? new(guid) : null;
                if (correlation is not null && correlationId is null) return null;
                string sender = FixtureAddress(msg.GetProperty("from").GetProperty("emailAddress").GetProperty("address"));
                string internetId = InternetId(msg.GetProperty("internetMessageId").GetString());
                var body = msg.GetProperty("body");
                string? text = body.GetProperty("content").GetString();
                if (text is null || text.Length > 4096) return null;
                bool plain = body.GetProperty("contentType").GetString() == "text";
                DateTimeOffset received = msg.GetProperty("receivedDateTime").GetDateTimeOffset().ToUniversalTime();
                if (received == default) return null;
                messages.Add(new(new(id), new(Token(msg.GetProperty("conversationId"))), internetId, inReplyTo,
                    correlationId, sender, received, plain ? text : "", msg.GetProperty("hasAttachments").GetBoolean(), plain));
            }
            return new(mailbox, revision, cursor, hasNext, messages);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    internal static OutlookSentFixtureReceipt? ParseReceipt(string? json, ActionIntentId action, string expectedRecipient)
    {
        try
        {
            using var doc = Parse(json);
            var value = doc.RootElement.GetProperty("value");
            if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 1) return null;
            var msg = value[0];
            if (ReadHeaders(msg).GetValueOrDefault("X-PrivacyPipe-Correlation") != action.Value.ToString("N")) return null;
            var recipients = msg.GetProperty("toRecipients");
            if (recipients.GetArrayLength() != 1) return null;
            string recipient = FixtureAddress(recipients[0].GetProperty("emailAddress").GetProperty("address"));
            if (!string.Equals(recipient, expectedRecipient, StringComparison.OrdinalIgnoreCase)) return null;
            return new(new(action, new(action.Value), new(Token(msg.GetProperty("id"))), new(Token(msg.GetProperty("conversationId")))),
                InternetId(msg.GetProperty("internetMessageId").GetString()), recipient);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    private static JsonDocument Parse(string? json) => json is { Length: > 0 and <= 65536 } ?
        JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 }) : throw new FormatException("Invalid fixture document.");

    private static Dictionary<string, string> ReadHeaders(JsonElement message)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!message.TryGetProperty("internetMessageHeaders", out var headers)) return result;
        if (headers.ValueKind != JsonValueKind.Array || headers.GetArrayLength() > 64) throw new FormatException("Invalid fixture headers.");
        foreach (var header in headers.EnumerateArray())
        {
            string? name = header.GetProperty("name").GetString();
            if (name is not ("In-Reply-To" or "X-PrivacyPipe-Correlation") &&
                !string.Equals(name, "In-Reply-To", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(name, "X-PrivacyPipe-Correlation", StringComparison.OrdinalIgnoreCase)) continue;
            string? val = header.GetProperty("value").GetString();
            if (val is not { Length: > 0 and <= 512 } || val.Any(char.IsControl) || !result.TryAdd(name!, val))
                throw new FormatException("Invalid fixture correlation header.");
        }
        return result;
    }

    private static string Token(JsonElement value)
    {
        string? text = value.GetString();
        return text is { Length: > 0 and <= 512 } && !text.Any(ch => char.IsControl(ch) || char.IsWhiteSpace(ch)) ?
            text : throw new FormatException("Invalid fixture ID.");
    }

    private static string InternetId(string? value) =>
        value is { Length: > 2 and <= 512 } && value.StartsWith('<') && value.EndsWith('>') &&
        !value.Any(ch => char.IsControl(ch) || char.IsWhiteSpace(ch)) ? value : throw new FormatException("Invalid fixture Internet ID.");

    private static string FixtureAddress(JsonElement value)
    {
        string? text = value.GetString();
        return text is { Length: > 0 and <= 254 } && MailAddress.TryCreate(text, out var address) &&
            address.Address == text && address.Host.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase) ?
            text : throw new FormatException("Nonfictional or malformed address.");
    }
}
