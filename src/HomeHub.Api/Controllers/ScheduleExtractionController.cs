using HomeHub.Api.Dtos;
using HomeHub.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace HomeHub.Api.Controllers;

[ApiController]
[Route("api/ai/schedule-extraction")]
public sealed class ScheduleExtractionController(ScheduleExtractionService service) : ControllerBase
{
    private const int MaxImageBytes = 10 * 1024 * 1024;
    private const int MaxRequestBytes = MaxImageBytes + 64 * 1024;

    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [ProducesResponseType<ScheduleExtractionDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Extract([FromForm] IFormFile image, CancellationToken cancellationToken)
    {
        if (image.Length == 0)
            return Problem(statusCode: 400, title: "이미지 파일이 비어 있습니다.");
        if (image.Length > MaxImageBytes)
            return Problem(statusCode: 413, title: "이미지는 10 MiB까지 업로드할 수 있습니다.");

        using var buffer = new MemoryStream((int)image.Length);
        await image.CopyToAsync(buffer, cancellationToken);
        var mediaType = DetectType(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
        if (mediaType is null || !string.Equals(mediaType, image.ContentType, StringComparison.OrdinalIgnoreCase))
            return Problem(statusCode: 415, title: "PNG, JPEG 또는 WebP 이미지가 필요합니다.");

        try
        {
            var base64 = Convert.ToBase64String(buffer.GetBuffer(), 0, (int)buffer.Length);
            return Ok(await service.AnalyzeAsync($"data:{mediaType};base64,{base64}", cancellationToken));
        }
        catch (OpenAiResponseException ex)
        {
            return Problem(statusCode: ex.Status, title: "이미지 분석 서비스에서 처리할 수 없습니다.",
                extensions: new Dictionary<string, object?> { ["code"] = ex.Code });
        }
    }

    private static string? DetectType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 33 && bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
            bytes[12..16].SequenceEqual("IHDR"u8) && bytes[^8..^4].SequenceEqual("IEND"u8))
            return "image/png";
        if (bytes.Length >= 11 && bytes.StartsWith(new byte[] { 255, 216, 255 }) &&
            bytes.EndsWith(new byte[] { 255, 217 }))
            return "image/jpeg";
        if (bytes.Length >= 20 && bytes.StartsWith("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8) &&
            System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..8]) == bytes.Length - 8 &&
            (bytes[12..16].SequenceEqual("VP8 "u8) || bytes[12..16].SequenceEqual("VP8L"u8) ||
                (bytes[12..16].SequenceEqual("VP8X"u8) && bytes.Length >= 30 && (bytes[20] & 2) == 0)))
            return "image/webp";

        return null;
    }
}
