using System.Xml;
using ExcelDataReader.Exceptions;
using Microsoft.AspNetCore.Http.Features;

namespace UserDirectory.Excel;

internal static class ExcelAnalysisEndpoint
{
    private const long MaxFileBytes = 10 * 1024 * 1024;
    private const long MaxRequestBytes = MaxFileBytes + 64 * 1024;
    private const int MaxQuestionLength = 300;

    public static async Task<IResult> Analyze(HttpContext context, ExcelAnalysisClient ai, CancellationToken ct)
    {
        var request = context.Request;
        context.Response.Headers.CacheControl = "no-store";
        if (request.ContentType is null || !request.HasFormContentType ||
            !request.ContentType.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase))
            return Error(400, "请选择一个 Excel 文件。");

        if (request.ContentLength > MaxRequestBytes)
            return FileTooLarge();

        var sizeLimit = context.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (sizeLimit is { IsReadOnly: false })
            sizeLimit.MaxRequestBodySize = MaxRequestBytes;

        IFormCollection form;
        try
        {
            var formFeature = new FormFeature(request, new FormOptions { MultipartBodyLengthLimit = MaxRequestBytes });
            form = await formFeature.ReadFormAsync(ct);
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return FileTooLarge();
        }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
        {
            return Error(400, "上传请求无效，请重新选择文件。");
        }

        var file = form.Files.GetFile("file");
        if (form.Files.Count != 1 || file is null || file.Length == 0)
            return Error(400, "请选择一个非空的 Excel 文件。");
        if (file.Length > MaxFileBytes)
            return FileTooLarge();

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not (".xlsx" or ".xls"))
            return Error(400, "请选择 .xlsx 或 .xls 格式的文件。");

        var question = form["question"].ToString().Trim();
        if (question.Length > MaxQuestionLength)
            return Error(400, "分析问题最多可输入 300 字。");

        ExcelWorkbookOverview workbook;
        try
        {
            using var stream = file.OpenReadStream();
            workbook = ExcelWorkbookReader.Read(stream, extension, ct);
        }
        catch (WorkbookTooLargeException)
        {
            return Error(413, "工作簿解压后的体积超过限制，请拆分后上传。");
        }
        catch (Exception ex) when (ex is ExcelReaderException or InvalidDataException or IOException or XmlException
            or ArgumentException or FormatException or OverflowException or IndexOutOfRangeException)
        {
            return Error(400, "无法读取此 Excel 文件，请确认文件完整且未加密。");
        }

        if (workbook.Data.Sheets.All(sheet => sheet.NonEmptyRows == 0))
        {
            return Error(400, workbook.Data.ScanLimited
                ? "读取范围内没有可分析的数据，请将包含数据的工作表或单元格移到前面。"
                : "工作簿中没有可分析的数据。");
        }

        try
        {
            var analysis = await ai.Analyze(workbook.Data, question, ct);
            return Results.Ok(new
            {
                Analysis = analysis.Text,
                workbook.Data.SheetCount,
                SheetsAnalyzed = workbook.Data.Sheets.Count(sheet => sheet.NonEmptyRows > 0),
                workbook.Limited,
                analysis.OutputLimited,
            });
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Error(504, "AI 分析超时，请稍后重试或缩小分析范围。");
        }
        catch (HttpRequestException ex) when (ex.StatusCode is null or System.Net.HttpStatusCode.ServiceUnavailable)
        {
            return Error(503, "本地 AI 服务尚未就绪。首次启动需要下载模型，请稍后重试。");
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or System.Text.Json.JsonException)
        {
            return Error(502, "AI 服务未返回有效的分析结果，请稍后重试。");
        }
    }

    private static IResult FileTooLarge() => Error(413, "文件大小不能超过 10 MB。");

    private static IResult Error(int status, string message) => Results.Problem(statusCode: status, title: message);
}
