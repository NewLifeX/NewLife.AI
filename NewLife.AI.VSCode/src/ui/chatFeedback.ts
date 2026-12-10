import * as vscode from 'vscode';
import { NEWLIFE_WEBSITE, PROJECT_HOME } from './links';

/** 对话反馈类型：与 Chat 的反馈按钮一一对应 */
export enum ChatFeedbackKind {
  Helpful = 'helpful',
  Unhelpful = 'unhelpful',
  /** 用户写错或发出的内容有问题 */
  UserContent = 'userContent',
  /** 助手回答有问题 */
  AssistantContent = 'assistantContent',
}

export interface ChatFeedbackPayload {
  kind: ChatFeedbackKind;
  request: { prompt?: string; command?: string };
  result: {
    errorDetails?: { message?: string };
    timings?: { totalElapsed: number; firstProgress: number };
  };
  /** 由 VS Code 生成的会话标识；不是 provider 接口的会话 id */
  chatSessionId?: string;
}

/**
 * 处理 `@usage` 的回答反馈。
 * 只在用户主动点击反馈时触发；打开一个预填模板的 GitHub issue，不自动提交任何内容。
 */
export async function reportChatFeedback(payload: ChatFeedbackPayload): Promise<void> {
  const kind = payload.kind === ChatFeedbackKind.Helpful ? '好用' : describeKind(payload.kind);
  const body = [
    '### 反馈类型',
    '',
    kind,
    '',
    '### 会话标识',
    '',
    payload.chatSessionId ? `\`${payload.chatSessionId}\`` : '（未提供）',
    '',
    '### 问题描述',
    '',
    '<!-- 请补充：期望结果、实际结果。无需粘贴密钥。 -->',
    '',
    '---',
    '',
    // 链接会被渲染成"已屏蔽"，这里用行内代码保留原样，避免 GitHub 改写 issue 正文
    `- 项目主页：\`${PROJECT_HOME}\``,
    `- 新生命团队官网：\`${NEWLIFE_WEBSITE}\``,
    `- VS Code：${vscode.version}`,
  ].join('\n');
  const title = encodeURIComponent(`[@usage] 反馈：${kind}`);
  const url = `${PROJECT_HOME}/issues/new?title=${title}&body=${encodeURIComponent(body)}`;

  try {
    const opened = await vscode.env.openExternal(vscode.Uri.parse(url));
    if (!opened) {
      await vscode.commands.executeCommand('vscode.open', vscode.Uri.parse(`${PROJECT_HOME}/issues`));
    }
  } catch {
    // 打不开浏览器时退回 issue 列表，不阻断对话
    await vscode.commands.executeCommand('vscode.open', vscode.Uri.parse(`${PROJECT_HOME}/issues`));
  }
}

function describeKind(kind: ChatFeedbackKind): string {
  switch (kind) {
    case ChatFeedbackKind.UserContent:
      return '我发的内容有问题';
    case ChatFeedbackKind.AssistantContent:
      return '回答有问题';
    default:
      return '不太好用';
  }
}
