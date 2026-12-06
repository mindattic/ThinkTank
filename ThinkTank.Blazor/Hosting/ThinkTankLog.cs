using MindAttic.Log;
using MindAttic.Log.Extensions;
using MindAttic.Vault.Paths;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;
using ThinkTank.Core.Services;

namespace ThinkTank.Blazor.Hosting;

/// <summary>
/// Wires MindAttic.Log, the workspace's one logging schema, for every ThinkTank process (TT-T62), following
/// the Orchestrator's OrchestratorLog: its own standalone <c>MindAttic.Log.db</c> at the path MindAttic Vault
/// assigns it (<see cref="VaultPaths.LoggingDbPath"/>), each entry tagged with its <c>Component</c>
/// (the web host, or the <c>--write-settings-manifest</c> CLI run). Browse it with MindAttic.Log.Reader.
/// </summary>
public static class ThinkTankLog
{
    /// <summary>The application name the log entries are written under and the log database is named for.</summary>
    public const string Application = "ThinkTank";

    /// <summary>
    /// Environment variable that points the log at another file (TT-T64): the test assembly sets it to a temp
    /// file, so nothing a test logs reaches the real MindAttic.Log.db.
    /// </summary>
    public const string DbPathEnvVar = "THINKTANK_LOG_DB";

    /// <summary>
    /// The log database every ThinkTank process writes (open it with MindAttic.Log.Reader):
    /// <see cref="DbPathEnvVar"/> when set, else the Vault-assigned <see cref="VaultPaths.LoggingDbPath"/>.
    /// </summary>
    public static string DbPath => Environment.GetEnvironmentVariable(DbPathEnvVar) is { Length: > 0 } overridden
        ? overridden
        : VaultPaths.LoggingDbPath(Application);

    private static int unhandledHooked;

    /// <summary>
    /// Points the static <see cref="Serilog.Log"/> at MindAttic.Log, tagging entries with <paramref name="component"/>.
    /// Call once, at the entry point. Logging never stops ThinkTank from starting: when the log database can't be
    /// opened, the reason goes to stderr and the process carries on with the silent logger.
    /// </summary>
    public static void Start(string component)
    {
        try
        {
            Serilog.Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                // ASP.NET Core's own per-request chatter stays out; its warnings and errors still land.
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("System", LogEventLevel.Warning)
                .Enrich.WithProperty("Component", component)
                .WriteToMindAtticLog(new MindAtticLogOptions
                {
                    Application = Application,
                    DbPath = DbPath,
                })
                .CreateLogger();
            // TT-T63: ThinkTank.Core's settings store and static helpers run before the host's DI exists;
            // until Program.cs hands them the host's factory they log straight to MindAttic.Log.
            CoreLog.Factory = new SerilogLoggerFactory(dispose: false);
            // Environment.Exit paths skip the end of Program.cs, so flush on process exit too.
            AppDomain.CurrentDomain.ProcessExit += (_, _) => Stop();
            CatchUnhandled();
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[thinktank] MindAttic.Log could not be opened, so this run is not logged. ({ex.GetBaseException().Message})");
        }
    }

    /// <summary>
    /// Logs every exception nothing else caught (TT-T64), hooked once per process. Blazor Server has no UI thread
    /// of its own: an exception in a component is caught by MainLayout's ErrorBoundary or ends its circuit, and
    /// ASP.NET logs both through ILogger (Warning and Error, which pass the "Microsoft" override), so they reach
    /// MindAttic.Log through the bridge Program.cs adds. The rest is caught here: an exception that ends the process
    /// from any other thread (AppDomain; logged Fatal and flushed before the process dies) and a faulted task
    /// nobody awaited (TaskScheduler; logged Error and marked observed, so it never takes the process down).
    /// </summary>
    public static void CatchUnhandled()
    {
        if (Interlocked.Exchange(ref unhandledHooked, 1) == 1)
            return;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogUnhandled(e.ExceptionObject, e.IsTerminating);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            LogUnobserved(e.Exception);
            e.SetObserved();
        };
    }

    /// <summary>Logs an exception that reached the AppDomain; flushes the log when it is about to end the process.</summary>
    public static void LogUnhandled(object exceptionObject, bool isTerminating)
    {
        var log = For("Unhandled");
        if (exceptionObject is Exception ex)
            log.Fatal(ex, "Unhandled exception (terminating: {IsTerminating})", isTerminating);
        else
            log.Fatal("Unhandled non-exception object {Object} (terminating: {IsTerminating})", exceptionObject, isTerminating);
        if (isTerminating)
            Stop();
    }

    /// <summary>Logs a faulted task whose exception nobody observed.</summary>
    public static void LogUnobserved(AggregateException ex) =>
        For("Unhandled").Error(ex.Flatten(), "Unobserved task exception");

    /// <summary>A logger whose entries land in the log's Category column as <paramref name="category"/>.</summary>
    public static Serilog.ILogger For(string category) => Serilog.Log.ForContext(Constants.SourceContextPropertyName, category);

    /// <summary>Flushes and closes the log; call once, at exit.</summary>
    public static void Stop() => Serilog.Log.CloseAndFlush();
}
