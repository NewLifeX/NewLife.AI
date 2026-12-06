import * as fs from 'fs';
import * as path from 'path';

/** 读取 JSON 文件；文件不存在或损坏时返回兜底值，并把损坏文件改名保留 */
export async function readJsonFile<T>(filePath: string, fallback: T, onError?: (message: string) => void): Promise<T> {
  try {
    const text = await fs.promises.readFile(filePath, 'utf8');
    if (!text.trim()) return fallback;
    return JSON.parse(text) as T;
  } catch (error) {
    const code = (error as NodeJS.ErrnoException).code;
    if (code === 'ENOENT') return fallback;
    if (error instanceof SyntaxError) {
      const backup = `${filePath}.corrupt-${Date.now()}`;
      try {
        await fs.promises.rename(filePath, backup);
        onError?.(`配置文件损坏，已备份到 ${path.basename(backup)}`);
      } catch (renameError) {
        onError?.(`配置文件损坏且备份失败：${(renameError as Error).message}`);
      }
      return fallback;
    }
    onError?.(`读取 ${path.basename(filePath)} 失败：${(error as Error).message}`);
    return fallback;
  }
}

/** 原子写入 JSON 文件：先写临时文件再改名，避免崩溃留下半截内容 */
export async function writeJsonFileAtomic(filePath: string, value: unknown): Promise<void> {
  const dir = path.dirname(filePath);
  await fs.promises.mkdir(dir, { recursive: true });
  const temp = path.join(dir, `.${path.basename(filePath)}.${process.pid}.${Date.now()}.tmp`);
  const text = JSON.stringify(value, null, 2) + '\n';
  await fs.promises.writeFile(temp, text, 'utf8');
  try {
    await fs.promises.rename(temp, filePath);
  } catch (error) {
    await fs.promises.rm(temp, { force: true }).catch(() => undefined);
    throw error;
  }
}

/** 追加一行文本（调用方自行保证串行） */
export async function appendLine(filePath: string, line: string): Promise<void> {
  await fs.promises.mkdir(path.dirname(filePath), { recursive: true });
  await fs.promises.appendFile(filePath, line.endsWith('\n') ? line : line + '\n', 'utf8');
}

/** 判断路径是否存在 */
export async function fileExists(filePath: string): Promise<boolean> {
  try {
    await fs.promises.access(filePath);
    return true;
  } catch {
    return false;
  }
}
