using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>Festival and New Year emails to clients and inquiries: wording, preview, and sending by hand or on a date.</summary>
[Route("api/greetings")]
[ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
public class GreetingsController(IGreetingService greetings) : ApiControllerBase
{
    /// <summary>All greetings, the next one due first.</summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<GreetingDto>>>> GetAll(CancellationToken cancellationToken) =>
        OkResponse(await greetings.GetAllAsync(cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ApiResponse<GreetingDto>>> Get(int id, CancellationToken cancellationToken) =>
        OkResponse(await greetings.GetAsync(id, cancellationToken));

    [HttpPost]
    [ProducesResponseType<ApiResponse<GreetingDto>>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ApiResponse<GreetingDto>>> Create(
        [FromBody] GreetingSaveRequest request, CancellationToken cancellationToken)
    {
        var greeting = await greetings.CreateAsync(request, cancellationToken);
        return CreatedResponse(nameof(Get), new { id = greeting.Id }, greeting, "Greeting saved.");
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ApiResponse<GreetingDto>>> Update(
        int id, [FromBody] GreetingSaveRequest request, CancellationToken cancellationToken) =>
        OkResponse(await greetings.UpdateAsync(id, request, cancellationToken), "Greeting saved.");

    /// <summary>Soft delete. Emails already sent stay in the history.</summary>
    [HttpDelete("{id:int}")]
    public async Task<ActionResult<ApiResponse>> Delete(int id, CancellationToken cancellationToken)
    {
        await greetings.DeleteAsync(id, cancellationToken);
        return OkMessage("Greeting deleted.");
    }

    /// <summary>The finished email for a sample client. Nothing is saved or sent.</summary>
    [HttpPost("preview")]
    public ActionResult<ApiResponse<GreetingPreviewDto>> Preview([FromBody] GreetingSaveRequest request) =>
        OkResponse(greetings.Preview(request));

    /// <summary>Active clients and open inquiries with an email address, and whether they got this greeting in the last 60 days.</summary>
    [HttpGet("{id:int}/recipients")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<GreetingRecipientDto>>>> GetRecipients(int id, CancellationToken cancellationToken) =>
        OkResponse(await greetings.GetRecipientsAsync(id, cancellationToken));

    /// <summary>Queues the greeting for the chosen clients and inquiries; the emails go out one by one in the background.</summary>
    [HttpPost("{id:int}/send")]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<GreetingSendResultDto>>> Send(
        int id, [FromBody] GreetingSendRequest request, CancellationToken cancellationToken)
    {
        var result = await greetings.SendAsync(id, request, cancellationToken);
        var people = result.Queued == 1 ? "1 person" : $"{result.Queued} people";
        return OkResponse(result, result.TestMode
            ? $"Email is in test mode: {people} will show as sent, but the emails are saved on the server, not delivered."
            : $"Sending to {people}.");
    }

    /// <summary>Sends the greeting to one address of your own, as clients will see it.</summary>
    [HttpPost("{id:int}/test-email")]
    public async Task<ActionResult<ApiResponse>> SendTest(
        int id, [FromBody] GreetingTestRequest request, CancellationToken cancellationToken) =>
        OkMessage(await greetings.SendTestAsync(id, request.EmailAddress, cancellationToken));
}
