using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class CriticalAccessCoverageTests
{
    [Fact]
    public async AsyncTask CategoryLifecycleIsOwnerScopedAndRejectsDuplicateAndMissingRecords()
    {
        using var host = new ApiHost();
        using var owner = await host.User("category-owner");
        using var other = await host.User("category-intruder");
        var input = new { name = "Confidential planning", color = "#123456" };
        var created = await owner.PostAsJsonAsync("/api/categories", input);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = await created.Content.ReadFromJsonAsync<int>();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/categories", input)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await other.PostAsJsonAsync("/api/categories", input)).StatusCode);

        string url = $"/api/categories/{id}";
        var detail = await owner.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(input.name, detail.GetProperty("name").GetString());
        Assert.Equal(input.color, detail.GetProperty("color").GetString());
        var otherCategories = await other.GetFromJsonAsync<JsonElement[]>("/api/categories");
        Assert.DoesNotContain(otherCategories!, entry => entry.GetProperty("id").GetInt32() == id);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PutAsJsonAsync(url, new { name = "Unauthorized", color = "#000000" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync(url)).StatusCode);

        var update = new { name = "Renamed planning", color = "#abcdef" };
        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync(url, update)).StatusCode);
        var updated = await owner.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(update.name, updated.GetProperty("name").GetString());
        Assert.Equal(update.color, updated.GetProperty("color").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(url, new { name = " ", color = "#123456" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync(url, update)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.DeleteAsync(url)).StatusCode);
    }

    [Fact]
    public async AsyncTask TaskDetailAndMutationRejectOtherUsersAndMissingIds()
    {
        using var host = new ApiHost();
        using var owner = await host.User("task-owner");
        using var other = await host.User("task-intruder");
        int id = await ReportingTests.CreateTask(owner, "Confidential task");
        string url = $"/api/tasks/{id}";
        var update = new { title = "Updated task", description = "Updated details", difficulty = "Easy", durationMin = 30, status = "Open" };
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PutAsJsonAsync(url, update)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/tasks/-1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync("/api/tasks/-1", update)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.DeleteAsync("/api/tasks/-1")).StatusCode);

        var original = await owner.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal("Confidential task", original.GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(url, new { title = "Bad status", difficulty = "Easy", durationMin = 30, status = "999" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync(url, new { title = "Bad difficulty", difficulty = "999", durationMin = 30, status = "Open" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync(url, update)).StatusCode);
        var after = await owner.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(update.title, after.GetProperty("title").GetString());
    }
}
