using System.Diagnostics;
using System.Net;
using System.Text;

namespace WotCompanion.Tests;

public sealed class TestFailure(string message) : Exception(message);

/// <summary>Package-free test runner: register tests, run them, exit non-zero on failure.</summary>
public static class TestKit
{
    private static readonly List<(string Name, Func<Task> Body)> Tests = [];

    public static void Test(string name, Func<Task> body) => Tests.Add((name, body));

    public static void Equal<T>(T expected, T actual, string? context = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new TestFailure($"{context}{(context is null ? "" : ": ")}expected <{expected}> but was <{actual}>");
    }

    public static void True(bool condition, string message)
    {
        if (!condition) throw new TestFailure(message);
    }

    public static async Task<TEx> Throws<TEx>(Func<Task> body) where TEx : Exception
    {
        try
        {
            await body();
        }
        catch (TEx ex)
        {
            return ex;
        }
        throw new TestFailure($"expected {typeof(TEx).Name} to be thrown");
    }

    public static string FixturePath(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public static async Task<int> RunAllAsync(string? filter)
    {
        int passed = 0, failed = 0;
        foreach (var (name, body) in Tests.Where(t => filter is null || t.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))
        {
            var sw = Stopwatch.StartNew();
            try
            {
                await body();
                passed++;
                Console.WriteLine($"PASS {name} ({sw.ElapsedMilliseconds} ms)");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"FAIL {name}: {ex.GetType().Name}: {ex.Message}");
            }
        }
        Console.WriteLine($"{passed} passed, {failed} failed");
        return failed == 0 ? 0 : 1;
    }
}

/// <summary>
/// Serves canned API responses from Fixtures/. A route maps a URL path plus optional query
/// conditions to a fixture file. Every request is recorded.
/// </summary>
public sealed class FakeHandler : HttpMessageHandler
{
    private readonly List<(string Path, Dictionary<string, string> Query, string File)> _routes = [];
    public List<Uri> Requests { get; } = [];

    public FakeHandler Map(string path, string fixture, params (string Key, string Value)[] query)
    {
        _routes.Add((path, query.ToDictionary(q => q.Key, q => q.Value), fixture));
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;
        Requests.Add(uri);
        var query = ParseQuery(uri.Query);

        // Most specific route (most query conditions) wins.
        var route = _routes
            .Where(r => r.Path == uri.AbsolutePath && r.Query.All(q => query.TryGetValue(q.Key, out var v) && v == q.Value))
            .OrderByDescending(r => r.Query.Count)
            .FirstOrDefault();

        if (route.File is null)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("no route") });

        var path = TestKit.FixturePath(route.File);
        HttpContent content = route.File.EndsWith(".json")
            ? new StringContent(File.ReadAllText(path), Encoding.UTF8, "application/json")
            : new ByteArrayContent(File.ReadAllBytes(path));
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }

    public static Dictionary<string, string> ParseQuery(string query) =>
        query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .GroupBy(p => Uri.UnescapeDataString(p[0]))
            .ToDictionary(g => g.Key, g => Uri.UnescapeDataString(g.Last().ElementAtOrDefault(1) ?? ""));
}

/// <summary>A clock the test moves by hand.</summary>
public sealed class FixedTime(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}
