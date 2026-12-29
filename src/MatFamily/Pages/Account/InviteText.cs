using MatFamily.Localization;
using MatFamily.Services;

namespace MatFamily.Pages.Account;

/// <summary>Who invites to which circle, on the pages somebody sees before they have an account.</summary>
public static class InviteText
{
    public static string Of(InviteInfo invite) => invite.InvitedBy is null ? Text.T("Account.Invite", invite.CircleName) : Text.T("Account.InviteBy", invite.InvitedBy, invite.CircleName);
}
