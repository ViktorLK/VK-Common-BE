using System.Text;
using System.Text.Json;
using VK.Blocks.Core;
using VK.Blocks.Persistence.EFCore;
using VK.Blocks.Persistence.EFCore.Pagination.Internal;
using VK.Blocks.Testing;

namespace VK.Blocks.Persistence.UnitTests.Pagination;

public sealed class CursorSerializerTests
{
    private sealed record PageCursor(long Id, string Name);

    private sealed class SimpleJsonSerializer : IVKJsonSerializer
    {
        public string Serialize<T>(T value) => JsonSerializer.Serialize(value);
        public T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json);
        public object? Deserialize(string json, Type type) => JsonSerializer.Deserialize(json, type);
        public byte[] SerializeToUtf8Bytes<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value);
        public T? Deserialize<T>(ReadOnlySpan<byte> utf8Json) => JsonSerializer.Deserialize<T>(utf8Json);
        public ValueTask<T?> DeserializeAsync<T>(Stream stream, CancellationToken cancellationToken = default)
            => JsonSerializer.DeserializeAsync<T>(stream, cancellationToken: cancellationToken);
        public Task SerializeAsync<T>(Stream stream, T value, CancellationToken cancellationToken = default)
            => JsonSerializer.SerializeAsync(stream, value, cancellationToken: cancellationToken);
    }

    [Fact]
    public void SimpleCursorSerializer_ShouldRoundTripAndHandleMalformedTokens()
    {
        var serializer = new SimpleCursorSerializer(new SimpleJsonSerializer());
        var cursor = new PageCursor(42, "alpha");

        var token = serializer.Serialize(cursor);
        token.Should().NotBeNullOrWhiteSpace();

        var roundTrip = serializer.Deserialize<PageCursor>(token);
        roundTrip.Should().Be(cursor);

        serializer.Deserialize<PageCursor>(null).Should().BeNull();
        serializer.Deserialize<PageCursor>(string.Empty).Should().BeNull();
        serializer.Deserialize<PageCursor>("not-valid-base64!!!").Should().BeNull();
        serializer.Deserialize<PageCursor>(Convert.ToBase64String(Encoding.UTF8.GetBytes("{invalid-json"))).Should().BeNull();
    }

    [Fact]
    public void SecureCursorSerializer_WithoutSigningKey_ShouldThrowInvalidOperationException()
    {
        var act = () => new SecureCursorSerializer(
            new VKPaginationOptions { SigningKey = "   " },
            new SimpleJsonSerializer());

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void SecureCursorSerializer_ShouldRoundTripValidToken()
    {
        var fakeTime = new VKFakeTimeProvider(new DateTimeOffset(2026, 8, 1, 12, 0, 0, TimeSpan.Zero));
        var serializer = new SecureCursorSerializer(
            new VKPaginationOptions
            {
                UseSecureSerializer = true,
                SigningKey = "super-secret-hmac-key-for-unit-tests",
                DefaultExpiry = TimeSpan.FromMinutes(30)
            },
            new SimpleJsonSerializer(),
            fakeTime);

        var cursor = new PageCursor(100, "beta");
        var token = serializer.Serialize(cursor);
        token.Should().Contain(".");

        var restored = serializer.Deserialize<PageCursor>(token);
        restored.Should().Be(cursor);
    }

    [Fact]
    public void SecureCursorSerializer_WhenTokenTamperedOrWrongKey_ShouldReturnNull()
    {
        var fakeTime = new VKFakeTimeProvider(new DateTimeOffset(2026, 8, 1, 12, 0, 0, TimeSpan.Zero));
        var serializerA = new SecureCursorSerializer(
            new VKPaginationOptions { SigningKey = "key-A-1234567890" },
            new SimpleJsonSerializer(),
            fakeTime);
        var serializerB = new SecureCursorSerializer(
            new VKPaginationOptions { SigningKey = "key-B-0987654321" },
            new SimpleJsonSerializer(),
            fakeTime);

        var token = serializerA.Serialize(new PageCursor(7, "item"));

        // Different signing key rejects token
        serializerB.Deserialize<PageCursor>(token).Should().BeNull();

        // Tampered payload rejects token
        var parts = token.Split('.');
        var tamperedPayload = Convert.ToBase64String(Encoding.UTF8.GetBytes("{\"Version\":1,\"Data\":{\"Id\":999,\"Name\":\"hacked\"}}"));
        serializerA.Deserialize<PageCursor>($"{tamperedPayload}.{parts[1]}").Should().BeNull();

        // Missing dot / malformed base64 returns null
        serializerA.Deserialize<PageCursor>("nodot").Should().BeNull();
        serializerA.Deserialize<PageCursor>("invalid.base64!!!").Should().BeNull();
    }

    [Fact]
    public void SecureCursorSerializer_WhenExpired_ShouldReturnNull()
    {
        var fakeTime = new VKFakeTimeProvider(new DateTimeOffset(2026, 8, 1, 12, 0, 0, TimeSpan.Zero));
        var serializer = new SecureCursorSerializer(
            new VKPaginationOptions
            {
                SigningKey = "expiry-secret-key",
                DefaultExpiry = TimeSpan.FromMinutes(5)
            },
            new SimpleJsonSerializer(),
            fakeTime);

        var token = serializer.Serialize(new PageCursor(55, "expiring"));

        fakeTime.Advance(TimeSpan.FromMinutes(4));
        serializer.Deserialize<PageCursor>(token).Should().NotBeNull();

        fakeTime.Advance(TimeSpan.FromMinutes(2));
        serializer.Deserialize<PageCursor>(token).Should().BeNull();
    }
}
