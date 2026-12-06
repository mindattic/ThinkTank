using Microsoft.Data.Sqlite;
using NUnit.Framework;
using ThinkTank.Blazor.Hosting;
using ThinkTank.Core.Services;

namespace ThinkTank.UnitTests;

/// <summary>
/// TT-T64: tests log to a temp file (TestAssemblySetup points <see cref="ThinkTankLog.DbPathEnvVar"/> at it), and
/// exceptions nothing else caught land in MindAttic.Log under the "Unhandled" category.
/// </summary>
[TestFixture, NonParallelizable]
public class ThinkTankLogTests
{
    [TearDown]
    public void CloseLog()
    {
        ThinkTankLog.Stop();
        CoreLog.Factory = null;
    }

    [Test]
    public void DbPath_InTests_IsTheTempFile()
    {
        Assert.That(ThinkTankLog.DbPath, Is.EqualTo(TestAssemblySetup.LogDbPath));
        Assert.That(ThinkTankLog.DbPath, Does.StartWith(Path.GetTempPath()));
    }

    [Test]
    public void UnhandledAndUnobserved_AreLoggedToTheTempFile()
    {
        ThinkTankLog.Start("Tests");
        ThinkTankLog.LogUnhandled(new InvalidOperationException("tt-t64 unhandled"), isTerminating: false);
        ThinkTankLog.LogUnobserved(new AggregateException(new InvalidOperationException("tt-t64 unobserved")));
        ThinkTankLog.Stop();

        Assert.That(File.Exists(TestAssemblySetup.LogDbPath), Is.True, "the log went to the temp file");
        using var connection = new SqliteConnection($"Data Source={TestAssemblySetup.LogDbPath};Pooling=False");
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM MindAttic_Log WHERE Category = 'Unhandled';";
        Assert.That(Convert.ToInt32(cmd.ExecuteScalar()), Is.GreaterThanOrEqualTo(2));
    }
}
