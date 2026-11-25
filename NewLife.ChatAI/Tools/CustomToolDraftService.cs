using NewLife;
using NewLife.AI.Clients;
using NewLife.AI.Models;
using NewLife.ChatAI.Services;
using NewLife.Log;
using NewLife.Serialization;
using XCode.DataAccessLayer;

namespace NewLife.ChatAI.Tools;

/// <summary>自定义工具起草结果</summary>
public class CustomToolDraft
{
    /// <summary>工具名。snake_case</summary>
    public String? Name { get; set; }

    /// <summary>显示名称</summary>
    public String? DisplayName { get; set; }

    /// <summary>给模型看的说明</summary>
    public String? Description { get; set; }

    /// <summary>参数Schema</summary>
    public Object? Parameters { get; set; }

    /// <summary>执行配置</summary>
    public Object? Operation { get; set; }
}

/// <summary>自定义工具AI起草服务。只产出草稿，不落库、不启用，由人工确认后保存</summary>
/// <remarks>
/// SQL 类型会把连接下的真实表结构注入提示词，避免模型编造表名与字段名。
/// 草稿仍要经过保存期的机器校验（只读、URL安全、参数Schema），AI 没有特权。
/// </remarks>
/// <param name="modelService">模型服务</param>
/// <param name="schemaService">架构信息服务</param>
/// <param name="log">日志</param>
public class CustomToolDraftService(ModelService modelService, DbSchemaService schemaService, ILog log)
{
    /// <summary>起草工具配置</summary>
    /// <param name="toolType">工具类型。1=SQL，2=HTTP</param>
    /// <param name="connectorKind">连接器类型。1=数据库，2=HTTP接口</param>
    /// <param name="connectorId">连接器编号</param>
    /// <param name="intent">管理员的自然语言意图，HTTP类型可附带接口文档</param>
    /// <param name="modelCode">模型编码，为空时取第一个可用模型</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>草稿JSON</returns>
    public async Task<CustomToolDraft> DraftAsync(Int32 toolType, Int32 connectorKind, Int32 connectorId, String intent, String? modelCode = null, CancellationToken cancellationToken = default)
    {
        if (intent.IsNullOrWhiteSpace()) throw new ArgumentNullException(nameof(intent), Localization.Translate("Please describe what the tool should do"));

        var config = ResolveModel(modelCode);
        using var client = modelService.CreateClient(config);
        if (client == null) throw new InvalidOperationException(Localization.Translate("No available model is configured"));

        var system = BuildSystemPrompt(toolType);
        var user = BuildUserPrompt(toolType, connectorKind, connectorId, intent);

        log.Info("[CustomToolDraft] type={0}, connector={1}/{2}, model={3}", toolType, connectorKind, connectorId, config.Code);

        var messages = new List<NewLife.AI.Models.ChatMessage>
        {
            new() { Role = "system", Content = system },
            new() { Role = "user", Content = user },
        };
        var options = new ChatOptions { Temperature = 0.2, EnableThinking = false };

        var response = await client.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
        var text = response?.Text;

        return ParseDraft(text);
    }

    #region 辅助
    private ModelConfig ResolveModel(String? modelCode)
    {
        if (!modelCode.IsNullOrEmpty() && modelService.ResolveModelByCode(modelCode) is { } specified) return specified;

        var config = ModelConfig.FindAllEnabled().FirstOrDefault();
        if (config == null) throw new InvalidOperationException(Localization.Translate("No available model is configured"));

        return config;
    }

    private static String BuildSystemPrompt(Int32 toolType)
    {
        var common = """
你是企业数据平台的工具配置助手。根据用户意图生成一个"自定义工具"配置。
只输出JSON对象，不要解释，不要Markdown代码块。
JSON结构：{"name":"snake_case英文名","displayName":"中文名称","description":"给模型看的说明，写清何时该调用、返回什么","parameters":{JSON Schema对象},"operation":{执行配置}}
""";

        if (toolType == (Int32)CustomToolTypes.Sql)
            common += """

operation结构：{"sql":"只读SELECT语句，使用 @参数名 占位","maxRows":200,"timeout":30}
约束：只能生成 SELECT/WITH 查询；只能使用给定表结构中存在的表名与字段名；不要使用 * 之外的隐式列。
""";
        else
            common += """

operation结构：{"method":"GET或POST","path":"相对路径","queryParams":{"键":"{{参数名}}"},"headers":{"键":"值"},"bodyTemplate":"JSON文本","resultPath":"data.items","maxChars":8000}
约束：参数占位用 {{参数名}}，需要令牌时用 {{auth}} 引用连接器认证令牌，不要在配置里写明文密钥；不要虚构认证方式。
""";

        return common.Trim();
    }

    private String BuildUserPrompt(Int32 toolType, Int32 connectorKind, Int32 connectorId, String intent)
    {
        var context = "";

        if (toolType == (Int32)CustomToolTypes.Sql && connectorKind == (Int32)ConnectorKinds.Database)
        {
            var cfg = DbAccessConfig.FindById(connectorId);
            if (cfg != null && !cfg.ConnName.IsNullOrEmpty())
            {
                try
                {
                    var tables = schemaService.SearchTables(intent, cfg.ConnName, 30);
                    var list = tables.TryGetValue(cfg.ConnName, out var items) ? items : [];
                    if (list.Count > 0)
                    {
                        var xml = DAL.Export(list);
                        if (!xml.IsNullOrEmpty())
                            context = "\n\n可用表结构：\n" + (xml!.Length > 12000 ? xml[..12000] : xml);
                    }
                }
                catch (Exception ex)
                {
                    log.Warn("[CustomToolDraft] load schema failed: {0}", ex.Message);
                }
            }
        }
        else if (connectorKind == (Int32)ConnectorKinds.HttpApi)
        {
            var connector = HttpConnector.FindById(connectorId);
            if (connector != null)
                context = $"\n\n接口基础地址：{connector.BaseUrl}";
        }

        return $"需求：{intent.Trim()}{context}";
    }

    internal static CustomToolDraft ParseDraft(String? text)
    {
        if (text.IsNullOrWhiteSpace()) throw new InvalidOperationException(Localization.Translate("AI returned an empty draft"));

        var body = text!.Trim();
        if (body.StartsWith("```"))
        {
            var idx = body.IndexOf('\n');
            if (idx > 0) body = body[(idx + 1)..];
            var end = body.LastIndexOf("```", StringComparison.Ordinal);
            if (end > 0) body = body[..end];
        }

        var start = body.IndexOf('{');
        var last = body.LastIndexOf('}');
        if (start < 0 || last <= start) throw new InvalidOperationException(Localization.Translate("AI draft is not valid JSON"));

        try
        {
            return body[start..(last + 1)].ToJsonEntity<CustomToolDraft>()
                ?? throw new InvalidOperationException(Localization.Translate("AI draft is not valid JSON"));
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException(Localization.Translate("AI draft is not valid JSON: {0}", ex.Message), ex);
        }
    }
    #endregion
}
