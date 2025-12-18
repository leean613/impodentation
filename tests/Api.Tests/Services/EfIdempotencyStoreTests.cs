using Api.Data;
using Api.Models;
using Api.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Api.Tests.Services;

public class EfIdempotencyStoreTests
{
    private readonly Mock<IRedisCache> _redisCacheMock;
    private readonly Mock<ILogger<EfIdempotencyStore>> _loggerMock;
    private readonly DbContextOptions<AppDbContext> _dbOptions;

    public EfIdempotencyStoreTests()
    {
        _redisCacheMock = new Mock<IRedisCache>();
        _loggerMock = new Mock<ILogger<EfIdempotencyStore>>();
        
        // Setup in-memory database
        _dbOptions = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
    }

    [Fact]
    public async Task GetAsync_ShouldReturnNull_WhenRecordDoesNotExist()
    {
        // Arrange
        await using var context = new AppDbContext(_dbOptions);
        var store = new EfIdempotencyStore(context, _redisCacheMock.Object, _loggerMock.Object);

        // Act
        var result = await store.GetAsync("non-existent-key");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetAsync_ShouldReturnRecord_WhenRecordExists()
    {
        // Arrange
        await using var context = new AppDbContext(_dbOptions);
        var expectedRecord = new IdempotencyRecord
        {
            IdempotencyKey = "test-key",
            RequestHash = "hash123",
            HttpStatus = 200,
            ResponseBody = "{\"id\":1}",
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            Completed = true
        };
        context.IdempotencyRecords.Add(expectedRecord);
        await context.SaveChangesAsync();

        var store = new EfIdempotencyStore(context, _redisCacheMock.Object, _loggerMock.Object);

        // Act
        var result = await store.GetAsync("test-key");

        // Assert
        result.Should().NotBeNull();
        result!.IdempotencyKey.Should().Be("test-key");
        result.RequestHash.Should().Be("hash123");
        result.Completed.Should().BeTrue();
    }

    [Fact]
    public async Task SaveAsync_ShouldPersistRecord()
    {
        // Arrange
        await using var context = new AppDbContext(_dbOptions);
        var store = new EfIdempotencyStore(context, _redisCacheMock.Object, _loggerMock.Object);
        
        var record = new IdempotencyRecord
        {
            IdempotencyKey = "new-key",
            RequestHash = "hash456",
            HttpStatus = 201,
            ResponseBody = "{\"id\":2}",
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(1),
            Completed = false
        };

        // Act
        await store.SaveAsync(record);

        // Assert
        var saved = await context.IdempotencyRecords.FindAsync("new-key");
        saved.Should().NotBeNull();
        saved!.RequestHash.Should().Be("hash456");
        saved.Completed.Should().BeFalse();
    }

    [Fact]
    public async Task SaveCachedResponseAsync_ShouldCallRedisSetString()
    {
        // Arrange
        await using var context = new AppDbContext(_dbOptions);
        var store = new EfIdempotencyStore(context, _redisCacheMock.Object, _loggerMock.Object);
        
        var key = "cache-key";
        var responseJson = "{\"data\":\"test\"}";
        var status = 200;
        var ttl = TimeSpan.FromHours(1);

        // Act
        await store.SaveCachedResponseAsync(key, responseJson, status, ttl);

        // Assert
        _redisCacheMock.Verify(
            x => x.SetStringAsync(
                $"idem:{key}",
                It.Is<string>(s => s.Contains("200") && s.Contains(responseJson)),
                ttl),
            Times.Once);
    }

    [Fact]
    public async Task GetCachedResponseAsync_ShouldReturnNull_WhenCacheKeyDoesNotExist()
    {
        // Arrange
        await using var context = new AppDbContext(_dbOptions);
        _redisCacheMock.Setup(x => x.GetStringAsync(It.IsAny<string>()))
            .ReturnsAsync((string?)null);
        
        var store = new EfIdempotencyStore(context, _redisCacheMock.Object, _loggerMock.Object);

        // Act
        var result = await store.GetCachedResponseAsync("missing-key");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetCachedResponseAsync_ShouldReturnResponse_WhenCacheHit()
    {
        // Arrange
        await using var context = new AppDbContext(_dbOptions);
        var cachedJson = "{\"status\":201,\"body\":\"{\\\"id\\\":123}\"}";
        _redisCacheMock.Setup(x => x.GetStringAsync("idem:cached-key"))
            .ReturnsAsync(cachedJson);
        
        var store = new EfIdempotencyStore(context, _redisCacheMock.Object, _loggerMock.Object);

        // Act
        var result = await store.GetCachedResponseAsync("cached-key");

        // Assert
        result.Should().NotBeNull();
        result!.Value.status.Should().Be(201);
        result.Value.body.Should().Be("{\"id\":123}");
    }
}
