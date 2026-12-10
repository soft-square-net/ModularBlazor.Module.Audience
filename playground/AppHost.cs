// Audience playground: a small platform with this repo's module in it, for local development. Two loops:
//
//   dev (default, launch profile "dev"): the WebApi loads the module, and its client parts, straight from their build
//     output (Modules:Local and ClientModules:Local, Development only). Save a file: the "watch-server" and
//     "watch-client" resources (dotnet watch build, from the Module SDK's AddModuleWatch) rebuild it, the WebApi swaps
//     the new server build in without a restart and the open page reloads the client parts in place. With
//     Playground:Watch=false (dotnet run ... -- --Playground:Watch=false) there are no watchers: build in the IDE and
//     the same swap happens.
//   install (launch profile "install"): the platform starts without the module, as in production. Every build zips
//     the module to playground/out/audience.zip and copies its client parts to playground/out/client; upload the zip on
//     the client's Host Modules page (http://localhost:5070, sign in as the dev platform admin) and activate it, then
//     the client dlls on the Client Modules page (the API client first, then the admin pages). This runs the real install path before a release.
//
//   postgres ─► identity (5090)    tenant store + tenant databases + identity database, one server
//            └► webapi (5080)  ◄── blzwebclient (5070)
//
// The platform's projects build from the ModularBlazor.Platform checkout next to this repo (Audience.Playground.csproj).
// It uses the same ports as the platform's Hybird lab (the client and identity are registered for them), so stop the
// lab, and any other module's playground, first. Data stays in the Docker volume "audience-playground-data" and in
// playground/.data (the module catalogs).

using System.Reflection;

var builder = DistributedApplication.CreateBuilder(args);

var mode = (builder.Configuration["Playground:Mode"] ?? "dev").Trim().ToLowerInvariant();
if (mode is not ("dev" or "install"))
    throw new InvalidOperationException($"Playground:Mode '{mode}' is not supported: use dev or install.");

// Fixed by the platform: the identity service registers the client's callbacks on 5070 and the client calls the API on
// 5080 (the Hybird gateway's port; here the one WebApi answers on it directly).
const int IdentityPort = 5090;
const int WebApiPort = 5080;
const int ClientPort = 5070;
const string Issuer = "http://localhost:5090/";
const string ClientOrigin = "http://localhost:5070";

// One PostgreSQL server, named like the lab's ("tenant-data"): the tenant store, the identity database and the tenants'
// databases. In Development the platform seeds the tenants acme and globex on it.
var tenantData = builder.AddPostgres("tenant-data")
    .WithDataVolume("audience-playground-data")
    .WithPgAdmin();
var tenantStore = tenantData.AddDatabase("TenantStore", databaseName: "PlaygroundTenants");
var identityDb = tenantData.AddDatabase("identity-db", databaseName: "identity");

// Development settings of the identity service: dev accounts (admin@modular.local, ...) and the dev client secrets.
var identity = builder.AddProject<Projects.WebApi_Identity_Server>("identity", launchProfileName: null)
    .WithHttpEndpoint(port: IdentityPort)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("Identity__Issuer", Issuer)
    .WithReference(identityDb, connectionName: "identity").WaitFor(identityDb)
    .WithHttpHealthCheck("/health");

// Outgoing mail: a Mailpit container catches every message (inbox UI http://localhost:5025, SMTP 5026). The WebApi's
// ITransactionalMail sends the confirmation mails to it, so a sign-up can be read as a reader would see it.
// Mail:Enabled=false leaves the module on its logging fake (nothing is sent).
const int MailInboxPort = 5025;
const int MailSmtpPort = 5026;
var mailEnabled = !string.Equals(builder.Configuration["Mail:Enabled"], "false", StringComparison.OrdinalIgnoreCase);
if (mailEnabled)
    builder.AddContainer("mailpit", "axllent/mailpit", "v1.34")
        .WithHttpEndpoint(port: MailInboxPort, targetPort: 8025, name: "inbox")
        .WithEndpoint(port: MailSmtpPort, targetPort: 1025, name: "smtp");

var data = Metadata("PlaygroundData");
var catalog = Path.Combine(data, mode == "dev" ? "modules" : "modules-install");
// The client-modules core module keeps its catalog in a folder relative to the WebApi, i.e. inside the platform
// checkout; keep the playground's in playground/.data instead (a host override, Modules:Settings:{id}:{key}).
var clientCatalog = Path.Combine(data, mode == "dev" ? "client-modules" : "client-modules-install");
var webApi = builder.AddProject<Projects.WebApi>("webapi", launchProfileName: null)
    .WithHttpEndpoint(port: WebApiPort)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WithEnvironment("Modules__Pool", "playground")
    .WithEnvironment("Modules__Role", "Api")
    // Every module the platform ships plus this one; the catalog lives in this repo, not in the platform checkout.
    .WithEnvironment("Modules__Path", catalog)
    .WithEnvironment("Modules__Settings__client-modules__ClientModules__Path", clientCatalog)
    .WithReference(tenantStore).WaitFor(tenantStore)
    .WithEnvironment("DatabaseServers__TenantStore__Provider", "PostgreSql")
    .WithReference(tenantData)
    .WithEnvironment("DatabaseServers__tenant-data__Provider", "PostgreSql")
    .WithEnvironment("Auth__Authority", Issuer)
    .WithEnvironment("Auth__Audience", "modular-webapi")
    .WithEnvironment("Cors__AllowedOrigins__0", ClientOrigin)
    // Development only (Access:DevGrants): the module's permissions for the dev accounts of tenant acme, written as
    // ordinary grants (source "dev") the first time each one calls the API there.
    .WithEnvironment("Access__DevGrants__0__Tenant", "acme")
    .WithEnvironment("Access__DevGrants__0__Email", "acme-admin@modular.local")
    .WithEnvironment("Access__DevGrants__0__Permissions__0", "audience.*")
    .WithEnvironment("Access__DevGrants__1__Tenant", "acme")
    .WithEnvironment("Access__DevGrants__1__Email", "editor@modular.local")
    .WithEnvironment("Access__DevGrants__1__Permissions__0", "audience.read")
    // Development only: a throwaway key for the confirmation tokens, and the fake mailer logs the links.
    .WithEnvironment("Modules__Settings__audience__Audience__TokenKey", "playground-only-token-key-0123456789abcdef")
    .WithEnvironment("Modules__Settings__audience__Audience__LogMailLinks", "true")
    .WithEnvironment("Modules__Settings__audience__Audience__SiteBaseUrl", "http://acme.localhost:5085")
    .WaitFor(identity)
    .WithHttpHealthCheck("/health");
if (mailEnabled)
    webApi.WithEnvironment("ConnectionStrings__mail", "smtp://localhost:" + MailSmtpPort.ToString(System.Globalization.CultureInfo.InvariantCulture))
        .WithEnvironment("Mail__Security", "None")
        .WithEnvironment("Mail__FromAddress", "news@modular.local")
        .WithEnvironment("Mail__FromName", "Playground");
if (mode == "dev")
{
    // The server part from its build output (Modules:Local), and the client parts too (the client-modules module's
    // ClientModules:Local, set through a host override): every start installs what changed, the API client first.
    // The admin pages are at http://localhost:5070/audience (sign in as the dev platform admin; grant audience.read/manage to others).
    // The API is at http://localhost:5080/scalar. Set Audience__TokenKey for the webapi.
    const string ClientLocal = "Modules__Settings__client-modules__ClientModules__Local__";
    webApi.WithEnvironment("Modules__Local__audience", Metadata("ModuleOutput"))
        .WithEnvironment(ClientLocal + "WebApi.Modules.Audience.Client", Metadata("ApiClientOutput"))
        .WithEnvironment(ClientLocal + "WebApi.Modules.Audience.Admin", Metadata("UiOutput"));

    // Rebuild on save: one "dotnet watch build" resource per ModuleWatch item of the project file (watch-server,
    // watch-client), started once the WebApi runs. Playground:Watch=false adds none.
    builder.AddModuleWatch(webApi);
}

builder.AddProject<Projects.ModularBlazor_BlzWebClient>("blzwebclient", launchProfileName: null)
    .WithHttpEndpoint(port: ClientPort)
    .WithEnvironment("ASPNETCORE_ENVIRONMENT", "Development")
    .WaitFor(identity)
    .WaitFor(webApi);

if (mode == "install")
    Console.WriteLine($"Install loop: upload {Metadata("ModulePackage")} on {ClientOrigin}/host-modules and activate it, then the client parts (out/client, API client first) on {ClientOrigin}/client-modules.");

builder.Build().Run();

// Paths the project file computes (AssemblyMetadata in Audience.Playground.csproj).
static string Metadata(string key) =>
    Assembly.GetEntryAssembly()!.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == key).Value!;
