using System.Net;
using System.Text;
using FileSyncService.Middlewares;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FileSyncService.Tests;

public class AuthMiddlewareTests
{
    private static FileSyncConfig BuildConfig() => new()
    {
        Config = new FileSyncConfig.ConfigSection
        {
            Auth = new List<FileSyncConfig.ConfigSection.AuthEntry>
            {
                new() { Username = "admin", Password = "secret" },
                new() { Username = "user", Password = "pass" }
            },
            Https = new FileSyncConfig.ConfigSection.HttpsSection { Port = 8080 },
            Sync = new FileSyncConfig.ConfigSection.SyncSection { Schedule = [] }
        },
        Files = new FileSyncConfig.FileSection
        {
            Mirror = new FileSyncConfig.FileSection.MirrorSection { BasePath = "/tmp/mirror" }
        }
    };

    private static async Task<bool> InvokeMiddlewareAsync(HttpContext ctx, RequestDelegate next)
    {
        var mw = new AuthMiddleware(next, BuildConfig());
        await mw.Invoke(ctx);
        // next was called if status is still the default (not set to 401 by middleware)
        return ctx.Response.StatusCode != 401;
    }

    private static HttpContext CreateContext(string path)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Path = path;
        return ctx;
    }

    private static string BasicAuth(string user, string pass)
    {
        var bytes = Encoding.UTF8.GetBytes($"{user}:{pass}");
        return "Basic " + Convert.ToBase64String(bytes);
    }

    // ── /private — без заголовка Authorization ──

    [Fact]
    public async Task PrivatePath_NoAuthHeader_Returns401()
    {
        var ctx = CreateContext("/private/");
        var nextCalled = false;
        var passed = await InvokeMiddlewareAsync(ctx, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        Assert.False(passed);
        Assert.False(nextCalled);
        Assert.Equal("Basic", ctx.Response.Headers["WWW-Authenticate"].ToString());
    }

    // ── /private — с правильными данными ──

    [Fact]
    public async Task PrivatePath_ValidCredentials_CallsNext()
    {
        var ctx = CreateContext("/private/file.txt");
        ctx.Request.Headers["Authorization"] = BasicAuth("admin", "secret");
        var nextCalled = false;

        await InvokeMiddlewareAsync(ctx, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        Assert.True(nextCalled);
    }

    // ── /private — с неверными данными ──

    [Fact]
    public async Task PrivatePath_WrongCredentials_Returns401()
    {
        var ctx = CreateContext("/private/");
        ctx.Request.Headers["Authorization"] = BasicAuth("admin", "wrong");
        var nextCalled = false;

        await InvokeMiddlewareAsync(ctx, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        Assert.False(nextCalled);
    }

    // ── /private — с несуществующим пользователем ──

    [Fact]
    public async Task PrivatePath_UnknownUser_Returns401()
    {
        var ctx = CreateContext("/private/");
        ctx.Request.Headers["Authorization"] = BasicAuth("nobody", "whatever");

        var passed = await InvokeMiddlewareAsync(ctx, _ => Task.CompletedTask);
        Assert.False(passed);
    }

    // ── /private — malformed Base64 (ранее было 500) ──

    [Fact]
    public async Task PrivatePath_MalformedBase64_Returns401_Not500()
    {
        var ctx = CreateContext("/private/");
        ctx.Request.Headers["Authorization"] = "Basic !!!not-valid-base64!!!";
        var nextCalled = false;

        await InvokeMiddlewareAsync(ctx, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        Assert.False(nextCalled);
        Assert.Equal(401, ctx.Response.StatusCode);
    }

    // ── /private — Base64 без двоеточия (нет пароля) ──

    [Fact]
    public async Task PrivatePath_Base64WithoutColon_Returns401()
    {
        var ctx = CreateContext("/private/");
        var noColon = Convert.ToBase64String(Encoding.UTF8.GetBytes("onlyusername"));
        ctx.Request.Headers["Authorization"] = "Basic " + noColon;

        var passed = await InvokeMiddlewareAsync(ctx, _ => Task.CompletedTask);
        Assert.False(passed);
    }

    // ── /private — пустой пароль ──

    [Fact]
    public async Task PrivatePath_EmptyPassword_Returns401()
    {
        var ctx = CreateContext("/private/");
        ctx.Request.Headers["Authorization"] = BasicAuth("admin", "");

        var passed = await InvokeMiddlewareAsync(ctx, _ => Task.CompletedTask);
        Assert.False(passed);
    }

    // ── /private — пароль содержит двоеточие ──

    [Fact]
    public async Task PrivatePath_PasswordWithColon_MatchesCorrectly()
    {
        var cfg = BuildConfig();
        cfg.Config.Auth.Add(new FileSyncConfig.ConfigSection.AuthEntry
        {
            Username = "colonuser",
            Password = "pass:with:colons"
        });

        var mw = new AuthMiddleware(
            _ => Task.CompletedTask,
            cfg);

        var ctx = CreateContext("/private/");
        var bytes = Encoding.UTF8.GetBytes("colonuser:pass:with:colons");
        ctx.Request.Headers["Authorization"] = "Basic " + Convert.ToBase64String(bytes);

        await mw.Invoke(ctx);
        Assert.NotEqual(401, ctx.Response.StatusCode);
    }

    // ── Пути без /private не требуют авторизации ──

    [Theory]
    [InlineData("/public/file.txt")]
    [InlineData("/mirror/file.txt")]
    [InlineData("/")]
    [InlineData("/index.html")]
    [InlineData("/meta.json")]
    [InlineData("/sync/now")]
    public async Task NonPrivatePaths_NoAuth_NextIsCalled(string path)
    {
        var ctx = CreateContext(path);
        var nextCalled = false;

        await InvokeMiddlewareAsync(ctx, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        Assert.True(nextCalled, $"Path {path} should not require auth");
    }

    // ── /private case-insensitive ──

    [Theory]
    [InlineData("/PRIVATE/")]
    [InlineData("/Private/")]
    [InlineData("/private")]
    public async Task PrivatePath_CaseInsensitive(string path)
    {
        var ctx = CreateContext(path);
        var nextCalled = false;

        await InvokeMiddlewareAsync(ctx, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        Assert.False(nextCalled);
    }

    // ── Валидные credentials — второй пользователь ──

    [Fact]
    public async Task PrivatePath_SecondUser_ValidCredentials_CallsNext()
    {
        var ctx = CreateContext("/private/");
        ctx.Request.Headers["Authorization"] = BasicAuth("user", "pass");
        var nextCalled = false;

        await InvokeMiddlewareAsync(ctx, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        Assert.True(nextCalled);
    }

    // ── Authorization: Bearer (не Basic) ──

    [Fact]
    public async Task PrivatePath_BearerToken_Returns401()
    {
        var ctx = CreateContext("/private/");
        ctx.Request.Headers["Authorization"] = "Bearer sometoken";
        // "sometoken" is valid base64 → decodes to garbage, no colon → 401

        var passed = await InvokeMiddlewareAsync(ctx, _ => Task.CompletedTask);
        Assert.False(passed);
    }
}
