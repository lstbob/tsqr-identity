using System.Text;
using Reqnroll;
using TSQR.Identity.Api.Controllers;

namespace TSQR.Identity.E2E.Steps;

[Binding]
public sealed class AvatarImageSteps
{
    private byte[] _bytes = [];
    private AvatarImageType? _detected;

    [Given("the bytes of a plain text file")]
    public void GivenTheBytesOfAPlainTextFile() => _bytes = Encoding.UTF8.GetBytes("this is not an image");

    [Given("the bytes of a png image")]
    public void GivenTheBytesOfAPngImage() =>
        _bytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];

    [When("the avatar image type is detected")]
    public void WhenTheAvatarImageTypeIsDetected() => _detected = AvatarImage.Detect(_bytes);

    [Then("no image type is found")]
    public void ThenNoImageTypeIsFound() => Assert.Null(_detected);

    [Then("the image type is {string}")]
    public void ThenTheImageTypeIs(string type) => Assert.Equal("." + type, _detected?.Extension);
}
