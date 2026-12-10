import type { CopilotSession } from './copilotSessions';
import type { UsageRecord } from './store';

/** 一条请求归属到的会话（可能是精确，也可能是时间窗近似） */
export interface AttributedRequest {
  record: UsageRecord;
  session?: CopilotSession;
  /** 是否仅按时间窗近似归属（并发重叠或缺少 sdk 时为 true） */
  approx: boolean;
}

export interface SessionGroup {
  session?: CopilotSession;
  /** 归属到该会话的请求，按时间升序 */
  requests: UsageRecord[];
  /** 会话内请求是否全部为近似归属 */
  approx: boolean;
}

export interface AttributionResult {
  groups: SessionGroup[];
  /** 未归属到任何会话的请求（如 Copilot 库不可用） */
  unattributed: UsageRecord[];
}

/** 时间窗向后容忍量：会话 end 之后仍可能有少量收尾请求 */
const END_TOLERANCE_MS = 5 * 60 * 1000;
/** 时间窗向前容忍量：请求可能略早于记录的 start */
const START_TOLERANCE_MS = 60 * 1000;

/**
 * 把账本请求归到 Copilot 会话。
 * 规则：
 * 1. 记录带 sdk 时，与同 sdk 的会话精确匹配；
 * 2. 传了工作目录时，只在该目录的会话中按时间窗匹配，避免同机其它项目的会话串入；
 * 3. 否则请求时间落在 [start, end+容忍] 且 start 最近的会话，标记为近似；
 * 4. 无匹配则进 unattributed。
 */
export function attributeRequests(
  records: readonly UsageRecord[],
  sessions: readonly CopilotSession[],
  workspaceDir?: string
): AttributionResult {
  const bySdk = new Map<string, CopilotSession>();
  for (const s of sessions) if (s.sdk) bySdk.set(s.sdk, s);

  const scoped = workspaceDir ? scopeSessions(sessions, workspaceDir) : sessions;
  const ordered = [...records].sort((a, b) => a.ts - b.ts);
  const map = new Map<CopilotSession | undefined, AttributedRequest[]>();

  for (const record of ordered) {
    let session: CopilotSession | undefined;
    let approx = false;

    if (record.sdk && bySdk.has(record.sdk)) {
      session = bySdk.get(record.sdk);
    } else {
      session = findWindow(scoped, record.ts);
      approx = !!session;
    }

    const list = map.get(session) ?? [];
    list.push({ record, session, approx });
    map.set(session, list);
  }

  const groups: SessionGroup[] = [];
  let unattributed: UsageRecord[] = [];
  for (const [session, items] of map) {
    if (!session) {
      unattributed = items.map((i) => i.record);
      continue;
    }
    groups.push({
      session,
      requests: items.map((i) => i.record),
      approx: items.every((i) => i.approx),
    });
  }
  // 会话按开始时间倒序，未归属的顺延
  groups.sort((a, b) => (b.session?.start ?? 0) - (a.session?.start ?? 0));
  return { groups, unattributed };
}

/** 请求时间落在哪个会话时间窗内；重叠时取 start 最近（最大）者 */
function findWindow(sessions: readonly CopilotSession[], ts: number): CopilotSession | undefined {
  let best: CopilotSession | undefined;
  for (const s of sessions) {
    if (ts >= s.start - START_TOLERANCE_MS && ts <= s.end + END_TOLERANCE_MS) {
      if (!best || s.start > best.start) best = s;
    }
  }
  return best;
}

/** 把工作目录归一为正斜杠小写，便于与会话工作目录比较 */
function normalizeDir(dir: string): string {
  return dir.replace(/\\/g, '/').replace(/\/+$/, '').toLowerCase();
}

/** 只保留工作目录等于当前目录（或位于其子目录）的会话；候选为空时退回全部会话 */
function scopeSessions(sessions: readonly CopilotSession[], workspaceDir: string): readonly CopilotSession[] {
  const dir = normalizeDir(workspaceDir);
  if (!dir) return sessions;
  const matched = sessions.filter((s) => {
    if (!s.workdir) return false;
    const workdir = normalizeDir(s.workdir);
    return workdir === dir || workdir.startsWith(`${dir}/`);
  });
  return matched.length > 0 ? matched : sessions;
}
