using System.Text;

namespace Quzzler.Api.Rooms;

public static class JeopardyAnswerRules
{
    public static bool IsCorrect(
        string? submitted, string correctAnswer, IEnumerable<string>? acceptedAnswers = null)
    {
        var answer = Normalize(submitted);
        if (answer.Length == 0) return false;

        var candidates = (acceptedAnswers ?? [])
            .Append(correctAnswer)
            .Select(Normalize)
            .Where(candidate => candidate.Length > 0)
            .Distinct(StringComparer.Ordinal);
        if (candidates.Contains(answer, StringComparer.Ordinal)) return true;
        if (answer.Length < 4) return false;

        return candidates.Any(candidate =>
            candidate.Length >= 4 && IsOneEditAway(answer, candidate));
    }

    private static string Normalize(string? value)
    {
        var normalized = (value ?? "").Normalize(NormalizationForm.FormKC);
        return string.Concat(normalized
            .Where(char.IsLetterOrDigit)
            .Select(char.ToLowerInvariant));
    }

    private static bool IsOneEditAway(string left, string right)
    {
        if (Math.Abs(left.Length - right.Length) > 1) return false;
        if (left.Length != right.Length)
        {
            var longer = left.Length > right.Length ? left : right;
            var shorter = left.Length > right.Length ? right : left;
            var longIndex = 0;
            var shortIndex = 0;
            var skipped = false;
            while (longIndex < longer.Length && shortIndex < shorter.Length)
            {
                if (longer[longIndex] == shorter[shortIndex])
                {
                    longIndex++;
                    shortIndex++;
                }
                else if (skipped)
                {
                    return false;
                }
                else
                {
                    skipped = true;
                    longIndex++;
                }
            }

            return true;
        }

        var firstDifference = -1;
        var secondDifference = -1;
        for (var index = 0; index < left.Length; index++)
        {
            if (left[index] == right[index]) continue;
            if (firstDifference < 0)
            {
                firstDifference = index;
            }
            else if (secondDifference < 0)
            {
                secondDifference = index;
            }
            else
            {
                return false;
            }
        }

        if (secondDifference < 0) return true;
        return secondDifference == firstDifference + 1 &&
            left[firstDifference] == right[secondDifference] &&
            left[secondDifference] == right[firstDifference];
    }
}
