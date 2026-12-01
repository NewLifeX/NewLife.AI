using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NewLife.ChatAI.Entity;
using NewLife.ChatAI.Tools;
using NewLife.Log;
using Xunit;
using XUnitTest.Gateway;

namespace XUnitTest.Tools;

/// <summary>自定义工具真实执行链路集成测试。SQL 走真实 SQLite 连接，HTTP 走本机 Kestrel 服务</summary>
[Collection("CustomToolIntegration")]
[Trait("Category", "Integration")]
public class CustomToolIntegrationTests : IClassFixture<ChatAIWebAppFactory>
{
    private readonly ChatAIWebAppFactory _factory;

    public CustomToolIntegrationTests(ChatAIWebAppFactory factory) => _factory = factory;

    [Fact]
    [DisplayName("SQL工具通过真实连接执行只读查询")]
    public void SqlTool_RealConnection_ReturnsMarkdownTable()
    {
        var connName = "CustomToolSql_" + Guid.NewGuid().ToString("N")[..8];
        var chatAiConn = XCode.DataAccessLayer.DAL.ConnStrs["ChatAI"];
        var cfg = new DbAccessConfig
        {
            ConnName = connName,
            DbType = "SQLite",
            ConnString = chatAiConn,
            Enable = true,
            Sort = 0,
        };

        try
        {
            cfg.Insert();

            var tool = new CustomTool
            {
                Name = "integration_sql_" + Guid.NewGuid().ToString("N")[..8],
                DisplayName = "集成测试SQL",
                ConnectorKind = (Int32)ConnectorKinds.Database,
                ConnectorId = cfg.Id,
                ToolType = (Int32)CustomToolTypes.Sql,
                Operation = """{"sql":"SELECT ConnName, DbType FROM DbAccessConfig WHERE ConnName = @name","maxRows":10,"timeout":10}""",
                Enable = true,
            };

            var text = new SqlToolExecutor(Logger.Null).Execute(tool, JsonSerializer.Serialize(new { name = connName }));

            Assert.Contains("共 1 行", text);
            Assert.Contains("| ConnName | DbType |", text);
            Assert.Contains(connName, text);
            Assert.Contains("SQLite", text);
        }
        finally
        {
            cfg.Delete();
        }
    }

    [Fact]
    [DisplayName("SQL工具缺少必填参数时明确报错")]
    public void SqlTool_MissingParameter_Throws()
    {
        var connName = "CustomToolSql_" + Guid.NewGuid().ToString("N")[..8];
        var cfg = new DbAccessConfig
        {
            ConnName = connName,
            DbType = "SQLite",
            ConnString = XCode.DataAccessLayer.DAL.ConnStrs["ChatAI"],
            Enable = true,
        };

        try
        {
            cfg.Insert();

            var tool = new CustomTool
            {
                Name = "integration_sql_" + Guid.NewGuid().ToString("N")[..8],
                ConnectorKind = (Int32)ConnectorKinds.Database,
                ConnectorId = cfg.Id,
                ToolType = (Int32)CustomToolTypes.Sql,
                Operation = """{"sql":"SELECT ConnName FROM DbAccessConfig WHERE ConnName = @name"}""",
                Enable = true,
            };

            var ex = Assert.Throws<InvalidOperationException>(() => new SqlToolExecutor(Logger.Null).Execute(tool, "{}"));
            Assert.Contains("name", ex.Message);
        }
        finally
        {
            cfg.Delete();
        }
    }

    [Fact]
    [DisplayName("HTTP工具真实调用本机服务并注入认证、参数与结果路径")]
    public async Task HttpTool_RealServer_InjectsAuthAndExtractsResult()
    {
        var app = WebApplication.CreateBuilder();
        app.WebHost.UseUrls("http://127.0.0.1:0");
        app.Logging.ClearProviders();
        var server = app.Build();

        String? path = null, query = null, auth = null, staticHeader = null, toolHeader = null, body = null;
        server.MapPost("/echo/{id}", async context =>
        {
            path = context.Request.Path.Value;
            query = context.Request.QueryString.Value;
            auth = context.Request.Headers.Authorization.ToString();
            staticHeader = context.Request.Headers["X-Static"].ToString();
            toolHeader = context.Request.Headers["X-Tool"].ToString();
            using var reader = new StreamReader(context.Request.Body);
            body = await reader.ReadToEndAsync();
            await context.Response.WriteAsJsonAsync(new
            {
                data = new
                {
                    items = new[] { new { id = 42, name = "星语" } },
                },
            });
        });

        await server.StartAsync();
        try
        {
            var address = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            var connector = new HttpConnector
            {
                Name = "integration_http_" + Guid.NewGuid().ToString("N")[..8],
                BaseUrl = address,
                AuthType = "Bearer",
                AuthToken = "sk-integration",
                Headers = """{"X-Static":"static-value"}""",
                Timeout = 5,
                NetworkPolicy = false,
                Enable = true,
            };

            try
            {
                connector.Insert();

                var tool = new CustomTool
                {
                    Name = "integration_http_" + Guid.NewGuid().ToString("N")[..8],
                    DisplayName = "集成测试HTTP",
                    ConnectorKind = (Int32)ConnectorKinds.HttpApi,
                    ConnectorId = connector.Id,
                    ToolType = (Int32)CustomToolTypes.Http,
                    Operation = """
                    {
                      "method": "POST",
                      "path": "/echo/{{id}}",
                      "queryParams": { "q": "{{q}}" },
                      "headers": { "X-Tool": "{{id}}" },
                      "bodyTemplate": "{\"name\":\"{{name}}\",\"auth\":\"{{auth}}\"}",
                      "resultPath": "data.items",
                      "maxChars": 2000
                    }
                    """,
                    Enable = true,
                };

                var text = await new HttpToolExecutor(Logger.Null).ExecuteAsync(
                    tool,
                    JsonSerializer.Serialize(new { id = "7", q = "a b", name = "星语\"x" })
                );

                Assert.Contains("\"id\":42", text.Replace(" ", ""));
                Assert.Equal("/echo/7", path);
                Assert.Equal("?q=a%20b", query);
                Assert.Equal("Bearer sk-integration", auth);
                Assert.Equal("static-value", staticHeader);
                Assert.Equal("7", toolHeader);
                Assert.Contains("\"name\":\"星语\\\"x\"", body);
                Assert.Contains("\"auth\":\"sk-integration\"", body);
            }
            finally
            {
                connector.Delete();
            }
        }
        finally
        {
            await server.StopAsync();
            await server.DisposeAsync();
        }
    }

    [Fact]
    [DisplayName("HTTP工具未配置令牌时拒绝认证占位")]
    public async Task HttpTool_MissingAuthToken_Throws()
    {
        var address = "http://127.0.0.1:1";
        var connector = new HttpConnector
        {
            Name = "integration_http_" + Guid.NewGuid().ToString("N")[..8],
            BaseUrl = address,
            AuthType = "Bearer",
            AuthToken = "",
            Timeout = 1,
            NetworkPolicy = false,
            Enable = true,
        };

        try
        {
            connector.Insert();

            var tool = new CustomTool
            {
                Name = "integration_http_" + Guid.NewGuid().ToString("N")[..8],
                ConnectorKind = (Int32)ConnectorKinds.HttpApi,
                ConnectorId = connector.Id,
                ToolType = (Int32)CustomToolTypes.Http,
                Operation = """{"method":"GET","path":"/x","headers":{"Authorization":"Bearer {{auth}}"}}""",
                Enable = true,
            };

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new HttpToolExecutor(Logger.Null).ExecuteAsync(tool, "{}"));
            Assert.True(ex.Message.Contains("token", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("令牌"), ex.Message);
        }
        finally
        {
            connector.Delete();
        }
    }
}
