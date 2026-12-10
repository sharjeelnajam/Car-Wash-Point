using Blazored.Toast;
using CarWashApp;
using CarWashApp.Components;
using CarWashApp.Repositories;
using CarWashApp.Services;
using CarWashApp.Services.HttpClientServices;
using CarWashApp.Services.Scanner;
using Microsoft.EntityFrameworkCore;
using TransactionWashApp.Repositories;
using Microsoft.AspNetCore.StaticFiles;

var builder = WebApplication.CreateBuilder(args);

// Email settings are the "ShiftReport" section of appsettings.json. A server may also have its own
// appsettings.Email.json, which wins; a typing mistake in that optional file does not stop the website.
builder.Configuration.AddJsonFile(source =>
{
    source.Path = "appsettings.Email.json";
    source.Optional = true;
    source.ReloadOnChange = true;
    source.OnLoadException = context => context.Ignore = true;
});

// Dates are shown in UK time whatever time zone the server is in.
ShopClock.Configure(builder.Configuration["ShopTimeZone"]);


builder.Services.AddDbContext<CarWashAppDbContext>(options => options.UseSqlServer(builder.Configuration.GetConnectionString("Connection")));
builder.Services.AddScoped<ICarRepository, CarRepository>();
builder.Services.AddScoped<ICarService, CarService>();
builder.Services.AddScoped<ITransactionRepository, TransactionRepository>();
builder.Services.AddScoped<ITransactionService, TransactionService>();
builder.Services.AddScoped<IAuthenticationService, AuthenticationService>();
builder.Services.AddScoped<StaffService>();
builder.Services.AddScoped(typeof(InvoiceService));
builder.Services.AddScoped<ScannerService>();
builder.Services.AddHostedService<CarWashApp.Services.Reports.ShiftReportEmailService>();
builder.Services.AddBlazoredToast();



// The cash machine is reached through the scanner helper on the shop PC (via the browser),
// so the server needs no direct connection or certificate handling for it.
builder.Services.AddScoped<CWPClient>();
// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options =>
    {
        options.DetailedErrors = builder.Environment.IsDevelopment();
    })
    // Scanned pictures come back from the shop PC through the browser, so allow bigger messages.
    .AddHubOptions(options => options.MaximumReceiveMessageSize = 20 * 1024 * 1024);

var app = builder.Build();

// Use UK formatting everywhere so amounts show as £ whatever the server's regional settings are.
var ukCulture = new System.Globalization.CultureInfo("en-GB");
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = ukCulture;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = ukCulture;
app.UseRequestLocalization(new Microsoft.AspNetCore.Builder.RequestLocalizationOptions()
    .SetDefaultCulture("en-GB")
    .AddSupportedCultures("en-GB")
    .AddSupportedUICultures("en-GB"));

// Create the database if it does not exist, then apply pending EF Core migrations on startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<CarWashAppDbContext>();
    var startupLogger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    try
    {
        var existed = db.Database.CanConnect();
        startupLogger.LogInformation(existed
            ? "Database found. Applying any pending migrations."
            : "Database not found. Creating it and applying migrations.");

        // Migrate() creates the database when it is missing, then builds/updates the tables.
        db.Database.Migrate();
        startupLogger.LogInformation("Database is ready.");

        // Default logins (admin / staff) the first time the Staff table is empty.
        StaffService.SeedAsync(db, builder.Configuration).GetAwaiter().GetResult();
    }
    catch (Exception ex)
    {
        startupLogger.LogCritical(ex, "Could not create or update the database. Check the connection string and that the SQL login may create databases.");
        throw;
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseAntiforgery();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Stream invoice files directly without loading into Blazor circuit
app.MapGet("/invoices/{fileName}", (string fileName, IConfiguration config) =>
{
    var root = CarWashApp.Services.InvoicePaths.Resolve(config);
    if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
    {
        return Results.NotFound();
    }

    var safeName = Path.GetFileName(fileName);
    var fullPath = Path.Combine(root, safeName);
    if (!File.Exists(fullPath))
    {
        return Results.NotFound();
    }

    var provider = new FileExtensionContentTypeProvider();
    if (!provider.TryGetContentType(fullPath, out var contentType))
    {
        contentType = "application/octet-stream";
    }

    return Results.File(fullPath, contentType, enableRangeProcessing: true);
});

app.Run();
