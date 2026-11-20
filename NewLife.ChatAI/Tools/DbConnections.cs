using NewLife;
using XCode.DataAccessLayer;

namespace NewLife.ChatAI.Tools;

/// <summary>数据库连接解析。把连接名解析为 DAL，支持 DbAccessConfig 里的动态连接串</summary>
public static class DbConnections
{
    /// <summary>按连接名获取 DAL。优先读取 DbAccessConfig，其次回退到 DAL.ConnStrs</summary>
    /// <param name="connName">连接名</param>
    /// <returns>DAL实例，找不到时返回null</returns>
    public static DAL? Resolve(String? connName)
    {
        if (connName.IsNullOrWhiteSpace()) return null;

        // 优先查 DbAccessConfig 数据表（运行时可能修改连接字符串）
        var cfg = DbAccessConfig.FindEnabledByConnName(connName);
        if (cfg != null)
        {
            // 有自定义连接字符串时动态注册
            if (!cfg.ConnString.IsNullOrEmpty())
            {
                var dbType = !cfg.DbType.IsNullOrEmpty() ? cfg.DbType : "SQLite";
                DAL.AddConnStr(connName, cfg.ConnString, null, dbType);
            }
            return DAL.Create(connName);
        }

        // 回退检查 DAL.ConnStrs
        if (DAL.ConnStrs != null && DAL.ConnStrs.ContainsKey(connName))
            return DAL.Create(connName);

        return null;
    }
}
