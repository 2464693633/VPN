using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProxyManager.Core.Models;
using ProxyManager.Core.Services;

namespace ProxyManager.SingBoxClient;

public sealed class SingBoxApiClient : ISingBoxApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    private readonly ISettingsService _settingsService;
    private readonly HttpClient _httpClient;

    public SingBoxApiClient(ISettingsService settingsService, HttpClient? httpClient = null)
    {
        _settingsService = settingsService;
        _httpClient = httpClient ?? new HttpClient();
    }

    public async Task<string> GetVersionAsync(CancellationToken ct = default)
    {
        using var response = await SendAsync(HttpMethod.Get, "/version", ct);
        return await response.Content.ReadAsStringAsync(ct);
    }

    public async Task<ConnectionsResponse> GetConnectionsAsync(CancellationToken ct = default)
    {
        using var response = await SendAsync(HttpMethod.Get, "/connections", ct);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await JsonSerializer.DeserializeAsync<ConnectionsResponse>(stream, JsonOptions, ct) ?? new ConnectionsResponse();
    }

    public async Task CloseAllConnectionsAsync(CancellationToken ct = default)
    {
        using var response = await SendAsync(HttpMethod.Delete, "/connections", ct);
    }

    public async IAsyncEnumerable<TrafficInfo> StreamTrafficAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        using var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Authorization", $"Bearer {_settingsService.Current.ClashApiSecret}");
        await ws.ConnectAsync(new Uri($"ws://{ControllerAddress()}/traffic"), ct);

        var buffer = new byte[4096];
        while (!ct.IsCancellationRequested && ws.State == WebSocketState.Open)
        {
            var builder = new StringBuilder();
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, ct);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    yield break;
                }

                builder.Append(Encoding.UTF8.GetString(buffer.AsSpan(0, result.Count)));
            }
            while (!result.EndOfMessage);

            var traffic = JsonSerializer.Deserialize<TrafficInfo>(builder.ToString(), JsonOptions);
            if (traffic is not null)
            {
                traffic.Timestamp = DateTimeOffset.Now;
                yield return traffic;
            }
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, $"http://{ControllerAddress()}{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settingsService.Current.ClashApiSecret);
        var response = await _httpClient.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return response;
    }

    private string ControllerAddress()
    {
        return _settingsService.Current.SingBoxApiAddress.StartsWith("127.0.0.1:", StringComparison.Ordinal)
            ? _settingsService.Current.SingBoxApiAddress
            : "127.0.0.1:9090";
    }
}
