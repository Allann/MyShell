namespace MyShell.WidgetContracts;

/// <summary>
/// How the runtime tells a widget who is asking. Every name starts with <see cref="Prefix"/>; the runtime removes any such
/// header a client sends and sets its own. A widget believes them only with the right <see cref="Ingress"/> secret, because
/// its port can also be reached without passing the runtime.
/// </summary>
public static class IdentityHeaders
{
    public const string Prefix = "X-MyShell-";
    /// <summary>The secret from <see cref="SecretVariable"/>, proving the request came through the runtime.</summary>
    public const string Ingress = Prefix + "Ingress";
    /// <summary>Who the request is for: <see cref="UserCaller"/> or <see cref="RuntimeCaller"/>.</summary>
    public const string Caller = Prefix + "Caller";
    /// <summary>The signed-in person's permanent login subject.</summary>
    public const string Subject = Prefix + "Subject";
    /// <summary>The person's username, percent-encoded; for display only.</summary>
    public const string Username = Prefix + "Username";
    /// <summary>The person's email, percent-encoded, when known; for display only.</summary>
    public const string Email = Prefix + "Email";
    /// <summary>The platform role: <see cref="UserRole"/> or <see cref="AdministratorRole"/>. It says nothing about HR rights.</summary>
    public const string Role = Prefix + "Role";
    /// <summary><c>true</c> when the person is the owner of a personal PC, where nobody else can sign in. Absent on a shared installation.</summary>
    public const string LocalOwner = Prefix + "Local-Owner";

    public const string UserCaller = "user";
    public const string RuntimeCaller = "runtime";
    public const string UserRole = "user";
    public const string AdministratorRole = "platform-administrator";

    /// <summary>The environment variable giving a widget container its own ingress secret.</summary>
    public const string SecretVariable = "MYSHELL_INGRESS_SECRET";
    /// <summary>The environment variable naming the installing administrator's login subject; it takes the place of a widget's own setting.</summary>
    public const string AdministratorVariable = "MYSHELL_ADMINISTRATOR_SUBJECT";
}
