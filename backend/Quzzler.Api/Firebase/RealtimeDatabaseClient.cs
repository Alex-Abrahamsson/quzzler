using System.Net.Http.Json;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Options;

namespace Quzzler.Api.Firebase;

public sealed class RealtimeDatabaseClient
{
    private static readonly string[] Scopes =
    [
        "https://www.googleapis.com/auth/firebase.database",
        "https://www.googleapis.com/auth/userinfo.email",
    ];

    private readonly HttpClient _http;
    private readonly GoogleCredential _credential;
    private readonly string _databaseUrl;

    public RealtimeDatabaseClient(HttpClient http, IOptions<FirebaseOptions> options)
    {
        var settings = options.Value;

        if (string.IsNullOrWhiteSpace(settings.DatabaseUrl))
        {
            throw new InvalidOperationException("Firebase:DatabaseUrl is not configured.");
        }

        _http = http;
        _databaseUrl = settings.DatabaseUrl.TrimEnd('/');
        _credential = LoadCredential(settings).CreateScoped(Scopes);
    }

    public async Task SetAsync<T>(string path, T value, CancellationToken ct = default)
    {
        using var request = await CreateRequestAsync(HttpMethod.Put, path, ct);
        request.Content = JsonContent.Create(value);
        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task<T?> GetAsync<T>(string path, CancellationToken ct = default)
    {
        using var request = await CreateRequestAsync(HttpMethod.Get, path, ct);
        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(ct);
    }

    public async Task UpdateAsync(string path, IReadOnlyDictionary<string, object?> updates, CancellationToken ct = default)
    {
        using var request = await CreateRequestAsync(HttpMethod.Patch, path, ct);
        request.Content = JsonContent.Create(updates);
        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteAsync(string path, CancellationToken ct = default)
    {
        using var request = await CreateRequestAsync(HttpMethod.Delete, path, ct);
        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
    }

    private async Task<HttpRequestMessage> CreateRequestAsync(HttpMethod method, string path, CancellationToken ct)
    {
        var token = await ((ITokenAccess)_credential).GetAccessTokenForRequestAsync(cancellationToken: ct);
        var request = new HttpRequestMessage(method, $"{_databaseUrl}/{path.Trim('/')}.json");
        request.Headers.Authorization = new("Bearer", token);
        return request;
    }

    private static GoogleCredential LoadCredential(FirebaseOptions settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.CredentialsJson))
        {
            return GoogleCredential.FromJson(settings.CredentialsJson);
        }

        if (!string.IsNullOrWhiteSpace(settings.CredentialsPath))
        {
            return GoogleCredential.FromFile(settings.CredentialsPath);
        }

        throw new InvalidOperationException(
            "Configure Firebase:CredentialsPath (local) or Firebase:CredentialsJson (Azure).");
    }
}
