using System.Reflection;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SupportHub.Api;
using SupportHub.Api.Controllers;
using SupportHub.Api.Mapping;
using SupportHub.Api.Observability;
using SupportHub.Api.Realtime;
using SupportHub.Core;
using SupportHub.Core.Configuration;
using SupportHub.Core.Tenancy;
using SupportHub.DataLayer;
using SupportHub.Integrations;

var builder = WebApplication.CreateBuilder(args).UseYamlAppSettings();

DtoMapping.Configure();

// Build-time OpenAPI generation runs this entry point without configuration or a database.
var isOpenApiGeneration = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

// The tenants are read and validated once, before the container is built; any problem stops startup.
var tenants = isOpenApiGeneration ? TenantSettings.None : TenantSettings.Load(builder.Configuration, builder.Environment.ContentRootPath);

builder.AddSupportHubObservability();
builder.Services
    .AddDataLayer(builder.Configuration)
    .AddCore(builder.Configuration, tenants)
    .AddIntegrations(builder.Configuration, tenants);
builder.Services.AddHostedService<InboxChangeNotifier>();

builder.Services.Configure<RouteOptions>(options => options.SetParameterPolicy<ObjectIdRouteConstraint>(ObjectIdRouteConstraint.Name));
// Controllers return typed IResults (written with the HTTP JSON options) and bind request bodies with the MVC JSON options.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
builder.Services.AddControllers(options =>
    {
        // Request DTOs mark optional text as non-nullable too; the services validate it and answer with problem details.
        options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
        // JSON bodies are application/json only, as the API spec documents.
        var json = options.InputFormatters.OfType<SystemTextJsonInputFormatter>().Single();
        json.SupportedMediaTypes.Clear();
        json.SupportedMediaTypes.Add("application/json");
    })
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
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

if (isOpenApiGeneration)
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

// Routing first, so the tenant in the path is known before any endpoint (and, later, authorization) runs.
app.UseRouting();
app.UseTenantResolution();

app.MapOpenApi();
app.MapControllers();
app.MapHub<InboxHub>(InboxHub.Route);
foreach (var prefix in new[] { "/api", "/hubs", "/webhooks" })
{
    app.MapFallback($"{prefix}/{{**path}}", () => Results.NotFound()).ExcludeFromDescription();
}
app.MapFallbackToFile("index.html");

app.Run();
