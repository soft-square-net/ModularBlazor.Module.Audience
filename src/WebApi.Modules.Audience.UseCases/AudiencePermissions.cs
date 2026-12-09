namespace soft.square.net.WebApi.Modules.Audience.UseCases;

/// <summary>
/// The module's permissions, named <c>&lt;module&gt;.&lt;action&gt;</c>. The public sign-up endpoints need none (they
/// are anonymous); every admin endpoint needs one of these.
/// </summary>
public static class AudiencePermissions
{
    public const string Read = "audience.read";
    public const string Manage = "audience.manage";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Read, "See subscribers (their email addresses), the consent log and the counts."),
        new(Manage, "Export the confirmed newsletter list and erase subscribers for good.")
    ];
}
