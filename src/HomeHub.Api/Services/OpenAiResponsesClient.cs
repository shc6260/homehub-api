using System.Net.Http.Headers;
using System.Text.Json;

namespace HomeHub.Api.Services;

public sealed class OpenAiResponseException(string code, int status) : Exception(code)
{
    public string Code { get; } = code;
    public int Status { get; } = status;
}

public sealed class OpenAiResponsesClient(HttpClient http, IConfiguration configuration)
{
    public async Task<string> AnalyzeImageAsync(string prompt, string imageUrl, string schemaName,
        JsonElement schema, CancellationToken cancellationToken)
    {
        var key = configuration["OpenAI:ApiKey"];
        if (string.IsNullOrEmpty(key) || key.Any(char.IsWhiteSpace))
            throw new OpenAiResponseException("OPENAI_NOT_CONFIGURED", 503);

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.openai.com/v1/responses");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        request.Content = JsonContent.Create(new
        {
            model = configuration["OpenAI:Model"] ?? "gpt-5.4-mini",
            store = false,
            instructions = prompt,
            input = new[] { new { role = "user", content = new[] { new { type = "input_image", image_url = imageUrl, detail = "high" } } } },
            text = new { format = new { type = "json_schema", name = schemaName, strict = true, schema } }
        });

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new OpenAiResponseException("OPENAI_HTTP_ERROR", 502);

            using var document = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
            var root = document.RootElement;
            if (root.GetProperty("status").GetString() != "completed")
                throw new OpenAiResponseException("OPENAI_INCOMPLETE", 502);

            var output = new List<string>();
            foreach (var item in root.GetProperty("output").EnumerateArray())
            {
                if (item.GetProperty("type").GetString() != "message")
                    continue;

                foreach (var part in item.GetProperty("content").EnumerateArray())
                {
                    switch (part.GetProperty("type").GetString())
                    {
                        case "refusal":
                            throw new OpenAiResponseException("OPENAI_REFUSAL", 502);
                        case "output_text":
                            output.Add(part.GetProperty("text").GetString() ?? "");
                            break;
                    }
                }
            }

            return output.Count == 1 && !string.IsNullOrWhiteSpace(output[0])
                ? output[0]
                : throw new OpenAiResponseException("OPENAI_INVALID_RESPONSE", 502);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new OpenAiResponseException("OPENAI_TIMEOUT", 504);
        }
        catch (HttpRequestException)
        {
            throw new OpenAiResponseException("OPENAI_HTTP_ERROR", 502);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new OpenAiResponseException("OPENAI_INVALID_RESPONSE", 502);
        }
    }
}
