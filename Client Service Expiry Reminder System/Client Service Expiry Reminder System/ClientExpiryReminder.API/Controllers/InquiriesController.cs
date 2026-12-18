using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Mvc;

namespace ClientExpiryReminder.API.Controllers;

/// <summary>Inquiries from prospective clients: track them, log follow-up remarks, convert confirmed ones into clients.</summary>
[Route("api/inquiries")]
[ProducesResponseType<ApiResponse>(StatusCodes.Status400BadRequest)]
public class InquiriesController(IInquiryService inquiryService, IInquiryEmailService inquiryEmail) : ApiControllerBase
{
    /// <summary>Searches, filters, sorts and pages inquiries (newest first by default).</summary>
    [HttpGet]
    [ProducesResponseType<ApiResponse<PagedResult<InquiryDto>>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<PagedResult<InquiryDto>>>> GetInquiries(
        [FromQuery] InquiryQueryParameters query, CancellationToken cancellationToken) =>
        OkResponse(await inquiryService.GetInquiriesAsync(query, cancellationToken));

    /// <summary>Counts by status and follow-ups due today or earlier.</summary>
    [HttpGet("summary")]
    [ProducesResponseType<ApiResponse<InquirySummaryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<InquirySummaryDto>>> GetSummary(CancellationToken cancellationToken) =>
        OkResponse(await inquiryService.GetSummaryAsync(cancellationToken));

    /// <summary>One inquiry with its remarks.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType<ApiResponse<InquiryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<InquiryDto>>> GetInquiry(int id, CancellationToken cancellationToken) =>
        OkResponse(await inquiryService.GetInquiryAsync(id, cancellationToken));

    /// <summary>
    /// Saves a new inquiry. When it has an email address, the thank-you letter is emailed to it straight away;
    /// the message says whether that worked (the inquiry is saved either way).
    /// </summary>
    [HttpPost]
    [ProducesResponseType<ApiResponse<InquiryDto>>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ApiResponse<InquiryDto>>> CreateInquiry(
        [FromBody] InquirySaveRequest request, CancellationToken cancellationToken)
    {
        var inquiry = await inquiryService.CreateInquiryAsync(request, cancellationToken);
        var message = "Inquiry saved successfully.";
        if (inquiry.EmailAddress is not null)
        {
            var email = await inquiryEmail.SendThankYouAsync(inquiry.Id, manual: false, cancellationToken);
            inquiry = email.Inquiry;
            if (email.Message.Length > 0)
                message += " " + email.Message;
        }
        return CreatedResponse(nameof(GetInquiry), new { id = inquiry.Id }, inquiry, message);
    }

    /// <summary>Emails the thank-you letter (documents required) to the inquiry's email address, again if already sent.</summary>
    [HttpPost("{id:int}/thank-you-email")]
    [ProducesResponseType<ApiResponse<InquiryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<InquiryDto>>> SendThankYouEmail(int id, CancellationToken cancellationToken)
    {
        var result = await inquiryEmail.SendThankYouAsync(id, manual: true, cancellationToken);
        return OkResponse(result.Inquiry, result.Message);
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType<ApiResponse<InquiryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<InquiryDto>>> UpdateInquiry(
        int id, [FromBody] InquirySaveRequest request, CancellationToken cancellationToken) =>
        OkResponse(await inquiryService.UpdateInquiryAsync(id, request, cancellationToken), "Inquiry updated successfully.");

    /// <summary>Soft delete. A client already created from the inquiry is kept.</summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse>> DeleteInquiry(int id, CancellationToken cancellationToken)
    {
        await inquiryService.DeleteInquiryAsync(id, cancellationToken);
        return OkMessage("Inquiry deleted successfully.");
    }

    /// <summary>Logs a follow-up remark; can move the next follow-up date and the status at the same time.</summary>
    [HttpPost("{id:int}/remarks")]
    [ProducesResponseType<ApiResponse<InquiryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<InquiryDto>>> AddRemark(
        int id, [FromBody] InquiryRemarkRequest request, CancellationToken cancellationToken) =>
        OkResponse(await inquiryService.AddRemarkAsync(id, request, cancellationToken), "Remark added.");

    [HttpDelete("{id:int}/remarks/{remarkId:int}")]
    [ProducesResponseType<ApiResponse<InquiryDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<InquiryDto>>> DeleteRemark(int id, int remarkId, CancellationToken cancellationToken) =>
        OkResponse(await inquiryService.DeleteRemarkAsync(id, remarkId, cancellationToken), "Remark deleted.");

    /// <summary>
    /// Creates a client from the inquiry (same body and rules as <c>POST /api/clients</c>) and marks the inquiry
    /// Converted, linked to the new client.
    /// </summary>
    [HttpPost("{id:int}/convert")]
    [ProducesResponseType<ApiResponse<ClientDto>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiResponse>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<ClientDto>>> ConvertToClient(
        int id, [FromBody] ClientSaveRequest request, CancellationToken cancellationToken)
    {
        var client = await inquiryService.ConvertToClientAsync(id, request, cancellationToken);
        return CreatedAtAction(nameof(ClientsController.GetClient), "Clients", new { id = client.Id },
            ApiResponse<ClientDto>.Ok(client, "Inquiry converted to client successfully."));
    }
}
