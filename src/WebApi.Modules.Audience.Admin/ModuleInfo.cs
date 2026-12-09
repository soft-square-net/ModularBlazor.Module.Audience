using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.Shell;

// The admin pages of the Audience module: newsletter readers, consents, export and erasure. Open to every signed-in
// user: the API decides (audience.read, audience.manage in the user's tenant) and the pages show its answer.
[assembly: ClientModule(Name = "Audience", Layout = "default", RoutePrefixes = new[] { "audience" },
    Dependencies = new[] { "WebApi.Modules.Audience.Client" }, Styles = new[] { "audience.css" })]

// One entry in the main menu (a Lucide icon); the pages link to each other with a tab bar. i18n/ar.json translates it.
[assembly: MenuLink("audience", "Audience", "audience", Icon = "mail", Order = 55)]
