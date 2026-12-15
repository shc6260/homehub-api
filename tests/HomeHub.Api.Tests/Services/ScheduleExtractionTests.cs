using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HomeHub.Api.Dtos;
using HomeHub.Api.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HomeHub.Api.Tests.Services;

public sealed class ScheduleExtractionTests
{
    private const string Success = """
        {"status":"SUCCESS","errorCode":null,"errorMessage":null,"warnings":[],
         "schedules":[{"month":2,"day":29,"dayOfWeek":"Thursday","startTime":"22:30",
         "endTime":"06:00","attendanceCode":"P-1","workStatus":"WORK"}]}
        """;

    [Theory]
    [InlineData("image/png", HttpStatusCode.OK)]
    [InlineData("image/jpeg", HttpStatusCode.UnsupportedMediaType)]
    public async Task UploadEndpointValidatesMultipartImage(string contentType, HttpStatusCode expectedStatus)
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ConnectionStrings:HomeHub"] = "Host=localhost;Database=unused",
                    ["OpenAI:ApiKey"] = "test-key"
                }));
            builder.ConfigureServices(services =>
            {
                services.AddHttpClient<OpenAiResponsesClient>()
                    .ConfigurePrimaryHttpMessageHandler(() => new FakeHandler(Completed("output_text", Success)));
            });
        });

        using var client = factory.CreateClient();
        using var form = new MultipartFormDataContent();
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aI1YAAAAASUVORK5CYII=");
        using var image = new ByteArrayContent(png);
        image.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(image, "image", "schedule.png");

        using var response = await client.PostAsync("/api/ai/schedule-extraction", form);
        Assert.Equal(expectedStatus, response.StatusCode);
        if (expectedStatus == HttpStatusCode.OK)
        {
            var body = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("SUCCESS", body.GetProperty("status").GetString());
            Assert.Equal("Thursday", body.GetProperty("schedules")[0].GetProperty("dayOfWeek").GetString());
        }
    }

    [Fact]
    public async Task SendsStrictSchemaAndDeserializesWork()
    {
        var handler = new FakeHandler(Completed("output_text", Success));
        var result = await AnalyzeAsync(handler);
        var row = Assert.Single(result.Schedules);
        Assert.Equal(ExtractionStatus.SUCCESS, result.Status);
        Assert.Equal(DayOfWeek.Thursday, row.DayOfWeek);
        Assert.Equal("P-1", row.AttendanceCode);
        Assert.Equal("SUCCESS", JsonSerializer.SerializeToElement(result, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            .GetProperty("status").GetString());

        using var document = JsonDocument.Parse(handler.RequestBody!);
        var request = document.RootElement;
        Assert.False(request.GetProperty("store").GetBoolean());
        Assert.Equal("gpt-5.4-mini", request.GetProperty("model").GetString());
        var format = request.GetProperty("text").GetProperty("format");
        Assert.True(format.GetProperty("strict").GetBoolean());
        var schema = format.GetProperty("schema");
        Assert.Equal(5, schema.GetProperty("required").GetArrayLength());
        Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        var properties = schema.GetProperty("properties");
        Assert.Equal("object", schema.GetProperty("type").GetString());
        var errorCode = properties.GetProperty("errorCode");
        Assert.Contains(errorCode.GetProperty("enum").EnumerateArray(), value => value.ValueKind == JsonValueKind.Null);
        Assert.Contains(errorCode.GetProperty("type").EnumerateArray(), value => value.GetString() == "null");
        Assert.Equal("string", properties.GetProperty("warnings").GetProperty("items").GetProperty("type").GetString());
        var rowSchema = properties.GetProperty("schedules").GetProperty("items");
        Assert.Equal("object", rowSchema.GetProperty("type").GetString());
        Assert.Equal(7, rowSchema.GetProperty("required").GetArrayLength());
        Assert.False(rowSchema.GetProperty("additionalProperties").GetBoolean());
        Assert.Contains("\"Monday\"", rowSchema.GetProperty("properties").GetProperty("dayOfWeek").GetRawText());
    }

    [Fact]
    public async Task DistinguishesFailedAndPartialAnalysis()
    {
        var failed = await AnalyzeAsync(new FakeHandler(Completed("output_text", """
            {"status":"FAILED","errorCode":"INVALID_DOCUMENT","errorMessage":"근무표가 아닙니다.","warnings":[],"schedules":[]}
            """)));
        Assert.Equal(ExtractionStatus.FAILED, failed.Status);
        Assert.Equal(ExtractionError.INVALID_DOCUMENT, failed.ErrorCode);

        var partial = Success.Replace("\"SUCCESS\"", "\"PARTIAL\"").Replace("\"errorCode\":null", "\"errorCode\":\"MISSING_INFORMATION\"")
            .Replace("\"errorMessage\":null", "\"errorMessage\":\"종료 시간을 읽을 수 없습니다.\"")
            .Replace("\"06:00\"", "null").Replace("\"WORK\"", "\"UNCERTAIN\"");
        var result = await AnalyzeAsync(new FakeHandler(Completed("output_text", partial)));
        Assert.Equal(ExtractionStatus.PARTIAL, result.Status);
        Assert.Equal(WorkStatus.UNCERTAIN, Assert.Single(result.Schedules).WorkStatus);
    }

    [Theory]
    [InlineData("HTTP", "OPENAI_HTTP_ERROR", 502)]
    [InlineData("timeout", "OPENAI_TIMEOUT", 504)]
    [InlineData("refusal", "OPENAI_REFUSAL", 502)]
    [InlineData("incomplete", "OPENAI_INCOMPLETE", 502)]
    [InlineData("malformed", "OPENAI_INVALID_RESPONSE", 502)]
    [InlineData("bad date", "OPENAI_INVALID_RESPONSE", 502)]
    [InlineData("bad time", "OPENAI_INVALID_RESPONSE", 502)]
    [InlineData("inconsistent", "OPENAI_INVALID_RESPONSE", 502)]
    public async Task HandlesExternalErrors(string scenario, string code, int status)
    {
        var handler = scenario switch
        {
            "HTTP" => new FakeHandler("external error", HttpStatusCode.TooManyRequests),
            "refusal" => new FakeHandler(Completed("refusal", "external refusal")),
            "incomplete" => new FakeHandler("""{"status":"incomplete"}"""),
            "malformed" => new FakeHandler(Completed("output_text", "{}")),
            "bad date" => new FakeHandler(Completed("output_text", Success.Replace("29", "30"))),
            "bad time" => new FakeHandler(Completed("output_text", Success.Replace("22:30", "24:30"))),
            "inconsistent" => new FakeHandler(Completed("output_text", Success.Replace("\"WORK\"", "\"OFF\""))),
            _ => new FakeHandler(null)
        };

        var error = await Assert.ThrowsAsync<OpenAiResponseException>(() => AnalyzeAsync(handler));
        Assert.Equal(code, error.Code);
        Assert.Equal(status, error.Status);
    }

    private static async Task<ScheduleExtractionDto> AnalyzeAsync(FakeHandler handler)
    {
        using var http = new HttpClient(handler);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["OpenAI:ApiKey"] = "test-key" }).Build();
        var environment = new TestEnvironment { ContentRootPath = AppContext.BaseDirectory };
        var service = new ScheduleExtractionService(new OpenAiResponsesClient(http, configuration), environment);
        return await service.AnalyzeAsync("data:image/png;base64,AAAA", CancellationToken.None);
    }

    private static string Completed(string type, string text) => JsonSerializer.Serialize(new
    {
        status = "completed",
        output = new[] { new { type = "message", content = new[] { new { type, text } } } }
    });

    private sealed class FakeHandler(string? body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public string? RequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (body is null)
                throw new TaskCanceledException();
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    private sealed class TestEnvironment : IWebHostEnvironment
    {
        public string ContentRootPath { get; set; } = "";
        public string WebRootPath { get; set; } = "";
        public string ApplicationName { get; set; } = "";
        public string EnvironmentName { get; set; } = "";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!;
    }
}
