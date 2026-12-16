using System.Net.Sockets;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using ShopHub.Api.ErrorHandling;
using StackExchange.Redis;

namespace ShopHub.UnitTests;

/// <summary>
/// Deep test round L (local recovery): with Redis stopped, signing in was a 500 "lỗi hệ thống" after five seconds. An outage of
/// a dependency is a 503 with Retry-After; an error the database itself returned keeps its own mapping.
/// </summary>
public class DependencyOutageTests
{
    private static async Task<(int Status, string? RetryAfter)> HandleAsync(Exception e)
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        await new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance).TryHandleAsync(context, e, CancellationToken.None);
        return (context.Response.StatusCode, context.Response.Headers.RetryAfter.FirstOrDefault());
    }

    [Fact]
    public async Task Redis_or_database_unreachable_is_a_503_the_client_may_retry()
    {
        var redis = new RedisConnectionException(ConnectionFailureType.UnableToConnect, "It was not possible to connect to the redis server(s).");
        (await HandleAsync(redis)).Should().Be((503, "30"));
        (await HandleAsync(new InvalidOperationException("wrapped", redis))).Status.Should().Be(503);
        (await HandleAsync(new RedisTimeoutException("Timeout awaiting response", CommandStatus.WaitingToBeSent))).Status.Should().Be(503);
        (await HandleAsync(new Npgsql.NpgsqlException("Failed to connect", new SocketException((int)SocketError.ConnectionRefused)))).Status.Should().Be(503);
    }

    [Fact]
    public async Task An_ordinary_fault_stays_a_500()
    {
        (await HandleAsync(new InvalidOperationException("bug"))).Should().Be((500, null));
        GlobalExceptionHandler.DependencyDown(new Npgsql.NpgsqlException("bad statement")).Should().BeFalse();
    }
}
