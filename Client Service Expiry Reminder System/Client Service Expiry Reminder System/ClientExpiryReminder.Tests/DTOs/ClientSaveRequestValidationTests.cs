using System.ComponentModel.DataAnnotations;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.Tests.DTOs;

public class ClientSaveRequestValidationTests
{
    private static ClientSaveRequest ValidRequest() => new()
    {
        ClientName = "ABC Industries",
        Area = "GIDC Vatva",
        PhoneNumber = "+91 98765 43210",
        EmailAddress = "abc@example.com",
        CTEExpiryDate = new DateOnly(2026, 12, 31)
    };

    private static List<ValidationResult> Validate(object model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }

    private static bool HasError(List<ValidationResult> results, string member) =>
        results.Any(r => r.MemberNames.Contains(member));

    [Fact]
    public void Valid_request_passes() => Assert.Empty(Validate(ValidRequest()));

    [Fact]
    public void Any_single_service_is_enough()
    {
        var request = ValidRequest();
        request.CTEExpiryDate = null;
        request.CGWAExpiryDate = new DateOnly(2027, 3, 1);

        Assert.Empty(Validate(request));
    }

    [Theory]
    [InlineData(nameof(ClientSaveRequest.ClientName))]
    [InlineData(nameof(ClientSaveRequest.Area))]
    [InlineData(nameof(ClientSaveRequest.PhoneNumber))]
    [InlineData(nameof(ClientSaveRequest.EmailAddress))]
    public void Basic_fields_are_required_and_not_blank(string field)
    {
        foreach (var blank in new[] { "", "   " })
        {
            var request = ValidRequest();
            typeof(ClientSaveRequest).GetProperty(field)!.SetValue(request, blank);
            Assert.True(HasError(Validate(request), field), $"{field} = '{blank}' should fail");
        }
    }

    [Fact]
    public void Other_services_alone_are_enough_and_each_needs_a_unique_name_and_a_date()
    {
        var request = ValidRequest();
        request.CTEExpiryDate = null;
        request.OtherServices =
        [
            new() { ServiceName = "Fire NOC", ExpiryDate = new DateOnly(2027, 5, 1) },
            new() { ServiceName = "Factory Licence", ExpiryDate = new DateOnly(2027, 5, 1) },
        ];
        Assert.Empty(Validate(request));

        request.OtherServices[1].ExpiryDate = null; // name without a date
        Assert.True(HasError(Validate(request), "OtherServices[1].ExpiryDate"));

        request.OtherServices[1] = new() { ServiceName = "  ", ExpiryDate = new DateOnly(2027, 5, 1) }; // no name
        Assert.True(HasError(Validate(request), "OtherServices[1].ServiceName"));

        request.OtherServices[1] = new() { ServiceName = new string('x', 101), ExpiryDate = new DateOnly(2027, 5, 1) };
        Assert.True(HasError(Validate(request), "OtherServices[1].ServiceName"));

        request.OtherServices[1] = new() { ServiceName = " fire noc ", ExpiryDate = new DateOnly(2028, 1, 1) }; // same name
        var duplicate = Validate(request);
        Assert.True(HasError(duplicate, "OtherServices[1].ServiceName"));
        Assert.False(HasError(duplicate, "OtherServices[0].ServiceName"));

        request.OtherServices[1] = new() { ServiceName = "Old", ExpiryDate = new DateOnly(1999, 1, 1) };
        Assert.True(HasError(Validate(request), "OtherServices[1].ExpiryDate"));

        request.OtherServices = Enumerable.Range(1, ClientSaveRequest.MaxOtherServices + 1)
            .Select(i => new OtherServiceRequest { ServiceName = $"Service {i}", ExpiryDate = new DateOnly(2027, 1, 1) })
            .ToList();
        Assert.True(HasError(Validate(request), nameof(ClientSaveRequest.OtherServices)));
    }

    [Fact]
    public void Client_status_must_be_a_known_value()
    {
        var request = ValidRequest();
        request.AccountStatus = ClientAccountStatus.OnHold;
        Assert.Empty(Validate(request));

        request.AccountStatus = (ClientAccountStatus)7;
        Assert.True(HasError(Validate(request), nameof(ClientSaveRequest.AccountStatus)));
    }

    [Fact]
    public void Enquiry_may_be_saved_without_any_service()
    {
        var request = ValidRequest();
        request.CTEExpiryDate = null;
        request.AccountStatus = ClientAccountStatus.Enquiry;
        Assert.Empty(Validate(request));

        request.AccountStatus = ClientAccountStatus.Active;
        Assert.Contains(Validate(request), r => r.ErrorMessage == ValidationMessages.AtLeastOneService);
    }

    [Fact]
    public void At_least_one_service_date_is_required()
    {
        var request = ValidRequest();
        request.CTEExpiryDate = null;

        var results = Validate(request);

        var error = Assert.Single(results);
        Assert.Equal(ValidationMessages.AtLeastOneService, error.ErrorMessage);
    }

    [Theory]
    [InlineData("5876543210")]
    [InlineData("12345")]
    [InlineData("+1 9876543210")]
    public void Invalid_mobile_is_rejected(string phone)
    {
        var request = ValidRequest();
        request.PhoneNumber = phone;

        var results = Validate(request);

        Assert.Contains(results, r => r.ErrorMessage == ValidationMessages.InvalidMobile);
    }

    [Fact]
    public void Gpcb_id_is_optional_and_at_most_50_characters()
    {
        var request = ValidRequest();
        request.GpcbId = new string('1', 50);
        Assert.Empty(Validate(request));

        request.GpcbId = new string('1', 51);
        Assert.True(HasError(Validate(request), nameof(ClientSaveRequest.GpcbId)));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("abc@")]
    [InlineData("abc@example")]
    [InlineData("a b@example.com")]
    [InlineData("abc@example.c")]
    public void Invalid_email_is_rejected(string email)
    {
        var request = ValidRequest();
        request.EmailAddress = email;

        Assert.True(HasError(Validate(request), nameof(ClientSaveRequest.EmailAddress)));
    }

    [Theory]
    [InlineData(1999, 12, 31)]
    [InlineData(2100, 1, 1)]
    [InlineData(226, 1, 1)]   // typo for 2026
    public void Dates_outside_2000_to_2099_are_rejected(int year, int month, int day)
    {
        var request = ValidRequest();
        request.CCAExpiryDate = new DateOnly(year, month, day);

        Assert.True(HasError(Validate(request), nameof(ClientSaveRequest.CCAExpiryDate)));
    }

    [Fact]
    public void Client_name_longer_than_200_characters_is_rejected()
    {
        var request = ValidRequest();
        request.ClientName = new string('A', 201);

        Assert.True(HasError(Validate(request), nameof(ClientSaveRequest.ClientName)));
    }

    [Fact]
    public void Query_rejects_from_date_after_to_date()
    {
        var query = new ClientQueryParameters { ExpiryFrom = new DateOnly(2027, 1, 1), ExpiryTo = new DateOnly(2026, 1, 1) };

        Assert.True(HasError(Validate(query), nameof(ClientQueryParameters.ExpiryFrom)));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public void Query_rejects_invalid_paging(int page, int pageSize)
    {
        var query = new ClientQueryParameters { Page = page, PageSize = pageSize };

        Assert.NotEmpty(Validate(query));
    }
}
