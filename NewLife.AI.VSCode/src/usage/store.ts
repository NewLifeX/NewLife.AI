import * as crypto from 'crypto';
import * as fs from 'fs';
import * as path from 'path';
import { appendLine } from '../shared/jsonFile';
import type { NormalizedUsage, ModelPricing } from '../shared/types';
import { sumMoney } from './cost';

/** 请求级用量记录，一行一条 */
export interface UsageRecord {
  ts: number;
  vendor: string;
  model: string;
  /** 请求唯一 id，用于跨窗口去重 */
  req: string;
  kind: 'chat' | 'unknown';
  usage?: NormalizedUsage;
  /** 总耗时（毫秒） */
  ms?: number;
  /** 首字耗时（毫秒） */
  ttft?: number;
  /** 估算费用；null 表示未知 */
  cost?: number | null;
  /** 币种；未知时缺省 */
  cur?: string;
  /** 费用是否包含估算成分 */
  estimated?: boolean;
  /** 计算时使用的费率快照，便于事后核对，不受价格表更新影响 */
  pricing?: ModelPricing;
  /** 本请求实际按高峰(true)还是空闲(false)计价；仅分时段模型有值 */
  peak?: boolean;
  /** 推理档位（provider 能取到时才有） */
  thinkLevel?: string;
  /** 会话 id（provider 能探测到时才有，用于精确归属） */
  sdk?: string;
  /** 写入该记录的扩展窗口标识，用于区分不同 VS Code 窗口 */
  win?: string;
  status: 'complete' | 'cancelled' | 'error';
  /** 错误摘要（已脱敏） */
  err?: string;
}

/** 时间范围 */
export type UsageRange = 'today' | 'week' | 'month' | 'all';

export interface UsageTotals {
  requests: number;
  prompt: number;
  cacheHit: number;
  cacheMiss: number;
  completion: number;
  reasoning: number;
  tokensKnownRequests: number;
  tokensUnknownRequests: number;
  costs: Record<string, number>;
  unknownCostRequests: number;
  estimatedCostRequests: number;
}

export interface GroupTotals extends UsageTotals {
  key: string;
}

export interface DayBucket {
  date: string;
  tokens: number;
  cacheHit: number;
  cacheMiss: number;
  costs: Record<string, number>;
  requests: number;
  unknownRequests: number;
}

export interface UsageAggregate {
  totals: UsageTotals;
  byVendor: GroupTotals[];
  byModel: GroupTotals[];
  byDay: DayBucket[];
  cacheHitRatio?: number;
}

/** 读取结果，包含损坏行与不完整尾部信息 */
export interface ReadResult {
  records: UsageRecord[];
  corruptLines: Array<{ file: string; line: number }>;
  truncatedFiles: string[];
}

/** 读取文件目录：`globalStorage/usage/` */
export class UsageStore {
  private writeChain: Promise<void> = Promise.resolve();
  // eslint-disable-next-line @typescript-eslint/no-unused-vars
  constructor(
    private readonly baseDir: string,
    private readonly windowId: string = crypto.randomBytes(4).toString('hex'),
    private readonly logger?: { warn(message: string, ...args: unknown[]): void }
  ) {}

  /** 当前窗口标识 */
  get window(): string {
    return this.windowId;
  }

  /** 追加一条记录；同窗口串行写入 */
  append(record: UsageRecord): Promise<void> {
    const withWin: UsageRecord = record.win ? record : { ...record, win: this.windowId };
    const file = this.fileFor(withWin.ts);
    const line = JSON.stringify(withWin);
    const run = this.writeChain.then(() => appendLine(file, line));
    this.writeChain = run.catch((error) => {
      this.logger?.warn(`写入用量记录失败：${(error as Error).message}`);
    });
    return run;
  }

  /** 读取指定月份（`YYYY-MM`）的全部记录 */
  async readMonth(month: string): Promise<ReadResult> {
    const dir = this.monthDir();
    const prefix = `${month}-`;
    const result: ReadResult = { records: [], corruptLines: [], truncatedFiles: [] };
    let files: string[];
    try {
      files = (await fs.promises.readdir(dir)).filter((name) => name.startsWith(prefix) && name.endsWith('.jsonl'));
    } catch {
      return result;
    }
    const byRequest = new Map<string, UsageRecord>();
    for (const name of files) {
      const filePath = path.join(dir, name);
      let text: string;
      try {
        text = await fs.promises.readFile(filePath, 'utf8');
      } catch (error) {
        this.logger?.warn(`读取 ${name} 失败：${(error as Error).message}`);
        continue;
      }
      if (!text) continue;
      const lines = text.split('\n');      for (let index = 0; index < lines.length; index++) {
        const line = lines[index].trim();
        if (!line) continue;
        const isLast = index === lines.length - 1;
        if (isLast && !text.endsWith('\n')) {
          // 崩溃留下的半行，跳过并记录
          result.truncatedFiles.push(`${name}:${index + 1}`);
          continue;
        }        try {
          const record = JSON.parse(line) as UsageRecord;
          if (!record || typeof record !== 'object' || typeof record.req !== 'string') throw new Error('invalid');
          byRequest.set(record.req, record);
        } catch {
          result.corruptLines.push({ file: name, line: index + 1 });
        }
      }
    }
    result.records = [...byRequest.values()].sort((a, b) => a.ts - b.ts);
    return result;
  }

  /** 读取跨度可能跨月的范围 */
  async readRange(range: UsageRange, now = new Date()): Promise<ReadResult> {
    if (range === 'all') {
      const months = await this.listMonths();
      const merged: ReadResult = { records: [], corruptLines: [], truncatedFiles: [] };
      for (const month of months) {
        const result = await this.readMonth(month);
        merged.records.push(...result.records);
        merged.corruptLines.push(...result.corruptLines);
        merged.truncatedFiles.push(...result.truncatedFiles);
      }
      merged.records.sort((a, b) => a.ts - b.ts);
      return merged;
    }
    const start = rangeStartMs(range, now);
    const months = monthsBetween(start, now.getTime());
    const merged: ReadResult = { records: [], corruptLines: [], truncatedFiles: [] };
    for (const month of months) {
      const result = await this.readMonth(month);
      merged.records.push(...result.records);
      merged.corruptLines.push(...result.corruptLines);
      merged.truncatedFiles.push(...result.truncatedFiles);
    }
    merged.records = merged.records.filter((record) => record.ts >= start).sort((a, b) => a.ts - b.ts);
    return merged;
  }

  /** 列出已有数据的月份 */
  async listMonths(): Promise<string[]> {
    try {
      const files = await fs.promises.readdir(this.monthDir());
      const months = new Set<string>();
      for (const name of files) {
        const match = name.match(/^(\d{4}-\d{2})-[^.]+\.jsonl$/);
        if (match) months.add(match[1]);
      }
      return [...months].sort();
    } catch {
      return [];
    }
  }

  /** 清空某月记录。先改名再删除，避免影响其它窗口的正常写入 */
  async clearMonth(month: string): Promise<number> {    const dir = this.monthDir();
    let files: string[];
    try {
      files = (await fs.promises.readdir(dir)).filter((name) => name.startsWith(`${month}-`) && name.endsWith('.jsonl'));
    } catch {
      return 0;
    }
    let cleared = 0;
    for (const name of files) {
      const from = path.join(dir, name);
      const to = `${from}.cleared-${Date.now()}`;
      try {
        await fs.promises.rename(from, to);
        await fs.promises.rm(to, { force: true });
        cleared++;
      } catch (error) {
        this.logger?.warn(`清理 ${name} 失败：${(error as Error).message}`);
      }
    }
    return cleared;
  }

  /**
   * 按保留期清理过期月份（默认 90 天，0 表示永久保留）。
   * 只删除整月早于截止日的文件；当月与上月永远保留，避免刚写入的数据被多窗口误删。
   * @returns 删除的月份数
   */
  async pruneExpired(retentionDays = DEFAULT_RETENTION_DAYS, now = new Date()): Promise<number> {
    if (retentionDays <= 0) return 0;
    const cutoff = cutoffMonthKey(now, retentionDays);
    const dir = this.monthDir();
    let files: string[];
    try {
      files = await fs.promises.readdir(dir);
    } catch {
      return 0;
    }
    const months = new Set<string>();
    for (const name of files) {
      const match = name.match(/^(\d{4}-\d{2})-[^.]+\.jsonl$/);
      if (match && match[1] < cutoff) months.add(match[1]);
    }
    let pruned = 0;
    for (const month of months) {
      const cleared = await this.clearMonth(month);
      if (cleared > 0) {
        pruned++;
        this.logger?.warn(`已按保留期清理 ${month} 的 ${cleared} 个用量文件`);
      }
    }
    return pruned;
  }

  private monthDir(): string {
    return path.join(this.baseDir, 'usage');
  }

  private fileFor(ts: number): string {
    return path.join(this.monthDir(), `${monthKey(new Date(ts))}-${this.windowId}.jsonl`);
  }
}

/** 默认保留天数；0 表示不自动清理 */
export const DEFAULT_RETENTION_DAYS = 90;

/** 保留期截止的月份键（含）；早于该月份的整月文件可删除 */
export function cutoffMonthKey(now: Date, retentionDays: number): string {
  const cutoff = new Date(now.getTime() - retentionDays * 86_400_000);
  return monthKey(cutoff);
}

/** 本地月份键 */
export function monthKey(date: Date): string {
  return `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}`;
}

/** 本地日期键 */
export function dayKey(date: Date): string {
  return `${monthKey(date)}-${String(date.getDate()).padStart(2, '0')}`;
}

/** 范围起点（本地时间）；all 返回 0 */
export function rangeStartMs(range: UsageRange, now = new Date()): number {
  const start = new Date(now.getFullYear(), now.getMonth(), now.getDate());
  if (range === 'today') return start.getTime();
  if (range === 'week') {
    const day = start.getDay() === 0 ? 7 : start.getDay();
    return start.getTime() - (day - 1) * 86_400_000;
  }
  if (range === 'month') return new Date(now.getFullYear(), now.getMonth(), 1).getTime();
  return 0;
}

function monthsBetween(startMs: number, endMs: number): string[] {
  const start = new Date(startMs);
  const end = new Date(endMs);
  const months: string[] = [];
  const cursor = new Date(start.getFullYear(), start.getMonth(), 1);
  while (cursor.getTime() <= end.getTime()) {
    months.push(monthKey(cursor));
    cursor.setMonth(cursor.getMonth() + 1);
  }
  return months;
}

/** 汇总记录 */
export function aggregateRecords(records: readonly UsageRecord[]): UsageAggregate {
  const totals = createTotals();
  const vendors = new Map<string, GroupTotals>();
  const models = new Map<string, GroupTotals>();
  const days = new Map<string, DayBucket>();

  for (const record of records) {
    accumulate(totals, record);
    accumulateGroup(vendors, record.vendor, record);
    accumulateGroup(models, `${record.vendor}/${record.model}`, record);

    const date = dayKey(new Date(record.ts));
    let bucket = days.get(date);
    if (!bucket) {
      bucket = { date, tokens: 0, cacheHit: 0, cacheMiss: 0, costs: {}, requests: 0, unknownRequests: 0 };
      days.set(date, bucket);
    }
    bucket.requests++;
    const usage = record.usage;
    if (usage) {
      bucket.tokens += (usage.prompt ?? 0) + (usage.completion ?? 0);
      bucket.cacheHit += usage.cacheHit ?? 0;
      bucket.cacheMiss += usage.cacheMiss ?? 0;
    }
    if (record.cost === null || record.cost === undefined || !record.cur) bucket.unknownRequests++;
    else sumMoney(bucket.costs, record.cost, record.cur);
  }

  const byDay = [...days.values()].sort((a, b) => a.date.localeCompare(b.date));
  const cacheKnown = totals.cacheHit + totals.cacheMiss;
  return {
    totals,
    byVendor: sortGroups([...vendors.values()]),
    byModel: sortGroups([...models.values()]),
    byDay,
    cacheHitRatio: cacheKnown > 0 ? totals.cacheHit / cacheKnown : undefined,
  };
}

/** 单周期汇总（仪表盘卡片用） */
export interface PeriodSummary {
  requests: number;
  tokens: number;
  costs: Record<string, number>;
  unknownCostRequests: number;
  cacheHitRatio?: number;
}

export interface DashboardAggregate {
  summaries: Record<UsageRange, PeriodSummary>;
  /** 选中范围的完整聚合（分组与明细用） */
  selected: UsageAggregate;
}

/**
 * 一次遍历同时算出今日/本周/本月/累计卡片与选中范围的完整聚合，
 * 避免 10 万条记录被重复扫描多次。
 */
export function aggregateDashboard(
  records: readonly UsageRecord[],
  selectedRange: UsageRange,
  now = new Date()
): DashboardAggregate {
  const starts: Record<UsageRange, number> = {
    today: rangeStartMs('today', now),
    week: rangeStartMs('week', now),
    month: rangeStartMs('month', now),
    all: 0,
  };
  const counters: Record<UsageRange, UsageTotals> = {
    today: createTotals(),
    week: createTotals(),
    month: createTotals(),
    all: createTotals(),
  };
  const selectedStart = starts[selectedRange];
  const selectedTotals = createTotals();
  const vendors = new Map<string, GroupTotals>();
  const models = new Map<string, GroupTotals>();
  const days = new Map<string, DayBucket>();

  for (const record of records) {
    for (const range of ['today', 'week', 'month', 'all'] as const) {
      if (record.ts >= starts[range]) accumulate(counters[range], record);
    }
    if (record.ts < selectedStart) continue;

    accumulate(selectedTotals, record);
    accumulateGroup(vendors, record.vendor, record);
    accumulateGroup(models, `${record.vendor}/${record.model}`, record);

    const date = dayKey(new Date(record.ts));
    let bucket = days.get(date);
    if (!bucket) {
      bucket = { date, tokens: 0, cacheHit: 0, cacheMiss: 0, costs: {}, requests: 0, unknownRequests: 0 };
      days.set(date, bucket);
    }
    bucket.requests++;
    const usage = record.usage;
    if (usage) {
      bucket.tokens += (usage.prompt ?? 0) + (usage.completion ?? 0);
      bucket.cacheHit += usage.cacheHit ?? 0;
      bucket.cacheMiss += usage.cacheMiss ?? 0;
    }
    if (record.cost === null || record.cost === undefined || !record.cur) bucket.unknownRequests++;
    else sumMoney(bucket.costs, record.cost, record.cur);
  }

  const selected: UsageAggregate = {
    totals: selectedTotals,
    byVendor: sortGroups([...vendors.values()]),
    byModel: sortGroups([...models.values()]),
    byDay: [...days.values()].sort((a, b) => a.date.localeCompare(b.date)),
  };
  const cacheKnown = selectedTotals.cacheHit + selectedTotals.cacheMiss;
  selected.cacheHitRatio = cacheKnown > 0 ? selectedTotals.cacheHit / cacheKnown : undefined;

  return {
    summaries: {
      today: toSummary(counters.today),
      week: toSummary(counters.week),
      month: toSummary(counters.month),
      all: toSummary(counters.all),
    },
    selected,
  };
}

function toSummary(totals: UsageTotals): PeriodSummary {
  const cacheKnown = totals.cacheHit + totals.cacheMiss;
  return {
    requests: totals.requests,
    tokens: totals.prompt + totals.completion,
    costs: totals.costs,
    unknownCostRequests: totals.unknownCostRequests,
    cacheHitRatio: cacheKnown > 0 ? totals.cacheHit / cacheKnown : undefined,
  };
}

/** 空汇总 */
export function createTotals(): UsageTotals {
  return {
    requests: 0,
    prompt: 0,
    cacheHit: 0,
    cacheMiss: 0,
    completion: 0,
    reasoning: 0,
    tokensKnownRequests: 0,
    tokensUnknownRequests: 0,
    costs: {},
    unknownCostRequests: 0,
    estimatedCostRequests: 0,
  };
}

function accumulate(totals: UsageTotals, record: UsageRecord): void {
  totals.requests++;
  const usage = record.usage;
  if (!usage || (usage.prompt === undefined && usage.completion === undefined)) {
    totals.tokensUnknownRequests++;
  } else {
    totals.tokensKnownRequests++;
    totals.prompt += usage.prompt ?? 0;
    totals.cacheHit += usage.cacheHit ?? 0;
    totals.cacheMiss += usage.cacheMiss ?? 0;
    totals.completion += usage.completion ?? 0;
    totals.reasoning += usage.reasoning ?? 0;
  }
  if (record.cost === null || record.cost === undefined || !record.cur) {
    totals.unknownCostRequests++;
  } else {
    sumMoney(totals.costs, record.cost, record.cur);
    if (record.estimated) totals.estimatedCostRequests++;
  }
}

function accumulateGroup(groups: Map<string, GroupTotals>, key: string, record: UsageRecord): void {
  let group = groups.get(key);
  if (!group) {
    group = { key, ...createTotals() };
    groups.set(key, group);
  }
  accumulate(group, record);
}

function sortGroups(groups: GroupTotals[]): GroupTotals[] {
  return groups.sort((a, b) => totalCost(b) - totalCost(a) || b.requests - a.requests);
}

function totalCost(group: GroupTotals): number {
  return Object.values(group.costs).reduce((sum, value) => sum + value, 0);
}
