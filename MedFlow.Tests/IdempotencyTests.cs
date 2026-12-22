using MedFlow.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MedFlow.Tests;

/// <summary>Idempotency-Key: bir xil kalit bilan ikki so'rov - amal bir marta bajariladi, javob qaytariladi.</summary>
[Collection("db")]
public class IdempotencyTests
{
    private readonly TestDatabase _db;
    public IdempotencyTests(TestDatabase db) => _db = db;

    private sealed record Body(string Name, int Amount);

    /// <summary>Filterni HTTP so'rovsiz chaqiradi; action har chaqirilganda hisoblagich oshadi.</summary>
    private async Task<(IActionResult? Result, HttpContext Http)> SendAsync(string? key, object body, Func<IActionResult> action, Counter counter)
    {
        await using var scope = _db.NewScope();
        var services = new ServiceCollection()
            .AddSingleton(scope.ServiceProvider.GetRequiredService<MedFlow.Application.Common.Interfaces.IIdempotencyStore>())
            .AddSingleton(Options.Create(new JsonOptions()))
            .BuildServiceProvider();

        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Method = "POST";
        http.Request.Path = "/Bookings/Create";
        if (key is not null) http.Request.Headers[IdempotentAttribute.HeaderName] = key;

        var actionContext = new ActionContext(http, new RouteData(), new ControllerActionDescriptor());
        var executing = new ActionExecutingContext(actionContext, new List<IFilterMetadata>(),
            new Dictionary<string, object?> { ["request"] = body }, controller: new object());

        await new IdempotentAttribute().OnActionExecutionAsync(executing, () =>
        {
            counter.Value++;
            var executed = new ActionExecutedContext(actionContext, new List<IFilterMetadata>(), new object()) { Result = action() };
            return Task.FromResult(executed);
        });
        return (executing.Result, http);
    }

    private sealed class Counter { public int Value; }

    private static int? StatusOf(IActionResult? r) => r switch { ObjectResult o => o.StatusCode, ContentResult c => c.StatusCode, _ => null };

    [Fact]
    public async Task SameKeySameBody_RunsOnce_AndReplaysResponse()
    {
        var key = Guid.NewGuid().ToString();
        var calls = new Counter();
        Func<IActionResult> created = () => new ObjectResult(new { id = 42 }) { StatusCode = 201 };

        var (first, _) = await SendAsync(key, new Body("a", 1), created, calls);
        var (second, http) = await SendAsync(key, new Body("a", 1), created, calls);

        Assert.Null(first); // birinchisida filter natijani o'zgartirmaydi - action javobi ketadi
        Assert.Equal(1, calls.Value);
        var replay = Assert.IsType<ContentResult>(second);
        Assert.Equal(201, replay.StatusCode);
        Assert.Contains("42", replay.Content);
        Assert.Equal("true", http.Response.Headers["Idempotency-Replayed"].ToString());
    }

    [Fact]
    public async Task SameKeyDifferentBody_Is422()
    {
        var key = Guid.NewGuid().ToString();
        var calls = new Counter();
        await SendAsync(key, new Body("a", 1), () => new OkObjectResult(1), calls);
        var (second, _) = await SendAsync(key, new Body("a", 2), () => new OkObjectResult(1), calls);

        Assert.Equal(1, calls.Value);
        Assert.Equal(422, StatusOf(second));
    }

    [Fact]
    public async Task FailedRequest_ReleasesKey_SoFixedRetryRuns()
    {
        var key = Guid.NewGuid().ToString();
        var calls = new Counter();
        await SendAsync(key, new Body("a", 1), () => new BadRequestObjectResult("xato"), calls);
        await SendAsync(key, new Body("a", 2), () => new OkObjectResult(1), calls);

        Assert.Equal(2, calls.Value);
    }

    [Fact]
    public async Task NoKey_AlwaysRuns()
    {
        var calls = new Counter();
        await SendAsync(null, new Body("a", 1), () => new OkObjectResult(1), calls);
        await SendAsync(null, new Body("a", 1), () => new OkObjectResult(1), calls);
        Assert.Equal(2, calls.Value);
    }
}
