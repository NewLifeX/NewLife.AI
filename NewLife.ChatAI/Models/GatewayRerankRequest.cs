namespace NewLife.ChatAI.Models;

/// <summary>网关重排序请求。同时接受扁平形式（query/documents/top_n）与 DashScope 原生形式（input.query/input.documents + parameters）</summary>
public class GatewayRerankRequest
{
    /// <summary>模型编码</summary>
    public String? Model { get; set; }

    /// <summary>查询文本（扁平形式）</summary>
    public String? Query { get; set; }

    /// <summary>候选文档列表（扁平形式）</summary>
    public IList<String>? Documents { get; set; }

    /// <summary>返回结果数量上限（扁平形式）</summary>
    public Int32? TopN { get; set; }

    /// <summary>是否返回原始文档文本（扁平形式）</summary>
    public Boolean? ReturnDocuments { get; set; }

    /// <summary>DashScope 原生输入结构</summary>
    public GatewayRerankInput? Input { get; set; }

    /// <summary>DashScope 原生参数结构</summary>
    public GatewayRerankParameters? Parameters { get; set; }
}

/// <summary>DashScope 重排序原生输入</summary>
public class GatewayRerankInput
{
    /// <summary>查询文本</summary>
    public String? Query { get; set; }

    /// <summary>候选文档列表</summary>
    public IList<String>? Documents { get; set; }
}

/// <summary>DashScope 重排序原生参数</summary>
public class GatewayRerankParameters
{
    /// <summary>返回结果数量上限</summary>
    public Int32? TopN { get; set; }

    /// <summary>是否返回原始文档文本</summary>
    public Boolean? ReturnDocuments { get; set; }
}
