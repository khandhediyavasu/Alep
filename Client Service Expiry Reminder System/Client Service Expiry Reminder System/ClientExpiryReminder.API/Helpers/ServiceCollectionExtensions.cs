using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClientExpiryReminder.API.BackgroundJobs;
using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services;
using ClientExpiryReminder.API.Services.Notifications;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>Dependency-injection registrations, grouped so Program.cs stays readable.</summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAppOptions(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AppOptions>()
            .Bind(configuration.GetSection(AppOptions.SectionName))
            .Validate(o =>
            {
                try { TimeZoneResolver.Resolve(o.TimeZone); return true; }
                catch (InvalidOperationException) { return false; }
            }, "App:TimeZone must be a valid IANA or Windows time zone ID (e.g. Asia/Kolkata).")
            .ValidateOnStart();

        services.Configure<DatabaseOptions>(configuration.GetSection(DatabaseOptions.SectionName));
        services.Configure<CorsOptions>(configuration.GetSection(CorsOptions.SectionName));
        services.Configure<SmtpOptions>(configuration.GetSection(SmtpOptions.SectionName));
        services.Configure<CompanyOptions>(configuration.GetSection(CompanyOptions.SectionName));
        services.Configure<FirebaseOptions>(configuration.GetSection(FirebaseOptions.SectionName));
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .Validate(o => o.ExpiryMinutes > 0, "Jwt:ExpiryMinutes must be greater than 0.")
            .ValidateOnStart();
        return services;
    }

    public static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException(
                "ConnectionStrings:DefaultConnection is not set. Development: run " +
                "`dotnet user-secrets set \"ConnectionStrings:DefaultConnection\" \"<connection string>\"` " +
                "in ClientExpiryReminder.API. Production: set the environment variable " +
                "ConnectionStrings__DefaultConnection. Never put it in appsettings*.json.");

        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
            {
                sql.MigrationsAssembly(typeof(AppDbContext).Assembly.GetName().Name);
                sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null);
            }));

        services.AddScoped<DbSeeder>();
        services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");
        return services;
    }

    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IClock, AppClock>();
        services.AddMemoryCache();

        // Repositories
        services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<IClientServiceRepository, ClientServiceRepository>();
        services.AddScoped<INotificationLogRepository, NotificationLogRepository>();
        services.AddScoped<IInquiryRepository, InquiryRepository>();
        services.AddScoped<IGreetingRepository, GreetingRepository>();

        // Services
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<IClientService, ClientService>();
        services.AddScoped<IClientImportService, ClientImportService>();
        services.AddScoped<IInquiryService, InquiryService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IReportExportService, ReportExportService>();
        services.AddScoped<ISystemStatusService, SystemStatusService>();

        // Reminders (Phase 5)
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<IPushSender, FcmPushSender>();
        services.AddScoped<IReminderService, ReminderService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IReminderSettingsService, ReminderSettingsService>();
        services.AddScoped<IInquirySummaryService, InquirySummaryService>();
        services.AddScoped<IInquiryEmailService, InquiryEmailService>();
        services.AddSingleton<ReminderRunCoordinator>();
        services.AddHostedService<ReminderBackgroundService>();

        // Greetings (festival and New Year emails)
        services.AddScoped<IGreetingService, GreetingService>();
        services.AddScoped<IGreetingDeliveryService, GreetingDeliveryService>();
        services.AddSingleton<GreetingQueueSignal>();
        services.AddHostedService<GreetingBackgroundService>();

        // Push devices (Phase 6)
        services.AddScoped<IDeviceService, DeviceService>();

        // Sign-in and users (Phase 8)
        services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
        services.AddSingleton(LoadSigningKey);
        services.AddSingleton<ITokenService, TokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserService, UserService>();

        return services;
    }

    /// <summary>Created by the seeder at start-up, before the first request needs it.</summary>
    private static SigningKey LoadSigningKey(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var value = scope.ServiceProvider.GetRequiredService<AppDbContext>().AppSecrets
                        .Where(s => s.Name == AppSecret.SigningKey).Select(s => s.Value).FirstOrDefault()
                    ?? throw new InvalidOperationException("The sign-in key is missing from AppSecrets. Restart the API to create it.");
        return new SigningKey(Convert.FromBase64String(value));
    }

    /// <summary>
    /// Every endpoint needs a signed-in user unless it is marked <c>[AllowAnonymous]</c>, so a new
    /// controller is protected by default.
    /// </summary>
    public static IServiceCollection AddApiAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<ITokenService>((options, tokens) =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = tokens.ValidationParameters;
                options.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var auth = context.HttpContext.RequestServices.GetRequiredService<IAuthService>();
                        var principal = await auth.RefreshPrincipalAsync(context.Principal!, context.HttpContext.RequestAborted);
                        if (principal is null)
                            context.Fail("The user was turned off or their password changed.");
                        else
                            context.Principal = principal;
                    },
                    // Same envelope as every other error.
                    OnChallenge = context =>
                    {
                        context.HandleResponse();
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        return context.Response.WriteAsJsonAsync(ApiResponse.Fail("Please sign in."));
                    },
                    OnForbidden = context =>
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        return context.Response.WriteAsJsonAsync(ApiResponse.Fail("You do not have permission to do that."));
                    }
                };
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(AuthPolicies.SuperAdminOnly, policy => policy.RequireRole(Role.SuperAdmin));
        return services;
    }

    public static IServiceCollection AddApiControllers(this IServiceCollection services)
    {
        services.AddControllers()
            .AddJsonOptions(o =>
            {
                // Enums travel as text ("CTE", "ExpiringSoon"); DateOnly as "yyyy-MM-dd".
                o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
            })
            .ConfigureApiBehaviorOptions(o =>
            {
                // Model-binding / DataAnnotations failures use the same envelope as everything else.
                o.InvalidModelStateResponseFactory = context =>
                {
                    var entries = context.ModelState
                        .Where(e => e.Value?.Errors.Count > 0)
                        .ToList();

                    // Syntax errors in the JSON body (unterminated string, missing brace...) are
                    // reported against whatever field the parser reached; report them as a body error.
                    if (entries.Any(e => e.Value!.Errors.Any(IsJsonSyntaxError)))
                        return new BadRequestObjectResult(ApiResponse.Fail("Validation failed.",
                            new Dictionary<string, string[]> { ["body"] = ["The request body is not valid JSON."] }));

                    // When the JSON body itself is malformed, MVC also reports "The request field is
                    // required." against the action parameter; that is noise once the real error is shown.
                    if (entries.Count > 1)
                        entries.RemoveAll(e => !e.Key.Contains('.') && !e.Key.StartsWith('$')
                                               && e.Value!.Errors.All(x => x.ErrorMessage.EndsWith("field is required.", StringComparison.Ordinal))
                                               && context.ActionDescriptor.Parameters.Any(p => p.Name.Equals(e.Key, StringComparison.OrdinalIgnoreCase)));

                    var errors = entries
                        .GroupBy(e => ToFieldName(e.Key))
                        .ToDictionary(
                            g => g.Key,
                            g => g.SelectMany(e => e.Value!.Errors.Select(x => ToFriendlyMessage(g.Key, x)))
                                  .Distinct()
                                  .ToArray());

                    return new BadRequestObjectResult(ApiResponse.Fail("Validation failed.", errors));
                };
            });

        return services;
    }

    public static IServiceCollection AddUiCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = configuration.GetSection(CorsOptions.SectionName).Get<CorsOptions>()?.AllowedOrigins ?? [];
        services.AddCors(options => options.AddPolicy(CorsOptions.PolicyName, policy =>
        {
            if (origins.Length > 0)
                policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod()
                      .WithExposedHeaders("Content-Disposition"); // Excel download file name
        }));
        return services;
    }

    public static IServiceCollection AddSwaggerDocumentation(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "Client Service Expiry Reminder API",
                Version = "v1",
                Description = "Manages clients' CTE / CCA / CGWA service expiry dates, dashboards, " +
                              "Excel reports and automated expiry reminders (FCM push and e-mail)."
            });

            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "The token from POST /api/auth/login."
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = []
            });

            var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
            var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
            if (File.Exists(xmlPath))
                options.IncludeXmlComments(xmlPath);
        });
        return services;
    }

    /// <summary>
    /// Model-state key → the JSON field name the client sent:
    /// "PhoneNumber" → "phoneNumber", "$.cteExpiryDate" → "cteExpiryDate", "request.ClientName" → "clientName",
    /// "CTEExpiryDate" → "cteExpiryDate", "$" / "" → "body".
    /// Fields of list items keep their path from the list: "request.OtherServices[1].ServiceName" → "otherServices[1].serviceName".
    /// </summary>
    internal static string ToFieldName(string key)
    {
        var name = key.StartsWith("$.", StringComparison.Ordinal) ? key[2..] : key;
        if (name is "" or "$")
            return "body";

        var segments = name.Split('.').Select(CamelCaseSegment).ToArray();
        var lastList = Array.FindLastIndex(segments, p => p.Contains('['));
        return lastList >= 0
            ? string.Join('.', segments[lastList..])
            : segments[^1];

        static string CamelCaseSegment(string segment)
        {
            var bracket = segment.IndexOf('[');
            return bracket < 0
                ? JsonNamingPolicy.CamelCase.ConvertName(segment)
                : JsonNamingPolicy.CamelCase.ConvertName(segment[..bracket]) + segment[bracket..];
        }
    }

    /// <summary>
    /// System.Text.Json reports both syntax and conversion problems with a "| LineNumber:" suffix;
    /// conversion problems (a valid JSON value of the wrong type/format) start with "The JSON value could not be converted".
    /// </summary>
    private static bool IsJsonSyntaxError(ModelError error) =>
        error.ErrorMessage.Contains("| LineNumber:", StringComparison.Ordinal)
        && !error.ErrorMessage.StartsWith("The JSON value could not be converted", StringComparison.Ordinal);

    /// <summary>Replaces System.Text.Json conversion errors with a message a user can act on.</summary>
    private static string ToFriendlyMessage(string field, ModelError error)
    {
        var isDateField = field.EndsWith("Date", StringComparison.OrdinalIgnoreCase)
                          || field is "expiryFrom" or "expiryTo" or "fromDate" or "toDate";
        var isJsonError = error.Exception is not null
                          || error.ErrorMessage.StartsWith("The JSON value could not be converted", StringComparison.Ordinal);
        // Query-string binding failure, e.g. "The value 'abc' is not valid for SortBy." (kept as is
        // for non-date fields because it names the bad value).
        var isQueryBindingError = error.ErrorMessage.StartsWith("The value '", StringComparison.Ordinal)
                                  && error.ErrorMessage.Contains("is not valid", StringComparison.Ordinal);

        if ((isJsonError || isQueryBindingError) && isDateField)
            return ValidationMessages.InvalidDate;
        if (isJsonError)
            return field == "body" ? "The request body is not valid JSON." : "The value is not in the expected format.";

        return string.IsNullOrWhiteSpace(error.ErrorMessage) ? "The value is invalid." : error.ErrorMessage;
    }
}
