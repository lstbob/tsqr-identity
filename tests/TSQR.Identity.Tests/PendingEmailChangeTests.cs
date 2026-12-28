using TSQR.Common.Errors;
using TSQR.Identity.Domain.Entities;

namespace TSQR.Identity.Tests;

public class PendingEmailChangeTests
{
    private static readonly DateTime Now = new(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("", "hash", "a@example.com", 1, "UserId")]
    [InlineData(" ", "hash", "a@example.com", 1, "UserId")]
    [InlineData("user-1", "", "a@example.com", 1, "TokenHash")]
    [InlineData("user-1", " ", "a@example.com", 1, "TokenHash")]
    [InlineData("user-1", "hash", "not-an-email", 1, "NewEmail")]
    [InlineData("user-1", "hash", "a@example.com", 0, "ExpiresAt")]
    [InlineData("user-1", "hash", "a@example.com", -1, "ExpiresAt")]
    public void Create_InvalidInput_ReturnsValidationErrorWithoutThrowing(
        string userId, string tokenHash, string email, int expiryHours, string code)
    {
        var result = PendingEmailChange.Create(
            userId, email, tokenHash, Now.AddHours(expiryHours), Now);

        Assert.True(result.IsFailure);
        Assert.Equal(code, Assert.IsType<ValidationError>(result.Error).Code);
    }

    [Fact]
    public void Create_ValidInput_NormalisesEmailAndIsUnconfirmed()
    {
        var result = PendingEmailChange.Create(
            "user-1", " New@Example.COM ", "hash", Now.AddHours(24), Now);

        Assert.True(result.IsSuccess);
        var pending = result.Value;
        Assert.Equal("new@example.com", pending.NewEmail);
        Assert.Equal("user-1", pending.UserId);
        Assert.Equal("hash", pending.TokenHash);
        Assert.Equal(Now.AddHours(24), pending.ExpiresAt);
        Assert.Equal(Now, pending.CreatedAt);
        Assert.False(pending.IsConfirmed);
    }

    [Fact]
    public void Confirm_SecondCall_ReturnsFailureWithoutThrowing()
    {
        var pending = PendingEmailChange.Create(
            "user-1", "a@example.com", "hash", DateTime.UtcNow.AddHours(1)).Value;

        var first = pending.Confirm();
        var second = pending.Confirm();

        Assert.True(first.IsSuccess);
        Assert.True(pending.IsConfirmed);
        Assert.True(second.IsFailure);
    }
}

public class IdentityDomainSourceTests
{
    [Fact]
    public void Domain_ContainsNoThrowStatements()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "TSQR.Identity.slnx")))
            dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);

        var domain = Path.Combine(dir!, "src", "TSQR.Identity.Domain");
        var offenders = Directory
            .EnumerateFiles(domain, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => File.ReadAllText(f).Contains("throw new"))
            .ToList();

        Assert.Empty(offenders);
    }
}

public class UserProfileValueObjectTests
{
    [Theory]
    [InlineData("FirstName")]
    [InlineData("LastName")]
    [InlineData("AvatarUrl")]
    [InlineData("Bio")]
    public void Create_InvalidField_ReturnsValidationErrorCodedWithFieldName(string field)
    {
        var tooLong = new string('x', 3000);
        var result = UserProfile.Create(
            "user-1",
            firstName: field == "FirstName" ? tooLong : "Ada",
            lastName: field == "LastName" ? tooLong : "Lovelace",
            avatarUrl: field == "AvatarUrl" ? " " : "a.png",
            bio: field == "Bio" ? tooLong : "bio");

        Assert.True(result.IsFailure);
        Assert.Equal(field, Assert.IsType<ValidationError>(result.Error).Code);
    }

    [Fact]
    public void Confirm_StoresPreviousEmailAndRehydrateKeepsIt()
    {
        var pending = PendingEmailChange.Create(
            "user-1", "new@example.com", "hash", Now.AddHours(1), Now).Value;
        Assert.Null(pending.PreviousEmail);

        Assert.True(pending.Confirm("old@example.com").IsSuccess);

        Assert.True(pending.IsConfirmed);
        Assert.Equal("old@example.com", pending.PreviousEmail);
        var rehydrated = PendingEmailChange.Rehydrate(
            pending.Id, "user-1", "new@example.com", "hash", pending.ExpiresAt, Now, true,
            previousEmail: "old@example.com");
        Assert.Equal("old@example.com", rehydrated.PreviousEmail);
    }

    [Fact]
    public void Confirm_WithoutPreviousEmailKeepsItNull()
    {
        var pending = PendingEmailChange.Create(
            "user-1", "new@example.com", "hash", Now.AddHours(1), Now).Value;

        Assert.True(pending.Confirm(null).IsSuccess);

        Assert.Null(pending.PreviousEmail);
    }

    [Fact]
    public void Confirm_TwiceFailsAndKeepsTheFirstPreviousEmail()
    {
        var pending = PendingEmailChange.Create(
            "user-1", "new@example.com", "hash", Now.AddHours(1), Now).Value;
        pending.Confirm("old@example.com");

        var second = pending.Confirm("other@example.com");

        Assert.True(second.IsFailure);
        Assert.Equal("old@example.com", pending.PreviousEmail);
    }
}
