using Microsoft.Extensions.Configuration;
using MindAttic.Vault.Databases;

namespace ThinkTank.Core.Data;

/// <summary>
/// Where ThinkTank's SQL database is (TT-T172): the <c>ThinkTank</c> database on the shared SQL Server on
/// <c>mindattic-01</c>, reached through the MindAttic Vault Databases entry <see cref="VaultEntry"/>
/// (<c>%APPDATA%\MindAttic\Databases\providers.json</c>, login <c>app_thinktank</c>, the password sealed in the
/// entry's <c>passwordFile</c>). There is no LocalDB, localhost or Azure SQL fallback any more.
///
/// <para>Resolution order:</para>
/// <list type="number">
/// <item>env <c>ConnectionStrings__ThinkTank</c>, then configuration <c>ConnectionStrings:ThinkTank</c>. A hosted
/// ThinkTank must be told its database this way (it refuses to start otherwise).</item>
/// <item>Otherwise the Vault Databases entry <see cref="VaultEntry"/>; a missing entry throws
/// <see cref="InvalidOperationException"/> with one line naming it.</item>
/// </list>
/// The string is never logged or printed; it carries the login's password.
/// </summary>
public static class ThinkTankDatabase
{
    public const string ConnectionStringName = "ThinkTank";
    public const string EnvironmentVariable = "ConnectionStrings__ThinkTank";
    public const string VaultEntry = "ThinkTank";
    public const string ApplicationName = "ThinkTank";

    /// <summary>The configured connection string, or null when neither the environment nor configuration names one.</summary>
    public static string? Configured(IConfiguration? configuration = null, Func<string, string?>? env = null)
    {
        env ??= Environment.GetEnvironmentVariable;
        var fromEnvironment = env(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment)) return fromEnvironment;
        var fromConfiguration = configuration?.GetConnectionString(ConnectionStringName);
        return string.IsNullOrWhiteSpace(fromConfiguration) ? null : fromConfiguration;
    }

    /// <summary>
    /// The connection string to use. <paramref name="hosted"/> = true never falls back to the machine's Vault:
    /// it returns null when nothing is configured, and the caller refuses to start. Otherwise the Vault Databases
    /// entry <see cref="VaultEntry"/> is used, and a missing entry throws <see cref="InvalidOperationException"/>.
    /// <paramref name="vault"/> replaces the Vault lookup (entry name in, connection string or null out) for tests.
    /// </summary>
    public static string? Resolve(IConfiguration? configuration, bool hosted, Func<string, string?>? env = null,
        Func<string, string?>? vault = null)
    {
        if (Configured(configuration, env) is { } configured) return configured;
        if (hosted) return null;
        return FromVault(vault);
    }

    /// <summary>The connection string of the Vault Databases entry <see cref="VaultEntry"/>; throws when it is missing.</summary>
    public static string FromVault(Func<string, string?>? vault = null)
    {
        vault ??= entry => DatabaseRegistry.Default.Resolve(entry, ApplicationName);
        var resolved = vault(VaultEntry);
        if (string.IsNullOrWhiteSpace(resolved))
            throw new InvalidOperationException(
                $"No connection string for ThinkTank's database: add the Databases entry '{VaultEntry}' to the MindAttic Vault " +
                $"(%APPDATA%\\MindAttic\\Databases\\providers.json, server mindattic-01) or set {EnvironmentVariable}.");
        return resolved.TrimEnd(';') + ";MultipleActiveResultSets=True;";
    }
}
