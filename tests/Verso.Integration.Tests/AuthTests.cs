using System.Net;
using System.Net.Http.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>Sign-in, cookies, the bootstrap admin and password changes (docs/SPEC.md 7).</summary>
public class AuthTests(PostgresDatabase database) : ApiTestBase(database)
{
    [Fact]
    public async Task The_bootstrap_admin_can_sign_in_but_must_change_the_password_first()
    {
        var client = await SignedInClientAsync(VersoApiFactory.AdminEmail, VersoApiFactory.AdminInitialPassword);

        var me = await ReadJsonAsync(await client.GetAsync("/api/auth/me"));
        Assert.Equal(VersoApiFactory.AdminEmail, me.GetProperty("email").GetString());
        Assert.Equal("Admin", me.GetProperty("roles")[0].GetString());
        Assert.True(me.GetProperty("mustChangePassword").GetBoolean());

        // Everything else is refused until the password is changed.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/invitations")).StatusCode);

        var changed = await client.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = VersoApiFactory.AdminInitialPassword, newPassword = AdminNewPassword });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.False((await ReadJsonAsync(changed)).GetProperty("mustChangePassword").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/invitations")).StatusCode);
    }

    [Fact]
    public async Task The_bootstrap_admin_gets_a_library_and_belongs_to_it()
    {
        await AdminClientAsync();

        Assert.Equal([1L], await QueryAsync<long>(
            "SELECT count(*) FROM library_memberships m JOIN users u ON u.id = m.user_id JOIN libraries l ON l.id = m.library_id "
            + "WHERE u.email = $1 AND l.owner_user_id = u.id", VersoApiFactory.AdminEmail));

        Assert.Equal([1L], await QueryAsync<long>(
            "SELECT count(*) FROM libraries l JOIN users u ON u.id = l.owner_user_id WHERE u.email = $1", VersoApiFactory.AdminEmail));
    }

    [Fact]
    public async Task Admin_variables_are_ignored_once_users_exist()
    {
        await AdminClientAsync();

        // A restart with different values must not create a second admin or reset the password.
        var settings = VersoApiFactory.ValidSettings(ConnectionString);
        settings["ADMIN_EMAIL"] = "someone-else@verso.test";
        settings["ADMIN_INITIAL_PASSWORD"] = "another-password-000";
        await using var restarted = new VersoApiFactory(settings);
        using var client = restarted.CreateBrowserLikeClient();
        await client.GetAsync("/api/auth/antiforgery");

        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = VersoApiFactory.AdminEmail, password = AdminNewPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal([1L], await QueryAsync<long>("SELECT count(*) FROM users"));
    }

    [Fact]
    public async Task First_run_without_admin_variables_fails_with_a_clear_message()
    {
        var settings = VersoApiFactory.ValidSettings(await Database.CreateDatabaseAsync());
        settings.Remove("ADMIN_EMAIL");
        await using var factory = new VersoApiFactory(settings);

        var ex = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("ADMIN_EMAIL and ADMIN_INITIAL_PASSWORD are required", ex.Message);
    }

    [Fact]
    public async Task A_weak_initial_admin_password_fails_startup_without_revealing_it()
    {
        var settings = VersoApiFactory.ValidSettings(await Database.CreateDatabaseAsync());
        settings["ADMIN_INITIAL_PASSWORD"] = "short-pw";
        await using var factory = new VersoApiFactory(settings);

        var ex = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("ADMIN_INITIAL_PASSWORD does not meet the password policy", ex.Message);
        Assert.DoesNotContain("short-pw", ex.Message);
    }

    [Fact]
    public async Task The_auth_cookie_is_http_only_and_same_site_strict()
    {
        var client = await AnonymousClientAsync();

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = VersoApiFactory.AdminEmail, password = VersoApiFactory.AdminInitialPassword });

        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("verso.auth=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);

        // The anti-forgery request token is readable by the SPA (not HttpOnly) and re-issued for the new user.
        var xsrf = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal));
        Assert.DoesNotContain("httponly", xsrf, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(VersoApiFactory.AdminEmail, "wrong-password-here")]
    [InlineData("nobody@verso.test", VersoApiFactory.AdminInitialPassword)]
    public async Task Wrong_credentials_get_the_same_401_problem(string email, string password)
    {
        var client = await AnonymousClientAsync();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Invalid email or password.", (await ReadJsonAsync(response)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Missing_login_fields_are_reported_per_field()
    {
        var client = await AnonymousClientAsync();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = "", password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await ReadJsonAsync(response)).GetProperty("errors");
        Assert.True(errors.TryGetProperty("email", out _));
        Assert.True(errors.TryGetProperty("password", out _));
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account()
    {
        var client = await AnonymousClientAsync();
        for (var i = 0; i < 5; i++)
        {
            await client.PostAsJsonAsync("/api/auth/login", new { email = VersoApiFactory.AdminEmail, password = "wrong-password-here" });
        }

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = VersoApiFactory.AdminEmail, password = VersoApiFactory.AdminInitialPassword });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("Too many failed attempts.", (await ReadJsonAsync(response)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_disabled_user_cannot_sign_in()
    {
        await AdminClientAsync();
        await ExecuteAsync("UPDATE users SET disabled_at = now() WHERE email = $1", VersoApiFactory.AdminEmail);
        var client = await AnonymousClientAsync();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { email = VersoApiFactory.AdminEmail, password = AdminNewPassword });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_ends_the_session()
    {
        var client = await AdminClientAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Change_password_reports_a_wrong_current_password_and_a_weak_new_one_per_field()
    {
        var client = await AdminClientAsync();

        var wrongCurrent = await client.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = "not-my-password", newPassword = "a-perfectly-fine-password" });
        Assert.Equal(HttpStatusCode.BadRequest, wrongCurrent.StatusCode);
        Assert.True((await ReadJsonAsync(wrongCurrent)).GetProperty("errors").TryGetProperty("currentPassword", out _));

        var tooShort = await client.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = AdminNewPassword, newPassword = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);
        Assert.True((await ReadJsonAsync(tooShort)).GetProperty("errors").TryGetProperty("newPassword", out _));
    }

    [Fact]
    public async Task Changing_the_password_ends_other_sessions()
    {
        var first = await AdminClientAsync();
        var second = await SignedInClientAsync(VersoApiFactory.AdminEmail, AdminNewPassword);

        var changed = await first.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = AdminNewPassword, newPassword = "yet-another-password" });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        // The other session is checked against the security stamp within five minutes.
        Time.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task An_active_session_still_ends_30_days_after_sign_in()
    {
        var client = await AdminClientAsync();

        // Use the app every 6 days: the sliding 7-day expiry keeps renewing...
        for (var day = 6; day <= 24; day += 6)
        {
            Time.Advance(TimeSpan.FromDays(6));
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
        }

        // ...but the absolute limit ends it after 30 days anyway.
        Time.Advance(TimeSpan.FromDays(7));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task An_unused_session_expires_after_7_days()
    {
        var client = await AdminClientAsync();

        Time.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }
}
