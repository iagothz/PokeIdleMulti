namespace PokeIdleMulti;

internal sealed class OfficialStreamers
{
    public static readonly TimeSpan Fresh = TimeSpan.FromMinutes(5);

    private readonly Dictionary<LiveSite, (List<BonusChannel> List, DateTime At)> _lists = new();

    public bool Update(LiveSite site, IEnumerable<BonusChannel> channels, DateTime now)
    {
        var list = channels
            .Select(c => new BonusChannel { Login = c.Login.Trim().ToLowerInvariant(), Live = c.Live })
            .Where(c => c.Login.Length > 0)
            .DistinctBy(c => c.Login)
            .ToList();
        bool changed = !_lists.TryGetValue(site, out var old) || now - old.At >= Fresh
            || !old.List.Select(c => (c.Login, c.Live)).SequenceEqual(list.Select(c => (c.Login, c.Live)));
        _lists[site] = (list, now);
        return changed;
    }

    public IReadOnlyList<BonusChannel>? Streamers(LiveSite site, DateTime now) =>
        _lists.TryGetValue(site, out var entry) && now - entry.At < Fresh && entry.List.Count > 0 ? entry.List : null;

    public List<string> Channels(LiveSite site, IEnumerable<string> extras, DateTime now) =>
        Merge(Streamers(site, now) ?? Array.Empty<BonusChannel>(), extras);

    public static List<string> Merge(IEnumerable<BonusChannel> official, IEnumerable<string> extras)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var merged = new List<string>();
        foreach (var channel in official.Select(c => c.Login).Concat(extras.Select(e => e.Trim().ToLowerInvariant())))
            if (channel.Length > 0 && seen.Add(channel))
                merged.Add(channel);
        return merged;
    }

    public void Clear() => _lists.Clear();

    public bool IsOfficial(LiveSite site, string channel, DateTime now) =>
        Streamers(site, now)?.Any(c => string.Equals(c.Login, channel, StringComparison.OrdinalIgnoreCase)) == true;
}
