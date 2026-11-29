using HackForge.Models;

namespace HackForge.Services;

public static class RubricScore
{
    public static decimal? Percentage(IReadOnlyCollection<Criteria> rubric, IReadOnlyDictionary<int, decimal> scores)
    {
        if (rubric.Count == 0 || rubric.Any(x => x.MaxScore <= 0 || x.Weight <= 0 ||
            !scores.TryGetValue(x.Id, out var score) || score < 0 || score > x.MaxScore))
            return null;
        return 100 * rubric.Sum(x => scores[x.Id] / x.MaxScore * x.Weight) / rubric.Sum(x => x.Weight);
    }
}
