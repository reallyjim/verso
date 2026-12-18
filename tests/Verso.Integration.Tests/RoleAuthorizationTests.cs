using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// Roles (docs/SPEC.md 7): a Viewer reads, a Member also changes data and exports, an Admin also manages
/// users. The API enforces it with 403; the SPA only hides the controls.
/// </summary>
public class RoleAuthorizationTests(PostgresDatabase database) : ApiTestBase(database)
{
    private const string ViewerEmail = "viewer@verso.test";
    private const string MemberEmail = "member@verso.test";
    private const string Password = "role-password-1234";

    private static readonly string Id = Guid.NewGuid().ToString();

    /// <summary>Every request a Viewer must not make: it changes data, looks up an ISBN, exports or administers.</summary>
    public static TheoryData<string, string> EditorRequests => new()
    {
        { "POST", "/api/copies" },
        { "POST", "/api/copies/batch" },
        { "PUT", $"/api/copies/{Id}" },
        { "DELETE", $"/api/copies/{Id}" },
        { "POST", $"/api/copies/{Id}/cover" },
        { "DELETE", $"/api/copies/{Id}/cover" },
        { "POST", $"/api/copies/{Id}/signature-image" },
        { "DELETE", $"/api/copies/{Id}/signature-image" },
        { "POST", "/api/editions" },
        { "PUT", $"/api/editions/{Id}" },
        { "POST", $"/api/editions/{Id}/cover/refresh" },
        { "POST", "/api/covers/find-missing" },
        { "POST", "/api/lookup/isbn" },
        { "GET", "/api/export" },
        { "GET", "/api/attention" },
        { "GET", "/api/attention/no-year" },
        { "POST", "/api/attention/duplicate-dismissals" },
        { "DELETE", "/api/attention/duplicate-dismissals" },
        { "GET", "/api/trash" },
        { "POST", $"/api/trash/{Id}/restore" },
        { "DELETE", $"/api/trash/{Id}" },
        { "POST", "/api/trash/empty" },
    };

    public static TheoryData<string> ReadRequests => new()
    {
        "/api/copies", "/api/facets", "/api/tags", "/api/summary", "/api/about", "/api/auth/me",
    };

    private async Task<HttpClient> ClientWithRoleAsync(string email, string role)
    {
        var admin = await AdminClientAsync();
        return await AcceptInviteAsync(await InviteAsync(admin, email, role), Password);
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path)
    {
        // The cover upload only matches a form request (anything else is 415 before authorization runs).
        HttpContent? content = method == "GET" ? null
            : method == "POST" && (path.EndsWith("/cover", StringComparison.Ordinal) || path.EndsWith("/signature-image", StringComparison.Ordinal))
                ? new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "cover.jpg" } }
                : JsonContent.Create(new { });
        return client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = content });
    }

    [Theory]
    [MemberData(nameof(EditorRequests))]
    public async Task A_viewer_gets_403_on_everything_that_changes_data_looks_up_or_exports(string method, string path)
    {
        var viewer = await ClientWithRoleAsync(ViewerEmail, "Viewer");

        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(viewer, method, path)).StatusCode);
    }

    [Theory]
    [MemberData(nameof(EditorRequests))]
    public async Task A_member_is_let_through_to_what_a_viewer_cannot_do(string method, string path)
    {
        var member = await ClientWithRoleAsync(MemberEmail, "Member");

        // Whatever the endpoint answers (400 for an empty body, 404 for an unknown ID), it is not a refusal.
        Assert.NotEqual(HttpStatusCode.Forbidden, (await SendAsync(member, method, path)).StatusCode);
    }

    [Theory]
    [MemberData(nameof(ReadRequests))]
    public async Task A_viewer_can_read(string path)
    {
        var viewer = await ClientWithRoleAsync(ViewerEmail, "Viewer");

        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync(path)).StatusCode);
    }

    [Theory]
    [InlineData("Viewer")]
    [InlineData("Member")]
    public async Task Viewers_and_members_get_403_on_the_admin_endpoints(string role)
    {
        var client = await ClientWithRoleAsync("someone@verso.test", role);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/invitations")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"/api/admin/invitations/{Id}/reinvite", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PutAsJsonAsync($"/api/admin/users/{Id}/role", new { role = "Admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/activity")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/libraries")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/admin/libraries", new { name = "Office" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PutAsJsonAsync($"/api/admin/libraries/{Id}", new { name = "Office" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/admin/libraries/{Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/tags")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PutAsJsonAsync($"/api/admin/tags/{Id}", new { name = "Fantasy" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync($"/api/admin/tags/{Id}/merge", new { targetId = Id })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/admin/tags/{Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PutAsJsonAsync($"/api/admin/users/{Id}/library", new { libraryId = Id })).StatusCode);
    }

    [Fact]
    public async Task An_admin_can_edit_and_export()
    {
        var admin = await AdminClientAsync();

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/export")).StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, (await SendAsync(admin, "POST", "/api/copies")).StatusCode);
    }

    [Fact]
    public async Task An_invitation_carries_the_role_to_the_new_account()
    {
        var viewer = await ClientWithRoleAsync(ViewerEmail, "Viewer");

        var me = await ReadJsonAsync(await viewer.GetAsync("/api/auth/me"));

        Assert.Equal(["Viewer"], me.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task A_role_change_applies_on_the_users_next_request_without_signing_in_again()
    {
        var admin = await AdminClientAsync();
        var member = await AcceptInviteAsync(await InviteAsync(admin, MemberEmail, "Member"), Password);
        var id = await IdOfAsync(admin, MemberEmail);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/export")).StatusCode);

        var demoted = await admin.PutAsJsonAsync($"/api/admin/users/{id}/role", new { role = "Viewer" });

        Assert.Equal(HttpStatusCode.OK, demoted.StatusCode);
        Assert.Equal("Viewer", (await ReadJsonAsync(demoted)).GetProperty("role").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/export")).StatusCode);
        Assert.Equal(["Viewer"], (await ReadJsonAsync(await member.GetAsync("/api/auth/me")))
            .GetProperty("roles").EnumerateArray().Select(r => r.GetString()));

        await admin.PutAsJsonAsync($"/api/admin/users/{id}/role", new { role = "Admin" });
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/admin/users")).StatusCode);
    }

    [Fact]
    public async Task The_last_enabled_admin_cannot_be_demoted_but_another_admin_can_be()
    {
        var admin = await AdminClientAsync();
        var adminId = await IdOfAsync(admin, VersoApiFactory.AdminEmail);

        var refused = await admin.PutAsJsonAsync($"/api/admin/users/{adminId}/role", new { role = "Member" });

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        await AcceptInviteAsync(await InviteAsync(admin, "second-admin@verso.test", "Admin"), Password);
        var allowed = await admin.PutAsJsonAsync($"/api/admin/users/{await IdOfAsync(admin, "second-admin@verso.test")}/role", new { role = "Member" });
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task Changing_the_role_of_an_unknown_user_is_404_and_to_the_same_role_changes_nothing()
    {
        var admin = await AdminClientAsync();
        await AcceptInviteAsync(await InviteAsync(admin, MemberEmail), Password);

        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.PutAsJsonAsync($"/api/admin/users/{Guid.NewGuid()}/role", new { role = "Viewer" })).StatusCode);
        var same = await admin.PutAsJsonAsync($"/api/admin/users/{await IdOfAsync(admin, MemberEmail)}/role", new { role = "Member" });
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.Equal("Member", (await ReadJsonAsync(same)).GetProperty("role").GetString());
    }

    private static async Task<string> IdOfAsync(HttpClient admin, string email)
    {
        var users = (await ReadJsonAsync(await admin.GetAsync("/api/admin/users"))).GetProperty("items").EnumerateArray();
        return users.Single(u => u.GetProperty("email").GetString() == email).GetProperty("id").GetString()!;
    }
}
