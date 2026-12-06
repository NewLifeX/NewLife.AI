import { describe, it, expect } from 'vitest';
import { NEWLIFE_WEBSITE, newIssueUrl, renderHelpFooter } from '../../src/ui/links';

describe('页面帮助链接', () => {
  it('新建 issue 链接带编码后的标题', () => {
    const url = new URL(newIssueUrl('[VS Code] 仪表盘问题：'));
    expect(url.origin + url.pathname).toBe('https://github.com/NewLifeX/NewLife.AI/issues/new');
    expect(url.searchParams.get('title')).toBe('[VS Code] 仪表盘问题：');
  });

  it('页脚包含反馈入口、仓库与新生命团队官网', () => {
    const html = renderHelpFooter('[VS Code] 模型管理问题：');
    expect(html).toContain('issues/new?title=');
    expect(html).toContain('github.com/NewLifeX/NewLife.AI');
    expect(html).toContain(NEWLIFE_WEBSITE);
    expect(html).toContain('新生命团队');
    expect(html).toContain('target="_blank"');
  });
});
