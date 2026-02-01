using RankOverlay.Web.BlazorWasm.Server.BlobStorage;
using Xunit;

namespace RankOverlay.Tests.BlobStorage;

public class PlayerPlatformIndexTests
{
    [Fact]
    public void CreateKey_ShouldFormatCorrectly()
    {
        // Arrange
        var platformId = "scoresaber";
        var platformPlayerId = "76561198012345678";

        // Act
        var key = PlayerPlatformIndex.CreateKey(platformId, platformPlayerId);

        // Assert
        Assert.Equal("scoresaber:76561198012345678", key);
    }

    [Fact]
    public void AddOrUpdate_ShouldAddNewEntry()
    {
        // Arrange
        var index = new PlayerPlatformIndex();

        // Act
        index.AddOrUpdate("scoresaber", "12345", "player-001");

        // Assert
        var result = index.TryGetPlayerId("scoresaber", "12345");
        Assert.Equal("player-001", result);
    }

    [Fact]
    public void AddOrUpdate_ShouldUpdateExistingEntry()
    {
        // Arrange
        var index = new PlayerPlatformIndex();
        index.AddOrUpdate("scoresaber", "12345", "player-001");

        // Act
        index.AddOrUpdate("scoresaber", "12345", "player-002");

        // Assert
        var result = index.TryGetPlayerId("scoresaber", "12345");
        Assert.Equal("player-002", result);
    }

    [Fact]
    public void TryGetPlayerId_ShouldReturnNullForMissingEntry()
    {
        // Arrange
        var index = new PlayerPlatformIndex();

        // Act
        var result = index.TryGetPlayerId("scoresaber", "nonexistent");

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void Remove_ShouldRemoveEntry()
    {
        // Arrange
        var index = new PlayerPlatformIndex();
        index.AddOrUpdate("scoresaber", "12345", "player-001");

        // Act
        index.Remove("scoresaber", "12345");

        // Assert
        var result = index.TryGetPlayerId("scoresaber", "12345");
        Assert.Null(result);
    }

    [Fact]
    public void Remove_ShouldNotThrowForMissingEntry()
    {
        // Arrange
        var index = new PlayerPlatformIndex();

        // Act & Assert (should not throw)
        var exception = Record.Exception(() => index.Remove("scoresaber", "nonexistent"));
        Assert.Null(exception);
    }

    [Fact]
    public void MultiplePlatforms_ShouldBeIndependent()
    {
        // Arrange
        var index = new PlayerPlatformIndex();

        // Act
        index.AddOrUpdate("scoresaber", "12345", "player-001");
        index.AddOrUpdate("beatleader", "12345", "player-002");

        // Assert
        Assert.Equal("player-001", index.TryGetPlayerId("scoresaber", "12345"));
        Assert.Equal("player-002", index.TryGetPlayerId("beatleader", "12345"));
    }

    [Fact]
    public void Entries_ShouldBeAccessibleDirectly()
    {
        // Arrange
        var index = new PlayerPlatformIndex();
        index.AddOrUpdate("scoresaber", "12345", "player-001");
        index.AddOrUpdate("beatleader", "67890", "player-002");

        // Assert
        Assert.Equal(2, index.Entries.Count);
        Assert.True(index.Entries.ContainsKey("scoresaber:12345"));
        Assert.True(index.Entries.ContainsKey("beatleader:67890"));
    }
}
