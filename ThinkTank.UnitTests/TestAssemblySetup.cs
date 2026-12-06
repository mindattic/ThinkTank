using MindAttic.Legion;
using MindAttic.Vault.Paths;
using NUnit.Framework;
using ThinkTank.Blazor.Hosting;
using ThinkTank.Core.Services;

namespace ThinkTank.UnitTests;

/// <summary>
/// Assembly-level fixture that keeps every test out of the user's real AppData: the shared
/// MindAttic.Legion credentials store goes to a per-run sandbox in <c>%TEMP%</c>, and so do the MindAttic
/// Vault roots (<c>MINDATTIC_VAULT_ROAMING_ROOT</c> / <c>_LOCAL_ROOT</c>), which hold ThinkTank's Vault settings,
/// its Settings.json content file and the named keys (LAMP, TT-T27; M.VALT-LAW-6).
/// </summary>
[SetUpFixture]
public class TestAssemblySetup
{
    private const string EnvVar = "MINDATTIC_LLM_CREDENTIALS";

    private string sharedCredentialsSandbox = null!;
    private string? originalSharedRoot;

    /// <summary>The temp folder holding this run's Vault roots.</summary>
    public static string VaultRoot { get; private set; } = "";

    [OneTimeSetUp]
    public void RedirectSharedCredentialsToSandbox()
    {
        sharedCredentialsSandbox = Path.Combine(Path.GetTempPath(), $"mindattic-creds-{Guid.NewGuid():N}");
        Directory.CreateDirectory(sharedCredentialsSandbox);
        originalSharedRoot = Environment.GetEnvironmentVariable(EnvVar);
        Environment.SetEnvironmentVariable(EnvVar, sharedCredentialsSandbox);

        VaultRoot = Path.Combine(Path.GetTempPath(), $"ThinkTankVault-{Guid.NewGuid():N}");
        Environment.SetEnvironmentVariable(VaultPaths.RoamingRootEnvVar, Path.Combine(VaultRoot, "roaming"));
        Environment.SetEnvironmentVariable(VaultPaths.LocalRootEnvVar, Path.Combine(VaultRoot, "local"));

        // TT-T64: anything a test logs through ThinkTankLog goes to a temp file, never the real MindAttic.Log.db.
        LogDbPath = Path.Combine(VaultRoot, "log", "MindAttic.Log.db");
        Environment.SetEnvironmentVariable(ThinkTankLog.DbPathEnvVar, LogDbPath);
    }

    /// <summary>The temp log database this run's tests write (TT-T64).</summary>
    public static string LogDbPath { get; private set; } = "";

    [OneTimeTearDown]
    public void RestoreSharedCredentialsRoot()
    {
        Environment.SetEnvironmentVariable(EnvVar, originalSharedRoot);
        Environment.SetEnvironmentVariable(VaultPaths.RoamingRootEnvVar, null);
        Environment.SetEnvironmentVariable(VaultPaths.LocalRootEnvVar, null);
        // Close the log before its temp folder goes, so the sink doesn't hold the file open.
        ThinkTankLog.Stop();
        Environment.SetEnvironmentVariable(ThinkTankLog.DbPathEnvVar, null);
        foreach (var dir in new[] { sharedCredentialsSandbox, VaultRoot })
        {
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch { }
        }
    }
}
