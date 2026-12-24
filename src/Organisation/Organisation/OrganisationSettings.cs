using MyShell.Identity;
using MyShell.OrganisationDomain;
using MyShell.WidgetContracts;

namespace MyShell.Organisation;

/// <summary>Installation settings: the installing administrator's login subject, who changes Organisation until HR can sign in.</summary>
public sealed record OrganisationSettings(LoginSubject? Administrator)
{
    public static OrganisationSettings From(IConfiguration configuration) => new(LoginSubject.Parse(configuration[IdentityHeaders.AdministratorVariable]));

    /// <summary>
    /// Whether the request may change Organisation (authentication AC-21). The owner of a personal PC always may, because nobody
    /// else can sign in there, and so may anyone when Organisation runs standalone for development.
    /// </summary>
    public async ValueTask<bool> MayChangeAsync(HttpContext http) => http.GetCaller() switch
    {
        Caller.Standalone or Caller.User { IsLocalOwner: true } => true,
        Caller.User user => (await http.RequestServices.GetRequiredService<IOrganisationStore>().ReadAsync(http.RequestAborted))
            .MayChange(LoginSubject.Parse(user.Subject), Administrator, DateOnly.FromDateTime(http.RequestServices.GetRequiredService<TimeProvider>().GetLocalNow().DateTime)),
        _ => false,
    };
}
