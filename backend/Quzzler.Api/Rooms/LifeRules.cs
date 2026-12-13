namespace Quzzler.Api.Rooms;

public sealed record LifeResult(Dictionary<string, int> Lives, bool SuddenDeath, string[]? Winners);

public static class LifeRules
{
    public static LifeResult Reveal(
        IReadOnlyDictionary<string, int> lives,
        IReadOnlyDictionary<string, bool> correct,
        bool lastQuestion,
        bool alreadySuddenDeath = false)
    {
        var active = lives.Where(player => player.Value > 0).Select(player => player.Key).ToArray();
        var next = lives.ToDictionary(player => player.Key, player =>
            player.Value > 0 && !correct.GetValueOrDefault(player.Key) ? player.Value - 1 : player.Value);
        var survivors = next.Where(player => player.Value > 0).Select(player => player.Key).ToArray();
        var allLost = survivors.Length == 0 && active.Length > 1;
        if (allLost)
        {
            foreach (var id in active) next[id] = 1;
            survivors = active;
        }
        var suddenDeath = allLost || (alreadySuddenDeath && survivors.Length > 1);
        return new(next, suddenDeath,
            survivors.Length <= 1 || (lastQuestion && !suddenDeath) ? survivors : null);
    }
}
