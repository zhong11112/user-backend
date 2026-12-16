using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http.Features;

namespace UserDirectory.Browser;

internal static class BrowserAutomationEndpoint
{
    private const int MaxBytes = 256 * 1024;

    public static async Task Run(HttpContext context, IHttpClientFactory clients, CancellationToken ct)
    {
        var request = context.Request;
        var response = context.Response;
        response.Headers.CacheControl = "no-store";

        if (!request.HasJsonContentType())
        {
            await Results.Problem(statusCode: 415, title: "请使用 JSON 提交浏览器任务。").ExecuteAsync(context);
            return;
        }
        if (request.ContentLength > MaxBytes)
        {
            await Results.Problem(statusCode: 413, title: "操作内容过长，请缩短后重试。").ExecuteAsync(context);
            return;
        }
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = MaxBytes;

        using var client = clients.CreateClient("browser");
        using var content = new StreamContent(request.Body);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        try
        {
            using var result = await client.PostAsync("run", content, ct);
            response.StatusCode = (int)result.StatusCode;
            response.ContentType = result.IsSuccessStatusCode ? "application/json" : "application/problem+json";
            await result.Content.CopyToAsync(response.Body, ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && !response.HasStarted)
        {
            await Results.Problem(statusCode: 504, title: "浏览器任务超时，请稍后重试。").ExecuteAsync(context);
        }
        catch (HttpRequestException) when (!response.HasStarted)
        {
            await Results.Problem(statusCode: 503, title: "浏览器服务尚未就绪，请稍后重试。").ExecuteAsync(context);
        }
    }
}
