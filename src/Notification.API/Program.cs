using Microsoft.OpenApi;
using Microsoft.EntityFrameworkCore;
using Notification.Application;
using Notification.Application.Common.Interfaces;
using Notification.API.Hubs;
using Notification.API.RealTime;
using Notification.Infrastructure;
using Notification.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// Layers
builder.Services.AddNotificationApplication();
builder.Services.AddNotificationInfrastructure(builder.Configuration);

// Controllers + Swagger
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "DevRadar Notification Service API", Version = "v1" });
    var xmlFile = $"{typeof(Program).Assembly.GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath)) options.IncludeXmlComments(xmlPath);
});

// SignalR + bridge notifier
builder.Services.AddSignalR();
builder.Services.AddScoped<IRealTimeNotifier, SignalRNotifier>();

// CORS - origin đọc từ cấu hình (Cors__AllowedOrigins); SignalR cần AllowCredentials
// Đọc danh sách origin từ cấu hình: Cors__AllowedOrigins="https://a.com,https://b.com"
// (hoặc dạng mảng Cors__AllowedOrigins__0, __1...). Mặc định giữ origin dev cũ.
var corsRaw = builder.Configuration["Cors:AllowedOrigins"];
var corsOrigins = !string.IsNullOrWhiteSpace(corsRaw)
    ? corsRaw.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    : builder.Configuration.GetSection("Cors:AllowedOrigins").GetChildren()
        .Select(c => c.Value?.Trim())
        .Where(v => !string.IsNullOrEmpty(v))
        .Select(v => v!)
        .ToArray();
if (corsOrigins.Length == 0)
{
    corsOrigins = new[] { "http://localhost:3000", "http://localhost:5173" };
}
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy => policy
        .WithOrigins(corsOrigins)
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials());
});

var app = builder.Build();

// Request logging: đặt ĐẦU pipeline để log mọi request kèm thời gian phản hồi
app.UseMiddleware<Notification.API.Middleware.RequestLoggingMiddleware>();

app.UseMiddleware<Notification.API.Middleware.ExceptionHandlingMiddleware>();
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHub<NotificationsHub>("/hubs/notifications");
app.MapGet("/healthz", () => Results.Ok(new { status = "Healthy", service = "NotificationService", timestamp = DateTime.UtcNow }));

// Auto-migrate database on startup (cần thiết khi chạy trong Docker container)
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<Notification.Infrastructure.Persistence.NotificationDbContext>();
    db.Database.Migrate();
}

app.Run();
