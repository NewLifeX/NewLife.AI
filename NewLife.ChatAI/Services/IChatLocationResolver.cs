namespace NewLife.ChatAI.Services;

/// <summary>对话位置解析器。为环境锚点提供位置文本，按“客户端显式位置 → 用户设置城市 → IP 归属地”优先级解析</summary>
public interface IChatLocationResolver
{
    /// <summary>解析位置</summary>
    /// <param name="userId">用户编号。大于 0 时读取用户设置中的城市</param>
    /// <param name="clientIp">客户端 IP。由入口从连接信息写入，可为 null</param>
    /// <param name="explicitLocation">客户端显式提供的位置，优先级最高</param>
    /// <returns>位置文本；无法解析时返回 null</returns>
    String? Resolve(Int32 userId, String? clientIp, String? explicitLocation);
}
