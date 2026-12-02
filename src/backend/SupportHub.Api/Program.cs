using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SupportHub.Api.Endpoints;
using SupportHub.Api.Mapping;
using SupportHub.Api.Observability;
using SupportHub.Api.Realtime;
using SupportHub.Common.Dtos;
using SupportHub.Core;
using SupportHub.DataLayer;
using SupportHub.Integrations;

var builder = WebApplication.CreateBuilder(args);

DtoMapping.Configure();

builder.AddSupportHubObservability();
builder.Services
    .AddDataLayer(builder.Configuration)
    .AddCore(builder.Configuration)
    .AddIntegrations(builder.Configuration);
builder.Services.AddHostedService<InboxChangeNotifier>();

builder.Services.Configure<RouteOptions>(options => options.SetParameterPolicy<ObjectIdRouteConstraint>(ObjectIdRouteConstraint.Name));
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder.Services.AddSignalR().AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi(options => options.AddSchemaTransformer((schema, _, _) =>
{
    // Responses always serialize every property (nulls included), so generated clients can rely on all of them.
    if (schema.Properties is { Count: > 0 })
    {
        schema.Required = new HashSet<string>(schema.Properties.Keys);
    }
    return Task.CompletedTask;
}));

// Build-time OpenAPI generation runs this entry point without configuration or a database.
if (Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider")
{
    builder.Services.RemoveAll<IHostedService>();
    builder.Services.RemoveAll<IStartupValidator>();
}

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

// Production: the React build is copied into wwwroot (see src/frontend/vite.config.ts).
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapOpenApi();
app.MapGet("/health", () => TypedResults.Ok(new HealthDto("ok"))).WithTags("System");
app.MapSystemEndpoints();
app.MapInboxEndpoints();
app.MapKnowledgeEndpoints();
app.MapWebhookEndpoints();
app.MapSimulatorEndpoints();
app.MapHub<InboxHub>(InboxHub.Route);
foreach (var prefix in new[] { "/api", "/hubs", "/webhooks" })
{
    app.MapFallback($"{prefix}/{{**path}}", () => Results.NotFound()).ExcludeFromDescription();
}
app.MapFallbackToFile("index.html");

app.Run();
