using Volo.Abp;
using Volo.Abp.ExceptionHandling;

namespace TMS.Domain.Shared;

/// <summary>PRD 通用规则：错误码 + "发生了什么 + 如何处理" 提示，不暴露堆栈。</summary>
/// <remarks>实现 IHasHttpStatusCode 让 ABP 对业务校验失败返回 400（默认 UserFriendlyException 为 403），
/// 错误码与提示文案仍按 ABP 标准格式输出。</remarks>
public class TmsBusinessException : UserFriendlyException, IHasHttpStatusCode
{
    public string Hint { get; }
    public int HttpStatusCode => 400;
    public TmsBusinessException(string code, string message, string hint) : base(message + " " + hint)
    {
        Code = code; Hint = hint;
    }
}
