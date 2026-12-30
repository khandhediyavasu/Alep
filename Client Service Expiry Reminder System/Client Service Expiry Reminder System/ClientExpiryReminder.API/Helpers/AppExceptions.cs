namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// Base class for expected, user-facing errors. The exception middleware turns these into
/// the standard <c>ApiResponse</c> envelope with the given HTTP status code.
/// </summary>
public abstract class AppException(string message, int statusCode) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>404: the requested record does not exist (or is soft-deleted).</summary>
public class NotFoundException(string message) : AppException(message, StatusCodes.Status404NotFound)
{
    public static NotFoundException For(string entity, object id) => new($"{entity} with id {id} was not found.");
}

/// <summary>400: a business rule failed. <see cref="Errors"/> is keyed by camelCase field name.</summary>
public class BusinessValidationException(string message, IDictionary<string, string[]>? errors = null)
    : AppException(message, StatusCodes.Status400BadRequest)
{
    public IDictionary<string, string[]> Errors { get; } = errors ?? new Dictionary<string, string[]>();

    public static BusinessValidationException ForField(string field, string error) =>
        new("Validation failed.", new Dictionary<string, string[]> { [field] = [error] });
}

/// <summary>409: the request conflicts with existing data.</summary>
public class ConflictException(string message) : AppException(message, StatusCodes.Status409Conflict);

/// <summary>401: not signed in, or the email/password is wrong.</summary>
public class UnauthorizedException(string message) : AppException(message, StatusCodes.Status401Unauthorized);

/// <summary>429: too many failed attempts; try again later.</summary>
public class TooManyAttemptsException(string message) : AppException(message, StatusCodes.Status429TooManyRequests);
