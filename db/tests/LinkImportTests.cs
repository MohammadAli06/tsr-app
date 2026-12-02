using System.Net;
using System.Text.Json;
using NUnit.Framework;

namespace Tsr.Db.Tests;

/// <summary>Issue 169, part 4: the quiz sheet import reads an old (retired) number as the member's. Run in <see cref="TestSheetsTests"/>' world (members 923101 to 923110; the fake sheets).</summary>
public sealed partial class TestSheetsTests
{
    // TC-LINK-R14-04
    [Test]
    public async Task A_sheet_row_with_an_old_number_counts_for_the_member_and_an_old_winner_is_still_excluded()
    {
        await SeedQuizWorldAsync(answers: false);
        var settings = MegaSettings();
        settings["excluded_tokens"] = "923105;923120";
        await PutDocAsync("settings", settings);
        await TestDatabase.ExecuteAsync(
            $"insert into identity.token_aliases (old_token, member_token, linked_by) values (923111, 923101, {Admin}), (923120, 923104, {Admin})");
        sheets.Set(Responses, "Form Responses 1!A2:C", Row(923111, "9 / 10"), Row(923103, "3 / 10"));
        sheets.Set(Responses, "Form Responses 2!A2:C", Row(923104, "7 / 10"));

        var download = await DownloadAsync();

        Assert.That(download.Status, Is.EqualTo(HttpStatusCode.OK), download.Body);
        var day1 = (await DocAsync("participants"))!["1"]!.AsArray();
        Assert.That(day1[0]!["token"]!.GetValueKind(), Is.EqualTo(JsonValueKind.Number), "a mapped token is written as a number");
        Assert.That(day1[0]!["token"]!.GetValue<int>(), Is.EqualTo(923101));
        Assert.That(day1[1]!["token"]!.GetValue<string>(), Is.EqualTo("923103"), "an unmapped row stays as downloaded");
        var overview = await kit.SendAsync(Admin, HttpMethod.Get, "/admin/quiz");
        var eligibility = overview.Json!["eligibility"]!.AsArray();
        Assert.That(eligibility[0]!["not_excluded"]!.GetValue<int>(), Is.EqualTo(2), "the old number counts for its member");
        Assert.That(eligibility[1]!["members"]!.GetValue<int>(), Is.EqualTo(1));
        Assert.That(eligibility[1]!["not_excluded"]!.GetValue<int>(), Is.Zero, "an old winner's number still excludes the member");
        Assert.That((await DocAsync("settings"))!["excluded_tokens"]!.GetValue<string>(), Is.EqualTo("923105;923120"), "the stored settings are not changed");

        var info = InfoSettings();
        info["excluded_tokens"] = "923120";
        await PutSettingsAsync(info);
        var member = await Info(923104);
        Assert.That(member.Json!["can_take_part"]!.GetValue<bool>(), Is.True, "quiz info leaves the number unmapped, as PHP does");
    }
}
