using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>/api/admin/users (docs/SPEC.md 7 and 11.2): list, disable and enable users, admins only.</summary>
public class AdminUserApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private const string MemberEmail = "reader@verso.test";
    private const string MemberPassword = "member-password-789";

    private static async Task<JsonElement[]> UsersAsync(HttpClient admin)
    {
        var response = await admin.GetAsync("/api/admin/users");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray()];
    }

    private static async Task<string> IdOfAsync(HttpClient admin, string email) =>
        (await UsersAsync(admin)).Single(u => u.GetProperty("email").GetString() == email).GetProperty("id").GetString()!;

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string path) =>
        client.PostAsync(path, content: null);

    [Fact]
    public async Task Admins_list_every_user_with_role_and_status()
    {
        var admin = await AdminClientAsync();
        await AcceptInviteAsync(await InviteAsync(admin, MemberEmail));
        await AcceptInviteAsync(await InviteAsync(admin, "another-admin@verso.test", "Admin"));

        var users = await UsersAsync(admin);

        Assert.Equal(
            [(VersoApiFactory.AdminEmail, "Admin"), ("another-admin@verso.test", "Admin"), (MemberEmail, "Member")],
            users.Select(u => (u.GetProperty("email").GetString(), u.GetProperty("role").GetString())));
        Assert.All(users, u => Assert.Equal(JsonValueKind.Null, u.GetProperty("disabledAt").ValueKind));
        Assert.All(users, u => Assert.False(u.GetProperty("mustChangePassword").GetBoolean()));
    }

    [Fact]
    public async Task A_disabled_user_cannot_sign_in_and_their_sessions_end_until_enabled()
    {
        var admin = await AdminClientAsync();
        var member = await AcceptInviteAsync(await InviteAsync(admin, MemberEmail), MemberPassword);
        var id = await IdOfAsync(admin, MemberEmail);

        var disabled = await PostAsync(admin, $"/api/admin/users/{id}/disable");

        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        Assert.Equal(Time.GetUtcNow(), (await ReadJsonAsync(disabled)).GetProperty("disabledAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        // The session is checked against the database every 5 minutes (AuthSetup), and the stamp changed.
        Time.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/copies")).StatusCode);
        var again = await AnonymousClientAsync();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await again.PostAsJsonAsync("/api/auth/login", new { email = MemberEmail, password = MemberPassword })).StatusCode);
        // Disabling twice changes nothing.
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(admin, $"/api/admin/users/{id}/disable")).StatusCode);

        var enabled = await PostAsync(admin, $"/api/admin/users/{id}/enable");

        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await ReadJsonAsync(enabled)).GetProperty("disabledAt").ValueKind);
        await SignedInClientAsync(MemberEmail, MemberPassword);
    }

    [Fact]
    public async Task An_admin_cannot_disable_their_own_account()
    {
        var admin = await AdminClientAsync();
        var id = await IdOfAsync(admin, VersoApiFactory.AdminEmail);

        var response = await PostAsync(admin, $"/api/admin/users/{id}/disable");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("own account", (await ReadJsonAsync(response)).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_disabled_admin_is_signed_out_at_once_so_the_last_admin_cannot_be_disabled_through_them()
    {
        var first = await AdminClientAsync();
        var second = await AcceptInviteAsync(await InviteAsync(first, "another-admin@verso.test", "Admin"));
        var firstId = await IdOfAsync(first, VersoApiFactory.AdminEmail);
        var secondId = await IdOfAsync(first, "another-admin@verso.test");

        // The second admin disables the first. The first one's very next request is refused (docs/SPEC.md 7),
        // so it cannot be used to disable the only admin left. (The use case also refuses that; see
        // the "last admin" check in DisableUser.)
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(second, $"/api/admin/users/{firstId}/disable")).StatusCode);
        var response = await PostAsync(first, $"/api/admin/users/{secondId}/disable");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_users_are_not_found()
    {
        var admin = await AdminClientAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(admin, $"/api/admin/users/{Guid.NewGuid()}/disable")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(admin, $"/api/admin/users/{Guid.NewGuid()}/enable")).StatusCode);
    }

    [Fact]
    public async Task Only_signed_in_admins_with_the_antiforgery_header_manage_users()
    {
        var admin = await AdminClientAsync();
        var member = await AcceptInviteAsync(await InviteAsync(admin, MemberEmail), MemberPassword);
        var adminId = await IdOfAsync(admin, VersoApiFactory.AdminEmail);

        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(member, $"/api/admin/users/{adminId}/disable")).StatusCode);
        var anonymous = await AnonymousClientAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/admin/users")).StatusCode);

        var memberId = await IdOfAsync(admin, MemberEmail);
        using var forged = new HttpRequestMessage(HttpMethod.Post, $"/api/admin/users/{memberId}/disable");
        forged.Headers.Add("X-XSRF-TOKEN", "forged");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.SendAsync(forged)).StatusCode);
        Assert.All(await UsersAsync(admin), u => Assert.Equal(JsonValueKind.Null, u.GetProperty("disabledAt").ValueKind));
    }
}
