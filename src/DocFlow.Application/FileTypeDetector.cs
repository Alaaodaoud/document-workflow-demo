using DocFlow.Domain;

namespace DocFlow.Application;

/// <summary>
/// Decides what an upload really is. The client's Content-Type header is never trusted:
/// the extension must be on the allow-list and the first bytes must match it.
/// </summary>
public static class FileTypeDetector
{
    private static readonly byte[] Pdf = "%PDF-"u8.ToArray();
    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF };

    public static string Detect(string fileName, ReadOnlySpan<byte> content)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        switch (extension)
        {
            case ".pdf" when content.StartsWith(Pdf):
                return "application/pdf";
            case ".png" when content.StartsWith(Png):
                return "image/png";
            case ".jpg" or ".jpeg" when content.StartsWith(Jpeg):
                return "image/jpeg";
            case ".txt" when !content[..Math.Min(content.Length, 4096)].Contains((byte)0):
                return "text/plain";
            case ".pdf" or ".png" or ".jpg" or ".jpeg" or ".txt":
                throw new UnsupportedFileTypeException($"The content of the file does not look like a {extension} file.");
            default:
                throw new UnsupportedFileTypeException("Allowed file types: .pdf, .png, .jpg, .jpeg, .txt.");
        }
    }
}
