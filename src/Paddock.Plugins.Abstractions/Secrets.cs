using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Paddock.Plugins;

/// <summary>
/// Secret plugin settings are stored as "dpapi:&lt;base64&gt;", encrypted for the current Windows user.
/// A config.json copied to another PC or user can't reveal them.
/// </summary>
internal static class Secrets
{
    private const string Prefix = "dpapi:";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Paddock plugin secret v1");

    public static string Protect(string plain) =>
        Prefix + Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), Entropy, DataProtectionScope.CurrentUser));

    public static string? Unprotect(string? value)
    {
        if (value is null || !value.StartsWith(Prefix, StringComparison.Ordinal)) return value;
        try
        {
            var data = ProtectedData.Unprotect(Convert.FromBase64String(value[Prefix.Length..]), Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(data);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null; // other user/PC: the secret has to be entered again
        }
    }

    /// <summary>Encrypts every listed top-level string setting (or each string in a listed array) that isn't encrypted yet.</summary>
    /// <returns>True if anything was encrypted.</returns>
    public static bool ProtectFields(JsonObject settings, IEnumerable<string> fields)
    {
        var changed = false;
        foreach (var field in fields)
        {
            switch (settings[field])
            {
                case JsonValue v when NeedsProtection(v, out var s):
                    settings[field] = Protect(s);
                    changed = true;
                    break;
                case JsonArray list:
                    for (var i = 0; i < list.Count; i++)
                    {
                        if (list[i] is not JsonValue item || !NeedsProtection(item, out var plain)) continue;
                        list[i] = Protect(plain);
                        changed = true;
                    }
                    break;
            }
        }
        return changed;
    }

    private static bool NeedsProtection(JsonValue value, out string plain) =>
        value.TryGetValue(out plain!) && plain.Length > 0 && !plain.StartsWith(Prefix, StringComparison.Ordinal);
}
