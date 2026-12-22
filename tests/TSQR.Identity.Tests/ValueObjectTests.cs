using TSQR.Common.Errors;
using TSQR.Identity.Domain.ValueObjects;

namespace TSQR.Identity.Tests;

public class EmailValueObjectTests
{
    [Fact]
    public void Create_ValidEmail_IsTrimmedAndLowercased()
    {
        var result = Email.Create("  New@Example.COM ");

        Assert.True(result.IsSuccess);
        Assert.Equal("new@example.com", result.Value.Value);
        Assert.Equal("new@example.com", result.Value.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-email")]
    public void Create_InvalidEmail_ReturnsValidationErrorWithField(string? input)
    {
        var result = Email.Create(input, "NewEmail");

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("NewEmail", error.Code);
    }

    [Fact]
    public void Create_Over200Characters_ReturnsValidationError()
    {
        var address = new string('a', 201 - "@example.com".Length) + "@example.com";
        Assert.Equal(201, address.Length);

        var result = Email.Create(address);

        Assert.True(result.IsFailure);
        Assert.IsType<ValidationError>(result.Error);
    }

    [Fact]
    public void Create_Exactly200Characters_Succeeds()
    {
        var address = new string('a', 200 - "@example.com".Length) + "@example.com";

        Assert.True(Email.Create(address).IsSuccess);
    }

    [Fact]
    public void Equality_SameAddress_IsEqual()
    {
        var a = Email.Create("A@Example.com").Value;
        var b = Email.Create(" a@example.com ").Value;

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }
}

public class PersonNameTests
{
    [Fact]
    public void Create_ValidName_Succeeds()
    {
        var result = PersonName.Create("Ada");

        Assert.True(result.IsSuccess);
        Assert.Equal("Ada", result.Value.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Create_Blank_ReturnsValidationErrorWithField(string? input)
    {
        var result = PersonName.Create(input, "FirstName");

        Assert.True(result.IsFailure);
        var error = Assert.IsType<ValidationError>(result.Error);
        Assert.Equal("FirstName", error.Code);
    }

    [Fact]
    public void Create_101Characters_Fails_And_100Succeeds()
    {
        var tooLong = PersonName.Create(new string('a', 101), "LastName");
        Assert.True(tooLong.IsFailure);
        Assert.Equal("LastName", Assert.IsType<ValidationError>(tooLong.Error).Code);

        Assert.True(PersonName.Create(new string('a', 100)).IsSuccess);
    }
}

public class AvatarUrlTests
{
    [Fact]
    public void Create_ValidUrl_Succeeds()
    {
        var result = AvatarUrl.Create("/avatars/user-1.png");

        Assert.True(result.IsSuccess);
        Assert.Equal("/avatars/user-1.png", result.Value.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Create_Blank_ReturnsValidationErrorWithField(string? input)
    {
        var result = AvatarUrl.Create(input, "AvatarUrl");

        Assert.True(result.IsFailure);
        Assert.Equal("AvatarUrl", Assert.IsType<ValidationError>(result.Error).Code);
    }

    [Fact]
    public void Create_Over2048Characters_Fails_And_2048Succeeds()
    {
        Assert.True(AvatarUrl.Create(new string('a', 2049)).IsFailure);
        Assert.True(AvatarUrl.Create(new string('a', 2048)).IsSuccess);
    }
}

public class BioTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(500)]
    public void Create_UpTo500Characters_Succeeds(int length)
    {
        var result = Bio.Create(new string('b', length));

        Assert.True(result.IsSuccess);
        Assert.Equal(length, result.Value.Value.Length);
    }

    [Fact]
    public void Create_501Characters_ReturnsValidationErrorWithField()
    {
        var result = Bio.Create(new string('b', 501), "Bio");

        Assert.True(result.IsFailure);
        Assert.Equal("Bio", Assert.IsType<ValidationError>(result.Error).Code);
    }
}
