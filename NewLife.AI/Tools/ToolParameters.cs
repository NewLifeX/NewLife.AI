namespace NewLife.AI.Tools;

/// <summary>模型输入的参数不能转换为工具方法声明的类型；它表示传入形状不对，并非工具本身损坏，可按 Schema 修正后再试。</summary>
internal sealed class ToolParameterException : Exception
{
    /// <summary>工具方法声明的参数类型。</summary>
    public String TypeName { get; }

    /// <summary>创建参数类型错误。</summary>
    /// <param name="typeName">声明的参数类型</param>
    /// <param name="detail">类型错误诊断</param>
    public ToolParameterException(String typeName, String detail)
        : base($"Object of type '{detail}' cannot be converted to type '{typeName}'. Provide a single native JSON value using the declared schema, not a JSON-encoded string.")
    {
        TypeName = typeName;
    }
}

/// <summary>参数转换器允许缺少字段，但不允许把对象、数组或非数字字符串当作单个数值传入。</summary>
internal static class ToolParameter
{
    /// <summary>解析单个数值；空值或空字符串沿用可选参数约定。</summary>
    /// <param name="value">模型输入值</param>
    /// <param name="targetType">目标数值类型</param>
    /// <param name="typeName">目标类型名</param>
    /// <param name="member">输入成员名，空表示参数</param>
    /// <returns>数值或空</returns>
    public static Object? TryNumber(Object? value, Type targetType, String typeName, String? member)
    {
        if (value == null || value is String { Length: 0 }) return null;
        var text = value as String;
        if (text != null && !Decimal.TryParse(text.Trim(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out _)) text = null;
        if (text != null) value = text.Trim();
        // 布尔和对象/数组等形状不能当成数值；此前调用 ToInt 会悄悄转成 0，执行了错误动作却没人报错
        if (value is not String && value is IConvertible && value is not Boolean)
        {
            try { return Convert.ChangeType(value, targetType, System.Globalization.CultureInfo.InvariantCulture); }
            catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException) { }
        }
        // 传给模型的是类型名和简短原因，不把不合法的长字符串原样回显到请求里占用上下文
        var detail = member.IsNullOrEmpty() ? typeName : member + " (" + typeName + ")";
        throw new ToolParameterException(detail, value is String stringValue && stringValue.Length > 40 ? "invalid numeric string" : value.GetType().Name);
    }
}