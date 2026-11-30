using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using DoggoDex.Shared.Profiles;

namespace DoggoDex.Web.Services;

public sealed class DoggoDexApiClient(HttpClient http)
{
    public async Task<OwnerResponse?> GetOwnerByIdAsync(Guid id, CancellationToken ct = default)
    {
        var response = await http.GetAsync($"api/owners/{id}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<OwnerResponse>(ct);
    }

    public async Task<OwnerResponse?> GetMyOwnerProfileAsync(string? bearerToken, CancellationToken ct = default)
    {
        using var request = CreateRequest(HttpMethod.Get, "api/owners/me", bearerToken);
        var response = await http.SendAsync(request, ct);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<OwnerResponse>(ct);
    }

    public async Task<DogResponse?> GetDogByIdAsync(Guid id, CancellationToken ct = default)
    {
        var response = await http.GetAsync($"api/dogs/{id}", ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<DogResponse>(ct);
    }

    public async Task<List<DogResponse>> GetDogsAsync(Guid? ownerId = null, CancellationToken ct = default)
    {
        var url = ownerId.HasValue ? $"api/dogs?ownerId={ownerId.Value}" : "api/dogs";
        return await http.GetFromJsonAsync<List<DogResponse>>(url, ct) ?? [];
    }

    public async Task<DogResponse> CreateDogAsync(DogUpsertRequest request, string? bearerToken, CancellationToken ct = default)
    {
        using var httpRequest = CreateRequest(HttpMethod.Post, "api/dogs", bearerToken);
        httpRequest.Content = JsonContent.Create(request);
        var response = await http.SendAsync(httpRequest, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DogResponse>(ct))!;
    }

    public async Task<DogResponse> UpdateDogAsync(Guid id, DogUpsertRequest request, string? bearerToken, CancellationToken ct = default)
    {
        using var httpRequest = CreateRequest(HttpMethod.Put, $"api/dogs/{id}", bearerToken);
        httpRequest.Content = JsonContent.Create(request);
        var response = await http.SendAsync(httpRequest, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<DogResponse>(ct))!;
    }

    public async Task DeleteDogAsync(Guid id, string? bearerToken, CancellationToken ct = default)
    {
        using var httpRequest = CreateRequest(HttpMethod.Delete, $"api/dogs/{id}", bearerToken);
        var response = await http.SendAsync(httpRequest, ct);
        response.EnsureSuccessStatusCode();
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, string relativeUrl, string? bearerToken)
    {
        var req = new HttpRequestMessage(method, relativeUrl);
        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }
        return req;
    }
}