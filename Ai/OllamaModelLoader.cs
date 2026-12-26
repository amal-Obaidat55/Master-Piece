using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;

namespace SpeakUp.Ai;

// Loads a local model before a request starts its own time limit. Ollama stops loading when the waiting request is
// dropped, so the load runs on its own: if a caller gives up, the model still finishes and the next request finds it ready.
public sealed class OllamaModelLoader(HttpClient http, ILogger<OllamaModelLoader> logger)
{
    private static readonly TimeSpan LoadLimit = TimeSpan.FromMinutes(3);
    private readonly ConcurrentDictionary<(string Model, int Context), Lazy<Task>> loading = new();

    // Returns when the model is ready, could not be loaded, or the caller stopped waiting. It never throws.
    public async Task Ready(string model, int context, CancellationToken token)
    {
        try
        {
            if (await IsLoaded(model, context, token)) return;
            var key = (model, context);
            await loading.GetOrAdd(key, _ => new Lazy<Task>(() => Load(key))).Value.WaitAsync(token);
        }
        catch (OperationCanceledException) { }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException) { }
    }

    private async Task<bool> IsLoaded(string model, int context, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(5));
        var running = await http.GetFromJsonAsync<Running>("api/ps", limit.Token);
        return running?.Models?.Any(item => item.Context_length == context &&
            string.Equals(item.Name, model, StringComparison.OrdinalIgnoreCase)) == true;
    }

    private async Task Load((string Model, int Context) key)
    {
        try
        {
            using var limit = new CancellationTokenSource(LoadLimit);
            using var response = await http.PostAsJsonAsync("api/generate",
                new { model = key.Model, stream = false, keep_alive = "10m", options = new { num_ctx = key.Context } }, limit.Token);
            if (!response.IsSuccessStatusCode)
                logger.LogWarning("Ollama could not load {Model} (HTTP {Status}).", key.Model, (int)response.StatusCode);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException)
        {
            logger.LogWarning("Ollama did not finish loading {Model} ({ErrorType}).", key.Model, error.GetType().Name);
        }
        finally { loading.TryRemove(key, out _); }
    }

    private sealed record Running(RunningModel[]? Models);
    private sealed record RunningModel(string? Name, int Context_length);
}
