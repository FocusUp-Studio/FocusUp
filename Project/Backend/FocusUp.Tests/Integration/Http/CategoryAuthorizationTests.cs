using System.Net;
using System.Net.Http.Json;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class CategoryAuthorizationTests
{
    [Fact]
    public async AsyncTask InvalidBodyCannotBypassCategoryAuthenticationOrChangeData()
    {
        using var host = new ApiHost();
        using var anonymous = host.Client();
        using var owner = await host.User("category-security-owner");

        var created = await owner.PostAsJsonAsync("/api/categories", new { name = "Original", color = "#123456" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = await created.Content.ReadFromJsonAsync<int>();
        string url = $"/api/categories/{id}";

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/categories", JsonContent.Create<object?>(null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsync(url, JsonContent.Create<object?>(null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync("/api/categories", JsonContent.Create<object?>(null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsync(url, JsonContent.Create<object?>(null))).StatusCode);

        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM Category WHERE name = 'Original'"));
    }
}
