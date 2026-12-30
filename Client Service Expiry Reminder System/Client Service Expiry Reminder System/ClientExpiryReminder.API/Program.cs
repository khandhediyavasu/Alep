using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Middleware;
using Serilog;

// Bootstrap logger: captures start-up failures before configuration is loaded.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    var setSuperAdmin = args is [SuperAdminCommand.Name];
    if (setSuperAdmin) // keep the log out of the questions and answers
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Serilog:MinimumLevel:Default"] = "Error",
            ["Serilog:MinimumLevel:Override:Microsoft.EntityFrameworkCore"] = "Error"
        });

    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services
        .AddAppOptions(builder.Configuration)
        .AddDatabase(builder.Configuration)
        .AddApplicationServices()
        .AddApiAuthentication()
        .AddApiControllers()
        .AddUiCors(builder.Configuration);

    var swaggerEnabled = builder.Configuration.GetValue<bool>("Swagger:Enabled");
    if (swaggerEnabled)
        builder.Services.AddSwaggerDocumentation();

    var app = builder.Build();

    await app.InitialiseDatabaseAsync();

    if (setSuperAdmin)
    {
        Environment.ExitCode = await SuperAdminCommand.RunAsync(app.Services);
        return;
    }

    // Request logging wraps the exception handler so it records the final status code
    // (e.g. 404 from NotFoundException) rather than seeing the raw exception as a 500.
    app.UseSerilogRequestLogging();
    app.UseMiddleware<ExceptionHandlingMiddleware>();

    if (swaggerEnabled)
    {
        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "Client Expiry Reminder API v1");
            options.DocumentTitle = "Client Expiry Reminder API";
        });
    }

    // Development runs on plain http://localhost:5080 for the Angular dev server;
    // everywhere else HTTPS is enforced.
    if (!app.Environment.IsDevelopment())
    {
        app.UseHsts();
        app.UseHttpsRedirection();
    }

    app.UseCors(CorsOptions.PolicyName);
    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();
    app.MapHealthChecks("/health").AllowAnonymous();

    Log.Information("Starting {Application} ({Environment})", "ClientExpiryReminder.API", app.Environment.EnvironmentName);
    await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException) // HostAbortedException = normal `dotnet ef` design-time exit
{
    Log.Fatal(ex, "Application terminated unexpectedly during start-up");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
