import assert from 'node:assert/strict';
import { createAppServer } from './server.mjs';

const { server } = createAppServer(':memory:');
await new Promise(resolve => server.listen(0, resolve));
const port = server.address().port;
const base = `http://localhost:${port}`;

async function json(path, opts = {}) {
  const res = await fetch(base + path, {
    ...opts,
    headers: { 'Content-Type': 'application/json', ...(opts.headers || {}) }
  });
  return { status: res.status, data: await res.json() };
}

try {
  // 1. Developer Login
  const devLogin = await json('/api/auth/login', {
    method: 'POST',
    body: JSON.stringify({ email: 'jake@hivep.dev', password: 'demo' })
  });
  assert.equal(devLogin.status, 200);
  const devToken = devLogin.data.token;

  // 2. RBAC: Developer cannot toggle agents
  const forbidden = await json('/api/agents/ag_ba/toggle', {
    method: 'POST',
    headers: { Authorization: `Bearer ${devToken}` }
  });
  assert.equal(forbidden.status, 403);

  // 3. AI Chat SSE Streaming with @BA-Agent
  const sseRes = await fetch(base + '/api/chat/stream', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${devToken}` },
    body: JSON.stringify({ content: '@BA-Agent Add rate limiter for Jake' })
  });
  assert.equal(sseRes.status, 200);
  const sseText = await sseRes.text();
  assert.ok(sseText.includes('"type":"token"'), 'Expected SSE token chunks');
  assert.ok(sseText.includes('BA Agent'), 'Expected BA Agent response');

  // 4. Developer completes task t_1 -> triggers Sales Agent + Reporting Agent
  const patchRes = await json('/api/tasks/t_1', {
    method: 'PATCH',
    headers: { Authorization: `Bearer ${devToken}` },
    body: JSON.stringify({ status: 'done' })
  });
  assert.equal(patchRes.status, 200);
  assert.equal(patchRes.data.chained_count, 2);

  // 5. Admin Login & Agent Control Plane toggle
  const adminLogin = await json('/api/auth/login', {
    method: 'POST',
    body: JSON.stringify({ email: 'kasun@hivep.dev', password: 'demo' })
  });
  const toggleRes = await json('/api/agents/ag_ba/toggle', {
    method: 'POST',
    headers: { Authorization: `Bearer ${adminLogin.data.token}` }
  });
  assert.equal(toggleRes.status, 200);
  assert.equal(toggleRes.data.is_enabled, false);

  console.log('ALL PROTOTYPE TESTS PASSED!');
} finally {
  server.close();
}
