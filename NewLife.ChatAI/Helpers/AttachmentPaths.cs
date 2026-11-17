namespace NewLife.ChatAI.Helpers;

/// <summary>附件在会话虚拟文件系统中的路径约定。宿主把附件暴露为只读文件时统一使用该前缀，
/// 使 AI 可用 read_file / grep_search / list_files 直接按路径访问</summary>
public static class AttachmentPaths
{
    /// <summary>附件路径前缀。路径形如 <c>attachments/销售明细.xlsx</c></summary>
    public const String Prefix = "attachments/";

    /// <summary>由附件文件名组合虚拟路径</summary>
    /// <param name="fileName">附件原始文件名</param>
    /// <returns>虚拟路径，如 <c>attachments/销售明细.xlsx</c></returns>
    public static String Compose(String? fileName) => Prefix + (fileName ?? String.Empty);

    /// <summary>判断路径是否指向附件</summary>
    /// <param name="path">文件路径</param>
    /// <returns>是附件路径时返回 true</returns>
    public static Boolean IsAttachmentPath(String? path)
    {
        if (path.IsNullOrEmpty()) return false;

        return path!.TrimStart('/').StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>从虚拟路径中取出附件文件名。非附件路径或缺少文件名时返回 null</summary>
    /// <param name="path">文件路径</param>
    /// <returns>附件文件名；不合法时返回 null</returns>
    public static String? GetFileName(String? path)
    {
        if (!IsAttachmentPath(path)) return null;

        var name = path!.TrimStart('/')[Prefix.Length..].Trim();
        return name.IsNullOrEmpty() || name.Contains('/') || name.Contains('\\') ? null : name;
    }
}
