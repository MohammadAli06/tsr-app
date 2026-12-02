using Microsoft.AspNetCore.Http;
using NUnit.Framework;
using Tsr.Platform.Api.Domain;

namespace Tsr.Platform.Api.Tests.Domain;

public sealed class FeedbackReviewTests
{
    private const string TwentyDigits = "99999999999999999999";

    private static DefaultHttpContext ContextWith(string query) => new() { Request = { QueryString = new QueryString(query) } };

    [TestCase("", 1L, 50)]
    [TestCase("?pageSize=0", 1L, 1)]
    [TestCase("?pageSize=", 1L, 1)]
    [TestCase("?pageSize=500", 1L, 100)]
    [TestCase("?pageSize=abc", 1L, 1)]
    [TestCase("?pageSize=7", 1L, 7)]
    [TestCase("?page=-3", 1L, 50)]
    [TestCase("?page=0", 1L, 50)]
    [TestCase("?page=abc", 1L, 50)]
    [TestCase("?page=2abc", 2L, 50)]
    [TestCase("?page=2&page=3", 3L, 50)]
    [TestCase("?page=" + TwentyDigits, long.MaxValue, 50)]
    public void Paging_reads_query_values_as_php(string query, long page, int pageSize)
    {
        var (readPage, readSize) = FeedbackReview.PagingOf(ContextWith(query));

        Assert.That(readPage, Is.EqualTo(page));
        Assert.That(readSize, Is.EqualTo(pageSize));
    }

    [Test]
    public void The_offset_of_a_huge_page_does_not_overflow()
    {
        var (page, size) = FeedbackReview.PagingOf(ContextWith("?page=" + TwentyDigits + "&pageSize=100"));

        Assert.That(FeedbackReview.OffsetOf(page, size), Is.EqualTo(long.MaxValue));
        Assert.That(FeedbackReview.OffsetOf(3, 10), Is.EqualTo(20));
    }

    [TestCase("7", 7L)]
    [TestCase("007", 7L)]
    [TestCase("999999999999999999", 999999999999999999L)]
    [TestCase("0", null)]
    [TestCase("000", null)]
    [TestCase("-1", null)]
    [TestCase("1.5", null)]
    [TestCase("", null)]
    [TestCase("abc", null)]
    [TestCase("1234567890123456789", null)]
    [TestCase("١٢", null)]
    [TestCase("7\n", 7L)]
    public void IdOf_accepts_1_to_18_ascii_digits_above_0(string raw, long? expected)
    {
        Assert.That(FeedbackReview.IdOf(raw), Is.EqualTo(expected));
    }

    [TestCase(null, 5, "Name", false, true)]
    [TestCase(0, 5, "Name", false, true)]
    [TestCase(1, null, "Name", false, true)]
    [TestCase(1, 0, "Name", false, true)]
    [TestCase(1, 5, null, false, true)]
    [TestCase(1, 5, "", false, true)]
    [TestCase(1, 5, "   ", false, true)]
    [TestCase(1, 5, " \t ", false, true)]
    [TestCase(1, 5, "Name", true, true)]
    [TestCase(1, 5, "Name", false, false)]
    public void IsFormerMember_follows_php(int? userId, int? token, string? name, bool deleted, bool expected)
    {
        Assert.That(FeedbackReview.IsFormerMember(userId, token, name, deleted), Is.EqualTo(expected));
    }
}
