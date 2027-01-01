using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using DocumentExtraction.Server.Services;
using DocumentExtraction.Pdf.Configuration;
using DocumentExtraction.Pipeline;
using DocumentExtraction.Processing;
using DocumentExtraction.Regions;

var builder = WebApplication.CreateBuilder(args);

PdfAppConfiguration.Initialize(builder.Configuration);
LogicClassResolver.RequireKnown(RegionPackRegistry.Countries.Append(RegionPackRegistry.Universal));

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Bounded ephemeral cache for parsed IPdfTextReader instances (disposed automatically on eviction).
builder.Services.AddMemoryCache(options =>
{
    options.SizeLimit = 16;
});

builder.Services.AddSingleton<DemoExtractionService>();
builder.Services.AddSingleton<InvoiceReconciler>();
builder.Services.AddSingleton<DocumentPipeline>();
builder.Services.AddScoped<DemoProcessingService>();

// Per-IP rate limiter to protect CPU-bound PDF parsing on public portfolio hosting.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("demo", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = builder.Configuration.GetValue<int?>("RateLimit:PermitsPerMinute") ?? 60,
                Window = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 4,
            }));
});

string[] allowedOrigins = Regex.Split(builder.Configuration["CORS:AllowedOrigins"] ?? string.Empty, @"[;,]")
    .Select(x => x.Trim())
    .Where(x => !string.IsNullOrEmpty(x))
    .ToArray();

builder.Services.AddCors(options =>
{
    options.AddPolicy("DemoCors", policy =>
    {
        if (allowedOrigins.Length == 0)
            policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader();
        else
            policy.WithOrigins(allowedOrigins).AllowAnyMethod().AllowAnyHeader();
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseCors("DemoCors");
app.UseRateLimiter();

// Keep search engines focused on the main portfolio domain rather than the embedded demo subdomain.
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    await next();
});

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", service = "invoice-extraction-demo" }));
app.MapControllers();

if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? Path.Combine(app.Environment.ContentRootPath, "wwwroot"), "index.html")))
{
    app.MapFallbackToFile("index.html");
}

app.Run();

public partial class Program { }
