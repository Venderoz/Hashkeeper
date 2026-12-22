using System.Net;
using System.Net.Http.Json;
using Hashkeeper.Contracts;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Hashkeeper.Api.Tests;

public class HealthTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task GetHealth_ReturnsOk()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new HealthResponse("ok"), await response.Content.ReadFromJsonAsync<HealthResponse>());
    }
}
