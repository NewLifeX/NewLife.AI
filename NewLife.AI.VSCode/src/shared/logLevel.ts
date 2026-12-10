/** 日志级别，数值越大越详细 */
export enum LogLevel {
  Off = 0,
  Error = 1,
  Warn = 2,
  Info = 3,
  Debug = 4,
}

/** 把字符串解析为日志级别 */
export function parseLogLevel(value: string | undefined): LogLevel {
  switch ((value ?? '').toLowerCase()) {
    case 'off':
      return LogLevel.Off;
    case 'error':
      return LogLevel.Error;
    case 'warn':
      return LogLevel.Warn;
    case 'debug':
      return LogLevel.Debug;
    default:
      return LogLevel.Info;
  }
}

const registeredSecrets = new Set<string>();

/** 登记需要脱敏的密钥，日志与错误信息统一替换为 `***` */
export function registerSecret(secret: string | undefined): void {
  if (secret && secret.length >= 4) registeredSecrets.add(secret);
}

/** 脱敏文本中的已知密钥与常见密钥格式 */
export function redact(text: string): string {
  let result = text;
  for (const secret of registeredSecrets) {
    if (secret) result = result.split(secret).join('***');
  }
  return result
    .replace(/\bsk-[A-Za-z0-9_-]{8,}/g, 'sk-***')
    .replace(/\bBearer\s+[A-Za-z0-9._-]{8,}/gi, 'Bearer ***');
}
