import * as fs from 'fs';
import * as path from 'path';
import type { Logger } from '../shared/logger';

/** Copilot 会话的只读快照 */
export interface CopilotSession {
  /** 会话 uri，如 `copilotcli:/<guid>` */
  uri: string;
  /** 开始时间（毫秒） */
  start: number;
  /** 最后修改时间（毫秒） */
  end: number;
  /** 真实会话标题（agent 生成或自动截取）；可能为空 */
  title?: string;
  /** 代码变更统计（来自 agentHost.changes） */
  additions?: number;
  deletions?: number;
  files?: number;
  /** 推理档位，如 max/high */
  thinkingLevel?: string;
  /** 模型 id，如 deepseek/deepseek-flash */
  model?: string;
  /** SDK 会话 id，用于精确归属 */
  sdk?: string;
  /** 项目名 */
  project?: string;
}

/** 读取结果；available=false 表示当前环境读不到 Copilot 库（应降级） */
export interface CopilotSessionsResult {
  available: boolean;
  sessions: CopilotSession[];
}

const EMPTY: CopilotSessionsResult = { available: false, sessions: [] };

/**
 * 从扩展 globalStorage 目录上溯找到 VS Code User/globalStorage/agent-host.db。
 * 目录结构：<User>/globalStorage/newlife.newlife-ai-provider/ ... → 上两级是 globalStorage。
 */
export function locateAgentHostDb(globalStorageUriFsPath: string): string | undefined {
  const dir = path.dirname(globalStorageUriFsPath);
  const candidate = path.join(dir, 'agent-host.db');
  if (fs.existsSync(candidate)) return candidate;
  return undefined;
}

/**
 * 只读读取 Copilot 会话元数据。任何失败都返回 available=false，绝不抛错，
 * 以免 Copilot 私有库格式变化导致仪表盘不可用。
 */
export function readCopilotSessions(globalStorageUriFsPath: string, logger?: Logger): CopilotSessionsResult {
  const dbPath = locateAgentHostDb(globalStorageUriFsPath);
  if (!dbPath) return EMPTY;

  let sqlite: { DatabaseSync: new (p: string, o?: unknown) => any };
  try {
    // 动态加载：VS Code 宿主 Node 版本可能不支持，缺失时降级
    // eslint-disable-next-line @typescript-eslint/no-var-requires
    sqlite = require('node:sqlite');
    if (!sqlite || typeof sqlite.DatabaseSync !== 'function') return EMPTY;
  } catch {
    return EMPTY;
  }

  let db: any;
  try {
    db = new sqlite.DatabaseSync(dbPath, { readOnly: true });
  } catch (error) {
    // 直接只读打开失败（锁/权限），尝试复制到临时文件后读取
    try {
      const tmp = path.join(require('os').tmpdir(), `newlife-agent-host-${process.pid}.db`);
      fs.copyFileSync(dbPath, tmp);
      db = new sqlite.DatabaseSync(tmp, { readOnly: true });
    } catch (copyError) {
      logger?.warn(`读取 Copilot 会话库失败：${(copyError as Error).message}`);
      return EMPTY;
    }
  }

  try {
    const rows = db
      .prepare(
        `SELECT s.session_uri AS uri, s.start_time AS start, s.modified_time AS end, c.metadata AS metadata, c.provider_data AS providerData
         FROM sessions s LEFT JOIN chats_v2 c ON c.owner_session_uri = s.session_uri
         WHERE s.provider = 'copilotcli' AND s.start_time IS NOT NULL
         ORDER BY s.start_time DESC LIMIT 2000`
      )
      .all();

    const sessions: CopilotSession[] = [];
    for (const row of rows) {
      const start = Number(row.start);
      const end = Number(row.end) || start;
      if (!Number.isFinite(start)) continue;
      const session: CopilotSession = { uri: String(row.uri), start, end };
      applyMetadata(session, row.metadata);
      applyProviderData(session, row.providerData);
      sessions.push(session);
    }
    return { available: true, sessions };
  } catch (error) {
    logger?.warn(`解析 Copilot 会话失败：${(error as Error).message}`);
    return EMPTY;
  } finally {
    try {
      db.close();
    } catch {
      // 忽略关闭异常
    }
  }
}

function applyMetadata(session: CopilotSession, raw: unknown): void {
  if (typeof raw !== 'string' || !raw) return;
  try {
    const parsed = JSON.parse(raw) as { data?: Record<string, unknown> };
    const data = parsed?.data;
    if (!data) return;
    if (typeof data.summary === 'string' && data.summary) session.title = data.summary;
    const changes = data.changes as { additions?: number; deletions?: number; files?: number } | undefined;
    if (changes) {
      if (typeof changes.additions === 'number') session.additions = changes.additions;
      if (typeof changes.deletions === 'number') session.deletions = changes.deletions;
      if (typeof changes.files === 'number') session.files = changes.files;
    }
  } catch {
    // 元数据结构可能随版本变化，忽略
  }
}

function applyProviderData(session: CopilotSession, raw: unknown): void {
  if (typeof raw !== 'string' || !raw) return;
  try {
    const parsed = JSON.parse(raw) as {
      sdkSessionId?: string;
      model?: { id?: string; config?: { thinkingLevel?: string } };
    };
    if (typeof parsed.sdkSessionId === 'string') session.sdk = parsed.sdkSessionId;
    if (typeof parsed.model?.id === 'string') session.model = parsed.model.id;
    if (typeof parsed.model?.config?.thinkingLevel === 'string') session.thinkingLevel = parsed.model.config.thinkingLevel;
  } catch {
    // 忽略
  }
}
