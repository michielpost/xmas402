using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using ProtoBuf.Grpc.Server;
using System.Reflection;
using x402;
using xmas402.Database;
using xmas402.Server.Persistence;
using xmas402.Server.Services;
using xmas402.Services;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

// Resolve the SQLite file against the content root so the database is always the same file,
// independent of the directory the process happens to be started from.
var databaseOptions = SqliteDatabaseOptions.Create(
    connectionString, builder.Configuration, builder.Environment.ContentRootPath);

builder.Services.AddSingleton(databaseOptions);
builder.Services.AddScoped<SqliteDatabaseMaintenance>();
builder.Services.AddHostedService<SqliteDatabaseBackupService>();

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(databaseOptions.ConnectionString));
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

// Add services to the container.

builder.Services.AddScoped<GiftService>();

builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();

var corsPolicyName = "AllowCredentialsPolicy";
var isDevelopment = builder.Environment.IsDevelopment();
builder.Services.AddCors(options =>
{
    options.AddPolicy(corsPolicyName, policy =>
    {
        policy.SetIsOriginAllowed(origin => IsAllowedOrigin(origin, isDevelopment))
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddGrpc();
builder.Services.AddResponseCompression(opts =>
{
    opts.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
        new[] { "application/octet-stream" });
});
builder.Services.AddCodeFirstGrpc();

builder.Services.AddOpenApi();

builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "xmas402 API", Version = "v1" });

    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    c.IncludeXmlComments(xmlPath);
});

builder.Services.AddHttpClient();
builder.Services.AddMemoryCache();


var facilitatorUrl = builder.Configuration["FacilitatorUrl"];
if (!string.IsNullOrEmpty(facilitatorUrl))
{
    builder.Services.AddX402().WithHttpFacilitator(facilitatorUrl);

}
else
{
    builder.Services.AddX402();
}


builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
});


var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

// Verify the database file, restore it from a backup when it is corrupt, apply migrations and take a snapshot.
// Design-time tooling (dotnet ef) only needs the DbContext, so it must not touch the database file.
if (!EF.IsDesignTime)
{
    await using var scope = app.Services.CreateAsyncScope();
    var maintenance = scope.ServiceProvider.GetRequiredService<SqliteDatabaseMaintenance>();
    await maintenance.InitializeAsync();
}

app.UseResponseCompression();

app.UseCors(corsPolicyName);

//app.UseHttpsRedirection();

// Add middleware to redirect to www domain, except on localhost
app.Use(async (context, next) =>
{
    var host = context.Request.Host;
    if (host.HasValue
        && host.Host != "localhost"
        && !host.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
        && !host.Host.Contains("azurewebsites", StringComparison.OrdinalIgnoreCase)
        && !host.Host.StartsWith("api.", StringComparison.OrdinalIgnoreCase))
    {
        var newUrl = $"{context.Request.Scheme}://www.{host.Host}{context.Request.Path}{context.Request.QueryString}";

        // 308 keeps the HTTP method and the body, which a 301 (or 302) does not guarantee for API clients.
        context.Response.Redirect(newUrl, permanent: true, preserveMethod: true);
        return;
    }
    await next();
});

app.UseBlazorFrameworkFiles();
app.UseStaticFiles();

app.UseRouting();

app.UseGrpcWeb();
app.MapGrpcService<GiftInfoGrpcService>().EnableGrpcWeb();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "xmas402 API");
});



app.MapRazorPages();
app.MapControllers();
app.MapFallbackToFile("index.html");

app.Run();

// Only the public xmas402 hosts may call the API with credentials. Matching the domain with a leading dot
// keeps look-alike hosts such as "evil-xmas402.com" out.
static bool IsAllowedOrigin(string origin, bool isDevelopment)
{
    if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri))
    {
        return false;
    }

    if (MatchesDomain(uri.Host, "xmas402.com") || MatchesDomain(uri.Host, "xmas402.pages.dev"))
    {
        return true;
    }

    // The Blazor client runs on a different port than the API during local development.
    return isDevelopment && uri.IsLoopback;
}

static bool MatchesDomain(string host, string domain) =>
    host.Equals(domain, StringComparison.OrdinalIgnoreCase)
    || host.EndsWith($".{domain}", StringComparison.OrdinalIgnoreCase);
