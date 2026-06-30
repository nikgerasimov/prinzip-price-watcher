using Microsoft.EntityFrameworkCore;
using PrinzipPriceWatcher.Api.Data;
using PrinzipPriceWatcher.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new() { Title = "Prinzip Price Watcher API", Version = "v1" });
});

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? "Data Source=/app/data/prinzip.db";

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services.AddHttpClient<IPrinzipPriceParser, PrinzipPriceParser>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
});

var emailMode = builder.Configuration["Email:Mode"] ?? "File";
if (emailMode.Equals("Smtp", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<IEmailNotifier, SmtpEmailNotifier>();
}
else
{
    builder.Services.AddSingleton<IEmailNotifier, FileEmailNotifier>();
}

builder.Services.AddScoped<IPriceCheckService, PriceCheckService>();
builder.Services.AddHostedService<PriceCheckBackgroundService>();

var app = builder.Build();

var dbDirectory = Path.GetDirectoryName(connectionString.Replace("Data Source=", string.Empty));
if (!string.IsNullOrWhiteSpace(dbDirectory))
{
    Directory.CreateDirectory(dbDirectory);
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

app.UseSwagger();
app.UseSwaggerUI();

app.MapControllers();

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));

app.Run();
