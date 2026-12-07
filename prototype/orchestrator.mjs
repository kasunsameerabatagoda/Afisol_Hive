import zlib from 'node:zlib';
import { rebuildLaunchPlanArtifact, uid } from './db.mjs';

const MAX_HOPS = 5;

export function getAgent(db, id) {
  return db.prepare('SELECT * FROM agents WHERE id = ?').get(id);
}

export function logAgentRun(db, { agentId, correlationId, hopCount, triggerSource, inputSummary, outputSummary, status = 'succeeded' }) {
  const id = uid('run');
  db.prepare(`
    INSERT INTO agent_runs (id, agent_id, correlation_id, hop_count, trigger_source, input_summary, output_summary, status, created_at)
    VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)
  `).run(id, agentId, correlationId, hopCount, triggerSource, inputSummary, outputSummary, status, new Date().toISOString());
  return id;
}

export function postMessage(db, { threadParentId = null, senderType, senderName, senderColor, content, actionCard = null }) {
  const id = uid('msg');
  const now = new Date().toISOString();
  db.prepare(`
    INSERT INTO messages (id, thread_parent_id, sender_type, sender_name, sender_color, content, action_card, created_at)
    VALUES (?, ?, ?, ?, ?, ?, ?, ?)
  `).run(id, threadParentId, senderType, senderName, senderColor, content, actionCard ? JSON.stringify(actionCard) : null, now);
  return db.prepare('SELECT * FROM messages WHERE id = ?').get(id);
}

export function emitDomainEvent(db, { correlationId, eventType, actorName, payload, hopCount = 0, broadcast }) {
  const eventId = uid('evt');
  const now = new Date().toISOString();
  db.prepare(`
    INSERT INTO domain_events (id, correlation_id, event_type, actor_name, payload, created_at)
    VALUES (?, ?, ?, ?, ?, ?)
  `).run(eventId, correlationId, eventType, actorName, JSON.stringify(payload), now);

  if (broadcast) broadcast({ type: 'event', event_type: eventType, payload });

  if (hopCount >= MAX_HOPS) return [];

  const chainedMessages = [];

  if (eventType === 'task.completed') {
    // 1. Sales Agent reacts if any open Sales Question is linked to this task
    const salesAgent = getAgent(db, 'ag_sales');
    if (salesAgent?.is_enabled) {
      const linkedQs = db.prepare("SELECT * FROM sales_questions WHERE linked_task_id = ? AND status = 'Open'").all(payload.task_id);
      for (const q of linkedQs) {
        const summary = `Task "${payload.title}" completed — ${q.id} (${q.client_account}) is ready for response.`;
        logAgentRun(db, {
          agentId: salesAgent.id,
          correlationId,
          hopCount: hopCount + 1,
          triggerSource: 'event',
          inputSummary: `task.completed: ${payload.task_id}`,
          outputSummary: summary
        });
        const msg = postMessage(db, {
          senderType: 'agent',
          senderName: 'Sales Agent',
          senderColor: '#d97706',
          content: `🔔 Engineering completed "${payload.title}". Sales Question ${q.id} (${q.client_account}) is ready to answer!`,
          actionCard: { type: 'sales_question', question_id: q.id, client: q.client_account, question: q.question_text }
        });
        chainedMessages.push(msg);
      }
    }

    // 2. Reporting Agent automatically refreshes the Launch Plan artifact
    const reportAgent = getAgent(db, 'ag_report');
    if (reportAgent?.is_enabled) {
      const art = rebuildLaunchPlanArtifact(db);
      const parsed = JSON.parse(art.content_json);
      const summary = `Refreshed Launch Plan v${art.version}: ${parsed.done}/${parsed.total} tasks done (${parsed.pct}%).`;
      logAgentRun(db, {
        agentId: reportAgent.id,
        correlationId,
        hopCount: hopCount + 1,
        triggerSource: 'event',
        inputSummary: `task.completed: ${payload.task_id}`,
        outputSummary: summary
      });
      const msg = postMessage(db, {
        senderType: 'agent',
        senderName: 'Reporting Agent',
        senderColor: '#16a34a',
        content: `📊 Auto-updated Atlas 2.0 Launch Plan (v${art.version}): ${parsed.done}/${parsed.total} tasks done (${parsed.pct}%).`,
        actionCard: { type: 'artifact_ready', title: art.title, version: art.version, pct: parsed.pct }
      });
      chainedMessages.push(msg);
    }
  }

  return chainedMessages;
}

export function handleAgentPrompt(db, { prompt, user, threadParentId = null, broadcast }) {
  const correlationId = uid('corr');
  const lower = prompt.toLowerCase();

  // Route to BA Agent
  if (lower.includes('@ba-agent') || lower.startsWith('/task')) {
    const ba = getAgent(db, 'ag_ba');
    if (!ba.is_enabled) {
      return {
        agentName: 'Platform Control',
        color: '#dc2626',
        reply: '⚠️ Business Analyst Agent is currently disabled by Platform Admin.',
        actionCard: null
      };
    }

    let cleanTitle = prompt.replace(/@ba-agent/gi, '').replace(/^\/task/i, '').trim() || 'Implement new feature requirement';
    let assignee = db.prepare("SELECT * FROM users WHERE role = 'developer' LIMIT 1").get();
    const allUsers = db.prepare('SELECT * FROM users').all();
    for (const u of allUsers) {
      if (lower.includes(`for ${u.full_name.toLowerCase()}`)) {
        assignee = u;
        cleanTitle = cleanTitle.replace(new RegExp(`for\\s+${u.full_name}`, 'i'), '').trim();
      }
    }

    const taskId = uid('t');
    const now = new Date().toISOString();
    db.prepare(`
      INSERT INTO tasks (id, title, status, priority, assignee_id, created_by_label, due_date, created_at, updated_at)
      VALUES (?, ?, 'open', 'High', ?, 'BA Agent', 'Dec 8', ?, ?)
    `).run(taskId, cleanTitle, assignee.id, now, now);

    const out = `Created task "${cleanTitle}" and assigned it to ${assignee.full_name} (Priority: High).`;
    logAgentRun(db, {
      agentId: ba.id,
      correlationId,
      hopCount: 0,
      triggerSource: lower.startsWith('/task') ? 'command' : 'mention',
      inputSummary: prompt,
      outputSummary: out
    });

    emitDomainEvent(db, {
      correlationId,
      eventType: 'task.created',
      actorName: 'BA Agent',
      payload: { task_id: taskId, title: cleanTitle, assignee: assignee.full_name },
      broadcast
    });

    return {
      agentName: 'BA Agent',
      color: '#8b5cf6',
      reply: out,
      actionCard: { type: 'task_created', task_id: taskId, title: cleanTitle, assignee: assignee.full_name, priority: 'High' }
    };
  }

  // Route to Sales Agent
  if (lower.includes('@sales-agent') || lower.startsWith('/ask')) {
    const sa = getAgent(db, 'ag_sales');
    if (!sa.is_enabled) {
      return {
        agentName: 'Platform Control',
        color: '#dc2626',
        reply: '⚠️ Sales Agent is currently disabled by Platform Admin.',
        actionCard: null
      };
    }

    const qText = prompt.replace(/@sales-agent/gi, '').replace(/^\/ask/i, '').trim() || 'Client asks when SSO ships?';
    const devTask = db.prepare("SELECT * FROM tasks WHERE status != 'done' ORDER BY created_at DESC LIMIT 1").get();
    const responder = devTask?.assignee_id
      ? db.prepare('SELECT * FROM users WHERE id = ?').get(devTask.assignee_id)
      : db.prepare("SELECT * FROM users WHERE role = 'developer' LIMIT 1").get();

    const qId = 'Q-' + (15 + db.prepare('SELECT COUNT(*) AS c FROM sales_questions').get().c);
    db.prepare(`
      INSERT INTO sales_questions (id, client_account, question_text, status, linked_task_id, assigned_responder_id, created_at)
      VALUES (?, 'Enterprise Lead', ?, 'Open', ?, ?, ?)
    `).run(qId, qText, devTask?.id || null, responder.id, new Date().toISOString());

    const out = `Logged Sales Question ${qId} for ${responder.full_name}: "${qText}"`;
    logAgentRun(db, {
      agentId: sa.id,
      correlationId,
      hopCount: 0,
      triggerSource: lower.startsWith('/ask') ? 'command' : 'mention',
      inputSummary: prompt,
      outputSummary: out
    });

    return {
      agentName: 'Sales Agent',
      color: '#d97706',
      reply: out,
      actionCard: { type: 'sales_question', question_id: qId, client: 'Enterprise Lead', question: qText, responder: responder.full_name }
    };
  }

  // Route to Reporting Agent
  if (lower.includes('@reporting-agent') || lower.startsWith('/summary') || lower.startsWith('/standup')) {
    const ra = getAgent(db, 'ag_report');
    if (!ra.is_enabled) {
      return {
        agentName: 'Platform Control',
        color: '#dc2626',
        reply: '⚠️ Reporting Agent is currently disabled by Platform Admin.',
        actionCard: null
      };
    }

    const art = rebuildLaunchPlanArtifact(db);
    const parsed = JSON.parse(art.content_json);
    const openTasks = db.prepare("SELECT title FROM tasks WHERE status != 'done' LIMIT 3").all().map(t => t.title);
    const out = `Atlas 2.0 Summary (v${art.version}): ${parsed.done}/${parsed.total} tasks completed (${parsed.pct}%), ${parsed.openQuestions} open Sales Q&A. Remaining focus: ${openTasks.join(', ') || 'None!'}`;

    logAgentRun(db, {
      agentId: ra.id,
      correlationId,
      hopCount: 0,
      triggerSource: lower.startsWith('/') ? 'command' : 'mention',
      inputSummary: prompt,
      outputSummary: out
    });

    return {
      agentName: 'Reporting Agent',
      color: '#16a34a',
      reply: out,
      actionCard: { type: 'artifact_ready', title: art.title, version: art.version, pct: parsed.pct }
    };
  }

  // General Workspace AI Assistant (@Brain or natural question)
  if (lower.includes('@brain') || lower.includes('?')) {
    const tasks = db.prepare('SELECT title, status FROM tasks').all();
    const done = tasks.filter(t => t.status === 'done').length;
    const openQ = db.prepare("SELECT COUNT(*) AS c FROM sales_questions WHERE status = 'Open'").get().c;
    return {
      agentName: 'Platform Brain',
      color: '#6e42f5',
      reply: `Workspace status for ${user.full_name}: ${done}/${tasks.length} tasks are Done, and ${openQ} Sales question(s) are Open. Tip: use @BA-Agent, @Sales-Agent, or @Reporting-Agent for specialized actions.`,
      actionCard: null
    };
  }

  return null;
}

export function extractAttachmentDetails(file) {
  const name = file.name || 'file';
  const sizeKb = Math.max(1, Math.round((file.size || 0) / 1024));
  const buf = file.base64 ? Buffer.from(file.base64.split(',').pop(), 'base64') : Buffer.alloc(0);

  if (/\.(png|jpg|jpeg|gif|webp|bmp)$/i.test(name) || (file.type || '').startsWith('image/')) {
    let dims = 'Unknown dimensions';
    if (buf.length > 24 && buf[0] === 0x89 && buf[1] === 0x50) {
      dims = `${buf.readUInt32BE(16)}x${buf.readUInt32BE(20)} px (PNG)`;
    } else if (buf.length > 4 && buf[0] === 0xFF && buf[1] === 0xD8) {
      dims = `JPEG image (${sizeKb} KB)`;
    }
    return `Image "${name}" (${dims}, ${sizeKb} KB): Ready for visual/UI review. If this is a UI mockup or error screenshot, ask me to create a task or explain specific elements.`;
  }

  let extractedText = '';
  if (/\.pdf$/i.test(name) && buf.length > 0) {
    const rawStr = buf.toString('latin1');
    const chunks = [];
    const streamRegex = /stream\r?\n([\s\S]*?)\r?\nendstream/g;
    let match;
    while ((match = streamRegex.exec(rawStr)) !== null) {
      const streamBuf = Buffer.from(match[1], 'latin1');
      let textPart = '';
      try { textPart = zlib.inflateSync(streamBuf).toString('utf8'); } catch { textPart = match[1]; }
      const tjMatches = textPart.match(/\(([^()]{2,200})\)\s*Tj/g) || [];
      for (const tj of tjMatches) {
        const inner = tj.replace(/^\(/, '').replace(/\)\s*Tj$/, '').replace(/\\([()\\])/g, '$1');
        if (/[a-zA-Z0-9]/.test(inner)) chunks.push(inner);
      }
      const tjArrMatches = textPart.match(/\[([^\]]{2,400})\]\s*TJ/g) || [];
      for (const arr of tjArrMatches) {
        const parts = arr.match(/\(([^()]+)\)/g) || [];
        const joined = parts.map(p => p.slice(1, -1)).join('');
        if (/[a-zA-Z0-9]/.test(joined)) chunks.push(joined);
      }
    }
    extractedText = chunks.join(' ').replace(/\s+/g, ' ').trim();
  } else if (buf.length > 0) {
    extractedText = buf.toString('utf8').replace(/\s+/g, ' ').trim();
  }

  if (!extractedText) {
    return `Document "${name}" (${sizeKb} KB): Uploaded, but no selectable text layer was found (it may be a scanned/image-based PDF).`;
  }

  const words = extractedText.split(' ').filter(Boolean);
  const emails = [...new Set(extractedText.match(/[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-z]{2,}/g) || [])];
  const snippet = words.slice(0, 50).join(' ') + (words.length > 50 ? '...' : '');
  const metaLine = emails.length ? `\n• Detected Contact(s): ${emails.join(', ')}` : '';
  return `Document "${name}" (${sizeKb} KB, ~${words.length} words extracted):${metaLine}\n• Extracted Details: "${snippet}"`;
}

export function handleBobMessage(db, { content, attachments = [], attachmentFiles = [], user, broadcast }) {
  const bob = getAgent(db, 'ag_bob');
  if (bob && !bob.is_enabled) {
    return '⚠️ BOB is currently disabled by Platform Admin.';
  }

  const lower = content.toLowerCase();
  const correlationId = uid('corr');

  // 0. Send message / remind / notify another user
  if (/(send\s+(a\s+)?message\s+to|message\s+to|tell\s+|notify\s+|remind\s+)/i.test(lower)) {
    const allUsers = db.prepare('SELECT * FROM users').all();
    const targetUser = allUsers.find(u => lower.includes(u.full_name.toLowerCase()));
    if (targetUser) {
      // Find private conversation between targetUser and BOB (not involving other employees)
      const allConvs = db.prepare("SELECT * FROM conversations WHERE chat_type = 'Employee to AI Agent'").all();
      let targetConv = allConvs.find(c => {
        const parts = JSON.parse(c.participants_json || '[]');
        return parts.some(p => p.name.toLowerCase() === targetUser.full_name.toLowerCase())
          && parts.every(p => p.name.toLowerCase() === targetUser.full_name.toLowerCase() || p.name === 'BOB');
      });

      if (!targetConv) {
        const newConvId = uid('c');
        db.prepare(`
          INSERT INTO conversations (id, title, subtitle, chat_type, participants_json, created_at)
          VALUES (?, ?, ?, 'Employee to AI Agent', ?, ?)
        `).run(
          newConvId,
          targetUser.full_name,
          targetUser.role,
          JSON.stringify([
            { name: targetUser.full_name, role: targetUser.role, type: 'Employee', initials: targetUser.full_name.slice(0, 2).toUpperCase(), color: targetUser.color },
            { name: 'BOB', role: 'AI Agent', type: 'AI Agent', initials: 'BO', color: '#0f2854' }
          ]),
          new Date().toISOString()
        );
        targetConv = db.prepare('SELECT * FROM conversations WHERE id = ?').get(newConvId);
      }

      const activeTasks = db.prepare("SELECT title FROM tasks WHERE assignee_id = ? AND status != 'done'").all(targetUser.id).map(t => t.title);
      const taskNote = (lower.includes('task') && activeTasks.length)
        ? ` (${activeTasks.join(', ')})`
        : '';

      const msgBodyMatch = content.match(/(?:to|that)\s+(.+)$/i);
      const actionText = msgBodyMatch ? msgBodyMatch[1].replace(new RegExp(`^${targetUser.full_name}\\s*(?:to)?\\s*`, 'i'), '').trim() : content;
      const outgoingToTarget = `Hi ${targetUser.full_name}, ${user.full_name} asked me to remind you to ${actionText}${taskNote}.`;
      const timeStr = new Date().toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit' });

      db.prepare(`
        INSERT INTO chat_messages (id, conversation_id, sender_name, sender_initials, sender_color, is_outgoing, content, reply_to_text, forwarded_from, attachments_json, is_starred, created_at)
        VALUES (?, ?, 'BOB', 'BO', '#0f2854', 0, ?, null, null, '[]', 0, ?)
      `).run(uid('cm'), targetConv.id, outgoingToTarget, timeStr);

      const summary = `Sent message to ${targetUser.full_name} in "${targetConv.title}": "${outgoingToTarget}"`;
      logAgentRun(db, { agentId: bob?.id || 'ag_bob', correlationId, hopCount: 0, triggerSource: 'mention', inputSummary: content, outputSummary: summary });
      if (broadcast) broadcast({ type: 'refresh' });
      return `BOB: ✉️ ${summary}`;
    }
  }

  // 1. Analyse attached images or documents (real content extraction)
  if ((attachmentFiles && attachmentFiles.length > 0) || (attachments && attachments.length > 0)) {
    const filesToAnalyse = (attachmentFiles && attachmentFiles.length > 0)
      ? attachmentFiles
      : attachments.map(n => ({ name: n, type: '', size: 0, base64: '' }));
    const feedback = filesToAnalyse.map(f => extractAttachmentDetails(f)).join('\n\n');

    logAgentRun(db, {
      agentId: bob?.id || 'ag_bob',
      correlationId,
      hopCount: 0,
      triggerSource: 'mention',
      inputSummary: `Attachments: ${filesToAnalyse.map(f => f.name).join(', ')}`,
      outputSummary: feedback.slice(0, 200)
    });
    return `BOB Document/Image Analysis:\n${feedback}`;
  }

  // 2. Create task
  if (lower.includes('create task') || lower.includes('add task') || lower.startsWith('/task')) {
    let cleanTitle = content
      .replace(/@?bob/gi, '')
      .replace(/create task|add task|\/task/gi, '')
      .replace(/high priority|low priority|normal priority/gi, '')
      .trim() || 'Follow-up task from BOB';

    let assignee = db.prepare("SELECT * FROM users WHERE role = 'developer' LIMIT 1").get();
    for (const u of db.prepare('SELECT * FROM users').all()) {
      if (lower.includes(`for ${u.full_name.toLowerCase()}`)) {
        assignee = u;
        cleanTitle = cleanTitle.replace(new RegExp(`for\\s+${u.full_name}`, 'i'), '').trim();
      }
    }
    const priority = lower.includes('high') ? 'High' : lower.includes('low') ? 'Low' : 'Normal';
    const taskId = uid('t');
    const now = new Date().toISOString();
    db.prepare(`
      INSERT INTO tasks (id, title, status, priority, assignee_id, created_by_label, due_date, start_day, duration_days, estimated_hours, created_at, updated_at)
      VALUES (?, ?, 'open', ?, ?, 'BOB', 'Dec 9', 2, 3, 8, ?, ?)
    `).run(taskId, cleanTitle, priority, assignee.id, now, now);

    rebuildLaunchPlanArtifact(db);
    const out = `Created task "${cleanTitle}" (${priority} priority) and assigned it to ${assignee.full_name}.`;
    logAgentRun(db, { agentId: bob?.id || 'ag_bob', correlationId, hopCount: 0, triggerSource: 'mention', inputSummary: content, outputSummary: out });
    return `BOB: ✅ ${out}`;
  }

  // 3. Update / Close task
  if (lower.includes('mark ') || lower.includes('update task') || lower.includes('complete') || lower.includes('close') || lower.includes('finish') || lower.includes('resolve')) {
    const tasks = db.prepare('SELECT * FROM tasks').all();
    const matched = tasks.find(t => lower.includes(t.title.toLowerCase()));
    if (matched) {
      const nextStatus = (lower.includes('done') || lower.includes('complete') || lower.includes('close') || lower.includes('finish') || lower.includes('resolve')) ? 'done'
        : lower.includes('progress') ? 'in_progress'
        : 'open';

      const descMatch = content.match(/(?:with|description[:\s]+)\s+(.+)$/i);
      const newDesc = descMatch ? descMatch[1].trim() : (nextStatus === 'done' ? 'Completed' : matched.description);

      db.prepare('UPDATE tasks SET status = ?, description = ?, updated_at = ? WHERE id = ?')
        .run(nextStatus, newDesc, new Date().toISOString(), matched.id);

      if (nextStatus === 'done') {
        emitDomainEvent(db, { correlationId, eventType: 'task.completed', actorName: 'BOB', payload: { task_id: matched.id, title: matched.title }, broadcast });
      } else {
        rebuildLaunchPlanArtifact(db);
      }
      const out = `Updated "${matched.title}" → ${nextStatus.replace('_', ' ')} (description: "${newDesc}").`;
      logAgentRun(db, { agentId: bob?.id || 'ag_bob', correlationId, hopCount: 0, triggerSource: 'mention', inputSummary: content, outputSummary: out });
      return `BOB: 🔄 ${out}`;
    }
  }

  // 4. Query / provide task details & feedback
  if (lower.includes('task') || lower.includes('working on') || lower.includes('open') || lower.includes('status') || lower.includes('feedback') || lower.includes('detail')) {
    let rows = db.prepare(`
      SELECT t.*, u.full_name AS assignee_name
      FROM tasks t LEFT JOIN users u ON t.assignee_id = u.id
      ORDER BY t.created_at DESC
    `).all();

    // Check if the user asked about a specific task by title
    const specificTask = rows.find(r => lower.includes(r.title.toLowerCase()));
    if (specificTask) {
      const linkedQs = db.prepare("SELECT id, client_account, status FROM sales_questions WHERE linked_task_id = ?").all(specificTask.id);
      const qNote = linkedQs.length ? `\n• Linked Sales Q&A: ${linkedQs.map(q => `${q.id} (${q.client_account} - ${q.status})`).join(', ')}` : '';
      const advice = specificTask.status === 'done'
        ? 'Feedback: This task is completed and reflected in the Launch Plan.'
        : specificTask.status === 'in_progress'
          ? `Feedback: Currently in progress with ${specificTask.assignee_name || 'team'}. On track for ${specificTask.due_date} (${specificTask.estimated_hours || 8}h estimated).`
          : `Feedback: Still Open—consider starting soon to meet the ${specificTask.due_date} due date.`;

      const detail = `Task: ${specificTask.title}\n• Status: ${specificTask.status} | Priority: ${specificTask.priority}\n• Assignee: ${specificTask.assignee_name || 'Unassigned'} | Due: ${specificTask.due_date} (${specificTask.estimated_hours || 8}h)${specificTask.description ? `\n• Description: ${specificTask.description}` : ''}${qNote}\n• ${advice}`;
      logAgentRun(db, { agentId: bob?.id || 'ag_bob', correlationId, hopCount: 0, triggerSource: 'mention', inputSummary: content, outputSummary: `Provided details for ${specificTask.title}` });
      return `BOB: 📋 ${detail}`;
    }

    let filteredByUser = false;
    for (const u of db.prepare('SELECT * FROM users').all()) {
      if (lower.includes(u.full_name.toLowerCase())) {
        rows = rows.filter(r => r.assignee_id === u.id);
        filteredByUser = true;
      }
    }
    if (!filteredByUser && /\b(my|me|mine)\b/i.test(lower) && user?.id) {
      rows = rows.filter(r => r.assignee_id === user.id);
    }
    if (lower.includes('open')) rows = rows.filter(r => r.status !== 'done');
    const summary = rows.slice(0, 5).map(r => `• ${r.title} [${r.status}, ${r.priority}, ${r.assignee_name || 'Unassigned'}, ${r.estimated_hours || 8}h]`).join('\n');
    const out = rows.length ? `Here are the matching tasks (${rows.length}):\n${summary}` : 'No matching tasks found.';
    logAgentRun(db, { agentId: bob?.id || 'ag_bob', correlationId, hopCount: 0, triggerSource: 'mention', inputSummary: content, outputSummary: `Listed ${rows.length} tasks` });
    return `BOB: 📋 ${out}`;
  }

  // 5. Default contextual reply
  const out = `Hi ${user.full_name}! I'm BOB. You can ask me to create tasks ("create task ... for Jake"), update tasks ("mark ... as done"), check task details ("what tasks are open?"), or attach an image/document for analysis.`;
  logAgentRun(db, { agentId: bob?.id || 'ag_bob', correlationId, hopCount: 0, triggerSource: 'mention', inputSummary: content, outputSummary: 'Conversational reply' });
  return `BOB: ${out}`;
}
