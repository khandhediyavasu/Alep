using System.Diagnostics;
using System.Text.Json;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClientExpiryReminder.API.Middleware;

/// <summary>
/// Converts every unhandled exception into the standard <see cref="ApiResponse"/> envelope.
/// Expected errors (<see cref="AppException"/>) keep their message; unexpected ones return a
/// generic message and are logged with the trace id. Stack traces never reach the client
/// outside Development.
/// </summary>
public class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger,
    IHostEnvironment environment)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Client disconnected: nothing to send back.
            logger.LogInformation("Request {Method} {Path} was cancelled by the client",
                context.Request.Method, context.Request.Path);
        }
        catch (Exception ex)
        {
            await HandleAsync(context, ex);
        }
    }

    private async Task HandleAsync(HttpContext context, Exception exception)
    {
        var traceId = Activity.Current?.Id ?? context.TraceIdentifier;
        int statusCode;
        ApiResponse body;

        switch (exception)
        {
            case BusinessValidationException validation:
                statusCode = validation.StatusCode;
                body = ApiResponse.Fail(validation.Message, validation.Errors, traceId);
                logger.LogInformation("Validation failed: {Message} {@Errors}", validation.Message, validation.Errors);
                break;

            case AppException app:
                statusCode = app.StatusCode;
                body = ApiResponse.Fail(app.Message, traceId: traceId);
                logger.LogInformation("Request failed ({StatusCode}): {Message}", statusCode, app.Message);
                break;

            case DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } }:
                statusCode = StatusCodes.Status409Conflict;
                body = ApiResponse.Fail("A record with the same unique value already exists.", traceId: traceId);
                logger.LogWarning(exception, "Unique constraint violation");
                break;

            case DbUpdateException { InnerException: SqlException { Number: 547 } }:
                statusCode = StatusCodes.Status400BadRequest;
                body = ApiResponse.Fail("The data violates a database rule (check or foreign-key constraint).", traceId: traceId);
                logger.LogWarning(exception, "Constraint violation");
                break;

            default:
                statusCode = StatusCodes.Status500InternalServerError;
                var message = environment.IsDevelopment()
                    ? $"An unexpected error occurred: {exception.Message}"
                    : "An unexpected error occurred. Please try again or contact support with the trace id.";
                body = ApiResponse.Fail(message, traceId: traceId);
                logger.LogError(exception, "Unhandled exception for {Method} {Path} (traceId {TraceId})",
                    context.Request.Method, context.Request.Path, traceId);
                break;
        }

        if (context.Response.HasStarted)
        {
            logger.LogWarning("Response already started; cannot write error body for traceId {TraceId}", traceId);
            return;
        }

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsync(JsonSerializer.Serialize(body, JsonOptions));
    }
}
