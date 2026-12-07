import { DatabaseSync } from 'node:sqlite';
import crypto from 'node:crypto';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));

export function createDb(dbPath = path.join(__dirname, 'hivep.db')) {
  const db = new DatabaseSync(dbPath);
  db.exec('PRAGMA journal_mode = WAL;');
  db.exec('PRAGMA foreign_keys = ON;');

  db.exec(`
    CREATE TABLE IF NOT EXISTS users (
      id TEXT PRIMARY KEY,
      email TEXT UNIQUE NOT NULL,
      password TEXT NOT NULL,
      full_name TEXT NOT NULL,
      role TEXT NOT NULL, -- admin | ba | developer | sales
      color TEXT NOT NULL
    );

    CREATE TABLE IF NOT EXISTS agents (
      id TEXT PRIMARY KEY,
      name TEXT NOT NULL,
      slug TEXT UNIQUE NOT NULL,
      role_area TEXT NOT NULL,
      agent_type TEXT NOT NULL DEFAULT 'System Agent',
      owner_name TEXT DEFAULT '—',
      provider TEXT DEFAULT 'Internal',
      endpoint_url TEXT DEFAULT '—',
      is_enabled INTEGER NOT NULL DEFAULT 1,
      model_name TEXT NOT NULL,
      system_prompt TEXT NOT NULL,
      allowed_tools TEXT NOT NULL
    );

    CREATE TABLE IF NOT EXISTS agent_access_keys (
      id TEXT PRIMARY KEY,
      key_name TEXT NOT NULL,
      token_preview TEXT NOT NULL,
      agent_id TEXT NOT NULL REFERENCES agents(id) ON DELETE CASCADE,
      created_at TEXT NOT NULL,
      expires_at TEXT NOT NULL,
      status TEXT NOT NULL DEFAULT 'Active' -- Active | Revoked
    );

    CREATE TABLE IF NOT EXISTS conversations (
      id TEXT PRIMARY KEY,
      title TEXT NOT NULL,
      subtitle TEXT DEFAULT '',
      chat_type TEXT NOT NULL, -- Employee to Employee | Employee to AI Agent | AI Agent to AI Agent
      participants_json TEXT NOT NULL, -- [{name, role, type, initials, color}]
      created_at TEXT NOT NULL
    );

    CREATE TABLE IF NOT EXISTS chat_messages (
      id TEXT PRIMARY KEY,
      conversation_id TEXT NOT NULL REFERENCES conversations(id) ON DELETE CASCADE,
      sender_name TEXT NOT NULL,
      sender_initials TEXT NOT NULL,
      sender_color TEXT NOT NULL,
      is_outgoing INTEGER NOT NULL DEFAULT 0,
      content TEXT NOT NULL,
      reply_to_text TEXT,
      forwarded_from TEXT,
      attachments_json TEXT DEFAULT '[]',
      is_starred INTEGER NOT NULL DEFAULT 0,
      created_at TEXT NOT NULL
    );

    CREATE TABLE IF NOT EXISTS tasks (
      id TEXT PRIMARY KEY,
      title TEXT NOT NULL,
      description TEXT DEFAULT '',
      status TEXT NOT NULL DEFAULT 'open', -- open | in_progress | review | done
      priority TEXT NOT NULL DEFAULT 'Normal', -- Low | Normal | High
      assignee_id TEXT REFERENCES users(id),
      created_by_label TEXT NOT NULL,
      due_date TEXT DEFAULT 'Dec 10',
      start_day INTEGER NOT NULL DEFAULT 1, -- Day offset (1..14)
      duration_days INTEGER NOT NULL DEFAULT 3,
      estimated_hours INTEGER NOT NULL DEFAULT 8,
      created_at TEXT NOT NULL,
      updated_at TEXT NOT NULL
    );

    CREATE TABLE IF NOT EXISTS sales_questions (
      id TEXT PRIMARY KEY,
      client_account TEXT NOT NULL,
      question_text TEXT NOT NULL,
      answer_text TEXT DEFAULT '',
      status TEXT NOT NULL DEFAULT 'Open', -- Open | Answered
      linked_task_id TEXT REFERENCES tasks(id),
      assigned_responder_id TEXT REFERENCES users(id),
      created_at TEXT NOT NULL
    );

    CREATE TABLE IF NOT EXISTS messages (
      id TEXT PRIMARY KEY,
      thread_parent_id TEXT,
      sender_type TEXT NOT NULL, -- user | agent | system
      sender_name TEXT NOT NULL,
      sender_color TEXT NOT NULL,
      content TEXT NOT NULL,
      action_card TEXT, -- JSON string
      created_at TEXT NOT NULL
    );

    CREATE TABLE IF NOT EXISTS domain_events (
      id TEXT PRIMARY KEY,
      correlation_id TEXT NOT NULL,
      event_type TEXT NOT NULL,
      actor_name TEXT NOT NULL,
      payload TEXT NOT NULL,
      created_at TEXT NOT NULL
    );

    CREATE TABLE IF NOT EXISTS agent_runs (
      id TEXT PRIMARY KEY,
      agent_id TEXT NOT NULL REFERENCES agents(id),
      correlation_id TEXT NOT NULL,
      hop_count INTEGER NOT NULL DEFAULT 0,
      trigger_source TEXT NOT NULL, -- mention | command | event
      input_summary TEXT NOT NULL,
      output_summary TEXT NOT NULL,
      status TEXT NOT NULL DEFAULT 'succeeded',
      created_at TEXT NOT NULL
    );

    CREATE TABLE IF NOT EXISTS artifacts (
      id TEXT PRIMARY KEY,
      title TEXT NOT NULL,
      status TEXT NOT NULL,
      version INTEGER NOT NULL DEFAULT 1,
      content_json TEXT NOT NULL,
      updated_at TEXT NOT NULL
    );
  `);

  seedIfEmpty(db);
  return db;
}

function seedIfEmpty(db) {
  const userCount = db.prepare('SELECT COUNT(*) AS c FROM users').get().c;
  if (userCount > 0) return;

  const now = new Date().toISOString();

  const users = [
    { id: 'u_jake', email: 'jake@hivep.dev', password: 'demo', full_name: 'Jake', role: 'developer', color: '#1882ff' },
    { id: 'u_mia', email: 'mia@hivep.dev', password: 'demo', full_name: 'Mia', role: 'developer', color: '#0ea5e9' },
    { id: 'u_priya', email: 'priya@hivep.dev', password: 'demo', full_name: 'Priya', role: 'ba', color: '#6e42f5' },
    { id: 'u_sarah', email: 'sarah@hivep.dev', password: 'demo', full_name: 'Sarah', role: 'sales', color: '#d97706' },
    { id: 'u_kasun', email: 'kasun@hivep.dev', password: 'demo', full_name: 'Kasun', role: 'admin', color: '#111218' },
  ];
  const insUser = db.prepare('INSERT INTO users (id, email, password, full_name, role, color) VALUES (?, ?, ?, ?, ?, ?)');
  for (const u of users) insUser.run(u.id, u.email, u.password, u.full_name, u.role, u.color);

  const agents = [
    {
      id: 'ag_bob',
      name: 'BOB',
      slug: '@BOB',
      role_area: 'bob',
      model_name: 'claude-sonnet',
      system_prompt: 'Create/update/query tasks and analyse attached images & documents in chat.',
      allowed_tools: JSON.stringify(['create_task', 'update_task', 'get_task_details', 'analyse_attachment'])
    },
    {
      id: 'ag_ba',
      name: 'Business Analyst Agent',
      slug: '@BA-Agent',
      role_area: 'ba',
      model_name: 'gemini-2.5-pro',
      system_prompt: 'Break down requirements into clear tasks and assign them to developers.',
      allowed_tools: JSON.stringify(['create_task', 'assign_developer', 'split_subtasks'])
    },
    {
      id: 'ag_sales',
      name: 'Sales Agent',
      slug: '@Sales-Agent',
      role_area: 'sales',
      model_name: 'gemini-2.5-flash',
      system_prompt: 'Log client questions, link them to engineering tasks, and alert on task completion.',
      allowed_tools: JSON.stringify(['create_question', 'link_task', 'notify_sales'])
    },
    {
      id: 'ag_report',
      name: 'Reporting Agent',
      slug: '@Reporting-Agent',
      role_area: 'reporting',
      model_name: 'gemini-2.5-pro',
      system_prompt: 'Summarize sprint progress, open questions, and update the Atlas 2.0 Launch Plan artifact.',
      allowed_tools: JSON.stringify(['read_tasks', 'read_questions', 'upsert_artifact'])
    }
  ];
  const insAgent = db.prepare('INSERT INTO agents (id, name, slug, role_area, agent_type, owner_name, provider, endpoint_url, model_name, system_prompt, allowed_tools) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)');
  for (const a of agents) insAgent.run(a.id, a.name, a.slug, a.role_area, 'System Agent', 'Kasun', 'AFISOL AI', 'https://api.afisol.internal/agents/' + a.role_area, a.model_name, a.system_prompt, a.allowed_tools);

  // Seed Agent Access Keys
  const insKey = db.prepare('INSERT INTO agent_access_keys (id, key_name, token_preview, agent_id, created_at, expires_at, status) VALUES (?, ?, ?, ?, ?, ?, ?)');
  insKey.run('key_1', 'BA Spec Sync Key', 'ak_live_VGNwSILv...', 'ag_ba', '11/25/2026, 05:35 PM', '01/25/2027', 'Active');
  insKey.run('key_2', 'Sales CRM Connector', 'ak_live_E5dsAJYX...', 'ag_sales', '11/24/2026, 02:16 AM', '01/22/2027', 'Active');
  insKey.run('key_3', 'Milestone Auto-Sync Service', 'ak_live_3f88kL9w...', 'ag_report', '11/14/2026, 02:02 AM', '01/23/2027', 'Active');

  // Seed Conversations (Employee to Employee, Employee to AI Agent, AI Agent to AI Agent)
  const insConv = db.prepare('INSERT INTO conversations (id, title, subtitle, chat_type, participants_json, created_at) VALUES (?, ?, ?, ?, ?, ?)');
  insConv.run('c_bob', 'BOB (AI Chat Agent)', 'AI Agent · Tasks, Images & Docs', 'Employee to AI Agent', JSON.stringify([
    { name: 'Jake', role: 'Engineering', type: 'Employee', initials: 'JK', color: '#1882ff' },
    { name: 'BOB', role: 'AI Agent', type: 'AI Agent', initials: 'BO', color: '#0f2854' }
  ]), now);
  insConv.run('c_1', 'Priya Silva', 'Business Analyst', 'Employee to Employee', JSON.stringify([
    { name: 'Jake', role: 'Engineering', type: 'Employee', initials: 'JK', color: '#1882ff' },
    { name: 'Priya Silva', role: 'Business Analyst', type: 'Employee', initials: 'PS', color: '#6e42f5' }
  ]), now);
  insConv.run('c_2', 'Business Analyst Agent', 'AI Agent · Task Planner', 'Employee to AI Agent', JSON.stringify([
    { name: 'Jake', role: 'Engineering', type: 'Employee', initials: 'JK', color: '#1882ff' },
    { name: 'Business Analyst Agent', role: 'AI Agent', type: 'AI Agent', initials: 'BA', color: '#0f2854' }
  ]), now);
  insConv.run('c_3', 'Sales Agent & Reporting Agent', 'AI Agent Sync', 'AI Agent to AI Agent', JSON.stringify([
    { name: 'Sales Agent', role: 'AI Agent', type: 'AI Agent', initials: 'SA', color: '#d97706' },
    { name: 'Reporting Agent', role: 'AI Agent', type: 'AI Agent', initials: 'RA', color: '#059669' }
  ]), now);

  const insChat = db.prepare('INSERT INTO chat_messages (id, conversation_id, sender_name, sender_initials, sender_color, is_outgoing, content, reply_to_text, forwarded_from, attachments_json, is_starred, created_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)');
  insChat.run('cm_bob1', 'c_bob', 'BOB', 'BO', '#0f2854', 0, 'Hi! I am BOB. Ask me to create, update, or list tasks—or attach an image or document for analysis.', null, null, '[]', 1, '10:00 AM');
  insChat.run('cm_1', 'c_1', 'Priya Silva', 'PS', '#6e42f5', 0, 'Hi Jake, can we prioritize the two auth bugs before Dec 3?', null, null, '[]', 1, '10:15 AM');
  insChat.run('cm_2', 'c_1', 'Jake', 'JK', '#1882ff', 1, 'Yes, working on the OAuth callback fix today.', null, 'Priya Silva: Hi Jake, can we prioritize the two auth bugs before Dec 3?', '[]', 0, '10:18 AM');
  insChat.run('cm_3', 'c_2', 'Jake', 'JK', '#1882ff', 1, 'What tasks are assigned to me for Atlas 2.0?', null, null, '[]', 0, '10:20 AM');
  insChat.run('cm_4', 'c_2', 'Business Analyst Agent', 'BA', '#0f2854', 0, 'You currently have "Fix the last two auth bugs" (High priority, due Dec 3).', null, null, '[]', 1, '10:20 AM');
  insChat.run('cm_5', 'c_3', 'Sales Agent', 'SA', '#d97706', 0, 'Client Acme Corp asked if SSO ships on Dec 10 (Q-14).', null, null, '[]', 0, '10:25 AM');
  insChat.run('cm_6', 'c_3', 'Reporting Agent', 'RA', '#059669', 0, 'Noted. Added Q-14 to the Atlas 2.0 Launch Plan readiness section.', null, null, '[]', 0, '10:26 AM');

  const tasks = [
    { id: 't_1', title: 'Fix the last two auth bugs', status: 'in_progress', priority: 'High', assignee_id: 'u_jake', created_by_label: 'BA Agent', due_date: 'Dec 5', start_day: 1, duration_days: 5, estimated_hours: 22 },
    { id: 't_2', title: 'Confirm the launch date', status: 'in_progress', priority: 'Normal', assignee_id: 'u_priya', created_by_label: 'Priya', due_date: 'Dec 10', start_day: 4, duration_days: 5, estimated_hours: 14 },
    { id: 't_3', title: 'Finish screens before launch', status: 'open', priority: 'Normal', assignee_id: 'u_mia', created_by_label: 'BA Agent', due_date: 'Dec 6', start_day: 2, duration_days: 4, estimated_hours: 16 },
    { id: 't_4', title: 'Send the launch update', status: 'open', priority: 'Low', assignee_id: 'u_sarah', created_by_label: 'Priya', due_date: 'Dec 11', start_day: 8, duration_days: 3, estimated_hours: 10 },
    { id: 't_5', title: 'Lock the pricing page', status: 'done', priority: 'Normal', assignee_id: 'u_sarah', created_by_label: 'Priya', due_date: 'Dec 2', start_day: 1, duration_days: 2, estimated_hours: 8 },
    { id: 't_6', title: 'Approve launch scope', status: 'done', priority: 'Low', assignee_id: 'u_priya', created_by_label: 'Priya', due_date: 'Dec 3', start_day: 1, duration_days: 3, estimated_hours: 10 },
    { id: 't_7', title: 'API rate-limit & load test', status: 'open', priority: 'High', assignee_id: 'u_jake', created_by_label: 'BA Agent', due_date: 'Dec 9', start_day: 3, duration_days: 4, estimated_hours: 20 },
  ];
  const insTask = db.prepare('INSERT INTO tasks (id, title, status, priority, assignee_id, created_by_label, due_date, start_day, duration_days, estimated_hours, created_at, updated_at) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)');
  for (const t of tasks) insTask.run(t.id, t.title, t.status, t.priority, t.assignee_id, t.created_by_label, t.due_date, t.start_day, t.duration_days, t.estimated_hours, now, now);

  db.prepare(`INSERT INTO sales_questions (id, client_account, question_text, answer_text, status, linked_task_id, assigned_responder_id, created_at)
    VALUES (?, ?, ?, ?, ?, ?, ?, ?)`).run(
    'Q-14', 'Acme Corp', 'Does SSO / auth fix ship in Atlas 2.0 on Dec 10?', '', 'Open', 't_1', 'u_jake', now
  );
  db.prepare(`INSERT INTO sales_questions (id, client_account, question_text, answer_text, status, linked_task_id, assigned_responder_id, created_at)
    VALUES (?, ?, ?, ?, ?, ?, ?, ?)`).run(
    'Q-13', 'Globex Inc', 'Are enterprise annual prices locked?', 'Yes, pricing page was locked Nov 29.', 'Answered', 't_5', 'u_sarah', now
  );

  const msgs = [
    { id: 'm_1', sender_type: 'user', sender_name: 'Jake', sender_color: '#1882ff', content: 'Engineering is close. Two auth bugs left, both fixed this week.', action_card: null },
    { id: 'm_2', sender_type: 'user', sender_name: 'Priya', sender_color: '#6e42f5', content: '@BA-Agent add Jake\'s two auth bugs to the list.', action_card: null },
    {
      id: 'm_3', sender_type: 'agent', sender_name: 'BA Agent', sender_color: '#8b5cf6',
      content: 'Created "Fix the last two auth bugs" and assigned it to Jake (Due Dec 3).',
      action_card: JSON.stringify({ type: 'task_created', task_id: 't_1', title: 'Fix the last two auth bugs', assignee: 'Jake', priority: 'High' })
    },
    {
      id: 'm_4', sender_type: 'agent', sender_name: 'Reporting Agent', sender_color: '#16a34a',
      content: 'Atlas 2.0 Launch Plan artifact is live and tracking 6 tasks.',
      action_card: JSON.stringify({ type: 'artifact_ready', title: 'Atlas 2.0 Launch Plan', version: 1 })
    }
  ];
  const insMsg = db.prepare('INSERT INTO messages (id, sender_type, sender_name, sender_color, content, action_card, created_at) VALUES (?, ?, ?, ?, ?, ?, ?)');
  for (const m of msgs) insMsg.run(m.id, m.sender_type, m.sender_name, m.sender_color, m.content, m.action_card, now);

  rebuildLaunchPlanArtifact(db);
}

export function rebuildLaunchPlanArtifact(db) {
  const tasks = db.prepare('SELECT status FROM tasks').all();
  const done = tasks.filter(t => t.status === 'done').length;
  const total = tasks.length || 1;
  const pct = Math.round((done / total) * 100);
  const openQuestions = db.prepare("SELECT COUNT(*) AS c FROM sales_questions WHERE status = 'Open'").get().c;
  const existing = db.prepare("SELECT version FROM artifacts WHERE id = 'art_launch'").get();
  const nextVer = existing ? existing.version + 1 : 1;
  const now = new Date().toISOString();

  const content = {
    done,
    total,
    pct,
    openQuestions,
    workstreams: [
      { name: 'Engineering', status: done >= 3 ? 'On track' : 'In progress', note: 'Auth & core API' },
      { name: 'Design', status: 'Needs review', note: 'Mia: Sign-off by Dec 4' },
      { name: 'Sales Readiness', status: openQuestions === 0 ? 'Ready' : `${openQuestions} Open Q&A`, note: 'Client Q&A tracking' }
    ]
  };

  if (existing) {
    db.prepare('UPDATE artifacts SET status = ?, version = ?, content_json = ?, updated_at = ? WHERE id = ?')
      .run(pct === 100 ? 'Shipped' : 'On Track', nextVer, JSON.stringify(content), now, 'art_launch');
  } else {
    db.prepare('INSERT INTO artifacts (id, title, status, version, content_json, updated_at) VALUES (?, ?, ?, ?, ?, ?)')
      .run('art_launch', 'Atlas 2.0 Launch Plan', 'On Track', 1, JSON.stringify(content), now);
  }

  return db.prepare("SELECT * FROM artifacts WHERE id = 'art_launch'").get();
}

export function uid(prefix) {
  return `${prefix}_${crypto.randomUUID().slice(0, 8)}`;
}
