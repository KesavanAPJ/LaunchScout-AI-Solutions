using LaunchScout.Web.Data;
using LaunchScout.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages();

// SQL Server Express via EF Core
builder.Services.AddDbContext<LaunchScoutDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("LaunchScoutDb")));

// Typed HttpClient for the Python FastAPI AI service
builder.Services.Configure<AiServiceOptions>(builder.Configuration.GetSection("AiService"));
builder.Services.AddHttpClient<AiServiceClient>((sp, http) =>
{
    var options = sp.GetRequiredService<IOptions<AiServiceOptions>>().Value;
    http.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
    http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
});

// Copies live progress and finished reports from the AI service into the database
builder.Services.AddHostedService<ResearchSyncWorker>();

var app = builder.Build();

// Create / upgrade the database on startup so no manual migration step is needed.
using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<LaunchScoutDbContext>().Database.Migrate();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseRouting();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();
