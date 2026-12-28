using System.Security.Claims;
using FocusUp.Application.DTOs;
using FocusUp.Controllers;
using FocusUp.Tests.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace FocusUp.Tests.Controllers;

public class CriticalControllerClaimsTests
{
    private static T WithPrincipal<T>(IServiceProvider services, ClaimsPrincipal principal) where T : ControllerBase
    {
        var controller = ActivatorUtilities.CreateInstance<T>(services);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = principal }
        };
        return controller;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-integer")]
    [InlineData("999999999999999999999")]
    public void ProtectedActionsRejectMissingAndMalformedIdentityEvenWithoutMiddleware(string? subject)
    {
        using var host = new ApiHost();
        using var client = host.Client();
        using var scope = host.Services.CreateScope();
        var identity = subject is null
            ? new ClaimsIdentity()
            : new ClaimsIdentity(new[] { new Claim("sub", subject) }, "test");
        var principal = new ClaimsPrincipal(identity);
        var auth = WithPrincipal<AuthController>(scope.ServiceProvider, principal);
        var task = WithPrincipal<TasksController>(scope.ServiceProvider, principal);
        var category = WithPrincipal<CategoriesController>(scope.ServiceProvider, principal);
        var badge = WithPrincipal<BadgesController>(scope.ServiceProvider, principal);
        var stats = WithPrincipal<StatsController>(scope.ServiceProvider, principal);
        var dashboard = WithPrincipal<DashboardController>(scope.ServiceProvider, principal);
        var create = new CreateTaskRequest { Title = "Test task", Difficulty = "Easy", DurationMin = 5 };
        var update = new UpdateTaskRequest { Title = "Test task", Difficulty = "Easy", DurationMin = 5, Status = "Open" };
        var categoryInput = new CategoryRequest { Name = "Test category", Color = "#abcdef" };

        var responses = new IActionResult[]
        {
            auth.Me(), auth.DeleteUser(),
            task.GetAllTasks(), task.GetTaskById(1), task.CreateTask(create), task.CreateTask(null!),
            task.UpdateTask(1, update), task.UpdateTask(1, null!), task.DeleteTask(1), task.CompleteTask(1),
            category.GetCategories(), category.GetCategoryById(1), category.CreateCategory(categoryInput),
            category.UpdateCategory(1, categoryInput), category.DeleteCategory(1),
            badge.GetBadges(), badge.GetBadgeById(1), badge.GetLockedBadges(), badge.GetUnlockedBadges(),
            stats.GetStats(null, null, null), stats.GetProductivityStats(null, null, null),
            dashboard.GetDashboardData(null),
        };
        Assert.All(responses, result => Assert.IsType<UnauthorizedResult>(result));
        Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM User"));
        Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM Task"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void TaskActionsRejectNonPositiveIdentityBeforeRequestValidation(string subject)
    {
        using var host = new ApiHost();
        using var client = host.Client();
        using var scope = host.Services.CreateScope();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", subject) }, "test"));
        var tasks = WithPrincipal<TasksController>(scope.ServiceProvider, principal);

        Assert.IsType<UnauthorizedResult>(tasks.CreateTask(null!));
        Assert.IsType<UnauthorizedResult>(tasks.UpdateTask(1, null!));
        Assert.IsType<UnauthorizedResult>(tasks.GetAllTasks());
        Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM Task"));
    }

    [Fact]
    public void MappedNameIdentifierReadsOnlyItsOwnDataAndMissingStatsReturnNotFound()
    {
        using var host = new ApiHost();
        using var client = host.Client();
        using var scope = host.Services.CreateScope();
        var user = TestDatabaseHelper.InsertUser();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.ToString(System.Globalization.CultureInfo.InvariantCulture))
        }, "test"));
        var badges = WithPrincipal<BadgesController>(scope.ServiceProvider, principal);
        var categories = WithPrincipal<CategoriesController>(scope.ServiceProvider, principal);
        var stats = WithPrincipal<StatsController>(scope.ServiceProvider, principal);
        var dashboard = WithPrincipal<DashboardController>(scope.ServiceProvider, principal);
        var tasks = WithPrincipal<TasksController>(scope.ServiceProvider, principal);

        Assert.IsType<OkObjectResult>(categories.GetCategories());
        Assert.IsType<OkObjectResult>(badges.GetBadges());
        Assert.IsType<NotFoundResult>(stats.GetStats(null, null, null));
        Assert.IsType<OkObjectResult>(stats.GetProductivityStats(null, null, null));
        Assert.IsType<NotFoundResult>(dashboard.GetDashboardData(null));
        Assert.IsType<NotFoundResult>(tasks.GetAllTasks());
        Assert.IsType<NotFoundResult>(tasks.GetTaskById(1));
        Assert.IsType<BadRequestResult>(categories.CreateCategory(null!));
        Assert.IsType<BadRequestResult>(categories.UpdateCategory(1, null!));
        Assert.IsType<BadRequestResult>(tasks.CreateTask(null!));
        Assert.IsType<BadRequestResult>(tasks.UpdateTask(1, null!));
    }
}
