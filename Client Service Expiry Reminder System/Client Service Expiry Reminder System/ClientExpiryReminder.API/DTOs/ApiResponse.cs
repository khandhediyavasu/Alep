using System.Diagnostics;

namespace ClientExpiryReminder.API.DTOs;

/// <summary>
/// Standard envelope for every API response.
/// <code>{ "success": true, "message": "...", "data": { }, "errors": null, "traceId": "..." }</code>
/// </summary>
public class ApiResponse<T>
{
    public bool Success { get; init; }
    public string? Message { get; init; }
    public T? Data { get; init; }

    /// <summary>Validation errors keyed by camelCase field name; null on success.</summary>
    public IDictionary<string, string[]>? Errors { get; init; }

    /// <summary>Correlates the response with server log entries.</summary>
    public string? TraceId { get; init; } = Activity.Current?.Id;

    public static ApiResponse<T> Ok(T data, string? message = null) =>
        new() { Success = true, Message = message, Data = data };
}

/// <summary>Envelope without a payload (errors, deletes).</summary>
public class ApiResponse : ApiResponse<object>
{
    public static ApiResponse Succeeded(string message) => new() { Success = true, Message = message };

    public static ApiResponse Fail(string message, IDictionary<string, string[]>? errors = null, string? traceId = null) =>
        new() { Success = false, Message = message, Errors = errors, TraceId = traceId ?? Activity.Current?.Id };
}

/// <summary>One page of results plus paging metadata.</summary>
public class PagedResult<T>
{
    public IReadOnlyList<T> Items { get; init; } = [];
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalCount { get; init; }
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
