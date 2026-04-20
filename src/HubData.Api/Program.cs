using HubData.Api.Security;
using HubData.Infrastructure.DependencyInjection;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<TenantResolutionOptions>(builder.Configuration.GetSection(TenantResolutionOptions.SectionName));
builder.Services.AddScoped<ITenantContextAccessor, TenantContextAccessor>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        var authority = builder.Configuration["Security:Jwt:Authority"];
        var audience = builder.Configuration["Security:Jwt:Audience"];
        var metadataAddress = builder.Configuration["Security:Jwt:MetadataAddress"];
        options.Authority = authority;
        options.Audience = audience;
        options.MetadataAddress = string.IsNullOrWhiteSpace(metadataAddress) ? null : metadataAddress;
        options.RequireHttpsMetadata = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = !string.IsNullOrWhiteSpace(authority),
            ValidateAudience = !string.IsNullOrWhiteSpace(audience),
            NameClaimType = "preferred_username",
            RoleClaimType = "roles"
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("resources.write", policy => policy.RequireAssertion(context => context.User.HasScopeOrRole("hub.resources.write", "hub-writer")));
    options.AddPolicy("resources.read", policy => policy.RequireAssertion(context => context.User.HasScopeOrRole("hub.resources.read", "hub-reader")));
    options.AddPolicy("resources.grant", policy => policy.RequireAssertion(context => context.User.HasScopeOrRole("hub.resources.grant", "hub-grant")));
    options.AddPolicy("resources.delete", policy => policy.RequireAssertion(context => context.User.HasScopeOrRole("hub.resources.delete", "hub-admin")));
    options.AddPolicy(
        "identity.manage",
        policy => policy.RequireAssertion(context =>
            context.User.HasAnyScopeOrRole(
                ["hub.identity.manage", "hub.resources.delete"],
                ["hub-admin"])));
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHubDataCore(builder.Configuration);
builder.Services.AddHubDataObservability(builder.Configuration);
builder.Services.AddHubDataHealthChecks(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler(exceptionHandler =>
{
    exceptionHandler.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(new
        {
            type = "https://httpstatuses.com/500",
            title = "Unhandled server error",
            status = 500,
            traceId = context.TraceIdentifier
        });
    });
});

app.UseSwagger();
app.UseSwaggerUI();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseMiddleware<TenantResolutionMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = registration => registration.Tags.Contains("live") });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = registration => registration.Tags.Contains("ready") });
app.MapPrometheusScrapingEndpoint("/metrics");

app.Run();

public partial class Program;
