namespace NewLife.AI.Turns;

/// <summary>轮次门禁的检查结果。</summary>
public readonly struct TurnGateResult
{
    private TurnGateResult(Boolean allowed, String? code, String? message)
    {
        Allowed = allowed;
        Code = code;
        Message = message;
    }

    /// <summary>是否允许进入本轮</summary>
    public Boolean Allowed { get; }

    /// <summary>拒绝时的错误码</summary>
    public String? Code { get; }

    /// <summary>拒绝时给用户看的说明</summary>
    public String? Message { get; }

    /// <summary>放行</summary>
    /// <returns>放行结果</returns>
    public static TurnGateResult Allow() => new(true, null, null);

    /// <summary>拒绝本轮</summary>
    /// <param name="code">错误码，不能为空</param>
    /// <param name="message">给用户看的说明</param>
    /// <returns>拒绝结果</returns>
    public static TurnGateResult Reject(String code, String? message = null)
    {
        if (code.IsNullOrEmpty()) throw new ArgumentNullException(nameof(code));

        return new(false, code, message);
    }
}
