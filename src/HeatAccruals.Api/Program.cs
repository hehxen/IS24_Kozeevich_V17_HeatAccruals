using System.Security.Claims;
using Dapper;
using HeatAccruals.Api;
using HeatAccruals.Core;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

DefaultTypeMap.MatchNamesWithUnderscores = true;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi(o => o.AddDocumentTransformer<BearerSecuritySchemeTransformer>());
builder.Services.AddSingleton(NpgsqlDataSource.Create(builder.Configuration.GetConnectionString("Default")!));
builder.Services.AddSingleton<AccrualCalculator>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = TokenService.Issuer,
            ValidateAudience = true,
            ValidAudience = TokenService.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = TokenService.GetKey(builder.Configuration),
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.NameIdentifier,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

// Swagger и генератор данных: в разработке или при EnableDocs=true (демо на сервере)
var enableDocs = app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("EnableDocs");
if (enableDocs)
{
    app.MapOpenApi();
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "HeatAccruals API v1"));
    app.MapPost("/dev/seed", async (NpgsqlDataSource db) => Results.Ok(await Seeder.RunAsync(db))).WithTags("Dev");
}

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health/db", async (NpgsqlDataSource db) =>
{
    await using var conn = await db.OpenConnectionAsync();
    var roles = await conn.ExecuteScalarAsync<int>("SELECT count(*) FROM roles");
    return Results.Ok(new { status = "ok", roles });
}).WithTags("Health");

app.MapApi();
app.MapReports();
app.Run();
