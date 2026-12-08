/**
 * SSE 解码器。
 * 按 UTF-8 字节增量解码，兼容分片、CRLF、多行 data、注释心跳与跨块事件。
 */
export class SseDecoder {
  private readonly decoder = new TextDecoder('utf-8');
  private buffer = '';
  private dataLines: string[] = [];

  /** 输入一个字节块，返回本次完成的事件 data 列表 */
  push(chunk: Uint8Array): string[] {
    this.buffer += this.decoder.decode(chunk, { stream: true });
    return this.drain(false);
  }

  /** 输入结束，返回剩余事件 */
  end(): string[] {
    this.buffer += this.decoder.decode();
    const events = this.drain(true);
    if (this.buffer.length > 0) {
      this.consumeLine(this.buffer, events);
      this.buffer = '';
    }
    this.flushEvent(events);
    return events;
  }

  private drain(final: boolean): string[] {
    const events: string[] = [];
    let start = 0;
    for (let index = 0; index < this.buffer.length; index++) {
      const char = this.buffer[index];
      if (char !== '\n' && char !== '\r') continue;
      if (char === '\r' && index + 1 >= this.buffer.length && !final) break;
      const line = this.buffer.slice(start, index);
      if (char === '\r' && this.buffer[index + 1] === '\n') index++;
      this.consumeLine(line, events);
      start = index + 1;
    }
    this.buffer = this.buffer.slice(start);
    return events;
  }

  private consumeLine(line: string, events: string[]): void {
    if (line === '') {
      this.flushEvent(events);
      return;
    }
    if (line.startsWith(':')) return;
    if (!line.startsWith('data:')) return;
    const value = line.slice(5);
    this.dataLines.push(value.startsWith(' ') ? value.slice(1) : value);
  }

  private flushEvent(events: string[]): void {
    if (this.dataLines.length === 0) return;
    events.push(this.dataLines.join('\n'));
    this.dataLines = [];
  }
}