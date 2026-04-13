using HubData.Application.Abstractions;
using HubData.Application.Options;
using HubData.Application.Services;
using HubData.Infrastructure.Compression;
using HubData.Infrastructure.HealthChecks;
using HubData.Infrastructure.Hashing;
using HubData.Infrastructure.Identity;
using HubData.Infrastructure.Options;
using HubData.Infrastructure.Persistence;
using HubData.Infrastructure.Security;
using HubData.Infrastructure.Storage;
using HubData.Infrastructure.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Minio;
using MongoDB.Driver;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace HubData.Infrastructure.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddHubDataCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<HubDataSecurityOptions>(configuration.GetSection(HubDataSecurityOptions.SectionName));
        services.Configure<MinioOptions>(configuration.GetSection(MinioOptions.SectionName));
        services.Configure<MongoOptions>(configuration.GetSection(MongoOptions.SectionName));
        services.Configure<KeycloakAdminOptions>(configuration.GetSection(KeycloakAdminOptions.SectionName));
        services.Configure<VaultOptions>(configuration.GetSection(VaultOptions.SectionName));

        services.AddSingleton<ISystemClock, SystemClock>();
        services.AddSingleton<ICompressionService, GzipCompressionService>();
        services.AddSingleton<IContentInspector, Sha256ContentInspector>();
        services.AddScoped<IResourceService, ResourceService>();
        services.AddSingleton<EnvironmentSecretsClient>();
        services.AddSingleton<VaultSecretsClient>();

        services.AddSingleton<ISecretsClient>(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<VaultOptions>>().Value;
            return options.Enabled
                ? serviceProvider.GetRequiredService<VaultSecretsClient>()
                : serviceProvider.GetRequiredService<EnvironmentSecretsClient>();
        });

        services.AddSingleton<IMinioClient>(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<MinioOptions>>().Value;
            return new MinioClient()
                .WithEndpoint(options.Endpoint)
                .WithCredentials(options.AccessKey, options.SecretKey)
                .WithSSL(options.UseSsl)
                .Build();
        });

        services.AddSingleton<IMongoClient>(serviceProvider =>
        {
            var options = serviceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<MongoOptions>>().Value;
            return new MongoClient(options.ConnectionString);
        });
        services.AddSingleton(serviceProvider =>
        {
            var client = serviceProvider.GetRequiredService<IMongoClient>();
            var options = serviceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<MongoOptions>>().Value;
            return client.GetDatabase(options.DatabaseName);
        });

        services.AddScoped<IObjectStorageClient, MinioObjectStorageClient>();
        services.AddScoped<IResourceRepository, MongoResourceRepository>();
        services.AddScoped<IAccessGrantTokenService, HmacAccessGrantTokenService>();

        services.AddHttpClient<IIdentityAdministrationClient, KeycloakAdministrationClient>((serviceProvider, client) =>
        {
            var options = serviceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<KeycloakAdminOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/'));
        });

        services.AddHostedService<IdentityBootstrapHostedService>();

        services.AddHttpClient("keycloak-health");
        services.AddHttpClient("vault-health");

        return services;
    }

    public static IServiceCollection AddHubDataObservability(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("HubData.Api"))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddPrometheusExporter());

        return services;
    }

    public static IServiceCollection AddHubDataHealthChecks(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHealthChecks()
            .AddCheck<MongoDbHealthCheck>("mongodb", tags: ["ready"])
            .AddCheck<MinioHealthCheck>("minio", tags: ["ready"])
            .AddCheck<KeycloakHealthCheck>("keycloak", tags: ["ready"])
            .AddCheck<VaultHealthCheck>("vault", tags: ["ready"])
            .AddCheck("self", () => Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy(), tags: ["live"]);

        return services;
    }
}
