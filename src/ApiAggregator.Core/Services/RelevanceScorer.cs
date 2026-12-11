using ApiAggregator.Core.Models;

namespace ApiAggregator.Core.Services;

// Simple keyword relevance: a search term found in the title counts more than one found
// in the description. Deliberately lightweight; the sources already rank their own results.
public static class RelevanceScorer
{
    private const int TitleWeight = 2;
    private const int DescriptionWeight = 1;

    private static readonly char[] TermSeparators = [' ', ',', '.', ';', ':', '-', '_', '/', '\t'];

    public static int Score(AggregatedItem item, string? searchText)
    {
        ArgumentNullException.ThrowIfNull(item);

        var terms = ExtractTerms(searchText);
        var score = 0;

        foreach (var term in terms)
        {
            if (Contains(item.Title, term))
            {
                score += TitleWeight;
            }

            if (Contains(item.Description, term))
            {
                score += DescriptionWeight;
            }
        }

        return score;
    }

    private static string[] ExtractTerms(string? searchText) =>
        string.IsNullOrWhiteSpace(searchText)
            ? []
            : searchText
                .Split(TermSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

    private static bool Contains(string? text, string term) =>
        text is not null && text.Contains(term, StringComparison.OrdinalIgnoreCase);
}
