using Windows.Security.Credentials;

namespace NatureRemoApp.Services;

/// <summary>Stores the access token in the Windows Credential Locker (PasswordVault).</summary>
public static class TokenStore
{
    private const string Resource = "NatureRemoApp";
    private const string UserName = "access-token";

    public static string? Load()
    {
        try
        {
            var credential = new PasswordVault().Retrieve(Resource, UserName);
            credential.RetrievePassword();
            return credential.Password;
        }
        catch
        {
            // Not found, or the vault is unavailable.
            return null;
        }
    }

    public static void Save(string token)
    {
        try
        {
            Clear();
            new PasswordVault().Add(new PasswordCredential(Resource, UserName, token));
        }
        catch
        {
            // Failing to remember the token must not break the app.
        }
    }

    public static void Clear()
    {
        try
        {
            var vault = new PasswordVault();
            vault.Remove(vault.Retrieve(Resource, UserName));
        }
        catch
        {
            // Nothing stored.
        }
    }
}
