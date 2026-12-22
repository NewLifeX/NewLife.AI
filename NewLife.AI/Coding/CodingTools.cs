using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using NewLife.AI.Tools;
using NewLife.Collections;

namespace NewLife.AI.Coding;

/// <summary>编码专用工具集。提供文件读写、目录浏览、代码搜索、命令执行和用户交互等 8 个工具，通过 ToolRegistry 注册后供 AI 模型调用</summary>
/// <remarks>
/// 支持工作区沙箱：设置 WorkspacePath 后，所有文件操作限制在工作区范围内；超出范围的操作需通过 ApprovalProvider 审批。
/// </remarks>
/// <remarks>初始化编码工具集并指定工作区路径</remarks>
/// <param name="workspacePath">工作区根路径</param>
public class CodingTools(String? workspacePath = null)
{
    /// <summary>命令执行超时上限（毫秒）。10 分钟，RunCommandAsync 与 GetErrorsAsync 共用（A-20）</summary>
    private const Int32 MaxCommandTimeoutMs = 600_000;

    /// <summary>内容搜索跳过目录。统一以 / 分隔，兼容 Windows 与 Linux/macOS</summary>
    private static readonly String[] _skipDirs = ["/obj/", "/bin/", "/node_modules/", "/.git/", "/dist/", "/out/", "/TestResults/"];

    #region 属性
    /// <summary>工作区根路径。设置后所有文件操作限制在此范围内；为 null 时不限制</summary>
    public String? WorkspacePath { get; set; } = workspacePath;

    /// <summary>工具审批提供者。工作区外的文件操作需经此审批；为 null 时直接拒绝</summary>
    public IToolApprovalProvider? ApprovalProvider { get; set; }

    /// <summary>用户输入提供者。设置后 AskUserAsync 通过此委托获取用户回答，而非阻塞控制台读取；常用于自动化测试场景</summary>
    public Func<String, String>? UserInputProvider { get; set; }
    #endregion

    #region 文件读写

    /// <summary>读取指定文件的内容，支持行范围截取</summary>
    /// <param name="path">相对于工作区的文件路径</param>
    /// <param name="startLine">起始行号（1-based），不指定则从第一行开始</param>
    /// <param name="endLine">结束行号（含），不指定则读到末尾</param>
    /// <returns>文件内容，含行号前缀</returns>
    [ToolDescription("read_file")]
    [DisplayName("Read File")]
    [Description("Read the content of a file, with optional line-range selection. Returns text prefixed with line numbers")]
    public Task<String> ReadFileAsync(
        [Description("File path relative to the workspace")] String path,
        [Description("Start line number (1-based); omit to read from the first line")] Int32? startLine = null,
        [Description("End line number (inclusive); omit to read to the end")] Int32? endLine = null)
    {
        var fullPath = ResolvePath(path);
        if (fullPath == null) return Task.FromResult("Error: 路径超出工作区范围，访问被拒绝");

        if (!File.Exists(fullPath))
            return Task.FromResult($"Error: 文件不存在 - {path}");

        try
        {
            // A-22：改用惰性 ReadLines 按需读取，仅请求小范围时避免全量读入大文件
            var from = startLine ?? 1;
            var to = endLine ?? Int32.MaxValue;

            // 边界保护
            if (from < 1) from = 1;
            if (to < from) return Task.FromResult($"Error: 起始行 {from} 大于结束行 {to}");

            var sb = Pool.StringBuilder.Get();
            try
            {
                var totalLines = 0;
                var appended = 0;
                foreach (var line in File.ReadLines(fullPath))
                {
                    totalLines++;
                    if (totalLines < from) continue;
                    if (totalLines > to) break;

                    sb.AppendLine($"{totalLines,6}: {line}");
                    appended++;
                }

                if (appended == 0)
                    return Task.FromResult($"Error: 起始行 {from} 超出文件总行数 {totalLines}");

                // 修正 header（先插入行数信息再输出，避免大文件前缀信息缺失）
                var header = $"// {path} (lines {from}-{Math.Min(to, totalLines)} of {totalLines})\n";
                var body = sb.ToString();
                if (to < totalLines)
                    body += $"// ... ({totalLines - to} more lines omitted)";

                return Task.FromResult(header + body);
            }
            finally
            {
                // 提前返回与异常路径都必须归还池化实例
                sb.Return(true);
            }
        }
        catch (Exception ex)
        {
            return Task.FromResult($"Error: 读取文件失败 - {ex.Message}");
        }
    }

    /// <summary>创建或覆盖文件内容</summary>
    /// <param name="path">相对于工作区的文件路径</param>
    /// <param name="content">要写入的文件内容</param>
    /// <returns>写入结果</returns>
    [ToolDescription("write_file")]
    [DisplayName("Write File")]
    [Description("Create a file or overwrite its content. Writing outside the workspace requires approval")]
    public async Task<String> WriteFileAsync(
        [Description("File path relative to the workspace")] String path,
        [Description("Content to write")] String content)
    {
        var fullPath = ResolvePath(path);
        if (fullPath == null)
        {
            // 工作区外路径：相对路径必须以工作区为基准解析，避免审批一个路径、实际写到进程当前目录
            fullPath = ResolveOutsidePath(path);
            if (fullPath == null) return "Error: 路径无效";

            var approved = await TryApproveAsync("write_file", $"{path} -> {fullPath}");
            if (!approved) return "Error: 路径超出工作区范围，审批未通过";
        }

        try
        {
            var dir = Path.GetDirectoryName(fullPath);
            if (!String.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var existed = File.Exists(fullPath);
            File.WriteAllText(fullPath, content);

            var size = content.Length;
            return existed
                ? $"已覆盖文件: {path} ({size} 字符)"
                : $"已创建文件: {path} ({size} 字符)";
        }
        catch (Exception ex)
        {
            return $"Error: 写入文件失败 - {ex.Message}";
        }
    }

    #endregion

    #region 目录浏览

    /// <summary>列出目录结构，以树形文本展示</summary>
    /// <param name="path">相对于工作区的目录路径，不指定则为工作区根目录</param>
    /// <param name="maxDepth">最大递归深度，默认 2</param>
    /// <returns>树形目录结构文本</returns>
    [ToolDescription("list_dir")]
    [DisplayName("List Directory")]
    [Description("List a directory tree as text, with an optional recursion depth limit")]
    public Task<String> ListDirAsync(
        [Description("Directory path relative to the workspace; defaults to the workspace root")] String? path = null,
        [Description("Maximum recursion depth. Default 2")] Int32? maxDepth = 2)
    {
        var targetPath = String.IsNullOrEmpty(path) ? WorkspacePath : ResolvePath(path);
        if (targetPath == null) return Task.FromResult("Error: 路径超出工作区范围");

        if (!Directory.Exists(targetPath))
            return Task.FromResult($"Error: 目录不存在 - {path ?? WorkspacePath}");

        try
        {
            var depth = maxDepth ?? 2;
            if (depth < 1) depth = 1;
            if (depth > 5) depth = 5;

            var sb = Pool.StringBuilder.Get();
            sb.AppendLine(targetPath);
            ListDirRecursive(targetPath, "", depth, sb);
            return Task.FromResult(sb.Return(true));
        }
        catch (Exception ex)
        {
            return Task.FromResult($"Error: 列出目录失败 - {ex.Message}");
        }
    }

    private void ListDirRecursive(String dir, String indent, Int32 remainingDepth, StringBuilder sb)
    {
        if (remainingDepth <= 0) return;

        try
        {
            var entries = Directory.GetFileSystemEntries(dir)
                .OrderBy(e => (File.GetAttributes(e) & FileAttributes.Directory) == 0)
                .ThenBy(e => Path.GetFileName(e))
                .Take(200) // 限制单层数量
                .ToList();

            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var isLast = i == entries.Count - 1;
                var prefix = isLast ? "└── " : "├── ";
                var childIndent = isLast ? "    " : "│   ";
                var name = Path.GetFileName(entry);

                var attributes = File.GetAttributes(entry);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    // 链接可能指向工作区外，只显示链接自身，不递归跟随
                    sb.AppendLine($"{indent}{prefix}{name}");
                }
                else if ((attributes & FileAttributes.Directory) != 0)
                {
                    sb.AppendLine($"{indent}{prefix}{name}/");
                    ListDirRecursive(entry, indent + childIndent, remainingDepth - 1, sb);
                }
                else
                {
                    sb.AppendLine($"{indent}{prefix}{name}");
                }
            }
        }
        catch
        {
            // 权限不足时静默跳过
            sb.AppendLine($"{indent}... (无法访问)");
        }
    }

    #endregion

    #region 代码搜索

    /// <summary>按文件名模式搜索文件</summary>
    /// <param name="pattern">glob 模式，如 **/*.cs、*.json、src/**/*.ts</param>
    /// <param name="path">搜索起始目录，默认工作区根</param>
    /// <returns>匹配的文件路径列表</returns>
    [ToolDescription("glob_search")]
    [DisplayName("File Search")]
    [Description("Search files by name pattern; supports ** recursive matching")]
    public Task<String> GlobSearchAsync(
        [Description("glob pattern, e.g. **/*.cs")] String pattern,
        [Description("Directory to start searching from; defaults to the workspace root")] String? path = null)
    {
        var baseRoot = String.IsNullOrEmpty(path) ? WorkspacePath : ResolvePath(path);
        if (baseRoot == null) return Task.FromResult("Error: 搜索路径超出工作区范围");
        if (!Directory.Exists(baseRoot))
            return Task.FromResult($"Error: 目录不存在 - {path ?? WorkspacePath}");

        try
        {
            var normalizedPattern = pattern?.Replace('\\', '/').Trim() ?? String.Empty;
            if (normalizedPattern.Length == 0)
                return Task.FromResult("Error: 文件搜索模式不能为空");
            if (Path.IsPathRooted(normalizedPattern) || normalizedPattern.StartsWith("/", StringComparison.Ordinal))
                return Task.FromResult("Error: 文件搜索模式不能使用绝对路径");

            var parts = normalizedPattern.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
                return Task.FromResult("Error: 文件搜索模式不能为空");
            if (parts.Any(e => e == ".."))
                return Task.FromResult("Error: 文件搜索模式不能包含上级目录");

            var starIndex = Array.IndexOf(parts, "**");
            var recursive = starIndex >= 0;
            if (recursive && starIndex != parts.Length - 2)
                return Task.FromResult("Error: 仅支持“**/文件名”形式的递归匹配");

            var prefixCount = recursive ? starIndex : parts.Length - 1;
            var prefixParts = parts.Take(prefixCount).ToArray();
            if (prefixParts.Any(e => e.IndexOfAny(['*', '?']) >= 0))
                return Task.FromResult("Error: 目录部分不支持通配符，仅文件名部分支持 * 和 ?");

            var fileNamePattern = parts[^1];
            var searchRoot = baseRoot;
            if (prefixParts.Length > 0)
            {
                searchRoot = ResolvePath(Path.Combine(baseRoot, String.Join(Path.DirectorySeparatorChar.ToString(), prefixParts)));
                if (searchRoot == null)
                    return Task.FromResult("Error: 搜索路径超出工作区范围");
            }
            if (!Directory.Exists(searchRoot))
                return Task.FromResult($"Error: 目录不存在 - {path ?? WorkspacePath}");

            var results = GlobSearch(searchRoot, fileNamePattern, recursive, 200);
            if (results.Count == 0)
                return Task.FromResult($"未找到匹配 '{pattern}' 的文件");

            var sb = Pool.StringBuilder.Get();
            sb.AppendLine($"找到 {results.Count} 个匹配 '{pattern}' 的文件:");
            foreach (var file in results)
                sb.AppendLine($"  {GetRelativeDisplayPath(file)}");

            return Task.FromResult(sb.Return(true));
        }
        catch (Exception ex)
        {
            return Task.FromResult($"Error: 文件搜索失败 - {ex.Message}");
        }
    }

    private static List<String> GlobSearch(String root, String pattern, Boolean recursive, Int32 maxResults)
    {
        var results = new List<String>();
        if (recursive)
        {
            foreach (var file in EnumerateFilesSafe(root, pattern))
            {
                results.Add(file);
                if (results.Count >= maxResults) break;
            }
        }
        else
        {
            foreach (var file in Directory.GetFiles(root, pattern, SearchOption.TopDirectoryOnly))
            {
                if (IsReparsePoint(file)) continue;
                results.Add(file);
                if (results.Count >= maxResults) break;
            }
        }

        return results;
    }

    /// <summary>在文件内容中搜索匹配的文本模式</summary>
    /// <param name="pattern">正则表达式模式</param>
    /// <param name="includePattern">限定搜索的文件 glob 模式，如 **/*.cs</param>
    /// <param name="path">搜索起始目录，默认工作区根</param>
    /// <param name="maxResults">最大结果数，默认 50</param>
    /// <returns>匹配结果，每行格式：文件路径:行号: 匹配内容</returns>
    [ToolDescription("grep_search")]
    [DisplayName("Content Search")]
    [Description("Search file contents for text matching a regular expression, with file-type filtering and a result limit")]
    public Task<String> GrepSearchAsync(
        [Description("Regular expression pattern")] String pattern,
        [Description("File glob pattern to restrict the search, e.g. **/*.cs")] String? includePattern = null,
        [Description("Directory to start searching from; defaults to the workspace root")] String? path = null,
        [Description("Maximum number of results. Default 50")] Int32? maxResults = 50)
    {
        var searchRoot = String.IsNullOrEmpty(path) ? WorkspacePath : ResolvePath(path);
        if (searchRoot == null) return Task.FromResult("Error: 搜索路径超出工作区范围");
        if (!Directory.Exists(searchRoot))
            return Task.FromResult($"Error: 目录不存在 - {path ?? WorkspacePath}");

        var max = maxResults ?? 50;
        if (max < 1) max = 1;
        if (max > 200) max = 200;

        try
        {
            // A-73：LLM 提供的 pattern 不可信，加 2 秒匹配超时防 ReDoS；超时由外层 catch 捕获返回错误
            var regex = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(2));
            var filePattern = includePattern ?? "*";
            var results = new List<String>();
            var cancelled = false;

            // A-21：AllDirectories 遇无权限子目录整体抛异常，改为递归遍历跳过无权限目录
            var files = EnumerateFilesSafe(searchRoot, filePattern);

            foreach (var file in files)
            {
                if (IsSkippedPath(file)) continue;
                if (results.Count >= max) { cancelled = true; break; }

                try
                {
                    // 流式读取：命中上限或文件很大时无需把整份文件读入内存
                    var lineNo = 0;
                    foreach (var line in File.ReadLines(file))
                    {
                        lineNo++;
                        if (results.Count >= max) { cancelled = true; break; }
                        if (regex.IsMatch(line))
                        {
                            results.Add($"{GetRelativeDisplayPath(file)}:{lineNo}: {line.Trim()}");
                        }
                    }
                }
                catch
                {
                    // 跳过无法读取的文件
                }
            }

            if (results.Count == 0)
                return Task.FromResult($"未找到匹配 '{pattern}' 的内容");

            var sb = Pool.StringBuilder.Get();
            sb.AppendLine($"找到 {results.Count} 条匹配{(cancelled ? $"（已达上限 {max}）" : "")}:");
            foreach (var line in results)
            {
                sb.AppendLine($"  {line}");
            }

            return Task.FromResult(sb.Return(true));
        }
        catch (Exception ex)
        {
            return Task.FromResult($"Error: 内容搜索失败 - {ex.Message}");
        }
    }

    #endregion

    #region 命令执行

    /// <summary>执行 shell 命令并返回输出</summary>
    /// <param name="command">要执行的命令，如 dotnet build</param>
    /// <param name="workDir">工作目录，默认工作区根</param>
    /// <param name="timeout">超时秒数，默认 120 秒</param>
    /// <returns>命令的标准输出和标准错误</returns>
    [ToolDescription("run_command")]
    [DisplayName("Run Command")]
    [Description("Run a shell command and return its standard output and standard error. Running outside the workspace requires approval")]
    public async Task<String> RunCommandAsync(
        [Description("Command to run, e.g. dotnet build")] String command,
        [Description("Working directory; defaults to the workspace root")] String? workDir = null,
        [Description("Timeout in seconds. Default 120")] Int32? timeout = 120)
    {
        if (String.IsNullOrWhiteSpace(command))
            return "Error: 命令不能为空";

        var requestedWorkDir = workDir;
        var workingDir = String.IsNullOrEmpty(requestedWorkDir)
            ? WorkspacePath ?? Environment.CurrentDirectory
            : ResolvePath(requestedWorkDir);
        if (workingDir == null)
        {
            // 工作区外路径：相对路径以工作区为基准解析，审批信息同时给出原始路径与目标路径
            var targetPath = ResolveOutsidePath(requestedWorkDir);
            if (targetPath == null) return "Error: 工作目录无效";

            var approved = await TryApproveAsync("run_command", $"{command} (workDir: {requestedWorkDir} -> {targetPath})");
            if (!approved) return "Error: 工作目录超出工作区范围，审批未通过";
            workingDir = targetPath;
        }

        var timeoutMs = (timeout ?? 120) * 1000;
        if (timeoutMs < 1000) timeoutMs = 1000;
        if (timeoutMs > MaxCommandTimeoutMs) timeoutMs = MaxCommandTimeoutMs; // 最大 10 分钟

        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    // A-19：按平台选择 shell（原硬编码 cmd.exe 在 Unix/macOS 失效）
                    FileName = Environment.OSVersion.Platform == PlatformID.Win32NT ? "cmd.exe" : "/bin/sh",
                    Arguments = Environment.OSVersion.Platform == PlatformID.Win32NT ? $"/c {command}" : $"-c \"{command}\"",
                    WorkingDirectory = workingDir,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                },
            };

            var output = Pool.StringBuilder.Get();
            var error = Pool.StringBuilder.Get();

            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data != null) output.AppendLine(e.Data);
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data != null) error.AppendLine(e.Data);
            };

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(); } catch { }

                // A-18：超时路径归还池化 StringBuilder
                var timedOut = $"Error: 命令执行超时（{timeoutMs / 1000}秒）\n已捕获输出:\n{output.Return(true)}";
                error.Return(true);
                return timedOut;
            }

            process.WaitForExit();

            var sb = Pool.StringBuilder.Get();
            sb.AppendLine($"[exit code: {process.ExitCode}]");
            sb.AppendLine("[stdout]:");
            sb.Append(output.Return(true));
            sb.AppendLine("[stderr]:");
            sb.Append(error.Return(true));

            return sb.Return(true);
        }
        catch (Exception ex)
        {
            return $"Error: 命令执行失败 - {ex.Message}";
        }
    }

    /// <summary>获取项目的编译错误信息</summary>
    /// <param name="projectPath">项目文件路径或目录，默认工作区根</param>
    /// <returns>编译错误列表</returns>
    [ToolDescription("get_errors")]
    [DisplayName("Get Compile Errors")]
    [Description("Run dotnet build and parse the MSBuild-formatted error messages from the output")]
    public async Task<String> GetErrorsAsync(
        [Description("Project file path or directory; defaults to the workspace root")] String? projectPath = null)
    {
        var targetPath = String.IsNullOrEmpty(projectPath) ? WorkspacePath : ResolvePath(projectPath);
        if (targetPath == null) return "Error: 项目路径超出工作区范围";

        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "dotnet",
                    Arguments = "build --no-restore",
                    WorkingDirectory = targetPath,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                },
            };

            var output = Pool.StringBuilder.Get();

            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data != null) output.AppendLine(e.Data);
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data != null) output.AppendLine(e.Data);
            };

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            if (!process.WaitForExit(MaxCommandTimeoutMs))
            {
                try { process.Kill(); } catch { }
                // A-18：超时路径归还池化 StringBuilder
                output.Return(true);
                return "Error: dotnet build 执行超时";
            }

            process.WaitForExit();

            var raw = output.Return(true);

            // 解析 MSBuild 错误格式：path(line,col): error CODE: message
            var errorLines = new List<String>();
            var errorRegex = new Regex(@"^(.+?)\((\d+),(\d+)\):\s*(error|warning)\s+(\w+):\s*(.+)$", RegexOptions.Multiline);
            var matches = errorRegex.Matches(raw);

            if (matches.Count == 0)
            {
                if (process.ExitCode == 0)
                    return "编译成功，无错误";

                return $"编译失败 (exit code: {process.ExitCode})\n{raw}";
            }

            var sb = Pool.StringBuilder.Get();
            sb.AppendLine($"编译失败 (exit code: {process.ExitCode})，发现 {matches.Count} 条错误/警告:");
            foreach (Match match in matches)
            {
                var file = match.Groups[1].Value;
                var line = match.Groups[2].Value;
                var severity = match.Groups[4].Value.ToUpperInvariant();
                var code = match.Groups[5].Value;
                var message = match.Groups[6].Value;

                var relativePath = WorkspacePath != null && file.StartsWith(WorkspacePath, StringComparison.OrdinalIgnoreCase)
                    ? file[(WorkspacePath.Length + 1)..]
                    : file;

                sb.AppendLine($"  [{severity}] {relativePath}({line}): {code}: {message}");
            }

            return sb.Return(true);
        }
        catch (Exception ex)
        {
            return $"Error: 获取编译错误失败 - {ex.Message}";
        }
    }

    #endregion

    #region 用户交互

    /// <summary>向用户提问并获取回答。当 Agent 遇到不确定的情况时使用此工具暂停并请求用户输入</summary>
    /// <param name="question">向用户提出的问题</param>
    /// <returns>用户的回答</returns>
    [ToolDescription("ask_user")]
    [DisplayName("Ask User")]
    [Description("Pause and ask the user a question when the agent is uncertain. Only effective in a console environment")]
    public Task<String> AskUserAsync(
        [Description("Question to ask the user")] String question)
    {
        // 如果注入了 UserInputProvider，优先通过回调获取回答（不阻塞控制台，适用于自动化测试）
        if (UserInputProvider != null)
            return Task.FromResult(UserInputProvider(question));

        Console.WriteLine();
        Console.WriteLine(L.T("🤖 [Agent question] {0}", question));
        Console.Write("👤 [Your answer] > ");
        var answer = Console.ReadLine();
        return Task.FromResult(answer ?? "");
    }

    #endregion

    #region 辅助

    /// <summary>递归枚举文件，跳过无权限访问的目录（A-21）。Directory.GetFiles(AllDirectories) 遇无权限目录整体抛异常</summary>
    /// <param name="root">搜索根目录</param>
    /// <param name="filePattern">文件 glob 模式，如 *.cs</param>
    /// <returns>匹配文件的完整路径流</returns>
    private static IEnumerable<String> EnumerateFilesSafe(String root, String filePattern)
    {
        var stack = new Stack<String>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var dir = stack.Pop();
            String[] files;
            String[] dirs;
            try
            {
                files = Directory.GetFiles(dir, filePattern, SearchOption.TopDirectoryOnly);
                dirs = Directory.GetDirectories(dir);
            }
            catch (UnauthorizedAccessException)
            {
                // 无权限目录：跳过该目录继续
                continue;
            }
            catch (IOException)
            {
                // IO 异常（如目录被占用）：跳过继续
                continue;
            }

            foreach (var f in files)
            {
                if (!IsReparsePoint(f)) yield return f;
            }

            // 按字典序压栈，保证遍历顺序可预期
            foreach (var d in dirs.OrderByDescending(x => x, StringComparer.OrdinalIgnoreCase))
            {
                if (!IsReparsePoint(d)) stack.Push(d);
            }
        }
    }

    private static Boolean IsReparsePoint(String path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch
        {
            return false;
        }
    }

    private Boolean ContainsReparsePoint(String workspaceRoot, String fullPath)
    {
        if (fullPath.Length <= workspaceRoot.Length) return false;

        var relative = fullPath.Substring(workspaceRoot.Length)
            .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (relative.Length == 0) return false;

        var current = workspaceRoot;
        foreach (var segment in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(current);
            }
            catch (FileNotFoundException)
            {
                return false;
            }
            catch (DirectoryNotFoundException)
            {
                return false;
            }
            catch
            {
                return true;
            }

            if ((attributes & FileAttributes.ReparsePoint) != 0) return true;
        }

        return false;
    }

    private static StringComparison PathComparison
        => Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static String TrimTrailingSeparators(String path)
    {
        var root = Path.GetPathRoot(path) ?? String.Empty;
        return path.Length > root.Length ? path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : path;
    }

    private static Boolean IsWithinDirectory(String path, String directory, StringComparison comparison)
    {
        if (String.Equals(path, directory, comparison)) return true;
        if (directory.Length == 0) return false;
        if (directory[directory.Length - 1] == Path.DirectorySeparatorChar || directory[directory.Length - 1] == Path.AltDirectorySeparatorChar)
            return path.StartsWith(directory, comparison);

        return path.StartsWith(directory + Path.DirectorySeparatorChar, comparison)
            || (Path.AltDirectorySeparatorChar != Path.DirectorySeparatorChar && path.StartsWith(directory + Path.AltDirectorySeparatorChar, comparison));
    }

    private String GetRelativeDisplayPath(String file)
    {
        if (WorkspacePath.IsNullOrEmpty()) return file;

        var normalizedWorkspace = TrimTrailingSeparators(Path.GetFullPath(WorkspacePath));
        var normalizedFile = TrimTrailingSeparators(Path.GetFullPath(file));
        if (!IsWithinDirectory(normalizedFile, normalizedWorkspace, PathComparison)) return file;
        if (normalizedFile.Length == normalizedWorkspace.Length) return normalizedFile;

        return normalizedFile.Substring(normalizedWorkspace.Length)
            .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    /// <summary>判断文件是否位于构建产物或依赖目录。路径统一为 / 分隔后按忽略大小写匹配，兼容 Windows 与 Linux/macOS</summary>
    /// <param name="file">文件完整路径</param>
    /// <returns>应跳过时返回 true</returns>
    internal static Boolean IsSkippedPath(String file)
    {
        var normalized = file.Replace('\\', '/');
        foreach (var dir in _skipDirs)
        {
            if (normalized.IndexOf(dir, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        }
        return false;
    }

    /// <summary>解析并验证路径。在工作区内返回全路径，超出范围返回 null</summary>
    /// <param name="path">待解析路径，可为 null（null/空白时返回工作区根）</param>
    private String? ResolvePath(String? path)
    {
        if (String.IsNullOrWhiteSpace(path)) return WorkspacePath;

        try
        {
            // 相对路径：先与工作区根组合，避免 Path.GetFullPath 基于当前目录解析
            if (!Path.IsPathRooted(path) && !String.IsNullOrEmpty(WorkspacePath))
                path = Path.Combine(WorkspacePath, path);

            var fullPath = Path.GetFullPath(path);

            // 未设置工作区时不限制
            if (String.IsNullOrEmpty(WorkspacePath)) return fullPath;

            var normalizedWorkspace = TrimTrailingSeparators(Path.GetFullPath(WorkspacePath));
            var normalizedPath = TrimTrailingSeparators(fullPath);

            // 前缀匹配必须校验目录分隔符边界，并拒绝路径中任一已存在的符号链接/联接点，避免工作区内链接逃逸
            return IsWithinDirectory(normalizedPath, normalizedWorkspace, PathComparison)
                && !ContainsReparsePoint(normalizedWorkspace, normalizedPath)
                ? fullPath
                : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>解析工作区外路径。相对路径以工作区为基准，避免按进程当前目录解析导致审批路径与实际路径不一致</summary>
    /// <param name="path">原始路径</param>
    /// <returns>全路径；空白或无效路径返回 null</returns>
    private String? ResolveOutsidePath(String? path)
    {
        if (String.IsNullOrWhiteSpace(path)) return null;

        try
        {
            // 相对路径：先与工作区根组合，保持与 ResolvePath 一致的语义
            if (!Path.IsPathRooted(path) && !String.IsNullOrEmpty(WorkspacePath))
                path = Path.Combine(WorkspacePath, path);

            var fullPath = Path.GetFullPath(path);
            if (!WorkspacePath.IsNullOrEmpty())
            {
                var normalizedWorkspace = TrimTrailingSeparators(Path.GetFullPath(WorkspacePath));
                var normalizedPath = TrimTrailingSeparators(fullPath);
                // 词法上仍在工作区内的路径却未通过 ResolvePath，通常是符号链接/联接点；不能把审批提示伪装成外部普通路径
                if (IsWithinDirectory(normalizedPath, normalizedWorkspace, PathComparison)) return null;
            }
            return fullPath;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>尝试审批工作区外的操作</summary>
    private async Task<Boolean> TryApproveAsync(String toolName, String details)
    {
        if (ApprovalProvider == null) return false;

        try
        {
            var result = await ApprovalProvider.RequestApprovalAsync(
                toolName,
                $"工作区外操作: {details}",
                CancellationToken.None);
            return result.Approved;
        }
        catch
        {
            return false;
        }
    }

    #endregion
}
