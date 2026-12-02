using ATMOnlineBanking.API.Data;
using ATMOnlineBanking.API.Middleware;
using ATMOnlineBanking.API.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
{
    var connStr = builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=ATMOnlineBanking.db";
    options.UseSqlite(connStr);
    // Nếu triển khai với SQL Server (script database/ATMOnlineBanking.sql), cài Microsoft.EntityFrameworkCore.SqlServer và dùng:
    // options.UseSqlServer(builder.Configuration.GetConnectionString("SqlServerConnection"));
});

builder.Services.AddSingleton<HsmSecurityService>();
builder.Services.AddSingleton<InterbankSwitchService>();
builder.Services.AddScoped<OtpSmsGatewayService>();
builder.Services.AddScoped<EkycBiometricService>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AuthPolicyService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<AtmService>();
builder.Services.AddScoped<TransferService>();
builder.Services.AddScoped<TransactionService>();
builder.Services.AddScoped<AdminService>();

builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var firstError = context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault() ?? "Dữ liệu đầu vào không hợp lệ.";

            return new BadRequestObjectResult(new
            {
                success = false,
                message = firstError
            });
        };
    });

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader());
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await DbSeeder.SeedAsync(db);
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseCors("AllowFrontend");

var frontendPath = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "frontend"));
if (Directory.Exists(frontendPath))
{
    var fileProvider = new PhysicalFileProvider(frontendPath);
    app.UseDefaultFiles(new DefaultFilesOptions
    {
        FileProvider = fileProvider,
        DefaultFileNames = new List<string> { "index.html" }
    });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = fileProvider
    });
}

app.UseMiddleware<JwtAuthMiddleware>();
app.MapControllers();

app.Run();
