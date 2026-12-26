using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpeakUp.Ai;

public sealed class OllamaClient(HttpClient http, IConfiguration configuration, ILogger<OllamaClient> logger,
    OllamaModelLoader? loader = null)
{
    private static readonly JsonSerializerOptions InputJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly JsonSerializerOptions OutputJson = new(JsonSerializerDefaults.Web);

    public string Model { get; } = configuration["Ollama:Model"] is { Length: > 0 } model
        ? model.Trim() : "qwen3.5:9b-q4_K_M";
    public string? InterviewModel { get; } = configuration["Ollama:InterviewModel"]?.Trim();
    public string? CoachModel { get; } = configuration["Ollama:CoachModel"]?.Trim();
    public string EvaluationModel => string.IsNullOrWhiteSpace(configuration["Ollama:EvaluationModel"])
        ? Model : configuration["Ollama:EvaluationModel"]!.Trim();
    public string QuizModel => configuration["Ollama:QuizModel"]?.Trim() is { Length: > 0 } quizModel
        ? quizModel : InterviewModel is { Length: > 0 } fastModel ? fastModel : EvaluationModel;
    private readonly string? fallbackModel = configuration["Ollama:FallbackModel"]?.Trim();

    public async Task<(T Output, string Model)?> Generate<T>(JsonElement schema, string instructions, object input, CancellationToken token,
        int outputBudget = 640, int timeoutSeconds = 25, string? preferredModel = null, Func<string, Task>? onProgress = null, double temperature = 0.1)
        where T : class
    {
        if (token.IsCancellationRequested) return null;
        var primaryModel = string.IsNullOrWhiteSpace(preferredModel) ? Model : preferredModel;
        var fallback = string.Equals(primaryModel, fallbackModel, StringComparison.OrdinalIgnoreCase) ? Model : fallbackModel;
        if (!IsLocal(primaryModel))
        {
            logger.LogWarning("SpeakUp requires a locally installed Ollama text model.");
            return null;
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        var activeModel = primaryModel;
        try
        {
            var inputText = JsonSerializer.Serialize(input, InputJson);
            var inputBytes = Encoding.UTF8.GetByteCount(inputText) + Encoding.UTF8.GetByteCount(instructions);
            var estimatedTokens = (int)Math.Ceiling(inputBytes / 2.5) + outputBudget + 384;
            var context = estimatedTokens switch
            {
                <= 8192 => 8192,
                <= 12288 => 12288,
                <= 16384 => 16384,
                _ => 24576
            };
            // Loading the model does not count against the time allowed for the answer.
            if (loader is not null) await loader.Ready(primaryModel, context, token);
            deadline.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
            var messages = new[]
            {
                new { role = "system", content = instructions },
                new { role = "user", content = inputText }
            };
            async Task<HttpResponseMessage> Send(string model)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "api/chat")
                {
                    Content = JsonContent.Create(new
                    {
                        model, messages, format = schema, stream = onProgress is not null, think = false, keep_alive = "10m",
                        options = new { temperature, num_ctx = context, num_predict = outputBudget }
                    })
                };
                return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            }

            using var primary = await Send(primaryModel);
            if (primary.StatusCode == HttpStatusCode.NotFound && IsLocal(fallback) &&
                !string.Equals(fallback, primaryModel, StringComparison.OrdinalIgnoreCase))
            {
                activeModel = fallback!;
                using var backup = await Send(activeModel);
                return await Read<T>(backup, activeModel, deadline.Token, onProgress);
            }
            return await Read<T>(primary, primaryModel, deadline.Token, onProgress);
        }
        catch (OperationCanceledException)
        {
            if (!token.IsCancellationRequested)
            {
                if (deadline.IsCancellationRequested)
                    logger.LogWarning("Ollama model {Model} exceeded the {TimeoutSeconds}-second request budget.", activeModel, timeoutSeconds);
                else
                    logger.LogWarning("The HTTP connection to Ollama ended before {Model} returned a response.", activeModel);
            }
        }
        catch (HttpRequestException error)
        {
            logger.LogWarning("Could not reach Ollama for {Model} ({RequestError}, HTTP {Status}).",
                activeModel, error.HttpRequestError, error.StatusCode);
        }
        catch (Exception error) when (error is IOException or JsonException or NotSupportedException)
        {
            logger.LogWarning("Could not read the Ollama response for {Model} ({ErrorType}).", activeModel, error.GetType().Name);
        }
        return null;
    }

    private async Task<(T Output, string Model)?> Read<T>(HttpResponseMessage response, string model, CancellationToken token,
        Func<string, Task>? onProgress)
        where T : class
    {
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Ollama returned HTTP {Status} for {Model}.", (int)response.StatusCode, model);
            return null;
        }

        if (onProgress is not null) return await ReadStream<T>(response, model, token, onProgress);
        var reply = await response.Content.ReadFromJsonAsync<ChatReply>(OutputJson, token);
        if (reply is not { Done: true, DoneReason: "stop", Message.Content: { Length: > 0 } content })
        {
            logger.LogWarning("Ollama returned an incomplete response for {Model} ({DoneReason}).", model, reply?.DoneReason);
            return null;
        }
        return JsonSerializer.Deserialize<T>(content, OutputJson) is { } output ? (output, model) : null;
    }

    private async Task<(T Output, string Model)?> ReadStream<T>(HttpResponseMessage response, string model, CancellationToken token,
        Func<string, Task> onProgress) where T : class
    {
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(token));
        var output = new StringBuilder();
        while (await reader.ReadLineAsync(token) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var reply = JsonSerializer.Deserialize<ChatReply>(line, OutputJson);
            if (reply?.Message?.Content is { Length: > 0 } fragment)
            {
                output.Append(fragment);
                if (output.Length > 64_000) return null;
                await onProgress(output.ToString());
            }
            if (reply?.Done != true) continue;
            if (reply.DoneReason == "stop" && output.Length > 0)
                return JsonSerializer.Deserialize<T>(output.ToString(), OutputJson) is { } result ? (result, model) : null;
            logger.LogWarning("Ollama returned an incomplete response for {Model} ({DoneReason}).", model, reply.DoneReason);
            return null;
        }
        return null;
    }

    private static bool IsLocal(string? model) =>
        model is { Length: > 0 and <= 90 } && !model.Contains("cloud", StringComparison.OrdinalIgnoreCase);

    private sealed record ChatReply(bool Done, [property: JsonPropertyName("done_reason")] string? DoneReason,
        ChatMessage? Message);
    private sealed record ChatMessage(string? Content);
}
