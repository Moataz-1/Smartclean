using System.Text.RegularExpressions;
using Smartclean.Contracts.DTO.EmailAgent;

namespace Smartclean.infrastructure.Services.EmailAgent;

public sealed record PreparedMail(string Text, Dictionary<string, string> Replacements, bool Incomplete);

public static partial class PrivacyPreview
{
    // Best-effort pseudonymization, not anonymization. Cloud requests require a human-reviewed snapshot.
    [GeneratedRegex(@"(?i)\b[A-Z0-9._%+\-]+@[A-Z0-9.\-]+\.[A-Z]{2,}\b|\b(?:https?://|www\.)[^\s<>]+|\b[A-Z]{2}\d{2}(?:[ ]?[A-Z0-9]){11,30}\b|(?<!\w)(?:\+\d{1,3}|0)[\d ()/\-]{7,}\d", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SensitivePattern();

    [GeneratedRegex(@"(?i)\b(?:IBAN|BIC|Steuer(?:nummer|[- ]?ID)|Kontonummer|Passwort|Kennwort|API[- ]?Key)\s*[:=]\s*[^\r\n]+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex LabeledSecretPattern();

    public static PreparedMail Create(OriginalMail original, IEnumerable<string> documentTexts, bool incomplete)
    {
        var text = $"Betreff: {original.Subject}\nNachricht:\n{original.Text}";
        foreach (var doc in documentTexts) text += $"\n\nDokument:\n{doc}";
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);
        // Random namespace prevents a sender from forging a placeholder that restores unrelated data.
        var prefix = $"[SC_{Guid.NewGuid():N}_";
        string Replace(string value)
        {
            var existing = replacements.FirstOrDefault(x => x.Value == value);
            if (existing.Key is not null) return existing.Key;
            var token = prefix + (replacements.Count + 1) + "]";
            replacements.Add(token, value);
            return token;
        }

        // Match labelled secrets before generic patterns, then pseudonymize sender identifiers.
        text = LabeledSecretPattern().Replace(text, m => Replace(m.Value));
        text = SensitivePattern().Replace(text, m => Replace(m.Value));
        foreach (var value in new[] { original.SenderName, original.SenderAddress }.Where(x => !string.IsNullOrWhiteSpace(x)).OrderByDescending(x => x.Length))
            text = text.Replace(value, Replace(value), StringComparison.OrdinalIgnoreCase);
        if (text.Length > 24000) { text = text[..24000]; incomplete = true; }
        return new PreparedMail(text, replacements, incomplete);
    }

    public static bool ContainsObviousSensitiveData(string text) => SensitivePattern().IsMatch(text) || LabeledSecretPattern().IsMatch(text);

    // Rehydrate only exact server-created placeholders. A draft remains plain text and requires approval.
    public static string Restore(string text, PreparedMail preview)
    {
        foreach (var (token, value) in preview.Replacements)
            text = text.Replace(token, value, StringComparison.Ordinal);
        return text;
    }
}
