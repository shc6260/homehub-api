using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using HomeHub.Api.Dtos;

namespace HomeHub.Api.Services;

public sealed class ScheduleExtractionService(OpenAiResponsesClient client, IWebHostEnvironment environment)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        NumberHandling = JsonNumberHandling.Strict,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    private static readonly JsonElement Schema = JsonSerializer.SerializeToElement(
        Json.GetJsonSchemaAsNode(typeof(ScheduleExtractionDto), new JsonSchemaExporterOptions
        {
            TreatNullObliviousAsNonNullable = true,
            TransformSchemaNode = (_, schema) =>
            {
                if (schema is JsonObject definition && definition["enum"] is JsonArray values)
                    definition["type"] = values.Any(value => value is null)
                        ? new JsonArray("string", "null")
                        : JsonValue.Create("string");

                return schema;
            }
        }));

    public async Task<ScheduleExtractionDto> AnalyzeAsync(string imageUrl, CancellationToken cancellationToken)
    {
        var prompt = await File.ReadAllTextAsync(
            Path.Combine(environment.ContentRootPath, "Prompts", "ScheduleExtraction.txt"), cancellationToken);
        var content = await client.AnalyzeImageAsync(prompt, imageUrl, "schedule_extraction", Schema, cancellationToken);

        try
        {
            var result = JsonSerializer.Deserialize<ScheduleExtractionDto>(content, Json);
            if (result is null || !IsValid(result))
                throw new JsonException();
            return result;
        }
        catch (JsonException)
        {
            throw new OpenAiResponseException("OPENAI_INVALID_RESPONSE", 502);
        }
    }

    private static bool IsValid(ScheduleExtractionDto result)
    {
        if (result.Warnings.Any(warning => warning is null))
            return false;

        if (result.Status == ExtractionStatus.SUCCESS)
        {
            if (result.ErrorCode is not null || result.ErrorMessage is not null)
                return false;
        }
        else if (result.ErrorCode is null || string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            return false;
        }

        if (result.Status == ExtractionStatus.FAILED)
            return result.Schedules.Length == 0;

        var dates = new HashSet<(int, int)>();
        return result.Schedules.Length > 0 && result.Schedules.All(row =>
            row is not null &&
            row.Month is >= 1 and <= 12 && row.Day >= 1 && row.Day <= DateTime.DaysInMonth(2000, row.Month) &&
            dates.Add((row.Month, row.Day)) &&
            (row.StartTime is null || TryParseTime(row.StartTime, out _)) &&
            (row.EndTime is null || TryParseTime(row.EndTime, out _)) &&
            (row.WorkStatus switch
            {
                WorkStatus.WORK => row.StartTime is not null && row.EndTime is not null && row.StartTime != row.EndTime,
                WorkStatus.OFF => row.StartTime is null && row.EndTime is null,
                WorkStatus.UNCERTAIN => result.Status == ExtractionStatus.PARTIAL,
                _ => false
            }));
    }

    internal static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
