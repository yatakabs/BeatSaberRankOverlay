namespace RankOverlay.Web.BlazorWasm.Server.BlobStorage;

/// <summary>
/// Index mapping platform player IDs to internal player IDs for O(1) lookup.
/// Structure: Dictionary&lt;"{platformId}:{platformPlayerId}", PlayerId&gt;
/// </summary>
public class PlayerPlatformIndex
{
    /// <summary>
    /// Mapping of "{platformId}:{platformPlayerId}" to PlayerId
    /// </summary>
    public Dictionary<string, string> Entries { get; set; } = new();

    public static string CreateKey(string platformId, string platformPlayerId)
        => $"{platformId}:{platformPlayerId}";

    public void AddOrUpdate(string platformId, string platformPlayerId, string playerId)
    {
        var key = CreateKey(platformId, platformPlayerId);
        this.Entries[key] = playerId;
    }

    public string? TryGetPlayerId(string platformId, string platformPlayerId)
    {
        var key = CreateKey(platformId, platformPlayerId);
        return this.Entries.TryGetValue(key, out var playerId) ? playerId : null;
    }

    public void Remove(string platformId, string platformPlayerId)
    {
        var key = CreateKey(platformId, platformPlayerId);
        this.Entries.Remove(key);
    }
}
