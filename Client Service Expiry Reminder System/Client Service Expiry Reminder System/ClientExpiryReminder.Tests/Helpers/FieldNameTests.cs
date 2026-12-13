using ClientExpiryReminder.API.Helpers;

namespace ClientExpiryReminder.Tests.Helpers;

public class FieldNameTests
{
    [Theory]
    [InlineData("PhoneNumber", "phoneNumber")]
    [InlineData("$.cteExpiryDate", "cteExpiryDate")]
    [InlineData("request.ClientName", "clientName")]
    [InlineData("CTEExpiryDate", "cteExpiryDate")]
    [InlineData("", "body")]
    [InlineData("$", "body")]
    [InlineData("OtherServices[1].ServiceName", "otherServices[1].serviceName")]
    [InlineData("request.OtherServices[0].ExpiryDate", "otherServices[0].expiryDate")]
    [InlineData("$.otherServices[2].expiryDate", "otherServices[2].expiryDate")]
    public void Model_state_keys_become_the_json_field_names(string key, string expected) =>
        Assert.Equal(expected, ServiceCollectionExtensions.ToFieldName(key));
}
