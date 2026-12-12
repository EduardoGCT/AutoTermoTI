using AutoTermo.Api.Data;
using AutoTermo.Api.Hubs;
using AutoTermo.Api.Services;

var builder = WebApplication.CreateBuilder(args);

var dataDir = Environment.GetEnvironmentVariable("AUTOTERMO_DATA_DIR")
    ?? Path.Combine(builder.Environment.ContentRootPath, "data");
Directory.CreateDirectory(dataDir);

var dbPath = Path.Combine(dataDir, "autotermo.db");
var generatedDir = Path.Combine(dataDir, "generated");
var templatesDir = Path.Combine(builder.Environment.ContentRootPath, "Templates");

builder.Services.AddSingleton(_ => new SqliteDb(dbPath));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<HostNetworkAddressService>();
builder.Services.AddSingleton(sp => new TermTemplateService(
    templatesDir,
    generatedDir,
    sp.GetRequiredService<ILogger<TermTemplateService>>()));

builder.Services.AddSingleton<PrintDispatcherService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<PrintDispatcherService>());
builder.Services.AddScoped<QueueService>();

builder.Services.AddControllers();
builder.Services.AddSignalR();

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyHeader()
              .AllowAnyMethod()
              .SetIsOriginAllowed(_ => true)
              .AllowCredentials());
});

var app = builder.Build();

app.UseCors();

// Serve compiled React SPA when present in wwwroot
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();
app.MapHub<QueueHub>("/hubs/queue");

app.MapGet("/health", () => Results.Ok(new { status = "ok", time = TimeHelper.NowBrazil() }));

// Fallback to React SPA index.html for client-side routes like /ti
var indexHtmlPath = Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html");
if (File.Exists(indexHtmlPath))
{
    app.MapFallbackToFile("index.html");
}

app.Run();
