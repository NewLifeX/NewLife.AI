namespace NewLife.AI.Tools;

/// <summary>工具名称解析器。包装型工具提供者实现此接口后，别名解析、按需装载与路由仍能命中真实目标。</summary>
public interface IToolNameResolver
{
    /// <summary>服务端别名到真实目标工具名的映射</summary>
    IReadOnlyDictionary<String, String> Aliases { get; }

    /// <summary>解析工具名称（含服务端别名）；未命中时返回原名</summary>
    /// <param name="name">工具名称或别名</param>
    /// <returns>真实目标工具名或原名</returns>
    String ResolveName(String name);
}
