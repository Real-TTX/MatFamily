using System.Net.Mail;
using MatFamily.Data;
using MatFamily.Localization;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

public sealed record SignInResult(User? User, string? Error);

/// <summary>A message for one field of a form.</summary>
public sealed record FieldError(string Field, string Message);

/// <summary>An account with its person, as the profile and the administration show it.</summary>
public sealed record AccountView
{
    // set by name, not by a constructor: the database filters and sorts by these
    public long Id { get; init; }

    public string Email { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public UserRole Role { get; init; }

    public bool IsActive { get; init; }

    public bool Locked { get; init; }

    public DateTime? LastLoginDate { get; init; }

    public DateTime CreateDate { get; init; }

    public string Scheme { get; init; } = string.Empty;

    public string Language { get; init; } = string.Empty;

    public string TimeZone { get; init; } = string.Empty;
}

/// <summary>What the administration asks the list of accounts for.</summary>
public sealed record AccountQuery(string? Search, string? Role, string? State, string Sort, bool Descending, int Page, int PageSize);

/// <summary>What an administrator sets of an account; an empty password leaves it.</summary>
public sealed record AccountInput(string DisplayName, string Email, UserRole Role, bool IsActive, string Password);

/// <summary>
/// Accounts: registering (the first account is the administrator), signing in with a lockout after failed attempts, the person's own settings of the account, and the
/// administration of accounts (the last active administrator keeps the role and stays active).
/// </summary>
public sealed class AccountService(AppDbContext db, PasswordService passwords, PeopleService people)
{
    private const int MaxFailures = 8;

    public static string Normalize(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    public static bool IsEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254 || !email.Contains('@', StringComparison.Ordinal))
        {
            return false;
        }

        return MailAddress.TryCreate(email, out var parsed) && parsed.Address == email.Trim();
    }

    public async Task<bool> AnyUserAsync() => await db.Users.IgnoreQueryFilters().AnyAsync();

    /// <summary>Whether a person has an account: any user but the administrator a headless install seeds (<see cref="Database.SeedAdminAsync(WebApplication)"/>).</summary>
    public async Task<bool> AnyPersonAsync() => await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email != Database.SeededAdminEmail);

    public async Task<SystemSetting> SettingsAsync()
    {
        var s = await db.SystemSettings.FirstOrDefaultAsync(x => x.Id == 1);
        if (s is null)
        {
            s = new SystemSetting { Id = 1 };
            db.SystemSettings.Add(s);
            await db.SaveChangesAsync();
        }

        return s;
    }

    /// <summary>Creates an account with its person. The very first account is an administrator.</summary>
    public async Task<(User? User, FieldError? Error)> RegisterAsync(string email, string displayName, string password, string? timeZone = null, UserRole? role = null, string? language = null)
    {
        email = Normalize(email);
        if (!IsEmail(email))
        {
            return (null, new FieldError("Email", Text.T("Account.Email.Invalid")));
        }

        if (PasswordService.Check(password, email) is { } problem)
        {
            return (null, new FieldError("Password", problem));
        }

        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email))
        {
            return (null, new FieldError("Email", Text.T("Account.Email.Taken")));
        }

        var first = !await AnyUserAsync();
        var user = new User
        {
            Email = email,
            PasswordHash = passwords.Hash(password),
            Role = role ?? (first ? UserRole.Admin : UserRole.User),
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var name = string.IsNullOrWhiteSpace(displayName) ? email.Split('@')[0] : displayName.Trim();
        await ProvisionAsync(user, name, Dates.IsZone(timeZone) ? timeZone! : "Europe/Berlin", Languages.Normalize(language));
        return (user, null);
    }

    /// <summary>The person of MatFamily of a new account (same id): its name, zone and language (<see cref="PeopleService"/>).</summary>
    public async Task ProvisionAsync(User user, string displayName, string? timeZone = null, string? language = null)
    {
        await people.EnsureAsync(new Hosting.FamilyPerson(user.Id, displayName, user.Email, user.IsActive), timeZone, language);
        if (user.CreateUserId is null)
        {
            user.CreateUserId = user.Id;
            await db.SaveChangesAsync();
        }
    }

    public async Task<SignInResult> SignInAsync(string email, string password)
    {
        email = Normalize(email);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is null)
        {
            passwords.SpendTime(password);
            return new SignInResult(null, Text.T("Account.Login.Wrong"));
        }

        var now = DateTime.UtcNow;
        if (user.LockoutUntil is { } until && until > now)
        {
            return new SignInResult(null, Text.T("Account.LockedOut"));
        }

        if (!passwords.Verify(user.PasswordHash, password))
        {
            user.FailedLogins++;
            if (user.FailedLogins >= MaxFailures)
            {
                user.LockoutUntil = now.AddMinutes(10);
                user.FailedLogins = 0;
            }

            await db.SaveChangesAsync();
            return new SignInResult(null, Text.T("Account.Login.Wrong"));
        }

        if (!user.IsActive)
        {
            return new SignInResult(null, Text.T("Account.Login.Inactive"));
        }

        user.FailedLogins = 0;
        user.LockoutUntil = null;
        user.LastLoginDate = now;
        await db.SaveChangesAsync();
        return new SignInResult(user, null);
    }

    /// <summary>An account with its person; null when there is none.</summary>
    public Task<AccountView?> FindAsync(long id, CancellationToken ct = default) => Views(DateTime.UtcNow).FirstOrDefaultAsync(a => a.Id == id, ct);

    /// <summary>The accounts of the installation, a page of them.</summary>
    public async Task<(List<AccountView> Rows, int Matching, int Total)> ListAsync(AccountQuery q, CancellationToken ct = default)
    {
        var query = Views(DateTime.UtcNow);
        if (q.Search is { } search)
        {
            var s = search.ToLowerInvariant();
            query = query.Where(a => a.DisplayName.ToLower().Contains(s) || a.Email.Contains(s));
        }

        query = q.Role switch { "admin" => query.Where(a => a.Role == UserRole.Admin), "user" => query.Where(a => a.Role == UserRole.User), _ => query };
        query = q.State switch { "active" => query.Where(a => a.IsActive), "disabled" => query.Where(a => !a.IsActive), _ => query };
        query = (q.Sort, q.Descending) switch
        {
            ("email", false) => query.OrderBy(a => a.Email),
            ("email", true) => query.OrderByDescending(a => a.Email),
            ("login", false) => query.OrderBy(a => a.LastLoginDate),
            ("login", true) => query.OrderByDescending(a => a.LastLoginDate),
            ("created", false) => query.OrderBy(a => a.CreateDate),
            ("created", true) => query.OrderByDescending(a => a.CreateDate),
            (_, true) => query.OrderByDescending(a => a.DisplayName),
            _ => query.OrderBy(a => a.DisplayName),
        };
        return (await query.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToListAsync(ct), await query.CountAsync(ct), await db.Users.CountAsync(ct));
    }

    /// <summary>The profile of the person: name, language and zone are MatFamily's, the colour scheme is the account's.</summary>
    public async Task<FieldError?> SaveProfileAsync(long id, string displayName, string language, string timeZone, string scheme)
    {
        if (string.IsNullOrWhiteSpace(displayName))
        {
            return new FieldError("DisplayName", Text.T("Account.Name.Required"));
        }

        if (!Dates.IsZone(timeZone))
        {
            return new FieldError("TimeZone", Text.T("Settings.TimeZone.Invalid"));
        }

        await people.SaveProfileAsync(id, displayName, language, timeZone);
        var value = scheme is "paper" or "contrast" or "oled" ? scheme : "standard";
        await db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Scheme, value));
        SessionService.Invalidate();
        return null;
    }

    /// <summary>Light, dark or as the device; another value changes nothing.</summary>
    public async Task SaveThemeAsync(long id, string? theme)
    {
        if (theme is "system" or "light" or "dark")
        {
            await db.Users.Where(u => u.Id == id).ExecuteUpdateAsync(s => s.SetProperty(u => u.Theme, theme));
            SessionService.Invalidate();
        }
    }

    public async Task SaveLanguageAsync(long id, string language)
    {
        await people.SaveLanguageAsync(id, language);
        SessionService.Invalidate();
    }

    /// <summary>Is this the password of the account (before something that cannot be undone)?</summary>
    public async Task<bool> VerifyAsync(long id, string password)
        => await db.Users.Where(u => u.Id == id).Select(u => u.PasswordHash).FirstOrDefaultAsync() is { } hash && passwords.Verify(hash, password);

    /// <summary>A new password after the current one; the caller ends the other sessions.</summary>
    public async Task<FieldError?> ChangePasswordAsync(long id, string current, string next)
    {
        var user = await db.Users.FirstAsync(u => u.Id == id);
        if (!passwords.Verify(user.PasswordHash, current))
        {
            return new FieldError("Current", Text.T("Password.Current.Wrong"));
        }

        if (PasswordService.Check(next, user.Email) is { } problem)
        {
            return new FieldError("New", problem);
        }

        user.PasswordHash = passwords.Hash(next);
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>An administrator changes an account; the first problem, or null when it is saved.</summary>
    public async Task<FieldError?> UpdateAsync(long id, AccountInput input)
    {
        var user = await db.Users.FirstAsync(u => u.Id == id);
        var email = Normalize(input.Email);
        if (string.IsNullOrWhiteSpace(input.DisplayName))
        {
            return new FieldError("DisplayName", Text.T("Account.Name.Required"));
        }

        if (!IsEmail(email))
        {
            return new FieldError("Email", Text.T("Account.Email.Invalid"));
        }

        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email && u.Id != id))
        {
            return new FieldError("Email", Text.T("Account.Email.Taken"));
        }

        if ((input.Role != UserRole.Admin || !input.IsActive) && await IsLastAdminAsync(id))
        {
            return new FieldError("Role", Text.T("Users.LastAdmin"));
        }

        if (input.Password.Length > 0 && PasswordService.Check(input.Password, email) is { } problem)
        {
            return new FieldError("Password", problem);
        }

        user.Email = email;
        user.Role = Enum.IsDefined(input.Role) ? input.Role : UserRole.User;
        user.IsActive = input.IsActive;
        if (input.Password.Length > 0)
        {
            user.PasswordHash = passwords.Hash(input.Password);
            user.LockoutUntil = null;
            user.FailedLogins = 0;
        }

        await db.SaveChangesAsync();
        await people.EnsureAsync(new Hosting.FamilyPerson(id, input.DisplayName.Trim(), email, input.IsActive));
        SessionService.Invalidate();
        return null;
    }

    /// <summary>Is the person the last active administrator (who must not go, or nobody can run the installation)?</summary>
    public async Task<bool> IsLastAdminAsync(long id)
        => await db.Users.AnyAsync(u => u.Id == id && u.Role == UserRole.Admin && u.IsActive)
           && !await db.Users.AnyAsync(u => u.Id != id && u.Role == UserRole.Admin && u.IsActive);

    private IQueryable<AccountView> Views(DateTime now)
        => from u in db.Users.AsNoTracking()
           join p in db.People on u.Id equals p.Id into found
           from p in found.DefaultIfEmpty()
           select new AccountView
           {
               Id = u.Id,
               Email = u.Email,
               DisplayName = p != null ? p.DisplayName : u.Email,
               Role = u.Role,
               IsActive = u.IsActive,
               Locked = u.LockoutUntil > now,
               LastLoginDate = u.LastLoginDate,
               CreateDate = u.CreateDate,
               Scheme = u.Scheme,
               Language = p != null ? p.Language : string.Empty,
               TimeZone = p != null ? p.TimeZone : "Europe/Berlin",
           };
}
