using System.Security.Cryptography;
using System.Text;

namespace ProxyManager.Core.Security;

public static class DpapiHelper
{
    public static string Encrypt(string plain)
    {
        var bytes = Encoding.UTF8.GetBytes(plain);
        var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(protectedBytes);
    }

    public static string Decrypt(string cipher)
    {
        var protectedBytes = Convert.FromBase64String(cipher);
        var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(bytes);
    }
}
