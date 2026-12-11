namespace ShopHub.IntegrationTests.Infrastructure;

/// <summary>
/// The one place integration tests wait: poll a condition until it holds or the time is up (L254). A fixed
/// <c>Task.Delay</c> is either too short on a busy runner (flaky) or longer than needed (slow); the source scan
/// <c>Integration_tests_wait_for_a_condition_not_for_a_fixed_time</c> refuses one anywhere else.
/// </summary>
public static class Eventually
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(50);

    /// <summary>True as soon as <paramref name="condition"/> holds; false when it still does not after <paramref name="timeout"/>.</summary>
    public static async Task<bool> TrueAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            if (await condition()) return true;
            if (DateTime.UtcNow >= deadline) return false;
            await Task.Delay(Step);
        }
    }

    public static Task<bool> TrueAsync(Func<bool> condition, TimeSpan timeout) => TrueAsync(() => Task.FromResult(condition()), timeout);

    /// <summary>The first value <paramref name="read"/> gives that is not null, or a <see cref="TimeoutException"/>.</summary>
    public static async Task<T> ValueAsync<T>(Func<T?> read, TimeSpan timeout, string what) where T : struct
    {
        T? value = null;
        if (await TrueAsync(() => (value = read()) is not null, timeout)) return value!.Value;
        throw new TimeoutException($"Timed out waiting for {what}");
    }
}
