using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace TodoistExtension.Tests;

public class TodoistClientTests
{
    private const string TaskJson = """{"id":"abcXYZ9","content":"Test task","project_id":"projA","priority":4,"labels":[],"due":null,"day_order":-1,"child_order":1}""";
    private static readonly DateOnly Today = new(2026, 11, 26);

    private sealed record RecordedRequest(HttpMethod Method, Uri Uri, string? Authorization, string? ContentType, string? Charset, string? Body);

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];
        public Queue<HttpResponseMessage> Responses { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new(request.Method, request.RequestUri!, request.Headers.Authorization?.ToString(),
                request.Content?.Headers.ContentType?.MediaType, request.Content?.Headers.ContentType?.CharSet,
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            return Responses.Count > 0 ? Responses.Dequeue() : new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private static TodoistClient Client(HttpClient http, string token = "test-token") => new(http, () => token, TimeZoneInfo.Utc);

    [Fact]
    public async Task GetTodayAndOverdue_FollowsCursorUntilNull()
    {
        using var handler = new RecordingHandler();
        handler.Responses.Enqueue(Json("{\"results\":[" + TaskJson + "],\"next_cursor\":\"next+/=\"}"));
        handler.Responses.Enqueue(Json("{\"results\":[" + TaskJson.Replace("abcXYZ9", "second", StringComparison.Ordinal) + "],\"next_cursor\":null}"));
        using var http = new HttpClient(handler);
        var tasks = await Client(http).GetTodayAndOverdueAsync(CancellationToken.None);
        Assert.Equal(2, tasks.Count);
        Assert.Equal("abcXYZ9", tasks[0].Id);
        Assert.Equal("second", tasks[1].Id);
        Assert.Equal(2, handler.Requests.Count);
        foreach (var request in handler.Requests)
        {
            Assert.Equal("https://api.todoist.com/api/v1/tasks/filter", request.Uri.GetLeftPart(UriPartial.Path));
            Assert.Contains("query=today%20%7C%20overdue", request.Uri.Query, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("limit=200", request.Uri.Query, StringComparison.Ordinal);
        }
        Assert.Contains("cursor=next%2B%2F%3D", handler.Requests[1].Uri.Query, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetProjects_FollowsCursorUntilNull()
    {
        using var handler = new RecordingHandler();
        handler.Responses.Enqueue(Json("""{"results":[{"id":"projB","name":"First"}],"next_cursor":"next"}"""));
        handler.Responses.Enqueue(Json("""{"results":[{"id":"projA","name":"Second"}],"next_cursor":null}"""));
        using var http = new HttpClient(handler);
        var projects = await Client(http).GetProjectsAsync(CancellationToken.None);
        Assert.Equal(new[] { new TodoistProject("projB", "First"), new TodoistProject("projA", "Second") }, projects);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("?limit=200&cursor=next", handler.Requests[1].Uri.Query);
    }

    [Fact]
    public async Task Requests_SendBearerToken()
    {
        using var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        await Client(http).CloseAsync("abcXYZ9", CancellationToken.None);
        Assert.Equal("Bearer test-token", Assert.Single(handler.Requests).Authorization);
    }

    private static Task Call(TodoistClient client, int operation) => operation switch
    {
        0 => client.QuickAddAsync("test", CancellationToken.None),
        1 => client.GetTodayAndOverdueAsync(CancellationToken.None),
        2 => client.GetProjectsAsync(CancellationToken.None),
        3 => client.CloseAsync("abcXYZ9", CancellationToken.None),
        5 => client.GetProjectTasksAsync("projA", CancellationToken.None),
        _ => client.PostponeAsync(TaskSorterTests.Make("abcXYZ9"), PostponeTarget.Tomorrow, Today, CancellationToken.None),
    };

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public async Task AnyCall_401_ThrowsUnauthorized(int operation)
    {
        using var handler = new RecordingHandler();
        handler.Responses.Enqueue(new(HttpStatusCode.Unauthorized));
        using var http = new HttpClient(handler);
        await Assert.ThrowsAsync<TodoistUnauthorizedException>(() => Call(Client(http), operation));
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public async Task AnyCall_EmptyOrWhitespaceToken_ThrowsUnauthorizedWithoutHttp(string token)
    {
        using var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        for (var operation = 0; operation < 6; operation++)
            await Assert.ThrowsAsync<TodoistUnauthorizedException>(() => Call(Client(http, token), operation));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task GetProjectTasks_FollowsCursorAndEscapesId()
    {
        using var handler = new RecordingHandler();
        handler.Responses.Enqueue(Json("{\"results\":[" + TaskJson + "],\"next_cursor\":\"next+/=\"}"));
        handler.Responses.Enqueue(Json("{\"results\":[" + TaskJson.Replace("abcXYZ9", "second", StringComparison.Ordinal) + "],\"next_cursor\":null}"));
        using var http = new HttpClient(handler);
        var tasks = await Client(http).GetProjectTasksAsync("a&b /+", CancellationToken.None);
        Assert.Equal(2, tasks.Count);
        Assert.Equal("second", tasks[1].Id);
        Assert.Equal(2, handler.Requests.Count);
        foreach (var request in handler.Requests)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/api/v1/tasks", request.Uri.AbsolutePath);
            Assert.Contains("project_id=a%26b%20%2F%2B&limit=200", request.Uri.Query, StringComparison.OrdinalIgnoreCase);
        }
        Assert.DoesNotContain("cursor=", handler.Requests[0].Uri.Query, StringComparison.Ordinal);
        Assert.Contains("cursor=next%2B%2F%3D", handler.Requests[1].Uri.Query, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task QuickAdd_PostsBodyAndParsesTask()
    {
        const string text = "say \"hi\" 🎉 #Project with spaces p1";
        using var handler = new RecordingHandler();
        handler.Responses.Enqueue(Json(TaskJson));
        using var http = new HttpClient(handler);
        var task = await Client(http).QuickAddAsync(text, CancellationToken.None);
        Assert.Equal("abcXYZ9", task.Id);
        Assert.Equal("Test task", task.Content);
        Assert.Equal(1, task.PriorityLevel);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/api/v1/tasks/quick", request.Uri.AbsolutePath);
        Assert.Equal("application/json", request.ContentType);
        Assert.Equal("utf-8", request.Charset);
        using var body = JsonDocument.Parse(request.Body!);
        Assert.Equal(text, body.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Close_PostsToCloseEndpoint_Accepts204()
    {
        using var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        await Client(http).CloseAsync("abcXYZ9", CancellationToken.None);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/api/v1/tasks/abcXYZ9/close", request.Uri.AbsolutePath);
    }

    [Fact]
    public async Task AnyCall_OtherFailure_ThrowsHttpRequestExceptionWithStatus()
    {
        using var handler = new RecordingHandler();
        handler.Responses.Enqueue(new(HttpStatusCode.TooManyRequests));
        using var http = new HttpClient(handler);
        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => Client(http).CloseAsync("abc", CancellationToken.None));
        Assert.Contains("429", exception.Message, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.TooManyRequests, exception.StatusCode);
    }

    [Fact]
    public async Task Postpone_Recurring_ThrowsWithoutHttp()
    {
        using var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Client(http).PostponeAsync(
            TaskSorterTests.Make("abc", recurring: true), PostponeTarget.Tomorrow, Today, CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Postpone_Normal_PostsDueDate()
    {
        using var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        await Client(http).PostponeAsync(TaskSorterTests.Make("abc"), PostponeTarget.NextWeek, Today, CancellationToken.None);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/api/v1/tasks/abc", request.Uri.AbsolutePath);
        using var body = JsonDocument.Parse(request.Body!);
        Assert.Equal("2026-11-30", body.RootElement.GetProperty("due_date").GetString());
    }

    [Fact]
    public async Task QuickAdd_Whitespace_ThrowsWithoutHttp()
    {
        using var handler = new RecordingHandler();
        using var http = new HttpClient(handler);
        await Assert.ThrowsAsync<ArgumentException>(() => Client(http).QuickAddAsync("  ", CancellationToken.None));
        Assert.Empty(handler.Requests);
    }
}
