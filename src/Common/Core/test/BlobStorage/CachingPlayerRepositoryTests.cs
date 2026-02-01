using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Moq;
using RankOverlay;
using RankOverlay.Web.BlazorWasm.Server.BlobStorage;
using Xunit;

namespace RankOverlay.Core.Tests.BlobStorage;

public class CachingPlayerRepositoryTests
{
    private readonly Mock<IPlayerRepository> _innerMock;
    private readonly IMemoryCache _cache;
    private readonly ProfileCacheOptions _options;
    private readonly CachingPlayerRepository _sut;

    public CachingPlayerRepositoryTests()
    {
        this._innerMock = new Mock<IPlayerRepository>();
        this._cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 100 });
        this._options = new ProfileCacheOptions
        {
            Enabled = true,
            DefaultTTL = TimeSpan.FromMinutes(5),
            NegativeCacheTTL = TimeSpan.FromMinutes(1),
            UseSlidingExpiration = true
        };
        this._sut = new CachingPlayerRepository(
            this._innerMock.Object,
            this._cache,
            Options.Create(this._options));
    }

    #region GetPlayerProfileOrDefaultAsync - Cache Miss Tests

    [Fact]
    public async Task GetPlayerProfileOrDefaultAsync_ShouldCallInner_OnFirstCall()
    {
        // Arrange
        var playerId = PlayerId.New();
        var expectedProfile = CreateTestProfile(playerId);
        this._innerMock
            .Setup(x => x.GetPlayerProfileOrDefaultAsync(
                playerId,
                It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedProfile);

        // Act
        var result = await this._sut.GetPlayerProfileOrDefaultAsync(
            playerId,
            async (_, _) => null);

        // Assert
        Assert.Same(expectedProfile, result);
        this._innerMock.Verify(x => x.GetPlayerProfileOrDefaultAsync(
            playerId,
            It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region GetPlayerProfileOrDefaultAsync - Cache Hit Tests

    [Fact]
    public async Task GetPlayerProfileOrDefaultAsync_ShouldReturnCachedProfile_OnSecondCall()
    {
        // Arrange
        var playerId = PlayerId.New();
        var expectedProfile = CreateTestProfile(playerId);
        this._innerMock
            .Setup(x => x.GetPlayerProfileOrDefaultAsync(
                playerId,
                It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedProfile);

        // Act
        var firstResult = await this._sut.GetPlayerProfileOrDefaultAsync(
            playerId,
            async (_, _) => null);
        var secondResult = await this._sut.GetPlayerProfileOrDefaultAsync(
            playerId,
            async (_, _) => null);

        // Assert
        Assert.Same(expectedProfile, firstResult);
        Assert.Same(expectedProfile, secondResult);
        // Inner repository should only be called once - second call uses cache
        this._innerMock.Verify(x => x.GetPlayerProfileOrDefaultAsync(
            playerId,
            It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region GetPlayerProfileOrDefaultAsync - Negative Cache Tests

    [Fact]
    public async Task GetPlayerProfileOrDefaultAsync_ShouldCacheNullResult()
    {
        // Arrange
        var playerId = PlayerId.New();
        this._innerMock
            .Setup(x => x.GetPlayerProfileOrDefaultAsync(
                playerId,
                It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((PlayerProfile?)null);

        // Act
        var firstResult = await this._sut.GetPlayerProfileOrDefaultAsync(
            playerId,
            async (_, _) => null);
        var secondResult = await this._sut.GetPlayerProfileOrDefaultAsync(
            playerId,
            async (_, _) => null);

        // Assert
        Assert.Null(firstResult);
        Assert.Null(secondResult);
        // Negative cache should prevent second call to inner
        this._innerMock.Verify(x => x.GetPlayerProfileOrDefaultAsync(
            playerId,
            It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region GetPlayerProfileOrDefaultAsync - Disabled Cache Tests

    [Fact]
    public async Task GetPlayerProfileOrDefaultAsync_ShouldBypassCache_WhenDisabled()
    {
        // Arrange
        var playerId = PlayerId.New();
        var profile = CreateTestProfile(playerId);
        
        // Disable cache
        var disabledOptions = new ProfileCacheOptions { Enabled = false };
        var sut = new CachingPlayerRepository(
            this._innerMock.Object,
            this._cache,
            Options.Create(disabledOptions));

        this._innerMock
            .Setup(x => x.GetPlayerProfileOrDefaultAsync(
                playerId,
                It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(profile);

        // Act
        await sut.GetPlayerProfileOrDefaultAsync(playerId, async (_, _) => null);
        await sut.GetPlayerProfileOrDefaultAsync(playerId, async (_, _) => null);

        // Assert - inner called twice (cache bypassed)
        this._innerMock.Verify(x => x.GetPlayerProfileOrDefaultAsync(
            playerId,
            It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    #endregion

    #region GetPlayerProfileFromRankPlatformIdOrDefaultAsync - Cache Miss Tests

    [Fact]
    public async Task GetPlayerProfileFromRankPlatformIdOrDefaultAsync_ShouldCallInner_OnFirstCall()
    {
        // Arrange
        var platformId = RankPlatformId.WellKnownPlatforms.ScoreSaber;
        var platformPlayerId = "76561198012345678";
        var playerId = PlayerId.New();
        var expectedProfile = CreateTestProfileWithPlatform(playerId, platformId, platformPlayerId);

        this._innerMock
            .Setup(x => x.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
                platformId,
                platformPlayerId,
                It.IsAny<Func<RankPlatformId, string, CancellationToken, ValueTask<PlayerProfile?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedProfile);

        // Act
        var result = await this._sut.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
            platformId,
            platformPlayerId,
            async (_, _, _) => null);

        // Assert
        Assert.Same(expectedProfile, result);
        this._innerMock.Verify(x => x.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
            platformId,
            platformPlayerId,
            It.IsAny<Func<RankPlatformId, string, CancellationToken, ValueTask<PlayerProfile?>>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region GetPlayerProfileFromRankPlatformIdOrDefaultAsync - Cache Hit Tests

    [Fact]
    public async Task GetPlayerProfileFromRankPlatformIdOrDefaultAsync_ShouldReturnCachedProfile_OnSecondCall()
    {
        // Arrange
        var platformId = RankPlatformId.WellKnownPlatforms.ScoreSaber;
        var platformPlayerId = "76561198012345678";
        var playerId = PlayerId.New();
        var expectedProfile = CreateTestProfileWithPlatform(playerId, platformId, platformPlayerId);

        this._innerMock
            .Setup(x => x.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
                platformId,
                platformPlayerId,
                It.IsAny<Func<RankPlatformId, string, CancellationToken, ValueTask<PlayerProfile?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedProfile);

        // Act
        var firstResult = await this._sut.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
            platformId,
            platformPlayerId,
            async (_, _, _) => null);
        var secondResult = await this._sut.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
            platformId,
            platformPlayerId,
            async (_, _, _) => null);

        // Assert
        Assert.Same(expectedProfile, firstResult);
        Assert.Same(expectedProfile, secondResult);
        // Should only call inner once - second call uses cache
        this._innerMock.Verify(x => x.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
            platformId,
            platformPlayerId,
            It.IsAny<Func<RankPlatformId, string, CancellationToken, ValueTask<PlayerProfile?>>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region GetPlayerProfileFromRankPlatformIdOrDefaultAsync - Negative Cache Tests

    [Fact]
    public async Task GetPlayerProfileFromRankPlatformIdOrDefaultAsync_ShouldCacheNullResult()
    {
        // Arrange
        var platformId = RankPlatformId.WellKnownPlatforms.ScoreSaber;
        var platformPlayerId = "76561198012345678";

        this._innerMock
            .Setup(x => x.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
                platformId,
                platformPlayerId,
                It.IsAny<Func<RankPlatformId, string, CancellationToken, ValueTask<PlayerProfile?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((PlayerProfile?)null);

        // Act
        var firstResult = await this._sut.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
            platformId,
            platformPlayerId,
            async (_, _, _) => null);
        var secondResult = await this._sut.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
            platformId,
            platformPlayerId,
            async (_, _, _) => null);

        // Assert
        Assert.Null(firstResult);
        Assert.Null(secondResult);
        // Negative cache should prevent second call
        this._innerMock.Verify(x => x.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
            platformId,
            platformPlayerId,
            It.IsAny<Func<RankPlatformId, string, CancellationToken, ValueTask<PlayerProfile?>>>(),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    #endregion

    #region Two-Level Cache Tests

    [Fact]
    public async Task PlatformLookup_ShouldUsePrimaryCacheAfterFirstLookup()
    {
        // Arrange
        var platformId = RankPlatformId.WellKnownPlatforms.ScoreSaber;
        var platformPlayerId = "76561198012345678";
        var playerId = PlayerId.New();
        var expectedProfile = CreateTestProfileWithPlatform(playerId, platformId, platformPlayerId);

        // Set up platform lookup
        this._innerMock
            .Setup(x => x.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
                platformId,
                platformPlayerId,
                It.IsAny<Func<RankPlatformId, string, CancellationToken, ValueTask<PlayerProfile?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedProfile);

        // Set up direct playerId lookup (should not be called if two-level cache works)
        this._innerMock
            .Setup(x => x.GetPlayerProfileOrDefaultAsync(
                playerId,
                It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedProfile);

        // Act
        // First: lookup by platform
        var resultByPlatform = await this._sut.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
            platformId,
            platformPlayerId,
            async (_, _, _) => null);

        // Second: lookup by PlayerId directly (should use primary cache)
        var resultByPlayerId = await this._sut.GetPlayerProfileOrDefaultAsync(
            playerId,
            async (_, _) => null);

        // Assert
        Assert.Same(expectedProfile, resultByPlatform);
        Assert.Same(expectedProfile, resultByPlayerId);

        // Platform lookup called once
        this._innerMock.Verify(x => x.GetPlayerProfileFromRankPlatformIdOrDefaultAsync(
            platformId,
            platformPlayerId,
            It.IsAny<Func<RankPlatformId, string, CancellationToken, ValueTask<PlayerProfile?>>>(),
            It.IsAny<CancellationToken>()), Times.Once);

        // Direct PlayerId lookup should NOT be called - profile is already in primary cache
        this._innerMock.Verify(x => x.GetPlayerProfileOrDefaultAsync(
            playerId,
            It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region CreatePlayerProfileAsync Tests

    [Fact]
    public async Task CreatePlayerProfileAsync_ShouldCacheNewlyCreatedProfile()
    {
        // Arrange
        var playerId = PlayerId.New();
        var platformId = RankPlatformId.WellKnownPlatforms.ScoreSaber;
        var platformPlayerId = "76561198012345678";
        var createdProfile = CreateTestProfileWithPlatform(playerId, platformId, platformPlayerId);

        this._innerMock
            .Setup(x => x.CreatePlayerProfileAsync(
                It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(createdProfile);

        this._innerMock
            .Setup(x => x.GetPlayerProfileOrDefaultAsync(
                playerId,
                It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(createdProfile);

        // Act
        var created = await this._sut.CreatePlayerProfileAsync(async (pid, _) => createdProfile);
        var fetched = await this._sut.GetPlayerProfileOrDefaultAsync(
            playerId,
            async (_, _) => null);

        // Assert
        Assert.Same(createdProfile, created);
        Assert.Same(createdProfile, fetched);

        // Profile should be cached after creation - no additional inner call needed
        this._innerMock.Verify(x => x.GetPlayerProfileOrDefaultAsync(
            playerId,
            It.IsAny<Func<PlayerId, CancellationToken, ValueTask<PlayerProfile?>>>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion

    #region Helper Methods

    private static PlayerProfile CreateTestProfile(PlayerId playerId)
    {
        return new PlayerProfile
        {
            Id = playerId,
            DisplayName = $"TestPlayer_{playerId}",
            PlatformProfiles = new Dictionary<RankPlatformId, PlatformPlayerProfile>()
        };
    }

    private static PlayerProfile CreateTestProfileWithPlatform(
        PlayerId playerId,
        RankPlatformId platformId,
        string platformPlayerId)
    {
        return new PlayerProfile
        {
            Id = playerId,
            DisplayName = $"TestPlayer_{playerId}",
            PlatformProfiles = new Dictionary<RankPlatformId, PlatformPlayerProfile>
            {
                [platformId] = new PlatformPlayerProfile
                {
                    PlatformId = platformId,
                    PlatformPlayerId = platformPlayerId
                }
            }
        };
    }

    #endregion
}
