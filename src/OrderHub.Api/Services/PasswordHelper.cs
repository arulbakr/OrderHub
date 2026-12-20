using System.Security.Cryptography;
using System.Text;

namespace OrderHub.Api.Services;

public static class PasswordHelper
{
    public static string Hash(string password)
    {
        using var md5 = MD5.Create();
        var bytes = md5.ComputeHash(Encoding.UTF8.GetBytes(password));
        return Convert.ToHexString(bytes);
    }
}
