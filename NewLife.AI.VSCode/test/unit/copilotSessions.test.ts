import { describe, it, expect, beforeAll, afterAll } from 'vitest';
import * as fs from 'fs';
import * as os from 'os';
import * as path from 'path';
import { readCopilotSessions, locateAgentHostDb } from '../../src/usage/copilotSessions';

// 用 node:sqlite 造一个与真实 Copilot 库同结构的临时夹具
let root: string;
let available = false;

beforeAll(() => {
  root = fs.mkdtempSync(path.join(os.tmpdir(), 'newlife-sessions-'));
  const gs = path.join(root, 'globalStorage', 'newlife.newlife-ai-provider');
  fs.mkdirSync(gs, { recursive: true });
  const dbPath = path.join(root, 'globalStorage', 'agent-host.db');
  try {
    // eslint-disable-next-line @typescript-eslint/no-var-requires
    const { DatabaseSync } = require('node:sqlite');
    const db = new DatabaseSync(dbPath);
    db.exec(`CREATE TABLE sessions (session_uri TEXT, provider TEXT, start_time INTEGER, modified_time INTEGER);
             CREATE TABLE chats_v2 (owner_session_uri TEXT, metadata TEXT, provider_data TEXT);`);
    const insertS = db.prepare('INSERT INTO sessions VALUES (?,?,?,?)');
    insertS.run('copilotcli:/aaa', 'copilotcli', 1_000_000, 2_000_000);
    insertS.run('copilotcli:/bbb', 'copilotcli', 3_000_000, 4_000_000);
    const insertC = db.prepare('INSERT INTO chats_v2 VALUES (?,?,?)');
    insertC.run(
      'copilotcli:/aaa',
      JSON.stringify({ data: { summary: '真实会话标题', changes: { additions: 10, deletions: 3, files: 2 } } }),
      JSON.stringify({ sdkSessionId: 'sdk-aaa', model: { id: 'deepseek/deepseek-flash', config: { thinkingLevel: 'max' } } })
    );
    db.close();
    available = true;
  } catch {
    available = false;
  }
});

afterAll(() => {
  fs.rmSync(root, { recursive: true, force: true });
});

describe('readCopilotSessions', () => {
  it('定位 agent-host.db', () => {
    if (!available) return;
    const gs = path.join(root, 'globalStorage', 'newlife.newlife-ai-provider');
    expect(locateAgentHostDb(gs)).toBe(path.join(root, 'globalStorage', 'agent-host.db'));
  });

  it('解析真实标题、changes、思考档位与 sdk', () => {
    if (!available) return;
    const gs = path.join(root, 'globalStorage', 'newlife.newlife-ai-provider');
    const result = readCopilotSessions(gs);
    expect(result.available).toBe(true);
    const a = result.sessions.find((s) => s.uri.endsWith('/aaa'));
    expect(a?.title).toBe('真实会话标题');
    expect(a?.additions).toBe(10);
    expect(a?.deletions).toBe(3);
    expect(a?.files).toBe(2);
    expect(a?.thinkingLevel).toBe('max');
    expect(a?.sdk).toBe('sdk-aaa');
    expect(a?.model).toBe('deepseek/deepseek-flash');
  });

  it('库不存在时降级返回不可用，不抛错', () => {
    const result = readCopilotSessions(path.join(root, 'no-such-dir'));
    expect(result.available).toBe(false);
    expect(result.sessions).toEqual([]);
  });
});
