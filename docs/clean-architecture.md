# Layers of ModularBlazor.Module.Audience

Ardalis Clean Architecture, as in the platform's other modules. Dependencies point inward: Web → UseCases → Core;
Infrastructure → Core; Web also registers Infrastructure.

```
src/WebApi.Modules.Audience.Core/             Subscriber aggregate (consents as records), ConsentLogEntry, EmailAddress, ConsentWording,
                                              specifications, IAudienceStore. No dependencies; rules throw DomainException
src/WebApi.Modules.Audience.UseCases/         Mediator commands and queries (Public/, Subscribers/), AudienceTokens (HMAC),
                                              SlidingWindowLimiter, IAudienceMailer + templates, options, permissions
src/WebApi.Modules.Audience.Infrastructure/   AudienceDbContext (schema "audience"), mappings, AudienceStore, migrations per engine
src/WebApi.Modules.Audience.Web/              entry assembly: IRuntimeModule, route table, one endpoint class per route, retention job
src/openapi/audience.json                     exported OpenAPI document; src/WebApi.Modules.Audience.Client is generated from it
```

Adding a feature: the rule on the aggregate (Core), a command or query with its handler (UseCases), an endpoint class
and one line in `AudienceRoutes` (Web), then re-export the OpenAPI document (README, "Building"). Model change: a new
migration per engine with the platform's `Add-Migration.ps1`.

Handlers that change consents call the aggregate, hand the returned log rows to `IAudienceStore.AddLog` and save the
subscriber through the repository: the platform's repositories save through the module's one DbContext, so the
subscriber and its log rows land in one save.
