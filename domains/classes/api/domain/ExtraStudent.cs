using System.Globalization;
using Tsr.Shared.Api;

namespace Tsr.Classes.Api.Domain;

/// <summary>PHP <c>StudentLinkModel::isExtraStudent</c>: the one rule for who is an extra student (the link, the preview and the roster flag all use it).</summary>
internal static class ExtraStudent
{
    /// <summary>
    /// A positive token; an email that is blank or the stand-in <c>&lt;token&gt;@thestrongrope.com</c> (case ignored, as <c>strcasecmp</c>); no sign-in identity; never signed in.
    /// The caller passes the stored email and the identity's two facts (<c>identity.v_users</c>).
    /// </summary>
    public static bool Is(int token, string? email, bool hasFirebaseLink, bool hasSignedIn)
    {
        if (token <= 0)
        {
            return false;
        }

        var trimmed = PhpText.Trim(email ?? string.Empty);
        var standIn = token.ToString(CultureInfo.InvariantCulture) + "@thestrongrope.com";
        if (trimmed.Length > 0 && !string.Equals(trimmed, standIn, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !hasFirebaseLink && !hasSignedIn;
    }
}
