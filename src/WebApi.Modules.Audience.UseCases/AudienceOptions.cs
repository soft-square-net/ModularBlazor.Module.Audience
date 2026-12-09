namespace soft.square.net.WebApi.Modules.Audience.UseCases;

/// <summary>Module settings (section <c>Audience</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class AudienceOptions
{
    /// <summary>The largest page a list or search returns.</summary>
    public int MaxPageSize { get; set; } = 100;
}
