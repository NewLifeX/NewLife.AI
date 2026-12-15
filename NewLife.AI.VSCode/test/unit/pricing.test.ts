import { describe, it, expect } from "vitest";
import { buildPricingHints, isCheap, priceCategoryOf } from "../../src/providers/pricing";
import type { ModelPricing } from "../../src/shared/types";

const hints = (pricing: ModelPricing | undefined, language: "zh-cn" | "en" = "zh-cn") =>
  buildPricingHints(pricing, { catalogCurrency: "CNY", usdToCny: 7.2, language });
const cny: ModelPricing = { currency: "CNY", perTokens: 1_000_000, cacheHitInput: 0.5, cacheMissInput: 2, output: 8 };
const usd: ModelPricing = { currency: "USD", perTokens: 1_000_000, cacheHitInput: 0.02, cacheMissInput: 0.1, output: 0.4 };

describe("pricing 提示", () => {
  it("人民币价格折算成美元/百万 token，文案保留人民币", () => {
    const zh = hints({ ...cny, cacheWriteInput: 3 });
    expect(zh.pricing).toBe("¥2/1M");
    expect(zh.inputCost).toBeCloseTo(2 / 7.2, 4);
    expect(zh.outputCost).toBeCloseTo(8 / 7.2, 4);
    expect(zh.cacheCost).toBeCloseTo(0.5 / 7.2, 4);
    expect(zh.cacheWriteCost).toBeCloseTo(3 / 7.2, 4);
    expect(hints({ ...cny, cacheWriteInput: 3 }, "en").pricing).toBe("¥2/1M (≈$0.28)");
  });

  it("美元价格原样保留，中文界面附人民币参考价", () => {
    const en = hints(usd, "en");
    expect(en.inputCost).toBe(0.1);
    expect(en.outputCost).toBe(0.4);
    expect(en.pricing).toBe("$0.1/1M");
    expect(hints(usd).pricing).toBe("$0.1/1M (≈¥0.72)");
  });

  it("perTokens 不是百万时按比例折算", () => {
    expect(hints({ currency: "USD", perTokens: 1_000, cacheMissInput: 0.002 }, "en").inputCost).toBe(2);
  });

  it("没有价格时不抛异常，给通用档位", () => {
    const empty = hints(undefined, "en");
    expect(empty).toEqual({ priceCategory: "medium", category: "versatile" });
    expect(isCheap(empty)).toBe(false);
  });
});

describe("价格档位", () => {
  it("按输入输出平均价分段", () => {
    expect(priceCategoryOf(0.2, 0.6)).toBe("low");
    expect(priceCategoryOf(2, 4)).toBe("medium");
    expect(priceCategoryOf(10, 12)).toBe("high");
    expect(priceCategoryOf(30, 40)).toBe("very_high");
  });

  it("缺失一侧时按另一侧判定", () => {
    expect(priceCategoryOf(undefined, 0.5)).toBe("low");
    expect(priceCategoryOf(undefined, undefined)).toBe("medium");
  });

  it("极便宜的模型用价格文案代替成本表", () => {
    const cheap = hints({ ...usd, cacheMissInput: 0.02 }, "en");
    expect(isCheap(cheap)).toBe(true);
    expect(cheap.priceCategory).toBe("low");
  });

  it("价格正常的模型保留成本表", () => {
    const normal = hints(usd, "en");
    expect(isCheap(normal)).toBe(false);
    expect(normal.priceCategory).toBe("low");
  });
});
