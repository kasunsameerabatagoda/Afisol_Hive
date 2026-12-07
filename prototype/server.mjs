import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { createDb, rebuildLaunchPlanArtifact, uid } from './db.mjs';
import { emitDomainEvent, handleAgentPrompt, handleBobMessage, postMessage } from './orchestrator.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const PORT = Number(process.env.PORT || 3456);
const HOST = process.env.HOST || '0.0.0.0';

export function createAppServer(dbPath) {
  const db = createDb(dbPath);
  const sessions = new Map();
  const sseClients = new Set();

  // Pre-seed a default demo token for convenience if desired, or login via /api/auth/login
  function broadcast(data) {
    const payload = `data: ${JSON.stringify(data)}\n\n`;
    for (const res of sseClients) {
      try { res.write(payload); } catch { sseClients.delete(res); }
    }
  }

  function getAuthUser(req) {
    const auth = req.headers.authorization || '';
    const token = auth.startsWith('Bearer ') ? auth.slice(7) : null;
    if (token && sessions.has(token)) return sessions.get(token);
    return null;
  }

  function readJson(req) {
    return new Promise((resolve, reject) => {
      let raw = '';
      req.on('data', chunk => (raw += chunk));
      req.on('end', () => {
        try { resolve(raw ? JSON.parse(raw) : {}); }
        catch (err) { reject(err); }
      });
    });
  }

  function sendJson(res, status, data) {
    res.writeHead(status, { 'Content-Type': 'application/json' });
    res.end(JSON.stringify(data));
  }

  const server = http.createServer(async (req, res) => {
    const url = new URL(req.url, `http://localhost:${PORT}`);
    const p = url.pathname;

    try {
      // Serve frontend
      if (req.method === 'GET' && p === '/') {
        const html = fs.readFileSync(path.join(__dirname, 'public', 'index.html'), 'utf8');
        res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' });
        return res.end(html);
      }

      // Live SSE stream
      if (req.method === 'GET' && p === '/api/events/stream') {
        res.writeHead(200, {
          'Content-Type': 'text/event-stream',
          'Cache-Control': 'no-cache',
          Connection: 'keep-alive'
        });
        res.write('data: {"type":"connected"}\n\n');
        sseClients.add(res);
        req.on('close', () => sseClients.delete(res));
        return;
      }

      // List demo users for login screen
      if (req.method === 'GET' && p === '/api/users') {
        const users = db.prepare('SELECT id, email, full_name, role, color FROM users').all();
        return sendJson(res, 200, { users });
      }

      // Login
      if (req.method === 'POST' && p === '/api/auth/login') {
        const { email, password } = await readJson(req);
        const user = db.prepare('SELECT id, email, full_name, role, color, password FROM users WHERE email = ?').get(email);
        if (!user || (password && password !== user.password)) {
          return sendJson(res, 401, { error: 'Invalid credentials' });
        }
        const token = crypto.randomUUID();
        const safeUser = { id: user.id, email: user.email, full_name: user.full_name, role: user.role, color: user.color };
        sessions.set(token, safeUser);
        return sendJson(res, 200, { token, user: safeUser });
      }

      // Full workspace state (scoped to logged-in user's conversations)
      if (req.method === 'GET' && p === '/api/state') {
        const authUser = getAuthUser(req);
        const tasks = db.prepare(`
          SELECT t.*, u.full_name AS assignee_name, u.color AS assignee_color
          FROM tasks t LEFT JOIN users u ON t.assignee_id = u.id
          ORDER BY t.created_at DESC
        `).all();
        const questions = db.prepare(`
          SELECT q.*, u.full_name AS responder_name
          FROM sales_questions q LEFT JOIN users u ON q.assigned_responder_id = u.id
          ORDER BY q.created_at DESC
        `).all();
        const agents = db.prepare('SELECT * FROM agents').all();
        const runs = db.prepare(`
          SELECT r.*, a.name AS agent_name
          FROM agent_runs r JOIN agents a ON r.agent_id = a.id
          ORDER BY r.created_at DESC LIMIT 20
        `).all();
        const events = db.prepare('SELECT * FROM domain_events ORDER BY created_at DESC LIMIT 20').all();
        const messages = db.prepare('SELECT * FROM messages ORDER BY created_at ASC').all();

        const allConvs = db.prepare('SELECT * FROM conversations ORDER BY created_at DESC').all();
        const conversations = authUser
          ? allConvs.filter(c => {
              const parts = JSON.parse(c.participants_json || '[]');
              return parts.some(part => part.name.toLowerCase().split(' ')[0] === authUser.full_name.toLowerCase());
            })
          : [];
        const allowedConvIds = new Set(conversations.map(c => c.id));
        const chatMessages = db.prepare('SELECT * FROM chat_messages ORDER BY rowid ASC').all()
          .filter(m => allowedConvIds.has(m.conversation_id));

        const accessKeys = db.prepare(`
          SELECT k.*, a.name AS agent_name, a.system_prompt AS agent_desc
          FROM agent_access_keys k JOIN agents a ON k.agent_id = a.id
          ORDER BY k.rowid DESC
        `).all();
        const artifact = db.prepare("SELECT * FROM artifacts WHERE id = 'art_launch'").get();
        return sendJson(res, 200, { tasks, questions, agents, runs, events, messages, conversations, chatMessages, accessKeys, artifact });
      }

      // Create task (BA or Admin)
      if (req.method === 'POST' && p === '/api/tasks') {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        if (!['ba', 'admin'].includes(user.role)) {
          return sendJson(res, 403, { error: 'Only Business Analysts or Admins can create tasks manually' });
        }
        const { title, assignee_id, priority = 'Normal', due_date = 'Dec 9' } = await readJson(req);
        const id = uid('t');
        const now = new Date().toISOString();
        db.prepare(`
          INSERT INTO tasks (id, title, status, priority, assignee_id, created_by_label, due_date, created_at, updated_at)
          VALUES (?, ?, 'open', ?, ?, ?, ?, ?, ?)
        `).run(id, title, priority, assignee_id || 'u_jake', user.full_name, due_date, now, now);
        rebuildLaunchPlanArtifact(db);
        broadcast({ type: 'refresh' });
        return sendJson(res, 201, { id, title });
      }

      // Update task status, schedule, or assignee (Developer, BA, Admin)
      if (req.method === 'PATCH' && p.startsWith('/api/tasks/')) {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const taskId = p.split('/').pop();
        const { status, start_day, duration_days, estimated_hours, assignee_id } = await readJson(req);
        const task = db.prepare('SELECT * FROM tasks WHERE id = ?').get(taskId);
        if (!task) return sendJson(res, 404, { error: 'Task not found' });

        db.prepare(`
          UPDATE tasks
             SET status = COALESCE(?, status),
                 start_day = COALESCE(?, start_day),
                 duration_days = COALESCE(?, duration_days),
                 estimated_hours = COALESCE(?, estimated_hours),
                 assignee_id = COALESCE(?, assignee_id),
                 updated_at = ?
           WHERE id = ?
        `).run(status ?? null, start_day ?? null, duration_days ?? null, estimated_hours ?? null, assignee_id ?? null, new Date().toISOString(), taskId);

        if (status && status !== task.status) {
          postMessage(db, {
            senderType: 'user',
            senderName: user.full_name,
            senderColor: user.color,
            content: `Updated "${task.title}" → ${status.replace('_', ' ')}`
          });
        }

        let chained = [];
        if (status === 'done' && task.status !== 'done') {
          chained = emitDomainEvent(db, {
            correlationId: uid('corr'),
            eventType: 'task.completed',
            actorName: user.full_name,
            payload: { task_id: task.id, title: task.title },
            broadcast
          });
        } else {
          rebuildLaunchPlanArtifact(db);
        }

        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { ok: true, chained_count: chained.length });
      }

      // AI-Assisted Gantt & Workload Optimizer
      if (req.method === 'POST' && p === '/api/ai/optimize-schedule') {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });

        const devs = db.prepare("SELECT * FROM users WHERE role = 'developer'").all();
        const activeTasks = db.prepare("SELECT * FROM tasks WHERE status != 'done'").all();
        const hoursByUser = new Map(devs.map(d => [d.id, 0]));
        for (const t of activeTasks) {
          if (hoursByUser.has(t.assignee_id)) {
            hoursByUser.set(t.assignee_id, hoursByUser.get(t.assignee_id) + (t.estimated_hours || 8));
          }
        }

        const changes = [];
        for (const d of devs) {
          if ((hoursByUser.get(d.id) || 0) > 40) {
            const movable = activeTasks.find(t => t.assignee_id === d.id && t.status === 'open');
            const targetDev = devs.slice().sort((a, b) => (hoursByUser.get(a.id) || 0) - (hoursByUser.get(b.id) || 0))[0];
            if (movable && targetDev && targetDev.id !== d.id) {
              const newStart = Math.min(10, (movable.start_day || 1) + 3);
              db.prepare('UPDATE tasks SET assignee_id = ?, start_day = ?, updated_at = ? WHERE id = ?')
                .run(targetDev.id, newStart, new Date().toISOString(), movable.id);
              hoursByUser.set(d.id, hoursByUser.get(d.id) - movable.estimated_hours);
              hoursByUser.set(targetDev.id, hoursByUser.get(targetDev.id) + movable.estimated_hours);
              changes.push(`Reassigned "${movable.title}" (${movable.estimated_hours}h) from ${d.full_name} → ${targetDev.full_name} and shifted to Dec ${newStart}`);
            }
          }
        }

        const summary = changes.length
          ? `AI Optimizer balanced workload: ${changes.join('; ')}.`
          : 'AI Optimizer checked all schedules: team workload is already balanced under 40h/week.';

        db.prepare(`
          INSERT INTO agent_runs (id, agent_id, correlation_id, hop_count, trigger_source, input_summary, output_summary, status, created_at)
          VALUES (?, 'ag_ba', ?, 0, 'manual', 'AI Optimize Schedule & Workload', ?, 'succeeded', ?)
        `).run(uid('run'), uid('corr'), summary, new Date().toISOString());

        rebuildLaunchPlanArtifact(db);
        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { ok: true, changes, summary });
      }

      // Answer Sales Question
      if (req.method === 'POST' && p.startsWith('/api/sales-questions/') && p.endsWith('/answer')) {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const qId = p.split('/')[3];
        const { answer_text } = await readJson(req);
        db.prepare("UPDATE sales_questions SET answer_text = ?, status = 'Answered' WHERE id = ?").run(answer_text, qId);
        postMessage(db, {
          senderType: 'user',
          senderName: user.full_name,
          senderColor: user.color,
          content: `Answered Sales Question ${qId}: "${answer_text}"`
        });
        rebuildLaunchPlanArtifact(db);
        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { ok: true });
      }

      // Toggle Agent (Admin only)
      if (req.method === 'POST' && p.startsWith('/api/agents/') && p.endsWith('/toggle')) {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        if (user.role !== 'admin') return sendJson(res, 403, { error: 'Only Platform Admin can control agents' });
        const agentId = p.split('/')[3];
        const agent = db.prepare('SELECT * FROM agents WHERE id = ?').get(agentId);
        if (!agent) return sendJson(res, 404, { error: 'Agent not found' });
        const next = agent.is_enabled ? 0 : 1;
        db.prepare('UPDATE agents SET is_enabled = ? WHERE id = ?').run(next, agentId);
        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { is_enabled: Boolean(next) });
      }

      // AI Agents CRUD (Add, Edit, Delete)
      if (req.method === 'POST' && p === '/api/agents') {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const { name, agent_type = 'Individual', system_prompt = '', provider = 'AFISOL AI', endpoint_url = '—', is_enabled = true } = await readJson(req);
        const id = uid('ag');
        const slug = '@' + name.replace(/\s+/g, '-');
        db.prepare(`
          INSERT INTO agents (id, name, slug, role_area, agent_type, owner_name, provider, endpoint_url, is_enabled, model_name, system_prompt, allowed_tools)
          VALUES (?, ?, ?, 'custom', ?, ?, ?, ?, ?, 'gemini-2.5-pro', ?, '["read_tasks"]')
        `).run(id, name, slug, agent_type, user.full_name, provider, endpoint_url, is_enabled ? 1 : 0, system_prompt);
        broadcast({ type: 'refresh' });
        return sendJson(res, 201, { id, name });
      }

      if (req.method === 'PATCH' && p.startsWith('/api/agents/')) {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const agentId = p.split('/').pop();
        const { name, agent_type, system_prompt, provider, endpoint_url, is_enabled } = await readJson(req);
        db.prepare(`
          UPDATE agents SET name = COALESCE(?, name), agent_type = COALESCE(?, agent_type),
            system_prompt = COALESCE(?, system_prompt), provider = COALESCE(?, provider),
            endpoint_url = COALESCE(?, endpoint_url), is_enabled = COALESCE(?, is_enabled)
          WHERE id = ?
        `).run(name, agent_type, system_prompt, provider, endpoint_url, is_enabled === undefined ? null : (is_enabled ? 1 : 0), agentId);
        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { ok: true });
      }

      if (req.method === 'DELETE' && p.startsWith('/api/agents/')) {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const agentId = p.split('/').pop();
        db.prepare('DELETE FROM agents WHERE id = ?').run(agentId);
        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { ok: true });
      }

      // Agent Access Keys CRUD
      if (req.method === 'POST' && p === '/api/access-keys') {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const { agent_id, key_name, expires_at } = await readJson(req);
        const id = uid('key');
        const tokenPreview = 'ak_live_' + crypto.randomBytes(4).toString('hex') + '...';
        const created = new Date().toLocaleString('en-US', { month: '2-digit', day: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' });
        db.prepare(`
          INSERT INTO agent_access_keys (id, key_name, token_preview, agent_id, created_at, expires_at, status)
          VALUES (?, ?, ?, ?, ?, ?, 'Active')
        `).run(id, key_name, tokenPreview, agent_id, created, expires_at || '01/25/2027');
        broadcast({ type: 'refresh' });
        return sendJson(res, 201, { id, token_preview: tokenPreview });
      }

      if (req.method === 'POST' && p.startsWith('/api/access-keys/') && p.endsWith('/revoke')) {
        const keyId = p.split('/')[3];
        db.prepare("UPDATE agent_access_keys SET status = 'Revoked' WHERE id = ?").run(keyId);
        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { ok: true });
      }

      if (req.method === 'DELETE' && p.startsWith('/api/access-keys/')) {
        const keyId = p.split('/').pop();
        db.prepare('DELETE FROM agent_access_keys WHERE id = ?').run(keyId);
        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { ok: true });
      }

      // Conversations & Chat Messages (3-column Chat Module)
      if (req.method === 'POST' && p === '/api/conversations') {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const { participants } = await readJson(req);
        const id = uid('c');
        const hasAgent = participants.some(x => x.type === 'AI Agent');
        const chatType = hasAgent ? 'Employee to AI Agent' : 'Employee to Employee';
        const title = participants.map(x => x.name).join(', ');
        const subtitle = hasAgent ? 'AI Agent Conversation' : (participants[0]?.role || 'Team');
        db.prepare(`
          INSERT INTO conversations (id, title, subtitle, chat_type, participants_json, created_at)
          VALUES (?, ?, ?, ?, ?, ?)
        `).run(id, title, subtitle, chatType, JSON.stringify([{ name: user.full_name, role: user.role, type: 'Employee', initials: user.full_name.slice(0, 2).toUpperCase(), color: user.color }, ...participants]), new Date().toISOString());
        broadcast({ type: 'refresh' });
        return sendJson(res, 201, { id });
      }

      if (req.method === 'POST' && p.startsWith('/api/conversations/') && p.endsWith('/messages')) {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const convId = p.split('/')[3];
        const { content, reply_to_text = null, forwarded_from = null, attachments = [], attachmentFiles = [] } = await readJson(req);
        const conv = db.prepare('SELECT * FROM conversations WHERE id = ?').get(convId);
        if (!conv) return sendJson(res, 404, { error: 'Conversation not found' });

        const timeStr = new Date().toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit' });
        const msgId = uid('cm');
        db.prepare(`
          INSERT INTO chat_messages (id, conversation_id, sender_name, sender_initials, sender_color, is_outgoing, content, reply_to_text, forwarded_from, attachments_json, is_starred, created_at)
          VALUES (?, ?, ?, ?, ?, 1, ?, ?, ?, ?, 0, ?)
        `).run(msgId, convId, user.full_name, user.full_name.slice(0, 2).toUpperCase(), user.color, content, reply_to_text, forwarded_from, JSON.stringify(attachments), timeStr);

        // If conversation is with BOB or mentions @bob / has attachments, trigger BOB
        const participants = JSON.parse(conv.participants_json);
        const bobParticipant = participants.find(x => x.name === 'BOB');
        const aiParticipant = participants.find(x => x.type === 'AI Agent' && x.name !== 'BOB');
        if (bobParticipant || content.toLowerCase().includes('bob') || (attachments && attachments.length > 0) || (attachmentFiles && attachmentFiles.length > 0)) {
          const bobReply = handleBobMessage(db, { content, attachments, attachmentFiles, user, broadcast });
          db.prepare(`
            INSERT INTO chat_messages (id, conversation_id, sender_name, sender_initials, sender_color, is_outgoing, content, reply_to_text, forwarded_from, attachments_json, is_starred, created_at)
            VALUES (?, ?, 'BOB', 'BO', '#0f2854', 0, ?, null, null, '[]', 0, ?)
          `).run(uid('cm'), convId, bobReply, timeStr);
        } else if (aiParticipant) {
          const slug = aiParticipant.name.includes('Sales') ? '@Sales-Agent' : aiParticipant.name.includes('Reporting') ? '@Reporting-Agent' : '@BA-Agent';
          const aiRes = handleAgentPrompt(db, { prompt: `${slug} ${content}`, user, broadcast });
          if (aiRes) {
            db.prepare(`
              INSERT INTO chat_messages (id, conversation_id, sender_name, sender_initials, sender_color, is_outgoing, content, reply_to_text, forwarded_from, attachments_json, is_starred, created_at)
              VALUES (?, ?, ?, ?, ?, 0, ?, null, null, '[]', 0, ?)
            `).run(uid('cm'), convId, aiParticipant.name, aiParticipant.initials || 'AI', aiParticipant.color || '#0f2854', aiRes.reply, timeStr);
          }
        }
        broadcast({ type: 'refresh' });
        return sendJson(res, 201, { id: msgId });
      }

      if (req.method === 'POST' && p.startsWith('/api/chat-messages/') && p.endsWith('/star')) {
        const msgId = p.split('/')[3];
        const m = db.prepare('SELECT is_starred FROM chat_messages WHERE id = ?').get(msgId);
        if (!m) return sendJson(res, 404, { error: 'Message not found' });
        db.prepare('UPDATE chat_messages SET is_starred = ? WHERE id = ?').run(m.is_starred ? 0 : 1, msgId);
        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { is_starred: !m.is_starred });
      }

      // Delete specific chat message
      if (req.method === 'DELETE' && p.startsWith('/api/chat-messages/')) {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const msgId = p.split('/').pop();
        db.prepare('DELETE FROM chat_messages WHERE id = ?').run(msgId);
        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { ok: true });
      }

      // Clear all messages in a conversation
      if (req.method === 'DELETE' && p.startsWith('/api/conversations/') && p.endsWith('/messages')) {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const convId = p.split('/')[3];
        db.prepare('DELETE FROM chat_messages WHERE conversation_id = ?').run(convId);
        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { ok: true });
      }

      // Delete a specific conversation
      if (req.method === 'DELETE' && p.startsWith('/api/conversations/')) {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const convId = p.split('/').pop();
        db.prepare('DELETE FROM conversations WHERE id = ?').run(convId);
        broadcast({ type: 'refresh' });
        return sendJson(res, 200, { ok: true });
      }

      // Featured AI Chat with SSE Token Streaming
      if (req.method === 'POST' && p === '/api/chat/stream') {
        const user = getAuthUser(req);
        if (!user) return sendJson(res, 401, { error: 'Login required' });
        const { content, thread_parent_id = null } = await readJson(req);
        if (!content || !content.trim()) return sendJson(res, 400, { error: 'Empty message' });

        postMessage(db, {
          threadParentId: thread_parent_id,
          senderType: 'user',
          senderName: user.full_name,
          senderColor: user.color,
          content: content.trim()
        });

        res.writeHead(200, {
          'Content-Type': 'text/event-stream',
          'Cache-Control': 'no-cache',
          Connection: 'keep-alive'
        });

        const agentResult = handleAgentPrompt(db, { prompt: content.trim(), user, threadParentId: thread_parent_id, broadcast });

        if (!agentResult) {
          res.write(`data: ${JSON.stringify({ type: 'done' })}\n\n`);
          broadcast({ type: 'refresh' });
          return res.end();
        }

        // Stream thinking status, then token chunks
        res.write(`data: ${JSON.stringify({ type: 'status', text: `${agentResult.agentName} is thinking...` })}\n\n`);

        const words = agentResult.reply.split(' ');
        for (let i = 0; i < words.length; i++) {
          await new Promise(r => setTimeout(r, 20));
          res.write(`data: ${JSON.stringify({ type: 'token', text: (i === 0 ? '' : ' ') + words[i], agentName: agentResult.agentName, color: agentResult.color })}\n\n`);
        }

        const savedAgentMsg = postMessage(db, {
          threadParentId: thread_parent_id,
          senderType: 'agent',
          senderName: agentResult.agentName,
          senderColor: agentResult.color,
          content: agentResult.reply,
          actionCard: agentResult.actionCard
        });

        res.write(`data: ${JSON.stringify({ type: 'complete', message: savedAgentMsg })}\n\n`);
        broadcast({ type: 'refresh' });
        return res.end();
      }

      sendJson(res, 404, { error: 'Not found' });
    } catch (err) {
      console.error(err);
      if (!res.headersSent) sendJson(res, 500, { error: err.message });
      else res.end();
    }
  });

  return { server, db };
}

// Start server when run directly
if (process.argv[1] && path.resolve(process.argv[1]) === path.resolve(fileURLToPath(import.meta.url))) {
  const { server } = createAppServer();
  server.listen(PORT, HOST, () => {
    console.log(`AFISOL HiveP Prototype running at http://${HOST}:${PORT}`);
  });
}
