using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class EndpointContractsTests
{
    [Fact]
    public async AsyncTask BadgeDetailsIncludeMetadataAndOwnership()
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        int id = TestDatabaseHelper.InsertBadge(new Badge("First", "Complete a task", FocusUp.Domain.Enums.BadgeRuleType.tasks_completed, 1, BadgeRarity.Common, "#123456", "#FFFFFF"));
        var detail = await user.GetFromJsonAsync<JsonElement>($"/api/badges/{id}");
        Assert.Equal("First", detail.GetProperty("name").GetString());
        Assert.False(detail.GetProperty("hasBadge").GetBoolean());
        Assert.Equal("#123456", detail.GetProperty("primaryColor").GetString());
        var available = await user.GetFromJsonAsync<JsonElement[]>("/api/badges");
        Assert.Equal(id, Assert.Single(available!).GetProperty("id").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await user.GetAsync("/api/badges/-1")).StatusCode);
    }

    [Fact]
    public async AsyncTask TaskCompletionMapsOwnershipAndUnknownId()
    {
        using var host = new ApiHost();
        using var owner = await host.User("anna");
        using var other = await host.User("bob");
        int id = await ReportingTests.CreateTask(owner, "Task");
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync($"/api/tasks/{id}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsync("/api/tasks/-1/complete", null)).StatusCode);
    }

    [Fact]
    public async AsyncTask InvalidJsonRejectedByRequestPipeline()
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        var data = new StringContent("{", Encoding.UTF8, "application/json");
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsync("/api/tasks", data)).StatusCode);
    }

    [Theory]
    [InlineData(" ", "#000000")]
    [InlineData("Schule", "invalid")]
    public async AsyncTask InvalidCategoryRejected(string name, string color)
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/categories", new { name, color })).StatusCode);
    }
}
