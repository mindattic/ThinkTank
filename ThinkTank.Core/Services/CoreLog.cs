using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ThinkTank.Core.Services;

/// <summary>
/// The log for ThinkTank.Core's static helpers and its settings store, which are built before (or outside) the
/// web host's dependency injection (TT-T63). The host sets <see cref="Factory"/> at startup, so these entries
/// land in MindAttic.Log with everything else; with no factory set (tests, tools) a warning still reaches
/// stderr, as it did before.
/// </summary>
public static partial class CoreLog
{
    /// <summary>The logger factory entries go to; <c>null</c> until the host sets it.</summary>
    public static ILoggerFactory? Factory { get; set; }

    /// <summary>A logger for <paramref name="category"/>: the host's, or the null logger before it is set.</summary>
    public static ILogger For(string category) => Factory?.CreateLogger(category) ?? NullLogger.Instance;

    /// <summary>Logs a data change at Information (dropped when no factory is set: there is no log to keep it in).</summary>
    public static void Info(string category, string template, params object?[] args)
    {
        if (Factory is not null)
            For(category).LogInformation(template, args);
    }

    /// <summary>Logs a failure ThinkTank carries on from at Warning; stderr when no factory is set.</summary>
    public static void Warning(string category, Exception? ex, string template, params object?[] args)
    {
        if (Factory is not null)
            For(category).LogWarning(ex, template, args);
        else
            Console.Error.WriteLine($"[{category}] {Render(template, args)}{(ex is null ? "" : $": {ex.Message}")}");
    }

    /// <summary>Logs a failure that loses the user's data at Error; stderr when no factory is set.</summary>
    public static void Error(string category, Exception? ex, string template, params object?[] args)
    {
        if (Factory is not null)
            For(category).LogError(ex, template, args);
        else
            Console.Error.WriteLine($"[{category}] {Render(template, args)}{(ex is null ? "" : $": {ex.Message}")}");
    }

    /// <summary>Fills a message template's {Placeholders} in order, for the stderr fallback.</summary>
    internal static string Render(string template, object?[] args)
    {
        var i = 0;
        return Placeholder().Replace(template, m => i < args.Length ? args[i++]?.ToString() ?? "" : m.Value);
    }

    [GeneratedRegex(@"\{[^{}]+\}")]
    private static partial Regex Placeholder();
}
