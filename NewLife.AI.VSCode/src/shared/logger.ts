import * as vscode from 'vscode';
import { LogLevel, redact } from './logLevel';

export { LogLevel, parseLogLevel, redact, registerSecret } from './logLevel';

/** 扩展输出面板日志。所有写入前统一脱敏 */
export class Logger implements vscode.Disposable {
  private readonly channel: vscode.OutputChannel;
  private level: LogLevel;

  constructor(name: string, level: LogLevel = LogLevel.Info) {
    this.channel = vscode.window.createOutputChannel(name);
    this.level = level;
  }

  /** 调整日志级别 */
  setLevel(level: LogLevel): void {
    this.level = level;
  }

  /** 当前日志级别 */
  getLevel(): LogLevel {
    return this.level;
  }

  /** 输出调试日志 */
  debug(message: string, ...args: unknown[]): void {
    this.write(LogLevel.Debug, 'DEBUG', message, args);
  }

  /** 输出信息日志 */
  info(message: string, ...args: unknown[]): void {
    this.write(LogLevel.Info, 'INFO', message, args);
  }

  /** 输出警告日志 */
  warn(message: string, ...args: unknown[]): void {
    this.write(LogLevel.Warn, 'WARN', message, args);
  }

  /** 输出错误日志 */
  error(message: string, ...args: unknown[]): void {
    this.write(LogLevel.Error, 'ERROR', message, args);
  }

  /** 在输出面板中打开并聚焦 */
  show(): void {
    this.channel.show(true);
  }

  dispose(): void {
    this.channel.dispose();
  }

  private write(level: LogLevel, label: string, message: string, args: unknown[]): void {
    if (this.level < level) return;
    const parts = args.map((arg) => formatArg(arg));
    const line = redact(`[${new Date().toISOString()}] [${label}] ${message}${parts.length ? ' ' + parts.join(' ') : ''}`);
    this.channel.appendLine(line);
  }
}

function formatArg(value: unknown): string {
  if (value instanceof Error) return `${value.name}: ${value.message}`;
  if (typeof value === 'string') return value;
  try {
    return JSON.stringify(value);
  } catch {
    return String(value);
  }
}
