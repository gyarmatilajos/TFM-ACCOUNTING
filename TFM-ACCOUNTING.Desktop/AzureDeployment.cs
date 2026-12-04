using static TFM_ACCOUNTING.Desktop.WindowsCredentials;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace TFM_ACCOUNTING.Desktop;

internal static class AzureDeployment
{
    public static string? ReadConnectionString()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "azure-database.json");
        string configuration;
        try
        {
            configuration = File.ReadAllText(path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }

        using var document = JsonDocument.Parse(configuration);
        var settings = document.RootElement;
        if (settings.ValueKind != JsonValueKind.Object ||
            !settings.TryGetProperty("server", out var serverSetting) || serverSetting.ValueKind != JsonValueKind.String ||
            !settings.TryGetProperty("database", out var databaseSetting) || databaseSetting.ValueKind != JsonValueKind.String)
            throw new ArgumentException("Invalid Azure database settings.");

        var server = serverSetting.GetString()!;
        var database = databaseSetting.GetString()!;
        if (!server.EndsWith(".database.windows.net", StringComparison.OrdinalIgnoreCase) ||
            Uri.CheckHostName(server) != UriHostNameType.Dns || string.IsNullOrWhiteSpace(database))
            throw new ArgumentException("Invalid Azure SQL server or database name.");

        var target = $"TFM Accounting/{server.ToLowerInvariant()}/{database}";
        var (userName, password) = ReadWindowsCredential(target);
        return new SqlConnectionStringBuilder
        {
            DataSource = $"tcp:{server},1433",
            InitialCatalog = database,
            Authentication = SqlAuthenticationMethod.SqlPassword,
            UserID = userName,
            Password = password,
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = false,
            ConnectTimeout = 60,
            ApplicationName = "TFM Accounting"
        }.ConnectionString;
    }

    private static (string UserName, string Password) ReadWindowsCredential(string target)
    {
        const uint genericCredential = 1;
        const int credentialNotFound = 1168;
        if (!CredRead(target, genericCredential, 0, out var pointer))
        {
            var message = Marshal.GetLastWin32Error() == credentialNotFound
                ? "Az Azure SQL belépéséhez adj hozzá egy általános hitelesítő adatot a Windows Hitelesítőadat-kezelőben."
                : "A Windows Hitelesítőadat-kezelőből nem sikerült beolvasni az Azure SQL belépési adatokat.";
            throw new AzureCredentialException($"{message} Név: {target}. Ezután indítsd újra az alkalmazást.");
        }

        try
        {
            var credential = Marshal.PtrToStructure<WindowsCredential>(pointer);
            var userName = credential.UserName;
            var password = credential.SecretSize > 0 && credential.Secret != IntPtr.Zero
                ? Marshal.PtrToStringUni(credential.Secret, checked((int)credential.SecretSize / sizeof(char)))?.TrimEnd('\0')
                : null;
            if (string.IsNullOrWhiteSpace(userName) || string.IsNullOrEmpty(password))
                throw new AzureCredentialException($"Hiányos Windows-hitelesítő adat: {target}. Add meg az SQL-felhasználónevet és a jelszót, majd indítsd újra az alkalmazást.");
            return (userName, password);
        }
        finally
        {
            CredFree(pointer);
        }
    }

}

internal sealed class AzureCredentialException(string message) : Exception(message);
