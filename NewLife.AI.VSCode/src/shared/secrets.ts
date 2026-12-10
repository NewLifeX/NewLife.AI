import * as vscode from 'vscode';
import { registerSecret } from './logger';

/** 服务商密钥的 SecretStorage 键名 */
export function apiKeySecretName(vendor: string): string {
  return `provider.${vendor}.apiKey`;
}

/** 敏感请求头的 SecretStorage 键名 */
export function headersSecretName(vendor: string): string {
  return `provider.${vendor}.headers`;
}

/** 多服务商密钥存取。密钥只进 SecretStorage，不写设置文件 */
export class SecretStore implements vscode.Disposable {
  private readonly onDidChangeEmitter = new vscode.EventEmitter<void>();
  /** SecretStorage 变化时触发 */
  readonly onDidChange = this.onDidChangeEmitter.event;

  private readonly subscription: vscode.Disposable;

  constructor(private readonly secrets: vscode.SecretStorage) {
    this.subscription = secrets.onDidChange((event) => {
      if (event.key.startsWith('provider.')) this.onDidChangeEmitter.fire();
    });
  }

  /** 读取服务商密钥 */
  async getApiKey(vendor: string): Promise<string | undefined> {
    const value = await this.secrets.get(apiKeySecretName(vendor));
    if (value) registerSecret(value);
    return value;
  }

  /** 保存服务商密钥；传空字符串表示删除 */
  async setApiKey(vendor: string, apiKey: string): Promise<void> {
    const value = apiKey.trim();
    if (value) {
      registerSecret(value);
      await this.secrets.store(apiKeySecretName(vendor), value);
    } else {
      await this.secrets.delete(apiKeySecretName(vendor));
    }
  }

  /** 删除服务商密钥 */
  async deleteApiKey(vendor: string): Promise<void> {
    await this.secrets.delete(apiKeySecretName(vendor));
  }

  /** 读取敏感请求头（JSON 文本） */
  async getSensitiveHeaders(vendor: string): Promise<Record<string, string>> {
    const text = await this.secrets.get(headersSecretName(vendor));
    if (!text) return {};
    try {
      const parsed = JSON.parse(text) as Record<string, string>;
      for (const value of Object.values(parsed)) registerSecret(value);
      return parsed;
    } catch {
      return {};
    }
  }

  /** 保存敏感请求头 */
  async setSensitiveHeaders(vendor: string, headers: Record<string, string>): Promise<void> {
    const entries = Object.entries(headers).filter(([key, value]) => key.trim() && value);
    for (const [, value] of entries) registerSecret(value);
    if (entries.length === 0) {
      await this.secrets.delete(headersSecretName(vendor));
      return;
    }
    await this.secrets.store(headersSecretName(vendor), JSON.stringify(Object.fromEntries(entries)));
  }

  dispose(): void {
    this.subscription.dispose();
    this.onDidChangeEmitter.dispose();
  }
}
