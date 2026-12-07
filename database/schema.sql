-- Agent-Based Task Management System (PostgreSQL Schema)
-- Extensions
CREATE EXTENSION IF NOT EXISTS "pgcrypto";

-- Enums
CREATE TYPE user_role AS ENUM ('admin', 'ba', 'developer', 'sales', 'viewer');
CREATE TYPE task_status AS ENUM ('open', 'in_progress', 'review', 'blocked', 'done');
CREATE TYPE task_priority AS ENUM ('low', 'normal', 'high', 'urgent');
CREATE TYPE actor_type AS ENUM ('user', 'agent');
CREATE TYPE agent_role_area AS ENUM ('ba', 'sales', 'reporting', 'pm');
CREATE TYPE question_status AS ENUM ('open', 'answered', 'escalated', 'closed');
CREATE TYPE artifact_type AS ENUM ('launch_plan', 'sprint_summary', 'sales_digest');
CREATE TYPE run_status AS ENUM ('queued', 'running', 'succeeded', 'failed');

-- 1. Workspaces & Users
CREATE TABLE workspaces (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    name VARCHAR(120) NOT NULL,
    slug VARCHAR(80) UNIQUE NOT NULL,
    plan VARCHAR(40) NOT NULL DEFAULT 'pro',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE users (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    workspace_id UUID NOT NULL REFERENCES workspaces(id) ON DELETE CASCADE,
    email VARCHAR(255) UNIQUE NOT NULL,
    password_hash TEXT NOT NULL,
    full_name VARCHAR(120) NOT NULL,
    avatar_url TEXT,
    role user_role NOT NULL DEFAULT 'developer',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    last_login_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 2. Spaces (Projects)
CREATE TABLE spaces (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    workspace_id UUID NOT NULL REFERENCES workspaces(id) ON DELETE CASCADE,
    name VARCHAR(120) NOT NULL,
    space_key VARCHAR(16) NOT NULL,
    description TEXT,
    target_launch_date DATE,
    status VARCHAR(40) NOT NULL DEFAULT 'active',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (workspace_id, space_key)
);

-- 3. Platform Agent Control Plane
CREATE TABLE agents (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    workspace_id UUID NOT NULL REFERENCES workspaces(id) ON DELETE CASCADE,
    name VARCHAR(100) NOT NULL,
    slug VARCHAR(60) NOT NULL,
    role_area agent_role_area NOT NULL,
    is_enabled BOOLEAN NOT NULL DEFAULT TRUE,
    model_name VARCHAR(80) NOT NULL DEFAULT 'gemini-2.5-pro',
    system_prompt TEXT NOT NULL,
    allowed_tools JSONB NOT NULL DEFAULT '[]'::jsonb,
    daily_token_limit INTEGER NOT NULL DEFAULT 500000,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (workspace_id, slug)
);

CREATE TABLE agent_runs (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    agent_id UUID NOT NULL REFERENCES agents(id) ON DELETE CASCADE,
    space_id UUID REFERENCES spaces(id) ON DELETE SET NULL,
    parent_run_id UUID REFERENCES agent_runs(id) ON DELETE SET NULL,
    correlation_id UUID NOT NULL DEFAULT gen_random_uuid(),
    hop_count INTEGER NOT NULL DEFAULT 0,
    triggered_by_user_id UUID REFERENCES users(id) ON DELETE SET NULL,
    trigger_source VARCHAR(40) NOT NULL, -- mention | schedule | webhook | event | workflow | manual
    input_payload JSONB NOT NULL DEFAULT '{}'::jsonb,
    output_summary TEXT,
    tool_calls JSONB NOT NULL DEFAULT '[]'::jsonb,
    status run_status NOT NULL DEFAULT 'queued',
    tokens_used INTEGER NOT NULL DEFAULT 0,
    latency_ms INTEGER,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 3b. Event-Driven Agent Chaining & Workflow Pipelines
CREATE TABLE domain_events (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    space_id UUID REFERENCES spaces(id) ON DELETE CASCADE,
    correlation_id UUID NOT NULL,
    event_type VARCHAR(80) NOT NULL, -- e.g. task.completed, sales_question.answered, agent.run.completed
    actor_type actor_type NOT NULL,
    actor_id UUID NOT NULL,
    payload JSONB NOT NULL DEFAULT '{}'::jsonb,
    published_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE agent_subscriptions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    agent_id UUID NOT NULL REFERENCES agents(id) ON DELETE CASCADE,
    event_type VARCHAR(80) NOT NULL,
    filter_condition JSONB NOT NULL DEFAULT '{}'::jsonb, -- e.g. {"has_linked_sales_question": true}
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    require_human_approval BOOLEAN NOT NULL DEFAULT FALSE,
    max_hops INTEGER NOT NULL DEFAULT 5,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    UNIQUE (agent_id, event_type)
);

CREATE TABLE workflow_runs (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    space_id UUID NOT NULL REFERENCES spaces(id) ON DELETE CASCADE,
    correlation_id UUID NOT NULL DEFAULT gen_random_uuid(),
    name VARCHAR(140) NOT NULL,
    status VARCHAR(40) NOT NULL DEFAULT 'running', -- running | awaiting_approval | completed | failed
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    completed_at TIMESTAMPTZ
);

CREATE TABLE workflow_steps (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    workflow_run_id UUID NOT NULL REFERENCES workflow_runs(id) ON DELETE CASCADE,
    step_order INTEGER NOT NULL,
    agent_id UUID NOT NULL REFERENCES agents(id) ON DELETE CASCADE,
    depends_on_step_id UUID REFERENCES workflow_steps(id) ON DELETE SET NULL,
    status VARCHAR(40) NOT NULL DEFAULT 'pending', -- pending | ready | running | awaiting_approval | succeeded | failed
    input_data JSONB NOT NULL DEFAULT '{}'::jsonb,
    output_data JSONB NOT NULL DEFAULT '{}'::jsonb,
    agent_run_id UUID REFERENCES agent_runs(id) ON DELETE SET NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 4. Tasks & Activity
CREATE TABLE tasks (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    space_id UUID NOT NULL REFERENCES spaces(id) ON DELETE CASCADE,
    parent_task_id UUID REFERENCES tasks(id) ON DELETE SET NULL,
    title VARCHAR(255) NOT NULL,
    description TEXT,
    status task_status NOT NULL DEFAULT 'open',
    priority task_priority NOT NULL DEFAULT 'normal',
    assignee_id UUID REFERENCES users(id) ON DELETE SET NULL,
    created_by_user_id UUID REFERENCES users(id) ON DELETE SET NULL,
    created_by_agent_id UUID REFERENCES agents(id) ON DELETE SET NULL,
    due_date DATE,
    estimated_hours NUMERIC(6,2) DEFAULT 0,
    logged_hours NUMERIC(6,2) DEFAULT 0,
    position INTEGER NOT NULL DEFAULT 0,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE task_comments (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    task_id UUID NOT NULL REFERENCES tasks(id) ON DELETE CASCADE,
    author_type actor_type NOT NULL,
    author_user_id UUID REFERENCES users(id) ON DELETE SET NULL,
    author_agent_id UUID REFERENCES agents(id) ON DELETE SET NULL,
    body TEXT NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE task_activity_logs (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    task_id UUID NOT NULL REFERENCES tasks(id) ON DELETE CASCADE,
    actor_type actor_type NOT NULL,
    actor_id UUID NOT NULL,
    action VARCHAR(60) NOT NULL,
    old_value JSONB,
    new_value JSONB,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 5. Sales Agent Questions
CREATE TABLE sales_questions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    space_id UUID NOT NULL REFERENCES spaces(id) ON DELETE CASCADE,
    linked_task_id UUID REFERENCES tasks(id) ON DELETE SET NULL,
    asked_by_user_id UUID REFERENCES users(id) ON DELETE SET NULL,
    asked_by_agent_id UUID REFERENCES agents(id) ON DELETE SET NULL,
    assigned_responder_id UUID REFERENCES users(id) ON DELETE SET NULL,
    client_account VARCHAR(120),
    question_text TEXT NOT NULL,
    answer_text TEXT,
    status question_status NOT NULL DEFAULT 'open',
    priority task_priority NOT NULL DEFAULT 'normal',
    sla_due_at TIMESTAMPTZ,
    answered_at TIMESTAMPTZ,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 6. Channels & Messages
CREATE TABLE channels (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    space_id UUID NOT NULL REFERENCES spaces(id) ON DELETE CASCADE,
    name VARCHAR(80) NOT NULL,
    channel_type VARCHAR(30) NOT NULL DEFAULT 'space',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE messages (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    channel_id UUID NOT NULL REFERENCES channels(id) ON DELETE CASCADE,
    thread_parent_id UUID REFERENCES messages(id) ON DELETE SET NULL,
    sender_type actor_type NOT NULL,
    sender_user_id UUID REFERENCES users(id) ON DELETE SET NULL,
    sender_agent_id UUID REFERENCES agents(id) ON DELETE SET NULL,
    content TEXT NOT NULL,
    mentions JSONB NOT NULL DEFAULT '[]'::jsonb,
    attachments JSONB NOT NULL DEFAULT '[]'::jsonb, -- [{file_name, url, mime_type, size}]
    action_card JSONB, -- Interactive card: {type: "task_created" | "approval" | "artifact", payload: {...}}
    linked_task_id UUID REFERENCES tasks(id) ON DELETE SET NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 7. Reporting Agent Interactive Artifacts
CREATE TABLE artifacts (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    space_id UUID NOT NULL REFERENCES spaces(id) ON DELETE CASCADE,
    title VARCHAR(180) NOT NULL,
    type artifact_type NOT NULL DEFAULT 'launch_plan',
    status VARCHAR(40) NOT NULL DEFAULT 'on_track',
    generated_by_agent_id UUID REFERENCES agents(id) ON DELETE SET NULL,
    content_json JSONB NOT NULL DEFAULT '{}'::jsonb,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE artifact_versions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    artifact_id UUID NOT NULL REFERENCES artifacts(id) ON DELETE CASCADE,
    version_number INTEGER NOT NULL,
    snapshot_json JSONB NOT NULL,
    change_summary TEXT,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Helpful Indexes
CREATE INDEX idx_tasks_space_status ON tasks(space_id, status);
CREATE INDEX idx_tasks_assignee ON tasks(assignee_id);
CREATE INDEX idx_sales_questions_space_status ON sales_questions(space_id, status);
CREATE INDEX idx_messages_channel_created ON messages(channel_id, created_at);
CREATE INDEX idx_agent_runs_agent_created ON agent_runs(agent_id, created_at DESC);
CREATE INDEX idx_agent_runs_correlation ON agent_runs(correlation_id);
CREATE INDEX idx_domain_events_type_created ON domain_events(event_type, created_at DESC);
CREATE INDEX idx_workflow_steps_run_status ON workflow_steps(workflow_run_id, status);

-- ============================================================================
-- 8. Triggers & Stored Procedures (Atomic Integrity & Transactional Outbox)
-- ============================================================================

-- 8.1 Auto-update updated_at timestamps
CREATE OR REPLACE FUNCTION fn_set_updated_at()
RETURNS TRIGGER AS $$
BEGIN
    NEW.updated_at = NOW();
    RETURN NEW;
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER trg_tasks_updated_at
    BEFORE UPDATE ON tasks
    FOR EACH ROW EXECUTE FUNCTION fn_set_updated_at();

CREATE TRIGGER trg_agents_updated_at
    BEFORE UPDATE ON agents
    FOR EACH ROW EXECUTE FUNCTION fn_set_updated_at();

CREATE TRIGGER trg_workflow_steps_updated_at
    BEFORE UPDATE ON workflow_steps
    FOR EACH ROW EXECUTE FUNCTION fn_set_updated_at();

-- 8.2 Atomically complete a task, write audit log, and emit task.completed event
CREATE OR REPLACE PROCEDURE sp_complete_task_and_emit_event(
    p_task_id UUID,
    p_actor_type actor_type,
    p_actor_id UUID,
    p_correlation_id UUID DEFAULT gen_random_uuid()
)
LANGUAGE plpgsql
AS $$
DECLARE
    v_space_id UUID;
    v_old_status task_status;
    v_title VARCHAR(255);
BEGIN
    SELECT space_id, status, title
      INTO v_space_id, v_old_status, v_title
      FROM tasks
     WHERE id = p_task_id
       FOR UPDATE;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'Task % not found', p_task_id;
    END IF;

    UPDATE tasks
       SET status = 'done'
     WHERE id = p_task_id;

    INSERT INTO task_activity_logs (task_id, actor_type, actor_id, action, old_value, new_value)
    VALUES (
        p_task_id,
        p_actor_type,
        p_actor_id,
        'status_changed',
        jsonb_build_object('status', v_old_status),
        jsonb_build_object('status', 'done')
    );

    INSERT INTO domain_events (space_id, correlation_id, event_type, actor_type, actor_id, payload)
    VALUES (
        v_space_id,
        p_correlation_id,
        'task.completed',
        p_actor_type,
        p_actor_id,
        jsonb_build_object('task_id', p_task_id, 'title', v_title, 'previous_status', v_old_status)
    );
END;
$$;

-- 8.3 Unlock downstream workflow steps once a dependency succeeds
CREATE OR REPLACE FUNCTION fn_unlock_next_workflow_steps(p_completed_step_id UUID)
RETURNS TABLE (unlocked_step_id UUID, next_agent_id UUID, workflow_run_id UUID)
LANGUAGE plpgsql
AS $$
BEGIN
    RETURN QUERY
    UPDATE workflow_steps ws
       SET status = 'ready'
     WHERE ws.depends_on_step_id = p_completed_step_id
       AND ws.status = 'pending'
    RETURNING ws.id, ws.agent_id, ws.workflow_run_id;
END;
$$;

-- 8.4 Atomically update an artifact and record its next version snapshot
CREATE OR REPLACE PROCEDURE sp_upsert_artifact_version(
    p_artifact_id UUID,
    p_content_json JSONB,
    p_status VARCHAR(40),
    p_agent_id UUID,
    p_change_summary TEXT DEFAULT NULL
)
LANGUAGE plpgsql
AS $$
DECLARE
    v_next_version INTEGER;
BEGIN
    UPDATE artifacts
       SET content_json = p_content_json,
           status = COALESCE(p_status, status),
           generated_by_agent_id = COALESCE(p_agent_id, generated_by_agent_id),
           updated_at = NOW()
     WHERE id = p_artifact_id;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'Artifact % not found', p_artifact_id;
    END IF;

    SELECT COALESCE(MAX(version_number), 0) + 1
      INTO v_next_version
      FROM artifact_versions
     WHERE artifact_id = p_artifact_id;

    INSERT INTO artifact_versions (artifact_id, version_number, snapshot_json, change_summary)
    VALUES (p_artifact_id, v_next_version, p_content_json, p_change_summary);
END;
$$;

-- ============================================================================
-- 9. Real-Time BOB Chat, Attachments & Agent Access Keys (PostgreSQL 16)
-- ============================================================================

CREATE TYPE chat_type AS ENUM ('Direct', 'Group');
CREATE TYPE chat_member_role AS ENUM ('Owner', 'Admin', 'Member');
CREATE TYPE chat_message_type AS ENUM ('Text', 'Image', 'File', 'System');
CREATE TYPE message_delivery_status AS ENUM ('Sent', 'Delivered', 'Read');
CREATE TYPE scan_status AS ENUM ('Pending', 'Clean', 'Quarantined');

-- Extend users for Agent-as-User & Presence
ALTER TABLE users
    ADD COLUMN IF NOT EXISTS username VARCHAR(80),
    ADD COLUMN IF NOT EXISTS presence_status VARCHAR(20) NOT NULL DEFAULT 'Offline',
    ADD COLUMN IF NOT EXISTS is_agent BOOLEAN NOT NULL DEFAULT FALSE,
    ADD COLUMN IF NOT EXISTS agent_kind VARCHAR(30);

CREATE TABLE IF NOT EXISTS chats (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    space_id UUID REFERENCES spaces(id) ON DELETE SET NULL,
    type chat_type NOT NULL DEFAULT 'Direct',
    name VARCHAR(160) NOT NULL,
    avatar_url TEXT,
    last_message_id UUID,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS chat_members (
    chat_id UUID NOT NULL REFERENCES chats(id) ON DELETE CASCADE,
    user_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    role chat_member_role NOT NULL DEFAULT 'Member',
    joined_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    last_read_at TIMESTAMPTZ,
    is_muted BOOLEAN NOT NULL DEFAULT FALSE,
    PRIMARY KEY (chat_id, user_id)
);

CREATE TABLE IF NOT EXISTS chat_messages (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    chat_id UUID NOT NULL REFERENCES chats(id) ON DELETE CASCADE,
    sender_id UUID NOT NULL REFERENCES users(id) ON DELETE RESTRICT,
    type chat_message_type NOT NULL DEFAULT 'Text',
    content TEXT NOT NULL,
    reply_to_message_id UUID REFERENCES chat_messages(id) ON DELETE SET NULL,
    forwarded_from TEXT,
    sequence BIGINT NOT NULL,
    status message_delivery_status NOT NULL DEFAULT 'Sent',
    is_starred BOOLEAN NOT NULL DEFAULT FALSE,
    action_card_json JSONB,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    edited_at TIMESTAMPTZ,
    deleted_at TIMESTAMPTZ
);

CREATE UNIQUE INDEX IF NOT EXISTS idx_chat_messages_chat_seq ON chat_messages(chat_id, sequence);
CREATE INDEX IF NOT EXISTS idx_chat_messages_sender_created ON chat_messages(sender_id, created_at DESC);

CREATE TABLE IF NOT EXISTS attachments (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    message_id UUID NOT NULL REFERENCES chat_messages(id) ON DELETE CASCADE,
    file_name VARCHAR(255) NOT NULL,
    content_type VARCHAR(120) NOT NULL,
    size_bytes BIGINT NOT NULL,
    storage_url TEXT NOT NULL,
    thumbnail_url TEXT,
    checksum VARCHAR(128) NOT NULL DEFAULT '',
    scan_status scan_status NOT NULL DEFAULT 'Pending',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS bob_analyses (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    message_id UUID NOT NULL REFERENCES chat_messages(id) ON DELETE CASCADE,
    summary TEXT NOT NULL,
    detailed_analysis TEXT NOT NULL,
    key_points JSONB NOT NULL DEFAULT '[]'::jsonb,
    sentiment VARCHAR(40) NOT NULL DEFAULT 'Neutral',
    suggested_actions JSONB NOT NULL DEFAULT '[]'::jsonb,
    model_used VARCHAR(80) NOT NULL,
    tokens_used INTEGER NOT NULL DEFAULT 0,
    analysed_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS agent_access_keys (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    agent_id UUID NOT NULL REFERENCES agents(id) ON DELETE CASCADE,
    key_name VARCHAR(120) NOT NULL,
    token_hash TEXT NOT NULL,
    token_preview VARCHAR(40) NOT NULL,
    expires_at TIMESTAMPTZ NOT NULL,
    status VARCHAR(20) NOT NULL DEFAULT 'Active',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Atomic monotonic sequence generator for chat_messages
CREATE OR REPLACE FUNCTION fn_next_chat_sequence(p_chat_id UUID)
RETURNS BIGINT
LANGUAGE plpgsql
AS $$
DECLARE
    v_next BIGINT;
BEGIN
    SELECT COALESCE(MAX(sequence), 0) + 1
      INTO v_next
      FROM chat_messages
     WHERE chat_id = p_chat_id;
    RETURN v_next;
END;
$$;
