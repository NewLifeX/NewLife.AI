using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NewLife.AI.Coding;
using NewLife.AI.Tools;
using Xunit;

namespace XUnitTest.Coding;

/// <summary>编码工具集单元测试</summary>
[DisplayName("编码工具集测试")]
public class CodingToolsTests : IDisposable
{
    private readonly String _tempDir;
    private readonly CodingTools _tools;

    public CodingToolsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"CodingToolsTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);

        // 创建测试文件
        File.WriteAllText(Path.Combine(_tempDir, "test.cs"), """
// Test file
using System;

namespace Test;

public class TestClass
{
    public String GetName() => "test";
    
    private Int32 _count;
    
    public void DoSomething()
    {
        _count++;
    }
}
""");

        File.WriteAllText(Path.Combine(_tempDir, "readme.md"), "# Test Project\n\nThis is a test project.");

        // 创建子目录
        var subDir = Path.Combine(_tempDir, "SubDir");
        Directory.CreateDirectory(subDir);
        File.WriteAllText(Path.Combine(subDir, "nested.cs"), "// nested file");

        _tools = new CodingTools(_tempDir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_tempDir, true); } catch { }
    }

    #region read_file

    [Fact]
    [DisplayName("read_file—有效路径返回内容")]
    public async Task ReadFile_ValidPath_ReturnsContent()
    {
        var result = await _tools.ReadFileAsync("test.cs");

        Assert.Contains("public class TestClass", result);
        Assert.Contains("using System;", result);
    }

    [Fact]
    [DisplayName("read_file—行范围截取正确")]
    public async Task ReadFile_LineRange_ReturnsCorrectLines()
    {
        // 使用独立的测试文件避免被其他测试覆盖
        var testFile = Path.Combine(_tempDir, "linetest.cs");
        File.WriteAllText(testFile, """
// Line 1
// Line 2
// Line 3
// Line 4
// Line 5
// Line 6
// Line 7
// Line 8 - Target
// Line 9 - Target
// Line 10 - Target
""");

        var result = await _tools.ReadFileAsync("linetest.cs", startLine: 8, endLine: 10);

        Assert.Contains("lines 8-10", result);
        Assert.Contains("Line 8 - Target", result);
        Assert.Contains("Line 10 - Target", result);
    }

    [Fact]
    [DisplayName("read_file—不存在的文件返回错误")]
    public async Task ReadFile_NonexistentFile_ReturnsError()
    {
        var result = await _tools.ReadFileAsync("nonexistent.cs");

        Assert.StartsWith("Error:", result);
    }

    [Fact]
    [DisplayName("read_file—工作区外路径被拒绝")]
    public async Task ReadFile_OutsideWorkspace_Denied()
    {
        // 与工作区同级的兄弟路径（跨平台绝对路径），确保位于工作区之外
        var outside = Path.Combine(Path.GetDirectoryName(_tempDir.TrimEnd(Path.DirectorySeparatorChar))!, $"{Path.GetFileName(_tempDir)}_outside", "secret.txt");
        var result = await _tools.ReadFileAsync(outside);

        Assert.Contains("Error", result);
        Assert.Contains("超出工作区", result);
    }

    [Fact]
    [DisplayName("read_file—前缀相同的兄弟目录被拒绝（沙箱边界校验）")]
    public async Task ReadFile_PrefixSiblingDir_Denied()
    {
        // 构造一个与工作区前缀相同但实际是兄弟目录的路径（A-13：此前 StartsWith 前缀匹配会误放行）
        var sibling = _tempDir + "2";
        Directory.CreateDirectory(sibling);
        try
        {
            File.WriteAllText(Path.Combine(sibling, "secret.cs"), "// secret");

            // 绝对路径指向兄弟目录
            var result = await _tools.ReadFileAsync(Path.Combine(sibling, "secret.cs"));

            Assert.Contains("Error", result);
            Assert.Contains("超出工作区", result);
        }
        finally
        {
            try { Directory.Delete(sibling, true); } catch { }
        }
    }

    #endregion

    #region write_file

    [Fact]
    [DisplayName("write_file—新建文件成功")]
    public async Task WriteFile_NewFile_Succeeds()
    {
        var result = await _tools.WriteFileAsync("newfile.cs", "// new file content");

        Assert.Contains("已创建文件", result);
        Assert.True(File.Exists(Path.Combine(_tempDir, "newfile.cs")));
        Assert.Equal("// new file content", File.ReadAllText(Path.Combine(_tempDir, "newfile.cs")));
    }

    [Fact]
    [DisplayName("write_file—覆盖已有文件")]
    public async Task WriteFile_Overwrite_Succeeds()
    {
        var result = await _tools.WriteFileAsync("test.cs", "// overwritten");

        Assert.Contains("已覆盖文件", result);
        Assert.Equal("// overwritten", File.ReadAllText(Path.Combine(_tempDir, "test.cs")));
    }

    [Fact]
    [DisplayName("write_file—工作区外写入被拒绝")]
    public async Task WriteFile_OutsideWorkspace_Denied()
    {
        // 与工作区同级的兄弟路径（跨平台绝对路径），确保位于工作区之外
        var outside = Path.Combine(Path.GetDirectoryName(_tempDir.TrimEnd(Path.DirectorySeparatorChar))!, $"{Path.GetFileName(_tempDir)}_outside", "outside.txt");
        var result = await _tools.WriteFileAsync(outside, "test");

        Assert.Contains("Error", result);
        Assert.Contains("超出工作区", result);
    }

    [Fact]
    [DisplayName("write_file—工作区外相对路径按工作区基准解析并审批")]
    public async Task WriteFile_OutsideWorkspace_RelativePath_UsesWorkspaceBase()
    {
        var outsideName = $"{Path.GetFileName(_tempDir)}_outside_{Guid.NewGuid():N}";
        var parent = Path.GetDirectoryName(_tempDir.TrimEnd(Path.DirectorySeparatorChar))!;
        var outsideDir = Path.Combine(parent, outsideName);
        var relativePath = Path.Combine("..", outsideName, "approved.txt");

        var provider = new RecordingApprovalProvider();
        _tools.ApprovalProvider = provider;
        try
        {
            var result = await _tools.WriteFileAsync(relativePath, "approved-content");

            var expected = Path.Combine(outsideDir, "approved.txt");
            Assert.True(File.Exists(expected), $"预期写入 {expected}，实际结果：{result}");
            Assert.Equal("approved-content", File.ReadAllText(expected));
            Assert.Single(provider.Calls);
            Assert.Contains(relativePath, provider.Calls[0].Details);
            Assert.Contains(expected, provider.Calls[0].Details);
        }
        finally
        {
            if (Directory.Exists(outsideDir)) Directory.Delete(outsideDir, true);
        }
    }

    #endregion

    #region list_dir

    [Fact]
    [DisplayName("list_dir—根目录返回树形结构")]
    public async Task ListDir_Root_ReturnsTree()
    {
        var result = await _tools.ListDirAsync();

        Assert.Contains(_tempDir, result);
        Assert.Contains("test.cs", result);
        Assert.Contains("readme.md", result);
    }

    [Fact]
    [DisplayName("list_dir—maxDepth 限制生效")]
    public async Task ListDir_MaxDepth_RespectsLimit()
    {
        // depth=1 不应包含 SubDir 内的文件
        var result = await _tools.ListDirAsync(maxDepth: 1);

        Assert.Contains("SubDir/", result);
        Assert.DoesNotContain("nested.cs", result);
    }

    #endregion

    #region glob_search

    [Fact]
    [DisplayName("glob_search—找到 .cs 文件")]
    public async Task GlobSearch_CsFiles_FindsResults()
    {
        var result = await _tools.GlobSearchAsync("*.cs");

        Assert.Contains("test.cs", result);
        Assert.DoesNotContain("readme.md", result);
    }

    [Fact]
    [DisplayName("glob_search—** 递归匹配")]
    public async Task GlobSearch_Recursive_FindsNested()
    {
        var result = await _tools.GlobSearchAsync("**/*.cs");

        Assert.Contains("test.cs", result);
        Assert.Contains("nested.cs", result);
    }

    #endregion

    #region grep_search

    [Fact]
    [DisplayName("grep_search—已知模式找到结果")]
    public async Task GrepSearch_KnownPattern_FindsMatches()
    {
        var result = await _tools.GrepSearchAsync("TestClass");

        Assert.Contains("test.cs:", result);
        Assert.Contains("TestClass", result);
    }

    [Fact]
    [DisplayName("grep_search—maxResults 截断生效")]
    public async Task GrepSearch_MaxResults_Truncates()
    {
        // 使用宽泛模式，验证结果数限制
        var result = await _tools.GrepSearchAsync(".", maxResults: 1);

        Assert.Contains("找到 1 条匹配", result);
    }

    [Fact]
    [DisplayName("grep_search—跳过目录识别兼容 Unix 分隔符")]
    public void IsSkippedPath_UnixSeparators()
    {
        Assert.True(CodingTools.IsSkippedPath("/repo/node_modules/pkg/a.cs"));
        Assert.True(CodingTools.IsSkippedPath("/repo/obj/Debug/a.cs"));
        Assert.True(CodingTools.IsSkippedPath("/repo/.git/objects/a.cs"));
        Assert.False(CodingTools.IsSkippedPath("/repo/src/a.cs"));
    }

    [Fact]
    [DisplayName("grep_search—跳过 node_modules/obj/bin 等目录")]
    public async Task GrepSearch_SkipsBuildAndDependencyDirs()
    {
        var marker = "SKIP_MARKER_" + Guid.NewGuid().ToString("N");
        var skipDirs = new[] { "node_modules/pkg", "obj/Debug", "bin/Release", ".git/objects", "dist", "out", "TestResults" };
        foreach (var dir in skipDirs)
        {
            var path = Path.Combine(_tempDir, dir.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, "skip.cs"), marker);
        }
        File.WriteAllText(Path.Combine(_tempDir, "keep.cs"), marker);

        var result = await _tools.GrepSearchAsync(marker);

        Assert.Contains("keep.cs", result);
        Assert.DoesNotContain("skip.cs", result);
    }

    #endregion

    #region run_command

    [Fact]
    [DisplayName("run_command—工作区外相对目录审批信息包含原始路径")]
    public async Task RunCommand_OutsideWorkspace_ApprovalDetailsIncludePath()
    {
        var outsideName = $"{Path.GetFileName(_tempDir)}_cmd_{Guid.NewGuid():N}";
        var parent = Path.GetDirectoryName(_tempDir.TrimEnd(Path.DirectorySeparatorChar))!;
        var outsideDir = Path.Combine(parent, outsideName);
        Directory.CreateDirectory(outsideDir);

        var relativePath = Path.Combine("..", outsideName);
        var provider = new RecordingApprovalProvider();
        _tools.ApprovalProvider = provider;
        try
        {
            var result = await _tools.RunCommandAsync("echo ok", relativePath, timeout: 30);

            Assert.Single(provider.Calls);
            Assert.Contains(relativePath, provider.Calls[0].Details);
            Assert.Contains(outsideDir, provider.Calls[0].Details);
            Assert.Contains("exit code: 0", result);
        }
        finally
        {
            if (Directory.Exists(outsideDir)) Directory.Delete(outsideDir, true);
        }
    }

    #endregion

    #region ask_user

    [Fact]
    [DisplayName("ask_user—通过 UserInputProvider 回调返回回答")]
    public async Task AskUser_ReturnsAnswer()
    {
        // 注入模拟输入提供者，避免 Console.ReadLine 阻塞测试
        _tools.UserInputProvider = q => $"回答: {q}";

        var result = await _tools.AskUserAsync("测试问题");

        Assert.NotNull(result);
        Assert.Contains("测试问题", result);
        Assert.Equal("回答: 测试问题", result);
    }

    #endregion

    #region 边界

    [Fact]
    [DisplayName("工作区路径为空时不限制访问")]
    public async Task WorkspaceNull_NoRestriction()
    {
        var unboundTools = new CodingTools();
        var tempFile = Path.Combine(_tempDir, "test.cs");

        var result = await unboundTools.ReadFileAsync(tempFile);
        Assert.Contains("TestClass", result);
    }

    #endregion

    #region 沙盒绕过

    [Fact]
    [DisplayName("glob_search—拒绝上级目录和绝对路径模式，不泄露工作区外文件名")]
    public async Task GlobSearch_TraversalAndRootedPattern_Rejected()
    {
        var outsideName = $"{Path.GetFileName(_tempDir)}_glob_{Guid.NewGuid():N}";
        var parent = Path.GetDirectoryName(_tempDir.TrimEnd(Path.DirectorySeparatorChar))!;
        var outsideDir = Path.Combine(parent, outsideName);
        Directory.CreateDirectory(outsideDir);
        File.WriteAllText(Path.Combine(outsideDir, "secret.txt"), "GLOB-SECRET");
        try
        {
            var traversal = await _tools.GlobSearchAsync($"../{outsideName}/*.txt");
            Assert.StartsWith("Error:", traversal);
            Assert.DoesNotContain("secret.txt", traversal);

            var rooted = await _tools.GlobSearchAsync(Path.Combine(outsideDir, "*.txt"));
            Assert.StartsWith("Error:", rooted);
            Assert.DoesNotContain("secret.txt", rooted);
        }
        finally
        {
            try { Directory.Delete(outsideDir, true); } catch { }
        }
    }

    [Fact]
    [DisplayName("工作区内链接（符号链接/联接点）不能读写、列举或递归搜索工作区外")]
    public async Task ReparsePoint_DoesNotEscapeWorkspace()
    {
        var outsideName = $"{Path.GetFileName(_tempDir)}_linked_{Guid.NewGuid():N}";
        var parent = Path.GetDirectoryName(_tempDir.TrimEnd(Path.DirectorySeparatorChar))!;
        var outsideDir = Path.Combine(parent, outsideName);
        Directory.CreateDirectory(outsideDir);
        var mark = "REPARSE_MARKER_" + Guid.NewGuid().ToString("N");
        File.WriteAllText(Path.Combine(outsideDir, "outside-secret.txt"), mark);
        var linkPath = Path.Combine(_tempDir, "linked-outside");
        Assert.True(TryCreateDirectoryLink(linkPath, outsideDir), "当前环境无法创建目录链接，测试无法验证链接逃逸");
        try
        {
            var read = await _tools.ReadFileAsync("linked-outside/outside-secret.txt");
            Assert.StartsWith("Error:", read);
            Assert.DoesNotContain(mark, read);

            var write = await _tools.WriteFileAsync("linked-outside/escaped.txt", "ESCAPED");
            Assert.StartsWith("Error:", write);
            Assert.False(File.Exists(Path.Combine(outsideDir, "escaped.txt")));

            var list = await _tools.ListDirAsync("linked-outside");
            Assert.StartsWith("Error:", list);
            Assert.DoesNotContain("outside-secret.txt", list);

            var glob = await _tools.GlobSearchAsync("**/*.txt");
            Assert.DoesNotContain("outside-secret.txt", glob);

            var globDirect = await _tools.GlobSearchAsync("*.txt", "linked-outside");
            Assert.StartsWith("Error:", globDirect);

            var grep = await _tools.GrepSearchAsync(mark);
            Assert.StartsWith("未找到匹配", grep);
        }
        finally
        {
            RemoveDirectoryLink(linkPath);
            try { Directory.Delete(outsideDir, true); } catch { }
        }
    }

    [Fact]
    [DisplayName("路径大小写语义跟随平台：Windows 忽略大小写，类 Unix 区分大小写")]
    public async Task PathCase_UsesPlatformSemantics()
    {
        var variant = Path.Combine(_tempDir.ToUpperInvariant(), "test.cs");
        var result = await _tools.ReadFileAsync(variant);

        if (Path.DirectorySeparatorChar == '\\')
            Assert.Contains("public class TestClass", result);
        else
            Assert.StartsWith("Error:", result);
    }

    private static Boolean TryCreateDirectoryLink(String linkPath, String targetPath)
    {
        try
        {
            Directory.CreateSymbolicLink(linkPath, targetPath);
            if (IsReparsePointForTest(linkPath)) return true;
        }
        catch
        {
            // Windows 普通用户无符号链接权限时改试 junction
        }

        if (Path.DirectorySeparatorChar != '\\') return false;

        try
        {
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{linkPath}\" \"{targetPath}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            process?.WaitForExit(5000);
            return Directory.Exists(linkPath) && IsReparsePointForTest(linkPath);
        }
        catch
        {
            return false;
        }
    }

    private static Boolean IsReparsePointForTest(String path)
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

    private static void RemoveDirectoryLink(String linkPath)
    {
        try
        {
            if (Path.DirectorySeparatorChar == '\\')
            {
                using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c rmdir \"{linkPath}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                });
                process?.WaitForExit(5000);
            }
            else if (Directory.Exists(linkPath))
            {
                Directory.Delete(linkPath);
            }
        }
        catch
        {
            // 清理失败不掩盖断言结果
        }
    }

    #endregion

    private sealed class RecordingApprovalProvider : IToolApprovalProvider
    {
        public List<(String ToolName, String? Details)> Calls { get; } = [];

        public Task<ToolApprovalResult> RequestApprovalAsync(String toolName, String? argumentsJson, CancellationToken cancellationToken = default)
        {
            Calls.Add((toolName, argumentsJson));
            return Task.FromResult(ToolApprovalResult.Allow);
        }
    }
}
