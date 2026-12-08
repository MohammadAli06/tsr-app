using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClosedXML.Excel;
using NUnit.Framework;

namespace Tsr.Db.Tests;

public sealed class ProgrammeAttendanceTests
{
    private const int Admin = 949101, Student = 949102;
    private const string Root = "/admin/programmes/1";

    [Test]
    public async Task Admin_records_a_workbook_and_reopens_the_members_history()
    {
        await MembershipTestKit.ResetAsync();
        var adminId = await MembershipTestKit.AddMemberAsync(Admin, "Programme Admin", "1");
        await MembershipTestKit.AddMemberAsync(Student, "Synthetic Member", "1");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles(user_id,roleid) values({adminId},1)");
        using var host = TestApi.Create();
        using var client = host.CreateClient();
        using var unsigned = new HttpRequestMessage(HttpMethod.Get, Root);
        unsigned.Headers.Add(TestApi.Outcome, "missing");
        using var anonymous = await client.SendAsync(unsigned);
        Assert.That(anonymous.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        using var plain = host.CreateClient();
        SignIn(plain, Student);
        using var denied = await plain.GetAsync(Root);
        Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        SignIn(client, Admin);
        var p = await PostAsync(client, Root, new { name = "Synthetic programme" });
        var r = await PostAsync(client, $"{Root}/{p["id"]}/rosters", new { name = "First roster" });
        var catalogue = JsonNode.Parse(await client.GetStringAsync(Root))!;
        Assert.That(catalogue["rosters"]!.AsArray().Any(row => (int)row!["id"]! == (int)r["id"]!), Is.True);
        var found = JsonNode.Parse(await client.GetStringAsync(Root + "/members?q=Synthetic"))!.AsArray();
        Assert.That(found.Any(row => (int)row!["token"]! == Student), Is.True);
        var path = $"{Root}/rosters/{r["id"]}";
        int[] members = [Student];
        using var set = await client.PutAsJsonAsync(path + "/members", new { tokens = members, previous = Array.Empty<int>() });
        set.EnsureSuccessStatusCode();
        var detail = JsonNode.Parse(await client.GetStringAsync(path))!;
        Assert.That((int)detail["members"]![0]!["token"]!, Is.EqualTo(Student));
        using var scheduled = await client.PostAsJsonAsync(path + "/sessions", new { date = "2026-12-07" });
        scheduled.EnsureSuccessStatusCode();
        using var removed = await client.PutAsJsonAsync(path + "/members", new { tokens = Array.Empty<int>(), previous = members });
        removed.EnsureSuccessStatusCode();
        using var foreign = await client.GetAsync(path.Replace("/programmes/1/", "/programmes/2/", StringComparison.Ordinal) + "/workbook");
        Assert.That(foreign.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var input = new MemoryStream(await client.GetByteArrayAsync(path + "/workbook"));
        using var book = new XLWorkbook(input);
        book.Worksheet(1).Cell("D5").Value = "P";
        book.Worksheet(1).Cell("A6").Value = "unknown";
        using var upload = new MemoryStream();
        book.SaveAs(upload);
        using var content = new ByteArrayContent(upload.ToArray());
        using var response = await client.PostAsync(path + "/preview", content);
        var preview = await ReadAsync(response);
        Assert.That(preview["rows"]!.AsArray(), Has.Count.EqualTo(2));
        var history = $"{Root}/members/{Student}/history";
        Assert.That(JsonNode.Parse(await client.GetStringAsync(history))!.AsArray(), Is.Empty);
        using var unreviewed = await client.PostAsJsonAsync(path + "/confirm", new { previewId = preview["id"], skipped = Array.Empty<int>() });
        Assert.That(unreviewed.StatusCode, Is.EqualTo(HttpStatusCode.UnprocessableEntity));
        int[] skipped = [6];
        var confirmation = new { previewId = preview["id"], skipped };
        const int reviewer = 949103;
        var reviewerId = await MembershipTestKit.AddMemberAsync(reviewer, "Scoped reviewer", "1");
        await TestDatabase.ExecuteAsync($"insert into access.user_roles(user_id,roleid) values({reviewerId},3); insert into access.user_permissions(user_id,permission,reason) values({reviewerId},'programme-attendance:record:gender','attendance scope test')");
        using var scoped = host.CreateClient();
        SignIn(scoped, reviewer);
        using var forbidden = await scoped.GetAsync("/admin/programmes/2");
        Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var scopedUpload = new ByteArrayContent(upload.ToArray());
        using var secondResponse = await scoped.PostAsync(path + "/preview", scopedUpload);
        var second = await ReadAsync(secondResponse);
        using var wrongCaller = await scoped.PostAsJsonAsync(path + "/confirm", confirmation);
        Assert.That(wrongCaller.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var saved = await PostAsync(client, path + "/confirm", confirmation);
        Assert.That((int)saved["saved"]!, Is.EqualTo(1));
        var retry = await PostAsync(client, path + "/confirm", confirmation);
        Assert.That(retry.ToJsonString(), Is.EqualTo(saved.ToJsonString()));
        using var stale = await scoped.PostAsJsonAsync(path + "/confirm", new { previewId = second["id"], skipped });
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var rows = JsonNode.Parse(await client.GetStringAsync(history))!.AsArray();
        Assert.That(rows, Has.Count.EqualTo(1));
        Assert.That((string?)rows[0]!["programme"], Is.EqualTo("Synthetic programme"));
        Assert.That((int)rows[0]!["mark"]!, Is.EqualTo(0));
    }

    private static void SignIn(HttpClient client, int token)
    {
        foreach (var (name, value) in TestApi.SignedInAs("uid-" + token, MembershipTestKit.EmailOf(token)))
            client.DefaultRequestHeaders.Add(name, value);
    }
    private static async Task<JsonNode> PostAsync<T>(HttpClient client, string path, T data)
    {
        using var response = await client.PostAsJsonAsync(path, data);
        return await ReadAsync(response);
    }
    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.IsSuccessStatusCode, Is.True, $"{response.StatusCode}: {body}");
        return JsonNode.Parse(body)!;
    }
}
