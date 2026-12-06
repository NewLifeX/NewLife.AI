import * as crypto from 'crypto';
import type { ModelPricing, NormalizedUsage } from '../shared/types';
import { redact } from '../shared/logLevel';
import { calculateCost } from './cost';
import type { UsageRecord, UsageStore } from './store';

/** 一次请求的上下文 */
export interface RequestContext {
  id: string;
  vendor: string;
  model: string;
  startedAt: number;
  pricing?: ModelPricing;
  /** 会话 id（provider 能探测到时才有；用于精确归属） */
  sdk?: string;
  /** 推理档位（provider 能取到时才有） */
  thinkLevel?: string;
}

export interface FinishOptions {
  status: UsageRecord['status'];
  usage?: NormalizedUsage;
  /** 首字耗时 */
  ttft?: number;
  /** 错误摘要，写入前会脱敏 */
  error?: string;
}

/** 记录每一次请求的用量与估算费用 */
export class UsageRecorder {
  private readonly listeners = new Set<(record: UsageRecord) => void>();

  constructor(private readonly store: UsageStore) {}

  /** 订阅新记录 */
  onRecorded(listener: (record: UsageRecord) => void): { dispose(): void } {
    this.listeners.add(listener);
    return { dispose: () => this.listeners.delete(listener) };
  }

  /** 开始一次请求 */
  begin(vendor: string, model: string, pricing?: ModelPricing, extra?: { sdk?: string; thinkLevel?: string }): RequestContext {
    return {
      id: crypto.randomUUID(),
      vendor,
      model,
      startedAt: Date.now(),
      pricing,
      sdk: extra?.sdk,
      thinkLevel: extra?.thinkLevel,
    };
  }

  /** 结束请求并落账 */
  async finish(context: RequestContext, options: FinishOptions): Promise<UsageRecord> {
    // 按请求开始时刻判断闲忙，保证高峰/空闲价与真实时段一致
    const startedAt = new Date(context.startedAt);
    const cost = calculateCost(options.usage, context.pricing, startedAt);
    const record: UsageRecord = {
      ts: Date.now(),
      vendor: context.vendor,
      model: context.model,
      req: context.id,
      kind: 'chat',
      ms: Date.now() - context.startedAt,
      status: options.status,
    };
    if (options.usage) record.usage = options.usage;
    if (options.ttft !== undefined) record.ttft = Math.max(0, Math.round(options.ttft));
    record.cost = cost.amount;
    if (cost.currency) record.cur = cost.currency;
    if (cost.estimated) record.estimated = true;
    if (cost.peak !== undefined) record.peak = cost.peak;
    if (context.pricing) record.pricing = { ...context.pricing };
    if (context.sdk) record.sdk = context.sdk;
    if (context.thinkLevel) record.thinkLevel = context.thinkLevel;
    if (options.error) record.err = redact(options.error).slice(0, 300);

    await this.store.append(record);
    for (const listener of this.listeners) {
      try {
        listener(record);
      } catch {
        // 监听方异常不影响记账
      }
    }
    return record;
  }
}
