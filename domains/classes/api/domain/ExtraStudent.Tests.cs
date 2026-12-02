using NUnit.Framework;

namespace Tsr.Classes.Api.Domain;

[TestFixture]
internal sealed class ExtraStudentTests
{
    // PHP isExtraStudent: a positive token, an email that is blank or the token's own stand-in, no sign-in identity, never signed in.
    [TestCase(916401, "", false, false, true)]
    [TestCase(916401, null, false, false, true)]
    [TestCase(916401, "   ", false, false, true)]
    [TestCase(916401, " 916401@THESTRONGROPE.com ", false, false, true)]
    [TestCase(916401, "m916401@example.invalid", false, false, false)]
    [TestCase(916401, "916402@thestrongrope.com", false, false, false)]
    [TestCase(916401, "", true, false, false)]
    [TestCase(916401, "", false, true, false)]
    [TestCase(0, "", false, false, false)]
    [TestCase(-5, "", false, false, false)]
    public void Is_follows_PHPs_four_conditions(int token, string? email, bool hasFirebaseLink, bool hasSignedIn, bool expected) =>
        Assert.That(ExtraStudent.Is(token, email, hasFirebaseLink, hasSignedIn), Is.EqualTo(expected));
}
