using System.Security.Cryptography;
using System.Text;

namespace DocFlow.Domain;

/// <summary>
/// The electronic stamp placed on a decision: a SHA-256 seal over the document id, the file's hash,
/// the decision, who decided, and when. Changing any of those afterwards makes the seal stop matching.
///
/// This is a tamper-evidence seal, not a digital signature: it has no secret key, so someone with write
/// access to the database could recompute it. A signed variant (HMAC or an asymmetric key held outside
/// the database) is listed in the roadmap.
/// </summary>
public static class ApprovalStamp
{
    public static string Compute(Guid documentId, string contentSha256, DocumentStatus decision, string decidedBy, DateTimeOffset at)
    {
        // Ticks are used instead of a formatted date so the text cannot differ between machines or cultures.
        var canonical = string.Join('|', "v1", documentId.ToString("N"), contentSha256, decision, decidedBy.Trim().ToLowerInvariant(), at.UtcTicks);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    /// <summary>Short, human-friendly form for display and for quoting on paper: ABCD-1234-EF56-7890.</summary>
    public static string ToDisplayCode(string fullStamp)
    {
        var head = fullStamp[..16].ToUpperInvariant();
        return $"{head[..4]}-{head[4..8]}-{head[8..12]}-{head[12..16]}";
    }
}
