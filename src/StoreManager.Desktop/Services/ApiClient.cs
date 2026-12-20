using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StoreManager.Desktop.Services;

public sealed class ApiException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
    public bool IsUnauthorized => Status == HttpStatusCode.Unauthorized;
}

/// <summary>Exceção lançada quando a API não responde (sem internet ou servidor fora do ar).</summary>
public sealed class OfflineException(Exception inner) : Exception("Sem conexão com o servidor.", inner);

public sealed class ApiClient
{
    public static readonly JsonSerializerOptions JsonOptions = CreateOptions();

    private readonly HttpClient _http;
    private readonly LocalSettingsStore _settings;

    public ApiClient(HttpClient http, LocalSettingsStore settings)
    {
        _http = http;
        _settings = settings;
        _http.Timeout = TimeSpan.FromSeconds(20);
    }

    public string? Token { get; set; }

    /// <summary>Disparado quando a conectividade muda (true = online).</summary>
    public event Action<bool>? ConnectivityChanged;
    public bool IsOnline { get; private set; } = true;

    private static JsonSerializerOptions CreateOptions()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new JsonStringEnumConverter());
        o.Converters.Add(new LocalDateTimeOffsetConverter());
        return o;
    }

    /// <summary>A API manda horários em UTC; a tela mostra no horário deste computador.</summary>
    private sealed class LocalDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.GetDateTimeOffset().ToLocalTime();

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value);
    }

    public Task<T> GetAsync<T>(string path, CancellationToken ct = default) => SendAsync<T>(HttpMethod.Get, path, null, ct);
    public Task<T> PostAsync<T>(string path, object? body = null, CancellationToken ct = default) => SendAsync<T>(HttpMethod.Post, path, body, ct);
    public Task<T> PutAsync<T>(string path, object body, CancellationToken ct = default) => SendAsync<T>(HttpMethod.Put, path, body, ct);
    public Task<T> PatchAsync<T>(string path, object body, CancellationToken ct = default) => SendAsync<T>(HttpMethod.Patch, path, body, ct);
    public Task<T> DeleteAsync<T>(string path, CancellationToken ct = default) => SendAsync<T>(HttpMethod.Delete, path, null, ct);

    public async Task SendAsync(HttpMethod method, string path, object? body = null, CancellationToken ct = default)
    {
        using var response = await RawAsync(method, path, body, ct);
    }

    /// <summary>GET que devolve null quando a API responde 204 (ex.: nenhum caixa aberto).</summary>
    public async Task<T?> GetOrDefaultAsync<T>(string path, CancellationToken ct = default) where T : class
    {
        using var response = await RawAsync(HttpMethod.Get, path, null, ct);
        if (response.StatusCode == HttpStatusCode.NoContent) return null;
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var response = await RawAsync(method, path, body, ct);
        if (response.StatusCode == HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0)
            return default!;
        return (await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct))!;
    }

    private async Task<HttpResponseMessage> RawAsync(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        var baseUrl = _settings.Current.ApiBaseUrl.TrimEnd('/');
        using var request = new HttpRequestMessage(method, baseUrl + path);
        if (Token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType(), options: JsonOptions);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            SetOnline(false);
            throw new OfflineException(ex);
        }

        SetOnline(true);
        if (response.IsSuccessStatusCode) return response;

        var message = await ReadErrorAsync(response, ct);
        response.Dispose();
        throw new ApiException(message, response.StatusCode);
    }

    private void SetOnline(bool online)
    {
        if (IsOnline == online) return;
        IsOnline = online;
        ConnectivityChanged?.Invoke(online);
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(JsonOptions, ct);
            if (problem.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                return detail.GetString()!;
            if (problem.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
                return title.GetString()!;
        }
        catch
        {
            // corpo não é JSON
        }
        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Sessão expirada. Entre novamente.",
            HttpStatusCode.Forbidden => "Seu usuário não tem permissão para esta ação.",
            HttpStatusCode.NotFound => "Registro não encontrado.",
            _ => $"Erro do servidor ({(int)response.StatusCode})."
        };
    }
}
