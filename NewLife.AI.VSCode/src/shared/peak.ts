/**
 * DeepSeek 闲忙时段判断。
 *
 * 规则（官网 2026-12）：
 * - 高峰：北京时间周一至周五（不含中国法定节假日）09:00–12:00、14:00–18:00。
 * - 空闲：其余时段，含周末与中国法定节假日全天；空闲价 = 高峰价的一半。
 *
 * 首版不内置法定节假日表，只按“工作日 + 时段”判断；法定节假日当天会被当作高峰计价，
 * 属于已知偏差（可在后续版本补节日表）。
 */

/** 北京时间固定为 UTC+8，无夏令时 */
const BEIJING_OFFSET_MS = 8 * 60 * 60 * 1000;

/** 高峰时段：左闭右开 */
const PEAK_RANGES: ReadonlyArray<readonly [number, number]> = [
  [9 * 60, 12 * 60],
  [14 * 60, 18 * 60],
];

/**
 * 判断给定时刻是否处于 DeepSeek 高峰时段。
 * @param at 请求发生的时刻；缺省按当前时间
 */
export function isPeak(at: Date = new Date()): boolean {
  const beijing = new Date(at.getTime() + BEIJING_OFFSET_MS);
  const weekday = beijing.getUTCDay(); // 0=周日, 6=周六
  if (weekday === 0 || weekday === 6) return false;
  const minutes = beijing.getUTCHours() * 60 + beijing.getUTCMinutes();
  return PEAK_RANGES.some(([start, end]) => minutes >= start && minutes < end);
}

/** 高峰/空闲的中文标签，供界面显示 */
export function peakLabel(peak: boolean): string {
  return peak ? '高峰' : '空闲';
}
