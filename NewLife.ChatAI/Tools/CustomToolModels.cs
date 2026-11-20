using NewLife;
using NewLife.Serialization;

namespace NewLife.ChatAI.Tools;

/// <summary>连接器类型。自定义工具必须挂接到一个连接器，由连接器负责连接与凭证</summary>
public enum ConnectorKinds
{
    /// <summary>数据库连接。对应 DbAccessConfig</summary>
    Database = 1,

    /// <summary>HTTP接口连接。对应 HttpConnector</summary>
    HttpApi = 2,
}

/// <summary>自定义工具类型。决定执行器与专属配置结构</summary>
public enum CustomToolTypes
{
    /// <summary>SQL查询。只读，参数绑定执行</summary>
    Sql = 1,

    /// <summary>HTTP端点。调用外部WebAPI</summary>
    Http = 2,
}

/// <summary>SQL工具执行配置。存放在 CustomTool.Operation 的 JSON 中</summary>
public class SqlOperation
{
    /// <summary>配置版本。结构升级时用于迁移</summary>
    public Int32 Version { get; set; } = 1;

    /// <summary>SQL模板。使用 @name 占位符，仅允许 SELECT/WITH 只读查询</summary>
    public String? Sql { get; set; }

    /// <summary>最大返回行数</summary>
    public Int32 MaxRows { get; set; } = 200;

    /// <summary>执行超时秒数</summary>
    public Int32 Timeout { get; set; } = 30;
}

/// <summary>HTTP工具执行配置。存放在 CustomTool.Operation 的 JSON 中</summary>
public class HttpOperation
{
    /// <summary>配置版本。结构升级时用于迁移</summary>
    public Int32 Version { get; set; } = 1;

    /// <summary>请求方法。GET/POST/PUT/DELETE/PATCH</summary>
    public String? Method { get; set; } = "GET";

    /// <summary>相对路径。拼接在连接器 BaseUrl 之后，支持 {name} 参数占位</summary>
    public String? Path { get; set; }

    /// <summary>查询参数。值支持 {name} 参数占位与 {auth} 连接器令牌占位</summary>
    public IDictionary<String, String>? QueryParams { get; set; }

    /// <summary>专属请求头。值支持 {name} 参数占位与 {auth} 连接器令牌占位</summary>
    public IDictionary<String, String>? Headers { get; set; }

    /// <summary>请求体模板。JSON文本，值支持 {name} 参数占位与 {auth} 连接器令牌占位</summary>
    public String? BodyTemplate { get; set; }

    /// <summary>内容类型。默认 application/json</summary>
    public String? ContentType { get; set; }

    /// <summary>结果提取路径。点号分隔的JSON路径，如 data.items；为空返回整段</summary>
    public String? ResultPath { get; set; }

    /// <summary>最大返回字符数</summary>
    public Int32 MaxChars { get; set; } = 8000;
}

/// <summary>自定义工具执行配置解析器。按工具类型反序列化并校验，配置不合法时拒绝执行</summary>
public static class CustomToolOperation
{
    /// <summary>解析SQL执行配置</summary>
    /// <param name="json">Operation字段JSON</param>
    /// <returns>执行配置</returns>
    public static SqlOperation ParseSql(String? json)
    {
        var op = Parse<SqlOperation>(json);
        if (op.Sql.IsNullOrWhiteSpace()) throw new InvalidOperationException(Localization.Translate("SQL template is empty; configure the SQL operation first"));
        if (op.MaxRows <= 0) op.MaxRows = 200;
        if (op.Timeout <= 0) op.Timeout = 30;

        SqlGuard.EnsureReadOnly(op.Sql!);

        return op;
    }

    /// <summary>解析HTTP执行配置</summary>
    /// <param name="json">Operation字段JSON</param>
    /// <returns>执行配置</returns>
    public static HttpOperation ParseHttp(String? json)
    {
        var op = Parse<HttpOperation>(json);
        if (op.Method.IsNullOrWhiteSpace()) op.Method = "GET";

        op.Method = op.Method!.Trim().ToUpperInvariant();
        if (op.Method is not ("GET" or "POST" or "PUT" or "DELETE" or "PATCH"))
            throw new InvalidOperationException(Localization.Translate("Unsupported HTTP method [{0}], only GET/POST/PUT/DELETE/PATCH are allowed", op.Method));

        if (op.ContentType.IsNullOrWhiteSpace()) op.ContentType = "application/json";
        if (op.MaxChars <= 0) op.MaxChars = 8000;

        return op;
    }

    private static T Parse<T>(String? json) where T : class, new()
    {
        if (json.IsNullOrWhiteSpace()) throw new InvalidOperationException(Localization.Translate("Operation configuration is empty"));

        try
        {
            return json.ToJsonEntity<T>() ?? new T();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(Localization.Translate("Invalid operation configuration: {0}", ex.Message), ex);
        }
    }
}
