    using Microsoft.AspNetCore.HttpOverrides;
    using Microsoft.OpenApi;
    using Newtonsoft.Json;
    using NLog;
    using NLog.Extensions.Logging;
    using MediDocs.API.Helpers;
    using MediDocs.API.Middlewares;
    using MediDocs.API.Models;

var logger = NLog.LogManager.Setup()
    .LoadConfigurationFromFile("NLog.config")
    .GetCurrentClassLogger();

logger.Info($"MEDIDOCS API STARTED");

var builder = WebApplication.CreateBuilder(args);

var jwtIssuer = builder.Configuration.GetSection("Jwt:Issuer").Get<string>();
var jwtKey = builder.Configuration.GetSection("Jwt:Key").Get<string>();

// ── SERVICES ──────────────────────────────────────────────────
builder.Services.AddControllers()
    .AddNewtonsoftJson(opts =>
    {
        opts.SerializerSettings.ReferenceLoopHandling = ReferenceLoopHandling.Ignore;
        opts.SerializerSettings.NullValueHandling = NullValueHandling.Ignore;
    });

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "MediDocs.API", Version = "v1" });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste ONLY your accessToken (no 'Bearer ' prefix needed)."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = new List<string>()
    });
});

builder.Services.AddHttpClient();

// CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader());
});

// NLog
builder.Logging.ClearProviders();
builder.Logging.AddNLog(new NLogProviderOptions
{
    CaptureMessageProperties = true,
    CaptureMessageTemplates = true
});

// DI
builder.Services.AddSingleton<ILoggerManager, LoggerManager>();
builder.Services.AddTransient<DBHandler>(sp =>
    new DBHandler(builder.Configuration.GetConnectionString("DefaultConnection")!));

// Background processing orchestration (.NET drives the queue; the Python
// worker does OCR / AI parsing / vector upsert).
builder.Services.AddHostedService<MediDocs.API.Services.DocumentProcessingService>();

// ── APP ───────────────────────────────────────────────────────
var app = builder.Build();

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "MediDocs.API v1");
        c.RoutePrefix = "swagger";
    });
}

app.UseStaticFiles();
app.UseHttpsRedirection();
app.UseCors("AllowAll");
app.UseRouting();
app.UseJwtMiddleware();
app.UseAuthorization();

// Ensure the relational schema exists (idempotent) so the API works against
// a fresh MySQL database without manually running DDL.
try
{
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<DBHandler>();
        db.EnsureSchema();
        logger.Info("Schema ensured.");
    }
}
catch (Exception ex)
{
    logger.Error("Schema bootstrap failed: " + ex.Message + " - " + ex.StackTrace);
}

app.MapControllers();

app.Run();
