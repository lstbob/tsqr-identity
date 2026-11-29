using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace TSQR.Identity.IntegrationTests;

public sealed class SuiteConventionTests
{
    [Fact]
    public void Every_test_class_has_Integration_in_its_fully_qualified_name()
    {
        var testClasses = typeof(SuiteConventionTests).Assembly.GetTypes()
            .Where(type => type.GetMethods().Any(method => method.GetCustomAttributes<FactAttribute>().Any()))
            .ToList();

        Assert.NotEmpty(testClasses);
        Assert.All(testClasses, type => Assert.Contains("Integration", type.FullName));
    }

    [Fact]
    public void Test_tokens_are_signed_with_RS256_and_the_expected_key_id()
    {
        var token = new JsonWebTokenHandler().ReadJsonWebToken(TestTokens.Create(Guid.NewGuid()));

        Assert.Equal(SecurityAlgorithms.RsaSha256, token.Alg);
        Assert.Equal(TestTokens.KeyId, token.Kid);
    }

    [Fact]
    public void Test_tokens_can_use_a_key_of_at_least_2048_bits()
    {
        var pem = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(TestTokens.PublicKeyBase64));
        using var rsa = System.Security.Cryptography.RSA.Create();
        rsa.ImportFromPem(pem);

        Assert.True(rsa.KeySize >= 2048);
    }

    [Fact]
    public void No_project_in_the_repository_references_a_mocking_library()
    {
        var mockingLibraries = new Regex(
            "Include=\"(Moq|NSubstitute|FakeItEasy|JustMock|Rhino\\.Mocks|Telerik\\.JustMock)",
            RegexOptions.IgnoreCase);

        var files = Directory.EnumerateFiles(RepositoryPaths.Root, "*.csproj", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(RepositoryPaths.Root, "Directory.Packages.props", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                           && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();

        Assert.NotEmpty(files);
        Assert.All(files, path => Assert.DoesNotMatch(mockingLibraries, File.ReadAllText(path)));
    }
}
