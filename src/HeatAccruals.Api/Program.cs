using Dapper;
using HeatAccruals.Api;
using HeatAccruals.Core;
using Npgsql;

DefaultTypeMap.MatchNamesWithUnderscores = true; // roles.password_hash -> PasswordHash

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddOpenApi();
builder.Services.AddSingleton(NpgsqlDataSource.Create(builder.Configuration.GetConnectionString("Default")!));
builder.Services.AddSingleton<AccrualCalculator>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "HeatAccruals API v1"));
    app.MapPost("/dev/seed", async (NpgsqlDataSource db) => Results.Ok(await Seeder.RunAsync(db))).WithTags("Dev");
}

app.MapGet("/health/db", async (NpgsqlDataSource db) =>
{
    await using var conn = await db.OpenConnectionAsync();
    var roles = await conn.ExecuteScalarAsync<int>("SELECT count(*) FROM roles");
    return Results.Ok(new { status = "ok", roles });
}).WithTags("Health");

app.MapApi();
app.Run();
