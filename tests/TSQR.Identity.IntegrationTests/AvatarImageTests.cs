using System.Text;
using TSQR.Identity.Api.Controllers;

namespace TSQR.Identity.IntegrationTests;

public sealed class AvatarImageTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];

    [Fact]
    public void Content_that_is_not_an_image_has_no_detected_type()
    {
        Assert.Null(AvatarImage.Detect(Encoding.UTF8.GetBytes("this is not an image")));
    }

    [Fact]
    public void Empty_and_short_content_has_no_detected_type()
    {
        Assert.Null(AvatarImage.Detect([]));
        Assert.Null(AvatarImage.Detect([0x89, 0x50]));
    }

    [Fact]
    public void Riff_content_without_webp_marker_has_no_detected_type()
    {
        byte[] wave = [.. "RIFF"u8, 0x16, 0x00, 0x00, 0x00, .. "WAVE"u8];
        Assert.Null(AvatarImage.Detect(wave));
    }

    [Fact]
    public void The_detected_type_of_a_png_file_is_png()
    {
        var result = AvatarImage.Detect(Png);

        Assert.Equal(".png", result?.Extension);
        Assert.Equal("image/png", result?.ContentType);
    }

    [Fact]
    public void Jpeg_gif_and_webp_signatures_map_to_their_extension_and_content_type()
    {
        var jpeg = AvatarImage.Detect([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01]);
        var gif87 = AvatarImage.Detect([.. "GIF87a"u8, 0x01, 0x00, 0x01, 0x00]);
        var gif89 = AvatarImage.Detect([.. "GIF89a"u8, 0x01, 0x00, 0x01, 0x00]);
        var webp = AvatarImage.Detect([.. "RIFF"u8, 0x16, 0x00, 0x00, 0x00, .. "WEBP"u8]);

        Assert.Equal((".jpg", "image/jpeg"), (jpeg?.Extension, jpeg?.ContentType));
        Assert.Equal((".gif", "image/gif"), (gif87?.Extension, gif87?.ContentType));
        Assert.Equal((".gif", "image/gif"), (gif89?.Extension, gif89?.ContentType));
        Assert.Equal((".webp", "image/webp"), (webp?.Extension, webp?.ContentType));
    }
}
