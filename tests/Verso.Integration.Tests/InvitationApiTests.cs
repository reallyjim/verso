using System.Net;
using System.Net.Http.Json;
using Verso.Domain.Accounts;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>Acceptance criterion 2: invitation links create accounts once; expired, revoked or reused links are rejected.</summary>
public class InvitationApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    [Fact]
    public async Task An_invitee_can_create_an_account_and_is_signed_in()
    {
        var admin = await AdminClientAsync();
        var token = await InviteAsync(admin, "Friend@Verso.test");

        var anonymous = await AnonymousClientAsync();
        var preview = await ReadJsonAsync(await anonymous.GetAsync($"/api/auth/invitations/{token}"));
        Assert.Equal("friend@verso.test", preview.GetProperty("email").GetString());
        Assert.Equal("Member", preview.GetProperty("role").GetString());

        var member = await AcceptInviteAsync(token);
        var me = await ReadJsonAsync(await member.GetAsync("/api/auth/me"));
        Assert.Equal("friend@verso.test", me.GetProperty("email").GetString());
        Assert.Equal("Member", me.GetProperty("roles")[0].GetString());
        Assert.False(me.GetProperty("mustChangePassword").GetBoolean());

        // The new user joins the inviting admin's library (no library of their own), and can sign in again
        // later with the chosen password.
        Assert.Equal([0L], await QueryAsync<long>(
            "SELECT count(*) FROM libraries l JOIN users u ON u.id = l.owner_user_id WHERE u.email = 'friend@verso.test'"));
        Assert.Equal([1L], await QueryAsync<long>(
            "SELECT count(*) FROM library_memberships m JOIN users u ON u.id = m.user_id JOIN users a ON a.email = $1 "
            + "JOIN library_memberships am ON am.user_id = a.id WHERE u.email = 'friend@verso.test' AND m.library_id = am.library_id",
            VersoApiFactory.AdminEmail));
        await SignedInClientAsync("friend@verso.test", "member-password-789");
    }

    [Fact]
    public async Task The_link_points_at_the_spa_and_only_a_hash_is_stored()
    {
        var admin = await AdminClientAsync();
        var response = await admin.PostAsJsonAsync("/api/admin/invitations", new { email = "friend@verso.test" });
        var link = (await ReadJsonAsync(response)).GetProperty("link").GetString()!;
        var token = Uri.UnescapeDataString(new Uri(link).Query.Split("token=")[1]);

        Assert.StartsWith("http://localhost:8080/accept-invite?token=", link);
        Assert.Equal([Invitation.HashToken(token)], await QueryAsync<string>("SELECT token_hash FROM invitations"));
        Assert.Empty(await QueryAsync<string>(
            "SELECT column_name::text FROM information_schema.columns WHERE table_name = 'invitations' AND column_name = 'token'"));
    }

    [Fact]
    public async Task A_link_can_be_used_only_once()
    {
        var admin = await AdminClientAsync();
        var token = await InviteAsync(admin, "friend@verso.test");
        await AcceptInviteAsync(token);

        var again = await AnonymousClientAsync();
        var check = await again.GetAsync($"/api/auth/invitations/{token}");
        Assert.Equal(HttpStatusCode.NotFound, check.StatusCode);
        Assert.Equal("This invitation has already been used.", (await ReadJsonAsync(check)).GetProperty("detail").GetString());

        var accept = await again.PostAsJsonAsync("/api/auth/accept-invite", new { token, password = "another-password-000" });
        Assert.Equal(HttpStatusCode.BadRequest, accept.StatusCode);
        Assert.Equal([1L], await QueryAsync<long>("SELECT count(*) FROM users WHERE email = 'friend@verso.test'"));
    }

    [Fact]
    public async Task An_expired_link_is_rejected()
    {
        var admin = await AdminClientAsync();
        var token = await InviteAsync(admin, "friend@verso.test");

        Time.Advance(TimeSpan.FromDays(7));
        var anonymous = await AnonymousClientAsync();

        var check = await anonymous.GetAsync($"/api/auth/invitations/{token}");
        Assert.Equal(HttpStatusCode.NotFound, check.StatusCode);
        Assert.Equal("This invitation has expired.", (await ReadJsonAsync(check)).GetProperty("detail").GetString());
        var accept = await anonymous.PostAsJsonAsync("/api/auth/accept-invite", new { token, password = "member-password-789" });
        Assert.Equal(HttpStatusCode.BadRequest, accept.StatusCode);
    }

    [Fact]
    public async Task A_revoked_link_is_rejected()
    {
        var admin = await AdminClientAsync();
        var created = await ReadJsonAsync(await admin.PostAsJsonAsync("/api/admin/invitations", new { email = "friend@verso.test" }));
        var id = created.GetProperty("invitation").GetProperty("id").GetString();
        var link = created.GetProperty("link").GetString()!;
        var token = Uri.UnescapeDataString(new Uri(link).Query.Split("token=")[1]);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/invitations/{id}")).StatusCode);

        var anonymous = await AnonymousClientAsync();
        var check = await anonymous.GetAsync($"/api/auth/invitations/{token}");
        Assert.Equal("This invitation has been revoked.", (await ReadJsonAsync(check)).GetProperty("detail").GetString());
        var accept = await anonymous.PostAsJsonAsync("/api/auth/accept-invite", new { token, password = "member-password-789" });
        Assert.Equal(HttpStatusCode.BadRequest, accept.StatusCode);
    }

    [Fact]
    public async Task An_unknown_token_is_a_404()
    {
        var anonymous = await AnonymousClientAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/api/auth/invitations/made-up-token")).StatusCode);
    }

    [Fact]
    public async Task A_weak_password_is_rejected_and_the_invitation_stays_usable()
    {
        var admin = await AdminClientAsync();
        var token = await InviteAsync(admin, "friend@verso.test");
        var anonymous = await AnonymousClientAsync();

        var weak = await anonymous.PostAsJsonAsync("/api/auth/accept-invite", new { token, password = "short" });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        Assert.True((await ReadJsonAsync(weak)).GetProperty("errors").TryGetProperty("password", out _));

        // Nothing was half-created: no user, no library, and the link still works.
        Assert.Equal([0L], await QueryAsync<long>("SELECT count(*) FROM users WHERE email = 'friend@verso.test'"));
        await AcceptInviteAsync(token);
    }

    [Fact]
    public async Task Inviting_an_existing_user_is_rejected()
    {
        var admin = await AdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/admin/invitations", new { email = VersoApiFactory.AdminEmail });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty("email", out _));
    }

    [Fact]
    public async Task Re_inviting_an_email_revokes_the_earlier_link()
    {
        var admin = await AdminClientAsync();
        var first = await InviteAsync(admin, "friend@verso.test");
        var second = await InviteAsync(admin, "friend@verso.test");
        var anonymous = await AnonymousClientAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/auth/invitations/{first}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/auth/invitations/{second}")).StatusCode);
    }

    [Fact]
    public async Task Admins_can_list_invitations_with_their_status()
    {
        var admin = await AdminClientAsync();
        await InviteAsync(admin, "first@verso.test");
        var used = await InviteAsync(admin, "second@verso.test");
        await AcceptInviteAsync(used);

        var list = await ReadJsonAsync(await admin.GetAsync("/api/admin/invitations?page=1&pageSize=10"));

        Assert.Equal(2, list.GetProperty("total").GetInt32());
        Assert.Equal(1, list.GetProperty("page").GetInt32());
        Assert.Equal(10, list.GetProperty("pageSize").GetInt32());
        var statuses = list.GetProperty("items").EnumerateArray()
            .ToDictionary(i => i.GetProperty("email").GetString()!, i => i.GetProperty("status").GetString());
        Assert.Equal("Pending", statuses["first@verso.test"]);
        Assert.Equal("Accepted", statuses["second@verso.test"]);
    }

    [Fact]
    public async Task Members_cannot_manage_invitations()
    {
        var admin = await AdminClientAsync();
        var member = await AcceptInviteAsync(await InviteAsync(admin, "friend@verso.test"));

        Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/admin/invitations")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await member.PostAsJsonAsync("/api/admin/invitations", new { email = "other@verso.test" })).StatusCode);
    }

    [Fact]
    public async Task An_admin_invitation_creates_an_admin()
    {
        var admin = await AdminClientAsync();
        var second = await AcceptInviteAsync(await InviteAsync(admin, "second-admin@verso.test", "Admin"));

        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync("/api/admin/invitations")).StatusCode);
    }
}
