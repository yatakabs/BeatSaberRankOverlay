using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace RankOverlay.Web.BlazorWasm.Server.BlobStorage;

/// <summary>
/// Decorator that adds in-memory caching to an underlying <see cref="IPlayerRepository"/>.
/// </summary>
/// <remarks>
/// <para>
/// Uses a two-level caching strategy:
/// </para>
/// <list type="bullet">
/// <item><description>Primary cache: PlayerId → PlayerProfile</description></item>
/// <item><description>Secondary cache: PlatformKey → PlayerId (reference to primary)</description></item>
/// </list>
/// <para>
/// Cache invalidation occurs automatically when profiles are updated via the underlying repository.
/// The decorator wraps the defaultValueProvider to intercept and cache newly created profiles.
/// </para>
/// </remarks>
public sealed class CachingPlayerRepository : IPlayerRepository
{
    private readonly IPlayerRepository _inner;
    private readonly IMemoryCache _cache;
    private readonly ProfileCacheOptions _options;
    private readonly ILogger<CachingPlayerRepository>? _logger;

    // Cache key prefixes to avoid collisions
    private const string ProfileKeyPrefix = "profile:";
    private const string PlatformKeyPrefix = "platform:";

    // Marker object for negative cache entries
    private static readonly object NullMarker = new();

    public CachingPlayerRepository(
        IPlayerRepository inner,
        IMemoryCache cache,
        IOptions<ProfileCacheOptions> options,
        ILogger<CachingPlayerRepository>? logger = null)
    {
        this._inner = inner ?? throw new ArgumentNullException(nameof(inner));
        this._cache = cache ?? throw new ArgumentNullException(nameof(cache));
        this._options = options?.Value ?? throw new ArgumentNullException(nameof(options));
        this._logger = logger;
    }

    /// <inheritdoc/>
    public async Task<PlayerProfile?> GetPlayerProfileOrDefaultAsync(
        PlayerId playerId,
        Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>> defaultValueProvider,
        CancellationToken cancellationToken = default)
    {
        if (!this._options.Enabled)
        {
            return await this._inner.GetPlayerProfileOrDefaultAsync(playerId, defaultValueProvider, cancellationToken);
        }

        var cacheKey = GetProfileCacheKey(playerId);

        if (this._cache.TryGetValue(cacheKey, out var cached))
        {
            if (ReferenceEquals(cached, NullMarker))
            {
                this._logger?.LogDebug("Cache hit (negative): {PlayerId}", playerId);
                return null;
            }
            this._logger?.LogDebug("Cache hit: {PlayerId}", playerId);
            return (PlayerProfile)cached!;
        }

        this._logger?.LogDebug("Cache miss: {PlayerId}", playerId);

        // Wrap the default value provider to cache its result too
        var profile = await this._inner.GetPlayerProfileOrDefaultAsync(
            playerId,
            async (pid, ct) =>
            {
                var result = await defaultValueProvider(pid, ct).ConfigureAwait(false);
                // Cache the result from the default provider as well
                if (result != null)
                {
                    this.SetProfileCache(GetProfileCacheKey(result.Id), result);
                }
                return result;
            },
            cancellationToken);

        this.SetProfileCache(cacheKey, profile);
        return profile;
    }

    /// <inheritdoc/>
    public async Task<PlayerProfile?> GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
        RankPlatformId platformId,
        string rankPlatformPlayerId,
        Func<RankPlatformId, string, CancellationToken, ValueTask<PlayerProfile?>> defaultValueProvider,
        CancellationToken cancellationToken = default)
    {
        if (!this._options.Enabled)
        {
            return await this._inner.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
                platformId, rankPlatformPlayerId, defaultValueProvider, cancellationToken);
        }

        var platformKey = GetPlatformCacheKey(platformId, rankPlatformPlayerId);

        // Check if we have a cached PlayerId for this platform lookup
        if (this._cache.TryGetValue(platformKey, out var cachedPlayerId))
        {
            if (ReferenceEquals(cachedPlayerId, NullMarker))
            {
                this._logger?.LogDebug(
                    "Platform cache hit (negative): {PlatformId}:{PlatformPlayerId}",
                    platformId, rankPlatformPlayerId);
                return null;
            }

            // We have the PlayerId, now get the profile from primary cache
            var playerId = (PlayerId)cachedPlayerId!;
            this._logger?.LogDebug(
                "Platform cache hit: {PlatformId}:{PlatformPlayerId} → {PlayerId}",
                platformId, rankPlatformPlayerId, playerId);

            // Use the primary cache lookup - pass through a no-op default provider
            // since we expect the profile to be cached already
            return await this.GetPlayerProfileOrDefaultAsync(
                playerId,
                defaultValueProvider: async (pid, ct) =>
                {
                    // If somehow not in primary cache, fall back to original provider
                    return await defaultValueProvider(platformId, rankPlatformPlayerId, ct).ConfigureAwait(false);
                },
                cancellationToken);
        }

        this._logger?.LogDebug(
            "Platform cache miss: {PlatformId}:{PlatformPlayerId}",
            platformId, rankPlatformPlayerId);

        var profile = await this._inner.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
            platformId,
            rankPlatformPlayerId,
            async (pid, ppid, ct) =>
            {
                var result = await defaultValueProvider(pid, ppid, ct).ConfigureAwait(false);
                // Cache the result from the default provider as well
                if (result != null)
                {
                    this.SetProfileCache(GetProfileCacheKey(result.Id), result);
                    this.SetPlatformCache(GetPlatformCacheKey(pid, ppid), result.Id);
                }
                return result;
            },
            cancellationToken);

        if (profile != null)
        {
            // Cache the platform → playerId mapping
            this.SetPlatformCache(platformKey, profile.Id);
            // Also cache the profile itself
            this.SetProfileCache(GetProfileCacheKey(profile.Id), profile);
        }
        else if (this._options.NegativeCacheTTL > TimeSpan.Zero)
        {
            // Cache the negative result
            this.SetPlatformCache(platformKey, null);
        }

        return profile;
    }

    /// <inheritdoc/>
    public async Task<PlayerProfile> CreatePlayerProfileAsync(
        Func<PlayerId, CancellationToken, ValueTask<PlayerProfile>> create,
        CancellationToken cancellationToken = default)
    {
        // Wrap the create function to cache the result
        var profile = await this._inner.CreatePlayerProfileAsync(
            async (playerId, ct) =>
            {
                var result = await create(playerId, ct).ConfigureAwait(false);
                return result;
            },
            cancellationToken);

        if (this._options.Enabled)
        {
            // Cache the newly created profile
            this.SetProfileCache(GetProfileCacheKey(profile.Id), profile);
            this._logger?.LogDebug("Cached newly created profile: {PlayerId}", profile.Id);

            // Also cache platform mappings for all platform profiles
            foreach (var kvp in profile.PlatformProfiles)
            {
                var platformKey = GetPlatformCacheKey(kvp.Key, kvp.Value.PlatformPlayerId);
                this.SetPlatformCache(platformKey, profile.Id);
            }
        }

        return profile;
    }

    private static string GetProfileCacheKey(PlayerId playerId)
        => $"{ProfileKeyPrefix}{playerId}";

    private static string GetPlatformCacheKey(RankPlatformId platformId, string platformPlayerId)
        => $"{PlatformKeyPrefix}{platformId}:{platformPlayerId}";

    private void SetProfileCache(string cacheKey, PlayerProfile? profile)
    {
        var options = this.CreateCacheEntryOptions();

        if (profile != null)
        {
            this._cache.Set(cacheKey, profile, options);
        }
        else if (this._options.NegativeCacheTTL > TimeSpan.Zero)
        {
            var negativeOptions = this.CreateCacheEntryOptions(this._options.NegativeCacheTTL);
            this._cache.Set(cacheKey, NullMarker, negativeOptions);
        }
    }

    private void SetPlatformCache(string cacheKey, PlayerId? playerId)
    {
        var options = this.CreateCacheEntryOptions();

        if (playerId != null)
        {
            this._cache.Set(cacheKey, playerId.Value, options);
        }
        else if (this._options.NegativeCacheTTL > TimeSpan.Zero)
        {
            var negativeOptions = this.CreateCacheEntryOptions(this._options.NegativeCacheTTL);
            this._cache.Set(cacheKey, NullMarker, negativeOptions);
        }
    }

    private MemoryCacheEntryOptions CreateCacheEntryOptions(TimeSpan? ttl = null)
    {
        var effectiveTtl = ttl ?? this._options.DefaultTTL;
        var options = new MemoryCacheEntryOptions()
            .SetSize(1); // Each entry counts as 1 for size limit tracking

        if (this._options.UseSlidingExpiration)
        {
            options.SetSlidingExpiration(effectiveTtl);
        }
        else
        {
            options.SetAbsoluteExpiration(effectiveTtl);
        }

        return options;
    }
}
