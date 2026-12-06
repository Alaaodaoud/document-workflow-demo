using System.Text;
using DocFlow.Application;
using DocFlow.Domain;

namespace DocFlow.UnitTests;

public class FileTypeDetectorTests
{
    private static readonly byte[] PdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n...");
    private static readonly byte[] PngBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00 };
    private static readonly byte[] JpegBytes = { 0xFF, 0xD8, 0xFF, 0xE0, 0x00 };

    [Theory]
    [InlineData("a.pdf", "application/pdf")]
    [InlineData("A.PDF", "application/pdf")]
    [InlineData("a.png", "image/png")]
    [InlineData("a.jpg", "image/jpeg")]
    [InlineData("a.jpeg", "image/jpeg")]
    [InlineData("a.txt", "text/plain")]
    public void Matching_extension_and_content_is_accepted(string fileName, string expected)
    {
        var content = expected switch
        {
            "application/pdf" => PdfBytes,
            "image/png" => PngBytes,
            "image/jpeg" => JpegBytes,
            _ => Encoding.UTF8.GetBytes("plain text")
        };

        Assert.Equal(expected, FileTypeDetector.Detect(fileName, content));
    }

    [Theory]
    [InlineData("malware.pdf")]
    [InlineData("photo.png")]
    [InlineData("photo.jpg")]
    public void Content_that_does_not_match_the_extension_is_rejected(string fileName)
    {
        // A Windows executable header renamed to something harmless.
        var exe = Encoding.ASCII.GetBytes("MZ\u0090\u0000\u0003");

        Assert.Throws<UnsupportedFileTypeException>(() => FileTypeDetector.Detect(fileName, exe));
    }

    [Theory]
    [InlineData("run.exe")]
    [InlineData("page.html")]
    [InlineData("script.js")]
    [InlineData("archive.zip")]
    [InlineData("noextension")]
    [InlineData("double.pdf.exe")]
    public void Extensions_outside_the_allow_list_are_rejected(string fileName)
    {
        Assert.Throws<UnsupportedFileTypeException>(() => FileTypeDetector.Detect(fileName, PdfBytes));
    }

    [Fact]
    public void A_text_file_with_binary_content_is_rejected()
    {
        Assert.Throws<UnsupportedFileTypeException>(() => FileTypeDetector.Detect("notes.txt", new byte[] { 0x41, 0x00, 0x42 }));
    }
}
