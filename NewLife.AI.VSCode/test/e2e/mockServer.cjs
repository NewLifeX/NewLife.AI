const http = require('http');

/** 本地 OpenAI 兼容模拟服务：按最后一条用户消息决定响应，便于在真实扩展宿主里验证完整链路 */
function startMockServer() {
  const requests = [];
  const state = { slowClosed: false };

  const server = http.createServer((req, res) => {
    const url = new URL(req.url, 'http://127.0.0.1');
    if (req.method === 'GET' && url.pathname === '/__requests') return json(res, 200, { requests, state });
    if (req.method === 'GET' && url.pathname === '/v1/models') {
      return json(res, 200, { data: [{ id: 'mock-chat' }, { id: 'mock-other' }] });
    }
    if (req.method === 'POST' && url.pathname === '/v1/chat/completions') {
      let raw = '';
      req.on('data', (chunk) => (raw += chunk));
      req.on('end', () => handleChat(JSON.parse(raw), res));
      return;
    }
    if (req.method === 'POST' && url.pathname === '/v1/responses') {
      let raw = '';
      req.on('data', (chunk) => (raw += chunk));
      req.on('end', () => handleResponses(JSON.parse(raw), res));
      return;
    }
    json(res, 404, { error: { message: 'not found' } });
  });

  function handleChat(body, res) {
    requests.push({ model: body.model, hasTools: Array.isArray(body.tools), streamOptions: body.stream_options, thinking: body.thinking, messages: body.messages });
    const last = body.messages[body.messages.length - 1];
    const text = typeof last.content === 'string' ? last.content : JSON.stringify(last.content);

    if (text.includes('unauthorized')) return json(res, 401, { error: { message: 'invalid api key' } });

    res.writeHead(200, { 'content-type': 'text/event-stream' });
    const send = (data) => res.write(`data: ${typeof data === 'string' ? data : JSON.stringify(data)}\n\n`);
    const delta = (content) => send({ choices: [{ index: 0, delta: { content } }] });

    if (text.includes('slow')) {
      let count = 0;
      const timer = setInterval(() => {
        delta('x');
        if (++count >= 100) {
          clearInterval(timer);
          res.end('data: [DONE]\n\n');
        }
      }, 100);
      res.on('close', () => {
        clearInterval(timer);
        state.slowClosed = true;
      });
      return;
    }

    if (last.role === 'tool') {
      delta('tool-done');
    } else if (text.includes('use-tool') && Array.isArray(body.tools) && body.tools.length > 0) {
      const name = body.tools[0].function.name;
      send({ choices: [{ index: 0, delta: { tool_calls: [{ index: 0, id: 'call_1', type: 'function', function: { name, arguments: '{"city":' } }] } }] });
      send({ choices: [{ index: 0, delta: { tool_calls: [{ index: 0, function: { arguments: '"Shanghai"}' } }] } }] });
      send({ choices: [{ index: 0, delta: {}, finish_reason: 'tool_calls' }] });
    } else {
      delta('po');
      delta('ng');
    }
    send({ choices: [], usage: { prompt_tokens: 10, completion_tokens: 2, total_tokens: 12 } });
    res.end('data: [DONE]\n\n');
  }

  function handleResponses(body, res) {
    requests.push({ protocol: 'responses', model: body.model, maxOutputTokens: body.max_output_tokens, input: body.input });
    res.writeHead(200, { 'content-type': 'text/event-stream' });
    const send = (data) => res.write(`data: ${JSON.stringify(data)}\n\n`);
    send({ type: 'response.output_text.delta', delta: 'res' });
    send({ type: 'response.output_text.delta', delta: 'ponses' });
    send({
      type: 'response.completed',
      response: { usage: { input_tokens: 11, output_tokens: 2, total_tokens: 13 } },
    });
    res.end();
  }

  return new Promise((resolve) => {
    server.listen(0, '127.0.0.1', () => resolve({ port: server.address().port, close: () => new Promise((r) => server.close(r)) }));
  });
}

function json(res, status, payload) {
  res.writeHead(status, { 'content-type': 'application/json' });
  res.end(JSON.stringify(payload));
}

module.exports = { startMockServer };
