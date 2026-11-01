using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RazorPagesDemo;

// Calls the auth server's API with the razor-pages-demo-backend client.
public class AuthServerApi(HttpClient http, IConfiguration configuration)
{
    // Creates an organization and makes the user its admin.
    public async Task<Guid> CreateOrganizationAsync(string name, string adminEmail)
    {
        var response = await SendAsync(HttpMethod.Post, "api/organization", new
        {
            name,
            adminEmail,
            adminRoleNames = new[] { Roles.OrganizationAdmin },
            // The invitation email links to the demo.
            clientId = configuration["AuthServer:WebClientId"]
        });

        var body = await response.Content.ReadFromJsonAsync<OrganizationCreateResponse>()
            ?? throw new InvalidOperationException("Empty response from api/organization.");
        return body.OrganizationId;
    }

    public async Task InviteUserAsync(Guid organizationId, string email, string roleName)
    {
        await SendAsync(HttpMethod.Post, "api/user/invite", new
        {
            email,
            organizationId,
            roleNames = new[] { roleName },
            clientId = configuration["AuthServer:WebClientId"]
        });
    }

    public async Task<List<OrganizationDomain>> GetDomainsAsync(Guid organizationId)
    {
        var response = await SendAsync(HttpMethod.Get, $"api/organization/{organizationId}/domain");
        return await response.Content.ReadFromJsonAsync<List<OrganizationDomain>>() ?? [];
    }

    public Task AddDomainAsync(Guid organizationId, string name) =>
        SendAsync(HttpMethod.Post, $"api/organization/{organizationId}/domain", new { name });

    // Fails with the auth server's message if the TXT record is not in the domain's DNS yet.
    public Task VerifyDomainAsync(Guid organizationId, Guid domainId) =>
        SendAsync(HttpMethod.Post, $"api/organization/{organizationId}/domain/{domainId}/verify");

    public Task DeleteDomainAsync(Guid organizationId, Guid domainId) =>
        SendAsync(HttpMethod.Delete, $"api/organization/{organizationId}/domain/{domainId}");

    // Exchanges the user's refresh token for tokens of another organization. Uses the web client (the one that
    // signs in users), not the backend client. Returns null if the auth server refuses.
    public async Task<OrganizationTokens?> SwitchOrganizationAsync(string refreshToken, Guid organizationId)
    {
        var response = await http.PostAsync("connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = configuration["AuthServer:WebClientId"]!,
            ["client_secret"] = configuration["AuthServer:WebClientSecret"]!,
            ["refresh_token"] = refreshToken,
            ["organization"] = organizationId.ToString()
        }));

        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<OrganizationTokens>();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, object? body = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await GetAccessTokenAsync());

        var response = await http.SendAsync(request);
        if (response.IsSuccessStatusCode)
            return response;

        // Shows the auth server's error message.
        var text = await response.Content.ReadAsStringAsync();
        throw new AuthServerApiException(ReadErrorMessage(text) ?? $"{(int)response.StatusCode} {text}");
    }

    // Gets a new token for each call.
    private async Task<string> GetAccessTokenAsync()
    {
        var response = await http.PostAsync("connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = configuration["AuthServer:ApiClientId"]!,
            ["client_secret"] = configuration["AuthServer:ApiClientSecret"]!,
            ["scope"] = "auth_server:api"
        }));

        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new AuthServerApiException($"Tokenin haku epäonnistui: {text}");

        using var json = JsonDocument.Parse(text);
        return json.RootElement.GetProperty("access_token").GetString()!;
    }

    private static string? ReadErrorMessage(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text);
            var messages = json.RootElement.GetProperty("errors").EnumerateArray()
                .Select(e => e.GetProperty("messageFi").GetString());
            return string.Join(" ", messages);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private record OrganizationCreateResponse(Guid OrganizationId, Guid UserId, string Slug);
}

public class AuthServerApiException(string message) : Exception(message);

// The token endpoint's answer.
public record OrganizationTokens(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("id_token")] string IdToken,
    [property: JsonPropertyName("refresh_token")] string RefreshToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn);

// A domain of the organization in the auth server.
public record OrganizationDomain(Guid Id, string Name, string TxtRecord, DateTimeOffset? VerifiedAt);
