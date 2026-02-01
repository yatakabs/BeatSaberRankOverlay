namespace RankOverlay.Web.BlazorWasm.Server.BlobStorage;

/// <summary>
/// Configuration options for the player profile cache.
/// </summary>
public sealed class ProfileCacheOptions
{
    /// <summary>
    /// Configuration section name for binding from appsettings.
    /// </summary>
    public const string SectionName = "ProfileCache";

    /// <summary>
    /// Gets or sets whether caching is enabled.
    /// </summary>
    /// <remarks>
    /// When disabled, all cache operations become pass-through to the underlying repository.
    /// Useful for debugging or when memory is constrained.
    /// </remarks>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the default time-to-live for cached profile entries.
    /// </summary>
    /// <remarks>
    /// After this duration, cached entries will be evicted and re-fetched from storage.
    /// Balance between freshness (shorter TTL) and performance (longer TTL).
    /// </remarks>
    public TimeSpan DefaultTTL { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets the maximum number of profile entries to cache.
    /// </summary>
    /// <remarks>
    /// When exceeded, least recently used entries are evicted.
    /// Set based on expected concurrent users and available memory.
    /// Each cached profile typically consumes 1-5 KB.
    /// </remarks>
    public int MaxEntries { get; set; } = 1000;

    /// <summary>
    /// Gets or sets the time-to-live for negative cache entries (not-found results).
    /// </summary>
    /// <remarks>
    /// Caching not-found results prevents repeated storage lookups for non-existent players.
    /// Set shorter than <see cref="DefaultTTL"/> to allow faster recovery if player is added.
    /// Set to <see cref="TimeSpan.Zero"/> to disable negative caching.
    /// </remarks>
    public TimeSpan NegativeCacheTTL { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Gets or sets whether to use sliding expiration instead of absolute expiration.
    /// </summary>
    /// <remarks>
    /// With sliding expiration, the TTL resets on each cache hit.
    /// This keeps frequently accessed profiles in cache longer.
    /// </remarks>
    public bool UseSlidingExpiration { get; set; } = true;
}
