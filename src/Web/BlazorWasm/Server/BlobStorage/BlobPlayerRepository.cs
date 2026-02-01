using Microsoft.Extensions.Options;
using Storage.Net.Blobs;

namespace RankOverlay.Web.BlazorWasm.Server.BlobStorage;

public class BlobPlayerRepository : IPlayerRepository
{
    private const string IndexFolderPath = "_index";
    private const string PlatformIndexFileName = "platform-player-index.json";

    private IBlobStorage BlobStorage { get; }
    private BlobStorageOptions BlobStorageOptions { get; }

    public BlobPlayerRepository(
        IBlobStorage blobStorage,
        IOptionsSnapshot<BlobStorageOptions> blobStorageOptions)
    {
        this.BlobStorage = blobStorage;
        this.BlobStorageOptions = blobStorageOptions.Value;
    }

    #region Helper methods

    private string GetBaseFolderPath()
    {
        return "players";
    }

    private string GetPlayerProfilePath(PlayerId playerId)
    {
        return Path.Combine(
            this.GetBaseFolderPath(),
            playerId,
            "profile.json");
    }

    private string GetIndexFilePath()
        => Path.Combine(this.GetBaseFolderPath(), IndexFolderPath, PlatformIndexFileName);

    #endregion

    #region Index management

    private async Task<PlayerPlatformIndex> LoadIndexAsync(CancellationToken cancellationToken)
    {
        var indexPath = this.GetIndexFilePath();
        var index = await this.BlobStorage
            .ReadJsonAsync<PlayerPlatformIndex>(
                fullPath: indexPath,
                ignoreInvalidJson: true,
                options: this.BlobStorageOptions.JsonSerializerOptions,
                encoding: this.BlobStorageOptions.TextEncoding,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return index ?? new PlayerPlatformIndex();
    }

    private async Task SaveIndexAsync(PlayerPlatformIndex index, CancellationToken cancellationToken)
    {
        var indexPath = this.GetIndexFilePath();
        await this.BlobStorage
            .WriteJsonAsync(
                fullPath: indexPath,
                instance: index,
                options: this.BlobStorageOptions.JsonSerializerOptions,
                encoding: this.BlobStorageOptions.TextEncoding,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Updates the platform-to-player index with entries from the given profile.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This method uses a read-modify-write pattern without explicit locking.
    /// This design decision is acceptable for the following reasons:
    /// </para>
    /// <list type="bullet">
    /// <item><description>Single-server deployment model - no distributed concurrency</description></item>
    /// <item><description>Profile updates are infrequent (user-initiated)</description></item>
    /// <item><description>Self-healing via fallback scan if index becomes stale</description></item>
    /// <item><description>Index is optimization layer; profile.json is source of truth</description></item>
    /// </list>
    /// <para>
    /// If concurrent access increases, consider adding <see cref="SemaphoreSlim"/> for serialization.
    /// </para>
    /// </remarks>
    /// <param name="profile">The player profile to index.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    private async Task UpdateIndexForProfileAsync(PlayerProfile profile, CancellationToken cancellationToken)
    {
        var index = await this.LoadIndexAsync(cancellationToken).ConfigureAwait(false);

        foreach (var (platformId, platformProfile) in profile.PlatformProfiles)
        {
            if (!string.IsNullOrEmpty(platformProfile.PlatformPlayerId))
            {
                index.AddOrUpdate(platformId.ToString(), platformProfile.PlatformPlayerId, profile.Id.ToString());
            }
        }

        await this.SaveIndexAsync(index, cancellationToken).ConfigureAwait(false);
    }

    #endregion

    public async Task<PlayerProfile> CreatePlayerProfileAsync(
        Func<PlayerId, CancellationToken, ValueTask<PlayerProfile>> create,
        CancellationToken cancellationToken = default)
    {
        var playerId = PlayerId.New();
        var path = this.GetPlayerProfilePath(playerId);

        var playerProfile = await create
            .Invoke(playerId, cancellationToken)
            .ConfigureAwait(false);

        if (playerProfile.Id != playerId)
        {
            throw new InvalidOperationException("Given snapshot ID must be set.");
        }

        await this.BlobStorage
            .WriteJsonAsync(
                fullPath: path,
                instance: playerProfile,
                options: this.BlobStorageOptions.JsonSerializerOptions,
                encoding: this.BlobStorageOptions.TextEncoding,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        // Update index for O(1) lookup by platform ID
        await this.UpdateIndexForProfileAsync(playerProfile, cancellationToken).ConfigureAwait(false);

        return playerProfile;
    }

    public async Task<PlayerProfile?> GetPlayerProfileOrDefaultAsync(
        PlayerId playerId,
        Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>> defaultValueProvider,
        CancellationToken cancellationToken = default)
    {
        var path = this.GetPlayerProfilePath(playerId);

        var playerProfile = await this.BlobStorage
            .ReadJsonAsync<PlayerProfile>(
                fullPath: path,
                ignoreInvalidJson: true,
                options: this.BlobStorageOptions.JsonSerializerOptions,
                encoding: this.BlobStorageOptions.TextEncoding,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return playerProfile
            ?? await defaultValueProvider
                .Invoke(playerId, cancellationToken)
                .ConfigureAwait(false);
    }

    public async Task<PlayerProfile?> GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
        RankPlatformId platformId,
        string rankPlatformPlayerId,
        Func<RankPlatformId, string, CancellationToken, ValueTask<PlayerProfile?>> defaultValueProvider,
        CancellationToken cancellationToken = default)
    {
        // Step 1: Try O(1) index lookup
        var index = await this.LoadIndexAsync(cancellationToken).ConfigureAwait(false);
        var playerId = index.TryGetPlayerId(platformId.ToString(), rankPlatformPlayerId);

        if (playerId is not null)
        {
            var profile = await this.GetPlayerProfileOrDefaultAsync(
                new PlayerId(playerId),
                static (_, _) => ValueTask.FromResult<PlayerProfile?>(null),
                cancellationToken).ConfigureAwait(false);

            // Verify the profile still has this platform ID (consistency check)
            if (profile?.PlatformProfiles.GetValueOrDefault(platformId)?.PlatformPlayerId == rankPlatformPlayerId)
            {
                return profile;
            }

            // Index was stale, continue to legacy scan
        }

        // Step 2: Fallback to legacy scan (only reads profile.json files, not snapshots)
        var scannedProfile = await this
            .LegacyScanForPlayerProfileAsync(platformId, rankPlatformPlayerId, cancellationToken)
            .ConfigureAwait(false);

        if (scannedProfile is not null)
        {
            return scannedProfile;
        }

        return await defaultValueProvider
            .Invoke(platformId, rankPlatformPlayerId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Legacy scan that only reads profile.json files (not snapshots).
    /// Used as fallback when index lookup fails.
    /// </summary>
    private async Task<PlayerProfile?> LegacyScanForPlayerProfileAsync(
        RankPlatformId platformId,
        string rankPlatformPlayerId,
        CancellationToken cancellationToken)
    {
        // List only top-level directories (player folders), excluding _index folder
        var playerFolders = await this.BlobStorage
            .ListFilesAsync(
                new ListOptions
                {
                    FolderPath = this.GetBaseFolderPath(),
                    Recurse = false,  // FIXED: No longer recurses into snapshots
                },
                cancellationToken)
            .ToAsyncEnumerable()
            .SelectMany(x => x.ToAsyncEnumerable())
            .Where(blob => blob.IsFolder && !blob.Name.StartsWith("_"))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var folder in playerFolders)
        {
            var profilePath = Path.Combine(folder.FullPath, "profile.json");
            var profile = await this.BlobStorage
                .ReadJsonAsync<PlayerProfile>(
                    fullPath: profilePath,
                    ignoreInvalidJson: true,
                    options: this.BlobStorageOptions.JsonSerializerOptions,
                    encoding: this.BlobStorageOptions.TextEncoding,
                    cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            if (profile?.PlatformProfiles.GetValueOrDefault(platformId)?.PlatformPlayerId == rankPlatformPlayerId)
            {
                // Found it - update index for next time
                await this.UpdateIndexForProfileAsync(profile, cancellationToken).ConfigureAwait(false);
                return profile;
            }
        }

        return null;
    }
}
