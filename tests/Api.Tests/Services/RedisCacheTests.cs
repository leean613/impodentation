using Api.Services;
using FluentAssertions;
using Moq;
using StackExchange.Redis;
using Xunit;

namespace Api.Tests.Services;

public class RedisCacheTests
{
    private readonly Mock<IDatabase> _databaseMock;
    private readonly Mock<IConnectionMultiplexer> _multiplexerMock;

    public RedisCacheTests()
    {
        _databaseMock = new Mock<IDatabase>();
        _multiplexerMock = new Mock<IConnectionMultiplexer>();
        _multiplexerMock.Setup(x => x.GetDatabase(It.IsAny<int>(), It.IsAny<object>()))
            .Returns(_databaseMock.Object);
    }

    [Fact]
    public async Task SetStringAsync_ShouldCallStringSet()
    {
        // Arrange
        var cache = new RedisCache(_multiplexerMock.Object);
        var key = "test-key";
        var value = "test-value";
        var ttl = TimeSpan.FromMinutes(5);

        // Act
        await cache.SetStringAsync(key, value, ttl);

        // Assert
        _databaseMock.Verify(
            x => x.StringSetAsync(
                key,
                value,
                ttl,
                It.IsAny<bool>(),
                It.IsAny<When>(),
                It.IsAny<CommandFlags>()),
            Times.Once);
    }

    [Fact]
    public async Task GetStringAsync_ShouldReturnNull_WhenKeyDoesNotExist()
    {
        // Arrange
        _databaseMock.Setup(x => x.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(RedisValue.Null);
        
        var cache = new RedisCache(_multiplexerMock.Object);

        // Act
        var result = await cache.GetStringAsync("missing-key");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetStringAsync_ShouldReturnValue_WhenKeyExists()
    {
        // Arrange
        var expectedValue = "cached-value";
        _databaseMock.Setup(x => x.StringGetAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(new RedisValue(expectedValue));
        
        var cache = new RedisCache(_multiplexerMock.Object);

        // Act
        var result = await cache.GetStringAsync("existing-key");

        // Assert
        result.Should().Be(expectedValue);
    }

    [Fact]
    public async Task KeyExistsAsync_ShouldReturnTrue_WhenKeyExists()
    {
        // Arrange
        _databaseMock.Setup(x => x.KeyExistsAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(true);
        
        var cache = new RedisCache(_multiplexerMock.Object);

        // Act
        var result = await cache.KeyExistsAsync("existing-key");

        // Assert
        result.Should().BeTrue();
    }

    [Fact]
    public async Task KeyExistsAsync_ShouldReturnFalse_WhenKeyDoesNotExist()
    {
        // Arrange
        _databaseMock.Setup(x => x.KeyExistsAsync(It.IsAny<RedisKey>(), It.IsAny<CommandFlags>()))
            .ReturnsAsync(false);
        
        var cache = new RedisCache(_multiplexerMock.Object);

        // Act
        var result = await cache.KeyExistsAsync("missing-key");

        // Assert
        result.Should().BeFalse();
    }

    [Fact]
    public async Task RemoveAsync_ShouldCallKeyDelete()
    {
        // Arrange
        var cache = new RedisCache(_multiplexerMock.Object);
        var key = "key-to-remove";

        // Act
        await cache.RemoveAsync(key);

        // Assert
        _databaseMock.Verify(
            x => x.KeyDeleteAsync(key, It.IsAny<CommandFlags>()),
            Times.Once);
    }
}
