using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace TodoistExtension;

public sealed class TodoistUnauthorizedException : Exception
{
    public TodoistUnauthorizedException() : base("Invalid or missing Todoist API token.") { }
}

public interface ITodoistApi
{
    Task<TodoistTask> QuickAddAsync(string text, CancellationToken ct);
    Task<IReadOnlyList<TodoistTask>> GetTodayAndOverdueAsync(CancellationToken ct);
    Task<IReadOnlyList<TodoistProject>> GetProjectsAsync(CancellationToken ct);
    Task<IReadOnlyList<TodoistTask>> GetProjectTasksAsync(string projectId, CancellationToken ct);
    Task CloseAsync(string id, CancellationToken ct);
    Task PostponeAsync(TodoistTask task, PostponeTarget target, DateOnly today, CancellationToken ct);
}

public sealed class TodoistClient : ITodoistApi
{
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static readonly Uri BaseUrl = new("https://api.todoist.com/api/v1/");
    private readonly HttpClient _http;
    private readonly Func<string> _token;
    private readonly TimeZoneInfo _zone;

    public TodoistClient(HttpClient http, Func<string> token) : this(http, token, TimeZoneInfo.Local) { }
    public TodoistClient(HttpClient http, Func<string> token, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(zone);
        _http = http;
        _token = token;
        _zone = zone;
    }

    public static TodoistClient Create(Func<string> token) => new(SharedHttp, token);

    public async Task<TodoistTask> QuickAddAsync(string text, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var json = await SendAsync(HttpMethod.Post, "tasks/quick", TodoistJson.QuickAddBody(text), ct).ConfigureAwait(false);
        using var document = JsonDocument.Parse(json);
        return TodoistJson.ParseTask(document.RootElement, _zone);
    }

    public async Task<IReadOnlyList<TodoistTask>> GetTodayAndOverdueAsync(CancellationToken ct)
    {
        var tasks = new List<TodoistTask>();
        string? cursor = null;
        do
        {
            var path = "tasks/filter?query=" + Uri.EscapeDataString("today | overdue") + "&limit=200" + CursorQuery(cursor);
            var page = TodoistJson.ParseTaskPage(await SendAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false), _zone);
            tasks.AddRange(page.Tasks);
            cursor = page.NextCursor;
        } while (!string.IsNullOrEmpty(cursor));
        return tasks.ToArray();
    }

    public async Task<IReadOnlyList<TodoistTask>> GetProjectTasksAsync(string projectId, CancellationToken ct)
    {
        var tasks = new List<TodoistTask>();
        string? cursor = null;
        do
        {
            var path = "tasks?project_id=" + Uri.EscapeDataString(projectId) + "&limit=200" + CursorQuery(cursor);
            var page = TodoistJson.ParseTaskPage(await SendAsync(HttpMethod.Get, path, null, ct).ConfigureAwait(false), _zone);
            tasks.AddRange(page.Tasks);
            cursor = page.NextCursor;
        } while (!string.IsNullOrEmpty(cursor));
        return tasks.ToArray();
    }

    public async Task<IReadOnlyList<TodoistProject>> GetProjectsAsync(CancellationToken ct)
    {
        var projects = new List<TodoistProject>();
        string? cursor = null;
        do
        {
            var page = TodoistJson.ParseProjectPage(await SendAsync(HttpMethod.Get, "projects?limit=200" + CursorQuery(cursor), null, ct).ConfigureAwait(false));
            projects.AddRange(page.Projects);
            cursor = page.NextCursor;
        } while (!string.IsNullOrEmpty(cursor));
        return projects.ToArray();
    }

    public async Task CloseAsync(string id, CancellationToken ct) =>
        _ = await SendAsync(HttpMethod.Post, "tasks/" + Uri.EscapeDataString(id) + "/close", null, ct).ConfigureAwait(false);

    public async Task PostponeAsync(TodoistTask task, PostponeTarget target, DateOnly today, CancellationToken ct)
    {
        var body = PostponeRequest.Body(task, target, today, _zone) ?? throw new InvalidOperationException("Recurring tasks cannot be postponed safely.");
        _ = await SendAsync(HttpMethod.Post, "tasks/" + Uri.EscapeDataString(task.Id), body, ct).ConfigureAwait(false);
    }

    private static string CursorQuery(string? cursor) => string.IsNullOrEmpty(cursor) ? "" : "&cursor=" + Uri.EscapeDataString(cursor);

    private async Task<string> SendAsync(HttpMethod method, string path, string? body, CancellationToken ct)
    {
        var token = _token();
        if (string.IsNullOrWhiteSpace(token)) throw new TodoistUnauthorizedException();
        using var request = new HttpRequestMessage(method, new Uri(BaseUrl, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new TodoistUnauthorizedException();
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Todoist returned HTTP {(int)response.StatusCode} ({response.StatusCode}).", null, response.StatusCode);
        return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }
}
