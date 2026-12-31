using System.Collections.Concurrent;
using System.Data;
using NewLife;
using NewLife.Caching;
using NewLife.ChatAI.Tools;
using NewLife.Log;
using XCode;
using XCode.DataAccessLayer;

namespace NewLife.ChatAI.Services;

/// <summary>数据库架构信息服务。按连接开放级别合并整理元数据、代码实体与数据库反向工程</summary>
/// <remarks>
/// 表清单与结构来源优先级：整理元数据（DbTableSchema） &gt; 代码实体（Model.xml） &gt; 数据库反向工程。
/// 整理元数据表数据量小且不频繁修改，由 DbTableSchema 自身做 300 秒实体缓存与 XML 解析缓存。
/// </remarks>
/// <param name="cacheProvider">缓存提供者，用于 DAL 表缓存</param>
/// <param name="log">日志</param>
public class DbSchemaService(ICacheProvider cacheProvider, ILog log)
{
    #region 缓存

    /// <summary>DAL 表缓存（进程内缓存），10 分钟过期</summary>
    private ICache DalTableCache => cacheProvider.InnerCache;

    /// <summary>实体表缓存（连接名→表列表），永久有效</summary>
    private readonly ConcurrentDictionary<String, IList<IDataTable>> _entityTableCache = new(StringComparer.OrdinalIgnoreCase);

    #endregion

    #region 表架构搜索

    /// <summary>搜索匹配关键字的数据库表，按连接名分组返回</summary>
    /// <param name="keywords">搜索关键字，多个用逗号或空格分隔，不能为空</param>
    /// <param name="connName">限定连接名，为空则搜索所有连接</param>
    /// <param name="maxResults">最大返回条数，默认 10</param>
    /// <param name="failures">连接扫描失败信息收集列表</param>
    /// <param name="filter">结果过滤条件。在排序后、截取前执行，返回 false 的表被剔除</param>
    /// <returns>匹配的表字典（key=连接名, value=该连接下匹配的表列表）</returns>
    public IDictionary<String, IList<TableSchemaInfo>> SearchTables(String keywords, String? connName = null, Int32 maxResults = 10, IList<String>? failures = null, Func<IDataTable, Boolean>? filter = null)
    {
        if (keywords.IsNullOrEmpty()) throw new ArgumentNullException(nameof(keywords));

        // 解析关键字
        var kwList = new List<String>();
        foreach (var part in keywords.Split([',', '，', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            var kw = part.Trim();
            if (!kw.IsNullOrEmpty()) kwList.Add(kw);
        }
        if (kwList.Count == 0) throw new ArgumentException(Localization.Translate("keywords cannot be empty"), nameof(keywords));

        // 获取所有连接的表（按开放级别合并整理、实体与反向工程）
        var allTables = new List<TableSchemaInfo>();
        if (!connName.IsNullOrEmpty())
        {
            TryLoadTables(connName, allTables, failures);
        }
        else
        {
            foreach (var cn in GetSearchableConnNames())
            {
                TryLoadTables(cn, allTables, failures);
            }
        }

        // 四级 Tier 排序，取前 maxResults 条，按连接名分组返回
        // Tier 3=表名精确匹配, Tier 2=表名前缀匹配, Tier 1=表名包含匹配, Tier 0=注释/字段匹配
        return allTables
            .Select(info =>
            {
                var bestTier = -1;
                var totalScore = 0;
                foreach (var kw in kwList)
                {
                    var (tier, score) = CalculateMatchLevel(kw, info);
                    if (tier > bestTier) bestTier = tier;
                    totalScore += score;
                }
                return (Info: info, Score: totalScore, Tier: bestTier);
            })
            .Where(x => x.Tier >= 0)
            .OrderByDescending(x => x.Tier)
            .ThenByDescending(x => x.Score)
            .Where(x => filter == null || filter(x.Info.Table))
            .Take(maxResults)
            .Select(x => x.Info)
            .GroupBy(t => t.Table.ConnName ?? "")
            .ToDictionary(g => g.Key, g => (IList<TableSchemaInfo>)g.ToList(), StringComparer.OrdinalIgnoreCase);
    }
    #endregion

    /// <summary>按表名获取指定连接下的表结构，供管理端按表生成工具</summary>
    /// <param name="connName">连接名</param>
    /// <param name="tableNames">表名集合；为空时返回连接下全部表</param>
    /// <param name="failures">连接或元数据读取失败信息收集列表</param>
    /// <returns>按输入顺序返回匹配的 XCode 表结构</returns>
    public IList<TableSchemaInfo> GetTableSchemas(String connName, IEnumerable<String>? tableNames = null, IList<String>? failures = null)
    {
        if (connName.IsNullOrWhiteSpace()) return [];

        var names = tableNames?
            .Where(e => !e.IsNullOrWhiteSpace())
            .Select(e => e.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList() ?? [];

        var cfg = DbAccessConfig.FindEnabledByConnName(connName);
        if (cfg == null)
        {
            failures?.Add($"连接 [{connName}] 未配置或未启用");
            return [];
        }
        if (cfg.OpenMode == DbOpenModes.Closed)
        {
            failures?.Add($"连接 [{connName}] 已关闭，请先在数据库连接中开启");
            return [];
        }

        var tables = GetTableInfos(connName, cfg, failures);
        foreach (var info in tables)
        {
            if (info.Table.TableName.IsNullOrEmpty())
                info.Table.TableName = info.Table.Name;
            if (info.Table.ConnName.IsNullOrEmpty())
                info.Table.ConnName = connName;
        }

        if (names.Count == 0) return tables;

        var lookup = new Dictionary<String, TableSchemaInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var info in tables)
        {
            var name = info.Table.TableName ?? info.Table.Name;
            if (!name.IsNullOrEmpty()) lookup[name] = info;
        }

        var result = new List<TableSchemaInfo>();
        foreach (var name in names)
        {
            if (lookup.TryGetValue(name, out var info))
                result.Add(info);
        }

        return result;
    }

    #region 表来源

    /// <summary>收集可搜索连接的名称列表。只取启用的配置，关闭的连接不参与扫描</summary>
    /// <returns>去重后的连接名列表</returns>
    private List<String> GetSearchableConnNames()
    {
        var names = new List<String>();
        foreach (var cfg in DbAccessConfig.FindAllEnabled())
        {
            if (cfg.OpenMode == DbOpenModes.Closed) continue;

            var cn = cfg.ConnName;
            if (cn.IsNullOrEmpty() || names.Contains(cn, StringComparer.OrdinalIgnoreCase)) continue;
            names.Add(cn);
        }

        return names;
    }

    /// <summary>尝试加载指定连接的全部表结构，失败时记录原因并继续</summary>
    /// <param name="connName">连接名</param>
    /// <param name="target">表列表收集目标</param>
    /// <param name="failures">失败原因收集列表（可为 null）</param>
    private void TryLoadTables(String connName, List<TableSchemaInfo> target, IList<String>? failures)
    {
        try
        {
            var cfg = DbAccessConfig.FindEnabledByConnName(connName);
            if (cfg == null)
            {
                failures?.Add($"连接 [{connName}] 未配置或未启用");
                return;
            }
            if (cfg.OpenMode == DbOpenModes.Closed)
            {
                failures?.Add($"连接 [{connName}] 已关闭");
                return;
            }

            var tables = GetTableInfos(connName, cfg, failures);

            // DAL 物理表可能未填充所属连接名，补齐后分组与权限判断才正确
            foreach (var info in tables)
            {
                if (info.Table.ConnName.IsNullOrEmpty()) info.Table.ConnName = connName;
            }

            target.AddRange(tables);
        }
        catch (Exception ex)
        {
            failures?.Add($"连接 [{connName}] 表结构获取失败: {ex.Message}");
            Log.Warn("[SearchTables] Failed to read the schema of connection [{0}]: {1}", connName, ex.Message);
        }
    }

    /// <summary>按开放级别获取连接的表清单</summary>
    /// <param name="connName">连接名</param>
    /// <param name="cfg">连接配置</param>
    /// <param name="failures">失败原因收集列表</param>
    /// <returns>带来源的表列表</returns>
    private IList<TableSchemaInfo> GetTableInfos(String connName, DbAccessConfig cfg, IList<String>? failures)
    {
        if (cfg.OpenMode == DbOpenModes.Closed) return [];

        IList<TableSchemaInfo> metadata;
        try
        {
            metadata = GetMetadataTables(cfg, connName, failures);
        }
        catch (Exception ex)
        {
            metadata = [];
            failures?.Add($"连接 [{connName}] 整理元数据读取失败: {ex.Message}");
            Log.Warn("[SearchTables] Failed to read table metadata of connection [{0}]: {1}", connName, ex.Message);
        }

        if (cfg.OpenMode == DbOpenModes.MetadataOnly) return metadata;

        // OpenAll：数据库反向工程打底，代码实体覆盖，整理元数据最终覆盖
        var dict = new Dictionary<String, TableSchemaInfo>(StringComparer.OrdinalIgnoreCase);
        var order = new List<String>();

        void Add(IDataTable table, SchemaSource source, String? displayName = null, String? usageGuide = null, String? sqlExample = null)
        {
            var name = table.TableName ?? table.Name;
            if (name.IsNullOrEmpty()) return;

            if (!dict.ContainsKey(name)) order.Add(name);
            table.TableName = name;
            table.ConnName = connName;
            dict[name] = new TableSchemaInfo { Table = table, Source = source, DisplayName = displayName, UsageGuide = usageGuide, SqlExample = sqlExample };
        }

        try
        {
            foreach (var table in GetDalTables(connName)) Add(table, SchemaSource.Database);
        }
        catch (Exception ex)
        {
            failures?.Add($"连接 [{connName}] 数据库结构读取失败: {ex.Message}");
            Log.Warn("[SearchTables] Failed to read database tables of connection [{0}]: {1}", connName, ex.Message);
        }

        try
        {
            foreach (var table in GetEntityTables(connName)) Add(table, SchemaSource.Entity);
        }
        catch (Exception ex)
        {
            Log.Warn("[SearchTables] Failed to read entity tables of connection [{0}]: {1}", connName, ex.Message);
        }

        foreach (var info in metadata) Add(info.Table, SchemaSource.Metadata, info.DisplayName, info.UsageGuide, info.SqlExample);

        return order.Select(e => dict[e]).ToList();
    }

    /// <summary>获取连接下启用的整理元数据表</summary>
    /// <param name="cfg">连接配置</param>
    /// <param name="connName">连接名</param>
    /// <param name="failures">失败原因收集列表</param>
    /// <returns>整理元数据表列表</returns>
    private IList<TableSchemaInfo> GetMetadataTables(DbAccessConfig cfg, String connName, IList<String>? failures)
    {
        var list = new List<TableSchemaInfo>();
        foreach (var row in DbTableSchema.FindAllEnabledByConfigId(cfg.Id))
        {
            try
            {
                var table = row.GetFilteredTable();
                if (table == null)
                {
                    failures?.Add($"连接 [{connName}] 表 [{row.TableName}] 的元数据 XML 无效");
                    continue;
                }

                var name = table.TableName ?? table.Name;
                if (name.IsNullOrEmpty()) continue;

                table.TableName = name;
                table.ConnName = connName;
                list.Add(new TableSchemaInfo
                {
                    Table = table,
                    Source = SchemaSource.Metadata,
                    DisplayName = row.DisplayName,
                    UsageGuide = row.UsageGuide,
                    SqlExample = row.SqlExample,
                });
            }
            catch (Exception ex)
            {
                failures?.Add($"连接 [{connName}] 表 [{row.TableName}] 的元数据 XML 无效: {ex.Message}");
                Log.Warn("[SearchTables] Invalid metadata XML of table [{0}] in connection [{1}]: {2}", row.TableName, connName, ex.Message);
            }
        }

        return list;
    }

    /// <summary>获取指定连接的 DAL 表（物理表），缓存 10 分钟</summary>
    /// <param name="connName">连接名</param>
    /// <returns>表列表</returns>
    private IList<IDataTable> GetDalTables(String connName)
    {
        var key = $"DbSchema:DalTables:{connName}";
        var tables = DalTableCache.Get<IList<IDataTable>>(key);
        if (tables != null) return tables;

        var dal = DbConnections.Resolve(connName);
        if (dal == null) throw new InvalidOperationException(Localization.Translate("Cannot open database connection [{0}]", connName));

        tables = dal.Tables;

        DalTableCache.Set(key, tables, 600);
        return tables;
    }

    /// <summary>清除 DAL 与服务层表结构缓存，确保同步时读取数据库最新结构</summary>
    /// <param name="connName">连接名</param>
    /// <param name="dal">DAL实例</param>
    private void RefreshDalTables(String connName, DAL dal)
    {
        dal.Tables = null;
        DalTableCache.Remove($"DbSchema:DalTables:{connName}");
    }

    /// <summary>获取指定连接的实体表（实体映射），永久缓存</summary>
    /// <param name="connName">连接名</param>
    /// <returns>表列表</returns>
    private IList<IDataTable> GetEntityTables(String connName) => _entityTableCache.GetOrAdd(connName, cn => EntityFactory.GetTables(cn, false));

    #endregion

    #region 导出与同步

    /// <summary>从数据库导出单张表的结构 XML</summary>
    /// <param name="connName">连接名</param>
    /// <param name="tableName">表名</param>
    /// <returns>结构 XML，表不存在时返回 null</returns>
    public String? ExportTableXml(String connName, String tableName)
    {
        if (connName.IsNullOrEmpty() || tableName.IsNullOrEmpty()) return null;

        var dal = DbConnections.Resolve(connName);
        if (dal == null) return null;

        RefreshDalTables(connName, dal);
        var table = dal.Tables.FirstOrDefault(e => (e.TableName ?? e.Name).EqualIgnoreCase(tableName));
        return table == null ? null : DAL.Export([table]);
    }

    /// <summary>同步连接下的表结构。表名称为空时同步全部表</summary>
    /// <param name="configId">连接器编号</param>
    /// <param name="tableName">表名，为空同步全部</param>
    /// <param name="overwriteDescriptions">是否用数据库说明覆盖已有说明</param>
    /// <returns>同步结果</returns>
    public SyncTableResult SyncTableMetadata(Int32 configId, String? tableName, Boolean overwriteDescriptions = false)
    {
        var result = new SyncTableResult();
        var cfg = DbAccessConfig.FindById(configId);
        if (cfg == null) throw new InvalidOperationException(Localization.Translate("Database connector #{0} does not exist", configId));

        var dal = DbConnections.Resolve(cfg.ConnName);
        if (dal == null) throw new InvalidOperationException(Localization.Translate("Cannot open database connection [{0}]", cfg.ConnName));

        RefreshDalTables(cfg.ConnName, dal);
        var tables = dal.Tables;
        foreach (var table in tables)
        {
            var name = table.TableName ?? table.Name;
            if (name.IsNullOrEmpty()) continue;
            if (!tableName.IsNullOrEmpty() && !name.EqualIgnoreCase(tableName)) continue;

            try
            {
                SyncOne(cfg, table, overwriteDescriptions, result);
            }
            catch (Exception ex)
            {
                result.Failed++;
                result.Errors.Add($"{name}: {ex.Message}");
                Log.Warn("[SyncTableMetadata] Failed to sync table [{0}] of connection [{1}]: {2}", name, cfg.ConnName, ex.Message);
            }
        }

        if (!tableName.IsNullOrEmpty() && result.Added + result.Updated == 0 && result.Failed == 0)
            result.NotFound++;

        return result;
    }

    /// <summary>同步指定的元数据行</summary>
    /// <param name="rows">元数据行</param>
    /// <param name="overwriteDescriptions">是否用数据库说明覆盖已有说明</param>
    /// <returns>同步结果</returns>
    public SyncTableResult SyncRows(IEnumerable<DbTableSchema> rows, Boolean overwriteDescriptions = false)
    {
        var result = new SyncTableResult();
        var dals = new Dictionary<String, DAL>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            try
            {
                var cfg = DbAccessConfig.FindById(row.ConfigId);
                if (cfg == null)
                {
                    result.NotFound++;
                    continue;
                }

                if (!dals.TryGetValue(cfg.ConnName, out var dal))
                {
                    dal = DbConnections.Resolve(cfg.ConnName);
                    if (dal != null)
                    {
                        RefreshDalTables(cfg.ConnName, dal);
                        dals[cfg.ConnName] = dal;
                    }
                }
                if (dal == null)
                {
                    result.Failed++;
                    result.Errors.Add($"{row.TableName}: {Localization.Translate("Cannot open database connection [{0}]", cfg.ConnName)}");
                    continue;
                }

                var table = dal.Tables.FirstOrDefault(e => (e.TableName ?? e.Name).EqualIgnoreCase(row.TableName));
                if (table == null)
                {
                    result.NotFound++;
                    continue;
                }

                SyncOne(cfg, table, overwriteDescriptions, result, row);
            }
            catch (Exception ex)
            {
                result.Failed++;
                result.Errors.Add($"{row.TableName}: {ex.Message}");
                Log.Warn("[SyncRows] Failed to sync table [{0}]: {1}", row.TableName, ex.Message);
            }
        }

        return result;
    }

    private void SyncOne(DbAccessConfig cfg, IDataTable table, Boolean overwriteDescriptions, SyncTableResult result, DbTableSchema? row = null)
    {
        var name = table.TableName ?? table.Name;
        if (name.IsNullOrEmpty()) return;

        var newTable = (IDataTable)table.Clone();
        row ??= DbTableSchema.FindByConfigIdAndTableName(cfg.Id, name);

        if (row == null)
        {
            newTable.ConnName = cfg.ConnName;
            var entity = new DbTableSchema
            {
                ConfigId = cfg.Id,
                TableName = name,
                DisplayName = DbTableSchema.ExtractDisplayName(newTable.Description),
                Xml = DAL.Export([newTable]),
                Description = newTable.Description,
                SyncTime = DateTime.Now,
                Enable = true,
            };
            entity.Insert();
            result.Added++;
            TableMetadataAuditService.WriteInsert(entity, "同步新增");
            return;
        }

        var oldValues = TableMetadataAuditService.Snapshot(row);
        IDataTable? oldTable = null;
        try { oldTable = row.GetDataTable(); }
        catch (Exception ex) { Log.Warn("[SyncOne] Invalid existing XML of table [{0}]: {1}", row.TableName, ex.Message); }

        var merged = MergeDescriptions(oldTable, newTable, overwriteDescriptions);
        merged.ConnName = cfg.ConnName;
        row.TableName = merged.TableName ?? merged.Name;
        if (row.DisplayName.IsNullOrEmpty()) row.DisplayName = DbTableSchema.ExtractDisplayName(merged.Description);
        row.Xml = DAL.Export([merged]);
        row.Description = merged.Description;
        row.SyncTime = DateTime.Now;
        row.Update();
        result.Updated++;
        TableMetadataAuditService.WriteUpdate(row, "同步结构", oldValues, overwriteDescriptions ? "模式：覆盖已有说明" : "模式：保留已有说明");
    }

    /// <summary>合并数据库结构与已有说明。默认保留已有非空说明</summary>
    /// <param name="oldTable">已有整理结构</param>
    /// <param name="newTable">数据库最新结构</param>
    /// <param name="overwrite">是否覆盖已有说明</param>
    /// <returns>合并后的结构</returns>
    private static IDataTable MergeDescriptions(IDataTable? oldTable, IDataTable newTable, Boolean overwrite)
    {
        if (oldTable == null) return newTable;

        if (!overwrite && !oldTable.Description.IsNullOrEmpty()) newTable.Description = oldTable.Description;

        var oldColumns = oldTable.Columns.ToDictionary(e => e.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var column in newTable.Columns)
        {
            if (oldColumns.TryGetValue(column.Name, out var old) && !overwrite && !old.Description.IsNullOrEmpty())
                column.Description = old.Description;
        }

        return newTable;
    }

    #endregion

    #region 查询辅助

    /// <summary>校验并执行 AI 生成的 SQL 示例，确认能从当前表查出数据</summary>
    /// <param name="configId">连接器编号</param>
    /// <param name="tableName">目标表名</param>
    /// <param name="sql">AI 生成的只读 SQL 示例</param>
    /// <returns>是否通过、查到的行数与失败原因</returns>
    public (Boolean Success, Int32 Rows, String? Error) ValidateSqlExample(Int32 configId, String tableName, String? sql)
    {
        try
        {
            var text = TableMetadataOrganizeService.ValidateSqlExample(sql, tableName);
            var cfg = DbAccessConfig.FindById(configId) ?? throw new InvalidOperationException(Localization.Translate("Database connector #{0} does not exist", configId));
            var dal = DbConnections.Resolve(cfg.ConnName) ?? throw new InvalidOperationException(Localization.Translate("Cannot open database connection [{0}]", cfg.ConnName));

            using var cmd = dal.Session.CreateCommand(text, CommandType.Text);
            cmd.CommandTimeout = 5;
            var ds = dal.Session.Query(cmd);
            var rows = ds != null && ds.Tables.Count > 0 ? ds.Tables[0].Rows.Count : 0;
            if (rows <= 0)
                return (false, 0, Localization.Translate("SQL example returned no rows; the table may be empty or the filter may be too strict"));

            return (true, rows, null);
        }
        catch (Exception ex)
        {
            return (false, 0, ex.Message);
        }
    }

    /// <summary>获取查询涉及表的字段说明。用于 run_sql 结果列注释</summary>
    /// <param name="connName">连接名</param>
    /// <param name="tableNames">表名集合</param>
    /// <returns>字段名→说明，不区分大小写</returns>
    public IDictionary<String, String> GetColumnDescriptions(String connName, IEnumerable<String> tableNames)
    {
        var result = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase);
        var cfg = DbAccessConfig.FindEnabledByConnName(connName);
        if (cfg == null) return result;

        try
        {
            var names = new HashSet<String>(tableNames, StringComparer.OrdinalIgnoreCase);
            foreach (var row in DbTableSchema.FindAllEnabledByConfigId(cfg.Id))
            {
                if (row.TableName.IsNullOrEmpty() || !names.Contains(row.TableName)) continue;

                var table = row.GetDataTable();
                if (table == null) continue;
                foreach (var column in table.Columns)
                {
                    if (!column.Name.IsNullOrEmpty() && !column.Description.IsNullOrEmpty() && !result.ContainsKey(column.Name))
                        result[column.Name] = column.Description;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn("[GetColumnDescriptions] Failed to read metadata of connection [{0}]: {1}", connName, ex.Message);
        }

        return result;
    }

    /// <summary>获取查询涉及表的行数与超时上限。多表取最小非零值</summary>
    /// <param name="connName">连接名</param>
    /// <param name="tableNames">表名集合</param>
    /// <returns>行数上限与超时秒数，0表示不覆盖</returns>
    public (Int32 MaxRows, Int32 Timeout) GetTableLimits(String connName, IEnumerable<String> tableNames)
    {
        var cfg = DbAccessConfig.FindEnabledByConnName(connName);
        if (cfg == null) return (0, 0);

        var maxRows = 0;
        var timeout = 0;
        try
        {
            foreach (var name in tableNames)
            {
                var row = DbTableSchema.FindByConfigIdAndTableName(cfg.Id, name);
                if (row is not { Enable: true }) continue;

                if (row.MaxRows > 0 && (maxRows == 0 || row.MaxRows < maxRows)) maxRows = row.MaxRows;
                if (row.Timeout > 0 && (timeout == 0 || row.Timeout < timeout)) timeout = row.Timeout;
            }
        }
        catch (Exception ex)
        {
            Log.Warn("[GetTableLimits] Failed to read metadata of connection [{0}]: {1}", connName, ex.Message);
        }

        return (maxRows, timeout);
    }

    /// <summary>获取查询涉及表的字段访问策略。仅整理元数据表有策略</summary>
    /// <param name="connName">连接名</param>
    /// <param name="tableNames">表名集合</param>
    /// <returns>字段访问策略列表</returns>
    public IList<TableColumnAccess> GetTableColumnAccess(String connName, IEnumerable<String> tableNames)
    {
        var list = new List<TableColumnAccess>();
        var cfg = DbAccessConfig.FindEnabledByConnName(connName);
        if (cfg == null) return list;

        try
        {
            var names = new HashSet<String>(tableNames, StringComparer.OrdinalIgnoreCase);
            foreach (var row in DbTableSchema.FindAllEnabledByConfigId(cfg.Id))
            {
                if (row.TableName.IsNullOrEmpty() || !names.Contains(row.TableName)) continue;
                if (row.WhiteColumns.IsNullOrEmpty() && row.BlackColumns.IsNullOrEmpty()) continue;

                var table = row.GetDataTable();
                if (table == null) continue;

                var allowed = table.Columns.Where(e => row.IsColumnAllowed(e.Name)).Select(e => e.Name).ToList();
                var disallowed = table.Columns.Where(e => !row.IsColumnAllowed(e.Name)).Select(e => e.Name).ToList();
                list.Add(new TableColumnAccess
                {
                    TableName = row.TableName,
                    AllowedColumns = allowed,
                    DisallowedColumns = disallowed,
                });
            }
        }
        catch (Exception ex)
        {
            Log.Warn("[GetTableColumnAccess] Failed to read metadata of connection [{0}]: {1}", connName, ex.Message);
        }

        return list;
    }

    #endregion

    #region 匹配

    /// <summary>计算单个关键字与表的匹配层级和分数</summary>
    /// <remarks>
    /// 层级（Tier）用于排序优先级，分数用于同层级内排序：
    /// Tier 3 = 表名精确匹配，Tier 2 = 表名前缀匹配，Tier 1 = 表名包含匹配，
    /// Tier 0 = 注释/字段匹配。返回 (-1, 0) 表示无匹配。
    /// </remarks>
    /// <param name="keyword">关键字</param>
    /// <param name="info">表结构与中文名</param>
    /// <returns>匹配层级与分数</returns>
    private static (Int32 Tier, Int32 Score) CalculateMatchLevel(String keyword, TableSchemaInfo info)
    {
        var table = info.Table;
        var tableName = table.TableName ?? table.Name ?? "";
        var displayName = info.DisplayName ?? "";
        var description = table.Description ?? "";

        if (tableName.Equals(keyword, StringComparison.OrdinalIgnoreCase))
            return (3, 100);
        if (!displayName.IsNullOrEmpty() && displayName.Equals(keyword, StringComparison.OrdinalIgnoreCase))
            return (3, 90);
        if (tableName.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
            return (2, 50);
        if (!displayName.IsNullOrEmpty() && displayName.StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
            return (2, 45);
        if (tableName.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            return (1, 20);
        if (!displayName.IsNullOrEmpty() && displayName.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            return (1, 15);
        if (description.Equals(keyword, StringComparison.OrdinalIgnoreCase))
            return (0, 30);
        if (description.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            return (0, 10);

        var columnScore = 0;
        foreach (var column in table.Columns)
        {
            var name = column.Name ?? "";
            var columnDescription = column.Description ?? "";
            if (name.Equals(keyword, StringComparison.OrdinalIgnoreCase))
                return (0, 25);
            if (name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                columnScore = Math.Max(columnScore, 15);
            else if (columnDescription.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                columnScore = Math.Max(columnScore, 5);
        }

        return columnScore > 0 ? (0, columnScore) : (-1, 0);
    }

    #endregion

    #region 日志

    private ILog Log { get; } = log;

    #endregion
}

/// <summary>表结构来源</summary>
public enum SchemaSource
{
    /// <summary>整理元数据</summary>
    Metadata,

    /// <summary>代码实体</summary>
    Entity,

    /// <summary>数据库反向工程</summary>
    Database,
}

/// <summary>带来源的表结构</summary>
public class TableSchemaInfo
{
    /// <summary>表结构</summary>
    public IDataTable Table { get; set; } = null!;

    /// <summary>来源</summary>
    public SchemaSource Source { get; set; }

    /// <summary>来源名称</summary>
    public String SourceName => Source switch
    {
        SchemaSource.Metadata => "整理",
        SchemaSource.Entity => "实体",
        _ => "反向",
    };

    /// <summary>中文名。仅整理元数据填写，其他来源为空</summary>
    public String? DisplayName { get; set; }

    /// <summary>使用说明。仅整理元数据填写</summary>
    public String? UsageGuide { get; set; }

    /// <summary>SQL 示例。仅整理元数据填写</summary>
    public String? SqlExample { get; set; }
}

/// <summary>表同步结果</summary>
public class SyncTableResult
{
    /// <summary>新增数量</summary>
    public Int32 Added { get; set; }

    /// <summary>更新数量</summary>
    public Int32 Updated { get; set; }

    /// <summary>未找到数量</summary>
    public Int32 NotFound { get; set; }

    /// <summary>失败数量</summary>
    public Int32 Failed { get; set; }

    /// <summary>错误明细</summary>
    public IList<String> Errors { get; } = [];

    /// <summary>已重载。返回摘要文本</summary>
    /// <returns></returns>
    public override String ToString() => $"新增 {Added}，更新 {Updated}，未找到 {NotFound}，失败 {Failed}";
}

/// <summary>表字段访问策略</summary>
public class TableColumnAccess
{
    /// <summary>表名</summary>
    public String TableName { get; set; } = "";

    /// <summary>允许字段。为空表示没有白名单限制</summary>
    public IList<String>? AllowedColumns { get; set; }

    /// <summary>禁止字段</summary>
    public IList<String> DisallowedColumns { get; set; } = [];
}

/// <summary>表架构信息（对外输出）</summary>
public class TableSchema
{
    /// <summary>表名</summary>
    public String TableName { get; set; } = "";

    /// <summary>表注释</summary>
    public String Description { get; set; } = "";

    /// <summary>所属连接名</summary>
    public String ConnName { get; set; } = "";

    /// <summary>数据库类型</summary>
    public String DbType { get; set; } = "";

    /// <summary>字段列表</summary>
    public IList<ColumnSchema> Columns { get; set; } = [];
}

/// <summary>字段架构信息（对外输出）</summary>
public class ColumnSchema
{
    /// <summary>字段名（C#属性名）</summary>
    public String Name { get; set; } = "";

    /// <summary>数据库列名</summary>
    public String ColumnName { get; set; } = "";

    /// <summary>数据类型</summary>
    public String DataType { get; set; } = "";

    /// <summary>字段注释</summary>
    public String Description { get; set; } = "";

    /// <summary>长度</summary>
    public Int32 Length { get; set; }

    /// <summary>是否主键</summary>
    public Boolean IsPrimaryKey { get; set; }

    /// <summary>是否允许空</summary>
    public Boolean IsNullable { get; set; }
}
