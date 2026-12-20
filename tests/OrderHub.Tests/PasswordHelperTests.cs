using OrderHub.Api.Services;

namespace OrderHub.Tests;

public class PasswordHelperTests
{
    [Fact]
    public void Hash_ReturnsSameValue_ForSameInput()
    {
        var first = PasswordHelper.Hash("secret");
        var second = PasswordHelper.Hash("secret");

        Assert.Equal(first, second);
    }

    [Fact]
    public void Hash_IsNotEmpty()
    {
        Assert.False(string.IsNullOrEmpty(PasswordHelper.Hash("secret")));
    }
}
