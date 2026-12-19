using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MindAttic.Authentication.Crypto;
using MindAttic.Authentication.Entities;
using MindAttic.Authentication.Services;
using ThinkTank.Core.Data;
using ThinkTank.Core.Services;

namespace ThinkTank.Blazor.Hosting;

/// <summary>
/// Development only (TT-T189): the Auto.GamePlay TourGroup's throwaway account, so the tour can sign in. It comes
/// from the "ThinkTank" entry of %APPDATA%\MindAttic\TourGroup\logins.json
/// (<c>{ "ThinkTank": { "user": "...", "password": "..." } }</c>); no credential lives in the repo. Program.cs lets
/// that one name past the allowed-accounts list and the two-factor step only when the environment is Development
/// and ThinkTank is not public.
/// </summary>
public static class TourAccount
{
    public const string EntryName = "ThinkTank";
    public const string Role = "User";

    public static string LoginsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MindAttic", "TourGroup", "logins.json");

    /// <summary>The account in <see cref="LoginsPath"/>, or null when there is none.</summary>
    public static (string UserName, string Password)? Read(Action<string> log)
    {
        var path = LoginsPath;
        if (!File.Exists(path)) return null;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty(EntryName, out var entry) || entry.ValueKind != JsonValueKind.Object) return null;
            var user = entry.TryGetProperty("user", out var u) ? u.GetString() : null;
            var password = entry.TryGetProperty("password", out var p) ? p.GetString() : null;
            if (string.IsNullOrWhiteSpace(user) || string.IsNullOrEmpty(password)) return null;
            return (user.Trim(), password);
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException)
        {
            log($"[thinktank] Could not read the tour account from {path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Creates the account when missing; otherwise makes its password match, reactivates it and clears its lockout.
    /// Then closes the conversations the account opened on earlier tours (TT-T191).
    /// </summary>
    public static async Task EnsureAsync(IServiceProvider services, string userName, string password, Action<string> log, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var admin = sp.GetRequiredService<IUserAdminService>();
        var db = sp.GetRequiredService<ThinkTankAuthDbContext>();
        var normalized = IUserStore.Normalize(userName);
        var user = await db.AuthUsers.FirstOrDefaultAsync(u => u.NormalizedUserName == normalized, ct);
        if (user is null)
        {
            var created = await admin.CreateAsync(userName, null, Role, password, mustChangePassword: false, displayName: "Tour Guest", ct: ct);
            log(created.Ok ? $"[thinktank] Created the tour account {userName}." : $"[thinktank] Could not create the tour account {userName}: {created.Error}");
        }
        else
        {
            var hasher = sp.GetRequiredService<IPasswordHasher>();
            if (!hasher.Verify(password, user.PasswordHash, user.PasswordPepperKeyId, user.LegacyHashScheme).Succeeded)
            {
                var reset = await admin.ResetPasswordAsync(user.Id, password, requireChange: false, ct);
                log(reset.Ok ? $"[thinktank] Reset the tour account's password." : $"[thinktank] Could not reset the tour account {userName}: {reset.Error}");
            }
            if (!user.IsActive || user.MustChangePassword)
            {
                user.IsActive = true;
                user.MustChangePassword = false;
                await db.SaveChangesAsync(ct);
            }
        }
        await sp.GetRequiredService<IAccountLockoutService>().ResetAsync(ThrottleScope.Account, userName, ct);

        var closed = sp.GetRequiredService<ChatConversationsService>().CloseCreatedBy(userName);
        if (closed > 0)
            log($"[thinktank] Closed {closed} conversation(s) left by the tour account.");
    }
}
