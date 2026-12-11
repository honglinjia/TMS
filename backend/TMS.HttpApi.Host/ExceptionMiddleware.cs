using System.Net;
using System.Text.Json;
using TMS.Domain.Shared;

namespace TMS.HttpApi.Host;

/// <summary>PRD 通用规则：用户提示“发生了什么 + 如何处理”，不暴露堆栈与内部编号。</summary>
public class ExceptionMiddleware : IMiddleware
{
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (TmsBusinessException ex)
        {
            await WriteAsync(context, HttpStatusCode.BadRequest, new
            {
                success = false, code = ex.Code, message = ex.Message, hint = ex.Hint
            });
        }
        catch (Exception ex)
        {
            var code = "SYS_500_" + Math.Abs(ex.GetHashCode() % 1000).ToString("000");
            await WriteAsync(context, HttpStatusCode.InternalServerError, new
            {
                success = false, code, message = "系统暂时无法处理请求", hint = "请稍后重试；如持续出现，请提供错误码联系管理员。"
            });
        }
    }

    private static async Task WriteAsync(HttpContext context, HttpStatusCode status, object body)
    {
        if (context.Response.HasStarted) return;
        context.Response.Clear();
        context.Response.StatusCode = (int)status;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(JsonSerializer.Serialize(body, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }));
    }
}
