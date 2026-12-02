namespace NewLife.ChatAI.Services;

/// <summary>默认位置解析器。按“客户端显式位置 → 用户设置城市”解析，不依赖外部 IP 库</summary>
/// <remarks>StarChat 商用版继承本类并追加 NewLife.IP 解析客户端 IP 归属地；ChatAI 社区版保持零额外依赖。</remarks>
public class ChatLocationResolver : IChatLocationResolver
{
    /// <inheritdoc />
    public virtual String? Resolve(Int32 userId, String? clientIp, String? explicitLocation)
    {
        if (!explicitLocation.IsNullOrWhiteSpace()) return explicitLocation.Trim();

        if (userId > 0)
        {
            var city = UserSetting.FindByUserId(userId)?.City;
            if (!city.IsNullOrWhiteSpace()) return city.Trim();
        }

        return null;
    }
}
