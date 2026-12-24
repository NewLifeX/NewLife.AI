using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace NewLife.AI.Scripting;

/// <summary>通用 C# 计算脚本上下文。脚本只能通过它访问本次任务的输入与输出工作区，结果写入 Result/Text/Messages。</summary>
/// <remarks>
/// <para>上下文只依赖 BCL，不引用 StarChat、数据库或配置；输入文件由宿主复制到任务目录，输出文件由宿主校验后登记为制品。</para>
/// <para>路径校验用于减少脚本误操作；生产环境仍建议不要让不可信用户控制任意 C# 代码。</para>
/// </remarks>
public sealed class ComputeScriptContext
{
    private readonly Dictionary<String, String> _inputPaths;

    /// <summary>创建计算上下文</summary>
    /// <param name="inputs">安全输入文件名到任务输入目录绝对路径的映射</param>
    /// <param name="inputDirectory">本次任务的只读输入目录</param>
    /// <param name="outputDirectory">本次任务的可写输出目录</param>
    public ComputeScriptContext(IReadOnlyDictionary<String, String> inputs, String inputDirectory, String outputDirectory)
    {
        if (inputs == null) throw new ArgumentNullException(nameof(inputs));
        if (String.IsNullOrWhiteSpace(inputDirectory)) throw new ArgumentException("Input directory is empty", nameof(inputDirectory));
        if (String.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("Output directory is empty", nameof(outputDirectory));

        InputDirectory = Path.GetFullPath(inputDirectory);
        OutputDirectory = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(OutputDirectory);
        _inputPaths = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in inputs)
        {
            if (String.IsNullOrWhiteSpace(item.Key) || Path.GetFileName(item.Key) != item.Key)
                throw new ArgumentException("Input name must be a file name: " + item.Key, nameof(inputs));
            _inputPaths[item.Key] = Path.GetFullPath(item.Value);
        }
    }

    /// <summary>输入文件名列表（按名称排序）。这些名称可直接传给 ReadInput/GetInputPath。</summary>
    public IReadOnlyList<String> InputNames => _inputPaths.Keys.OrderBy(e => e, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>只读输入目录绝对路径</summary>
    public String InputDirectory { get; }

    /// <summary>可写输出目录绝对路径。只有此目录下的普通文件会被登记为产物。</summary>
    public String OutputDirectory { get; }

    /// <summary>结构化计算结果。可在脚本中赋值任意可被 System.Text.Json 序列化的对象。</summary>
    public Dictionary<String, Object?> Result { get; } = new(StringComparer.Ordinal);

    /// <summary>文本结果。设置后随结果 JSON 的 text 字段返回。</summary>
    public String? Text { get; set; }

    /// <summary>脚本消息。通过 Print 追加，随结果 JSON 的 messages 字段返回。</summary>
    public List<String> Messages { get; } = new();

    /// <summary>追加一条脚本消息</summary>
    /// <param name="message">消息内容</param>
    public void Print(String? message)
    {
        if (message != null) Messages.Add(message);
    }

    /// <summary>取得指定输入文件的绝对路径（只读副本）</summary>
    /// <param name="name">输入文件名（来自 InputNames）</param>
    /// <returns>输入文件的绝对路径</returns>
    public String GetInputPath(String name)
    {
        if (String.IsNullOrWhiteSpace(name) || !_inputPaths.TryGetValue(name, out var path))
            throw new ArgumentException("Unknown input name: " + name + ". Available inputs: " + String.Join(", ", InputNames), nameof(name));
        return path;
    }

    /// <summary>取得输出目录内目标的绝对路径，自动创建父目录；禁止路径穿越或写入输出目录之外</summary>
    /// <param name="name">相对输出目录的文件名或相对路径</param>
    /// <returns>输出文件绝对路径</returns>
    public String GetOutputPath(String name)
    {
        if (String.IsNullOrWhiteSpace(name)) throw new ArgumentException("Output name is empty", nameof(name));
        var relative = name.Replace('\\', '/');
        if (relative.StartsWith("/", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            throw new ArgumentException("Output name must be relative: " + name, nameof(name));
        if (relative.Split('/').Any(e => e is "" or "." or ".."))
            throw new ArgumentException("Output name contains an invalid path segment: " + name, nameof(name));

        var root = OutputDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(OutputDirectory, relative.Replace('/', Path.DirectorySeparatorChar)));
        var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!full.StartsWith(root, comparison))
            throw new ArgumentException("Output path escapes the output directory: " + name, nameof(name));
        var parent = Path.GetDirectoryName(full);
        if (!String.IsNullOrWhiteSpace(parent)) Directory.CreateDirectory(parent);
        return full;
    }

    /// <summary>读取指定输入文件的全部字节</summary>
    /// <param name="name">输入文件名</param>
    /// <returns>文件内容</returns>
    public Byte[] ReadInput(String name) => File.ReadAllBytes(GetInputPath(name));

    /// <summary>按 UTF-8 读取指定输入文件的全部文本</summary>
    /// <param name="name">输入文件名</param>
    /// <returns>文本内容</returns>
    public String ReadInputText(String name) => File.ReadAllText(GetInputPath(name), Encoding.UTF8);

    /// <summary>把字节写入输出目录</summary>
    /// <param name="name">相对输出目录的文件名或相对路径</param>
    /// <param name="bytes">文件内容</param>
    public void WriteOutput(String name, Byte[] bytes)
    {
        if (bytes == null) throw new ArgumentNullException(nameof(bytes));
        File.WriteAllBytes(GetOutputPath(name), bytes);
    }

    /// <summary>把文本按 UTF-8 写入输出目录</summary>
    /// <param name="name">相对输出目录的文件名或相对路径</param>
    /// <param name="text">文本内容</param>
    public void WriteOutput(String name, String text) => WriteOutput(name, text ?? String.Empty, new UTF8Encoding(false));

    /// <summary>按指定编码把文本写入输出目录</summary>
    /// <param name="name">相对输出目录的文件名或相对路径</param>
    /// <param name="text">文本内容</param>
    /// <param name="encoding">文本编码</param>
    public void WriteOutput(String name, String text, Encoding encoding)
    {
        if (text == null) throw new ArgumentNullException(nameof(text));
        if (encoding == null) throw new ArgumentNullException(nameof(encoding));
        File.WriteAllText(GetOutputPath(name), text, encoding);
    }
}
