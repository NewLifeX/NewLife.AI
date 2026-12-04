using System;
using System.Collections.Generic;
using NewLife.AI.Tools;

namespace NewLife.ChatAI.Tools;

/// <summary>SQL工具服务端变量提供者。把当前调用上下文转换为 SQL 模板可用的 {{name}} 变量</summary>
/// <remarks>
/// <para>变量由服务端解析，模型不可见、不可伪造；SQL 模板中以 {{name}} 引用，与模型参数 @name 区分。</para>
/// <para>业务方实现本接口并注册到依赖注入，即可提供区域、客户、门店、仓库等业务变量。同名变量以注册顺序靠后的提供者为准。</para>
/// </remarks>
public interface ISqlVariableProvider
{
    /// <summary>解析变量值。未提供的变量不要放在返回值中</summary>
    /// <param name="context">工具调用上下文，可能为空</param>
    /// <returns>变量名与值</returns>
    IDictionary<String, Object?> Resolve(ToolCallContext? context);
}
