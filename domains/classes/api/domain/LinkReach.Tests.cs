using NUnit.Framework;
using Tsr.Access.Api;

namespace Tsr.Classes.Api.Domain;

[TestFixture]
internal sealed class LinkReachTests
{
    private static readonly int[] GentsOnly = [1];
    private static readonly int[] ClassFive = [5];

    private static readonly SearchReach NoSearch = new(false, null, [], null);

    private static Reach ReachOf(bool all = false, int? gender = null, int[]? classIds = null) =>
        new(all, gender, classIds ?? [], null, null, NoSearch);

    // TC-LINK-R19-05: PHP reachOf, the first rule that matches is the answer.
    [Test]
    public void From_follows_PHPs_reachOf()
    {
        var all = LinkReaches.From(ReachOf(all: true), []);
        Assert.That(all, Is.Not.Null);
        Assert.That(all!.All, Is.True);
        Assert.That(all.ClassIds, Is.Null);

        var gender = LinkReaches.From(ReachOf(gender: 1, classIds: [5]), [1]);
        Assert.That(gender, Is.Not.Null);
        Assert.That(gender!.All, Is.False);
        Assert.That(gender.Genders, Is.EqualTo(GentsOnly));
        Assert.That(gender.ClassIds, Is.Null, "the gender scope wins over assigned");

        var assigned = LinkReaches.From(ReachOf(classIds: [5, 5]), [1, 0]);
        Assert.That(assigned, Is.Not.Null);
        Assert.That(assigned!.All, Is.False);
        Assert.That(assigned.ClassIds, Is.EqualTo(ClassFive));
        Assert.That(assigned.Genders, Is.EqualTo(GentsOnly));

        Assert.That(LinkReaches.From(ReachOf(classIds: []), [1]), Is.Null, "assigned with no class");
        Assert.That(LinkReaches.From(ReachOf(), []), Is.Null, "nothing");
    }

    // TC-LINK-R26-02: PHP mayLinkIn.
    [Test]
    public void MayLinkIn_follows_PHPs_mayLinkIn()
    {
        var all = new LinkReach(true, [], null);
        var classes = new LinkReach(false, [1], [9811]);
        var gender = new LinkReach(false, [1], null);

        Assert.That(LinkReaches.MayLinkIn(null, 9811, 1), Is.False);
        Assert.That(LinkReaches.MayLinkIn(all, 9811, null), Is.True);
        Assert.That(LinkReaches.MayLinkIn(classes, 9811, 2), Is.True, "class ids decide, whatever the gender");
        Assert.That(LinkReaches.MayLinkIn(classes, 9812, 1), Is.False);
        Assert.That(LinkReaches.MayLinkIn(gender, 9812, 1), Is.True);
        Assert.That(LinkReaches.MayLinkIn(gender, 9812, 2), Is.False);
        Assert.That(LinkReaches.MayLinkIn(gender, 9812, null), Is.False);
        Assert.That(LinkReaches.MayLinkIn(gender, 9812, 0), Is.False);
    }

    // TC-LINK-R22-04: PHP memberOutsideReach.
    [Test]
    public void MemberOutside_follows_PHPs_memberOutsideReach()
    {
        Assert.That(LinkReaches.MemberOutside(new LinkReach(true, [], null), 1, null), Is.False);
        Assert.That(LinkReaches.MemberOutside(new LinkReach(false, [1], null), 1, null), Is.True);
        Assert.That(LinkReaches.MemberOutside(new LinkReach(false, [1, 2], null), 1, 2), Is.True);
        Assert.That(LinkReaches.MemberOutside(new LinkReach(false, [2], null), 1, 1), Is.True);
        Assert.That(LinkReaches.MemberOutside(new LinkReach(false, [1], null), 1, 1), Is.False);
    }
}
