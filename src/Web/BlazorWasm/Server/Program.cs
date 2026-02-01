using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using RankOverlay;
using RankOverlay.Configurations;
using RankOverlay.JsonConverters;
using RankOverlay.RankProviders.ScoreSaber;
using RankOverlay.Scores.Snapshots;
using RankOverlay.Web.BlazorWasm.Server.BlobStorage;
using Storage.Net;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services
    .AddControllersWithViews()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new ConcreteClassConverter<PlayerScoreSnapshot, ScoreSaberPlayerSnapshot>());
    });

builder.Services.AddRazorPages();

// Read ProfileCacheOptions early to configure MemoryCache with size limit
var cacheConfig = builder.Configuration.GetSection(ProfileCacheOptions.SectionName);
var maxCacheEntries = cacheConfig.GetValue<int?>("MaxEntries") ?? 1000;

// Add memory cache services for profile caching with size limit
builder.Services.AddMemoryCache(options =>
{
    // Size limit enables LRU eviction when cache is full
    // Each cached entry uses SetSize(1) for counting
    options.SizeLimit = maxCacheEntries;
});

builder.Services
    .AddHttpClient()
    .AddHttpClient(
        ScoreSaberApiClient.HttpClientName,
        client =>
        {
            client.BaseAddress = new Uri("https://scoresaber.com/");
        });

builder.Services
    .Configure<BlobStorageOptions>(builder.Configuration.GetSection("Storage:Blob"))
    .PostConfigure<BlobStorageOptions>(o =>
    {
        if (string.IsNullOrWhiteSpace(o.BaseDirectory))
        {
            o.BaseDirectory = Path.Combine(
                builder.Environment.ContentRootPath,
                ".database");
        }

        o.TextEncoding ??= Encoding.UTF8;
        o.TimeZoneOffset ??= TimeSpan.FromHours(9);

        o.JsonSerializerOptions ??= new System.Text.Json.JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
        };
    });

builder.Services.AddSingleton(sp =>
{
    var logger = sp.GetRequiredService<ILogger<Program>>();
    var options = sp.GetRequiredService<IOptions<BlobStorageOptions>>().Value;

    logger.LogInformation("Data Directory: {DataDirectory}", options.BaseDirectory);
    return StorageFactory.Blobs.DirectoryFiles(options.BaseDirectory);
});

builder.Services.AddScoped<IPlayerScoreSnapshotRepositoryFactory, BlobStorageScoreSnapshotRepositoryFactory>();
builder.Services.AddScoped<IPlatformPlayerOperations, ScoreSaberPlatformPlayerOperations>();
builder.Services.AddScoped<IConfigurationStorage, BlobConfigurationStorage>();

// Configure profile cache options from appsettings
builder.Services.Configure<ProfileCacheOptions>(
    builder.Configuration.GetSection(ProfileCacheOptions.SectionName));

// Register the concrete BlobPlayerRepository
builder.Services.AddScoped<BlobPlayerRepository>();

// Register the caching decorator as IPlayerRepository
builder.Services.AddScoped<IPlayerRepository>(sp =>
{
    var inner = sp.GetRequiredService<BlobPlayerRepository>();
    var cache = sp.GetRequiredService<IMemoryCache>();
    var options = sp.GetRequiredService<IOptions<ProfileCacheOptions>>();
    var logger = sp.GetService<ILogger<CachingPlayerRepository>>();
    return new CachingPlayerRepository(inner, cache, options, logger);
});

builder.Services.AddScoped<IScoreSaberApiClient, ScoreSaberApiClient>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseWebAssemblyDebugging();
}
else
{
    app.UseExceptionHandler("/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    //app.UseHsts();
}

//app.UseHttpsRedirection();

app.UseBlazorFrameworkFiles();
app.UseStaticFiles();

app.UseRouting();

app.MapRazorPages();
app.MapControllers();
app.MapFallbackToFile("index.html");

app.Run();
