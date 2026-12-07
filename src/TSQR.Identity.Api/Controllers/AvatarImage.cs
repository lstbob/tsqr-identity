namespace TSQR.Identity.Api.Controllers;

internal sealed record AvatarImageType(string Extension, string ContentType);

internal static class AvatarImage
{
    public const int HeaderLength = 12;

    public static readonly string[] StoredExtensions = [".jpg", ".jpeg", ".png", ".gif", ".webp"];

    private static readonly AvatarImageType Jpeg = new(".jpg", "image/jpeg");
    private static readonly AvatarImageType Png = new(".png", "image/png");
    private static readonly AvatarImageType Gif = new(".gif", "image/gif");
    private static readonly AvatarImageType Webp = new(".webp", "image/webp");

    public static AvatarImageType? Detect(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
            return Jpeg;
        if (header.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            return Png;
        if (header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8))
            return Gif;
        if (header.Length >= HeaderLength && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8))
            return Webp;
        return null;
    }

    public static AvatarImageType? FromExtension(string extension) => extension switch
    {
        ".jpg" or ".jpeg" => Jpeg,
        ".png" => Png,
        ".gif" => Gif,
        ".webp" => Webp,
        _ => null,
    };
}
