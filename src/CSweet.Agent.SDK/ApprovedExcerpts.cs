using System.Text.RegularExpressions;

namespace CSweet.Agent.SDK;

/// <summary>Recover verbatim source wording, without forwarding hypothetical examples as directions.</summary>
internal static class ApprovedExcerpts
{
    // Quotations are optional highlights. Their absence never changes a verdict.
    private static readonly Regex Quoted = new(
        """(?:^|[\s(])["'“‘«`](?<text>[^"'“”‘’«»`\r\n]{3,200})["'”’»`]""",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal static string[] InReview(string explanation, IReadOnlyList<string> sources, bool includeSingleWords = false)
    {
        var excerpts = new List<string>();
        foreach (var quote in Quoted.Matches(explanation).Take(24))
        {
            var text = quote.Groups["text"].Value.Trim().TrimEnd('.',',','!','?',':',';');
            if (text.Length < 3 || !includeSingleWords && !text.Any(char.IsWhiteSpace)) continue;
            foreach (var source in sources)
            {
                var start = source.IndexOf(text,StringComparison.OrdinalIgnoreCase);
                if (start < 0 || start > 0 && char.IsLetterOrDigit(source[start-1])) continue;
                var end = start+text.Length;
                if (end < source.Length && char.IsLetterOrDigit(source[end])) continue;
                excerpts.Add(source[start..end]);
                break;
            }
        }
        return excerpts.Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(s => !excerpts.Any(other => other.Length>s.Length && other.Contains(s,StringComparison.OrdinalIgnoreCase)))
            .Take(4).ToArray();
    }
}
