import { describe, it, expect, afterEach } from 'vitest';
import { ChatFeedbackKind, reportChatFeedback } from '../../src/ui/chatFeedback';
import { mockState } from '../mocks/vscode';
import { PROJECT_HOME, NEWLIFE_WEBSITE } from '../../src/ui/links';

afterEach(() => mockState.reset());

describe('对话反馈', () => {
  it('打开预填标题与正文的 GitHub 新建 issue 页面', async () => {
    await reportChatFeedback({
      kind: ChatFeedbackKind.AssistantContent,
      request: { prompt: '今天用了多少 token？' },
      result: { timings: { totalElapsed: 10, firstProgress: 2 } },
      chatSessionId: 'session-123',
    });

    expect(mockState.openedExternally).toHaveLength(1);
    const url = new URL(mockState.openedExternally[0]);
    expect(url.origin + url.pathname).toBe(`${PROJECT_HOME}/issues/new`);
    expect(url.searchParams.get('title')).toContain('回答有问题');
    const body = url.searchParams.get('body') ?? '';
    expect(body).toContain('回答有问题');
    expect(body).toContain('session-123');
    expect(body).toContain(NEWLIFE_WEBSITE);
  });

  it('不同反馈类型生成不同标题', async () => {
    await reportChatFeedback({ kind: ChatFeedbackKind.Helpful, request: {}, result: {} });
    await reportChatFeedback({ kind: ChatFeedbackKind.UserContent, request: {}, result: {} });

    const titles = mockState.openedExternally.map((item) => new URL(item).searchParams.get('title'));
    expect(titles[0]).toContain('好用');
    expect(titles[1]).toContain('我发的内容有问题');
  });
});
