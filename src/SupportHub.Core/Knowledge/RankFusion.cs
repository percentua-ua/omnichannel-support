namespace SupportHub.Core.Knowledge;

public static class RankFusion
{
    /// <summary>Reciprocal rank fusion: score(id) = Σ 1 / (k + rank), rank starting at 1.</summary>
    public static IReadOnlyList<(string Id, double Score)> Reciprocal(IEnumerable<IReadOnlyList<string>> rankings, int k = 60)
    {
        var scores = new Dictionary<string, double>();
        foreach (var ranking in rankings)
        {
            for (var i = 0; i < ranking.Count; i++)
            {
                scores[ranking[i]] = scores.GetValueOrDefault(ranking[i]) + 1.0 / (k + i + 1);
            }
        }

        return scores
            .OrderByDescending(pair => pair.Value)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => (pair.Key, pair.Value))
            .ToList();
    }
}
