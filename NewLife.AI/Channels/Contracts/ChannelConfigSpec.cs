namespace NewLife.AI.Channels;

/// <summary>渠道配置说明书。用一份字段清单同时驱动前端表单和后端校验</summary>
public sealed class ChannelConfigSpec
{
    /// <summary>说明书版本</summary>
    public Int32 Version { get; set; } = 1;

    /// <summary>字段清单</summary>
    public IList<ChannelConfigField> Fields { get; set; } = [];

    /// <summary>按字段名查找</summary>
    /// <param name="key">字段名</param>
    /// <returns>字段定义；未找到返回 null</returns>
    public ChannelConfigField? Find(String key)
    {
        foreach (var field in Fields)
        {
            if (String.Equals(field.Key, key, StringComparison.OrdinalIgnoreCase)) return field;
        }

        return null;
    }

    /// <summary>获取全部敏感字段名</summary>
    /// <returns>敏感字段名列表</returns>
    public IList<String> GetSecretFields()
    {
        var list = new List<String>();
        foreach (var field in Fields)
        {
            if (field.Secret) list.Add(field.Key);
        }

        return list;
    }

    /// <summary>校验配置值</summary>
    /// <param name="values">配置值</param>
    /// <returns>校验结果</returns>
    public ChannelValidateResult Validate(IReadOnlyDictionary<String, String?> values)
    {
        var result = new ChannelValidateResult();

        foreach (var field in Fields)
        {
            values.TryGetValue(field.Key, out var value);
            value = value?.Trim();

            if (field.Required && String.IsNullOrEmpty(value))
            {
                result.Errors.Add(new ChannelConfigError { Field = field.Key, Message = $"字段 {field.Title} 不能为空" });
                continue;
            }

            if (String.IsNullOrEmpty(value)) continue;

            switch (field.Type?.ToLowerInvariant())
            {
                case "url":
                    if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
                        (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                        result.Errors.Add(new ChannelConfigError { Field = field.Key, Message = $"字段 {field.Title} 必须是 http/https 地址" });
                    break;
                case "number":
                    if (!Double.TryParse(value, out _))
                        result.Errors.Add(new ChannelConfigError { Field = field.Key, Message = $"字段 {field.Title} 必须是数字" });
                    break;
                case "switch":
                    if (!Boolean.TryParse(value, out _))
                        result.Errors.Add(new ChannelConfigError { Field = field.Key, Message = $"字段 {field.Title} 必须是 true/false" });
                    break;
                case "select":
                    if (field.Options is { Count: > 0 })
                    {
                        var matched = false;
                        foreach (var option in field.Options)
                        {
                            if (String.Equals(option.Value, value, StringComparison.OrdinalIgnoreCase)) { matched = true; break; }
                        }
                        if (!matched)
                            result.Errors.Add(new ChannelConfigError { Field = field.Key, Message = $"字段 {field.Title} 的取值不在可选项内" });
                    }
                    break;
                case "json":
                    try
                    {
#if NET8_0_OR_GREATER
                        using var document = System.Text.Json.JsonDocument.Parse(value);
#else
                        NewLife.Serialization.JsonParser.Decode(value);
#endif
                    }
                    catch { result.Errors.Add(new ChannelConfigError { Field = field.Key, Message = $"字段 {field.Title} 必须是合法 JSON" }); }
                    break;
            }
        }

        return result;
    }
}

/// <summary>配置字段定义</summary>
public sealed class ChannelConfigField
{
    /// <summary>字段名。非敏感字段写入 Extra JSON，敏感字段写入 Secret</summary>
    public String Key { get; set; } = "";

    /// <summary>控件类型。text/password/url/number/switch/select/textarea/json</summary>
    public String Type { get; set; } = "text";

    /// <summary>显示标题</summary>
    public String Title { get; set; } = "";

    /// <summary>帮助说明</summary>
    public String? Description { get; set; }

    /// <summary>是否必填</summary>
    public Boolean Required { get; set; }

    /// <summary>是否敏感字段。敏感字段不回传明文</summary>
    public Boolean Secret { get; set; }

    /// <summary>默认值</summary>
    public String? Default { get; set; }

    /// <summary>输入提示</summary>
    public String? Placeholder { get; set; }

    /// <summary>下拉选项</summary>
    public IList<ChannelConfigOption>? Options { get; set; }

    /// <summary>表单分组标题</summary>
    public String? Group { get; set; }

    /// <summary>排序。越小越靠前</summary>
    public Int32 Order { get; set; }

    /// <summary>显示条件。格式 key=value，例如 receiveMode=stream</summary>
    public String? VisibleWhen { get; set; }
}

/// <summary>下拉选项</summary>
public sealed class ChannelConfigOption
{
    /// <summary>值</summary>
    public String Value { get; set; } = "";

    /// <summary>显示文本</summary>
    public String Label { get; set; } = "";
}

/// <summary>配置校验结果</summary>
public sealed class ChannelValidateResult
{
    /// <summary>字段级错误</summary>
    public IList<ChannelConfigError> Errors { get; set; } = [];

    /// <summary>是否通过</summary>
    public Boolean Success => Errors.Count == 0;

    /// <summary>添加错误</summary>
    /// <param name="field">字段名</param>
    /// <param name="message">错误说明</param>
    /// <returns>当前对象，便于链式调用</returns>
    public ChannelValidateResult AddError(String field, String message)
    {
        Errors.Add(new ChannelConfigError { Field = field, Message = message });
        return this;
    }
}

/// <summary>字段级配置错误</summary>
public sealed class ChannelConfigError
{
    /// <summary>字段名</summary>
    public String Field { get; set; } = "";

    /// <summary>错误说明</summary>
    public String Message { get; set; } = "";
}
