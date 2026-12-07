-- ============================================================================
-- AFISOL HiveP — PostgreSQL Stored Procedures & Functions (DAL Contract)
-- ============================================================================

-- 1. Auth & Users
CREATE OR REPLACE FUNCTION fn_get_user_by_email(p_email VARCHAR)
RETURNS TABLE (id UUID, username VARCHAR, full_name VARCHAR, email VARCHAR, role user_role, is_agent BOOLEAN, agent_kind VARCHAR)
LANGUAGE plpgsql AS $$
BEGIN
    RETURN QUERY
    SELECT u.id, u.username, u.full_name, u.email, u.role, u.is_agent, u.agent_kind
      FROM users u
     WHERE LOWER(u.email) = LOWER(p_email)
     LIMIT 1;
END;
$$;

CREATE OR REPLACE FUNCTION fn_search_users(p_query VARCHAR)
RETURNS TABLE (id UUID, username VARCHAR, full_name VARCHAR, email VARCHAR, role user_role, is_agent BOOLEAN)
LANGUAGE plpgsql AS $$
BEGIN
    RETURN QUERY
    SELECT u.id, u.username, u.full_name, u.email, u.role, u.is_agent
      FROM users u
     WHERE p_query = '' OR u.full_name ILIKE '%' || p_query || '%' OR u.email ILIKE '%' || p_query || '%'
     ORDER BY u.full_name;
END;
$$;

CREATE OR REPLACE PROCEDURE sp_register_user(
    p_id UUID, p_workspace_id UUID, p_username VARCHAR, p_full_name VARCHAR, p_email VARCHAR, p_password_hash TEXT, p_role user_role
)
LANGUAGE plpgsql AS $$
BEGIN
    INSERT INTO users (id, workspace_id, username, full_name, email, password_hash, role, presence_status, is_agent)
    VALUES (p_id, p_workspace_id, p_username, p_full_name, p_email, p_password_hash, p_role, 'Online', FALSE);
END;
$$;

-- 2. Chats & Messages (Per-User Isolated)
CREATE OR REPLACE FUNCTION fn_get_user_chats(p_user_id UUID)
RETURNS TABLE (id UUID, type chat_type, name VARCHAR, updated_at TIMESTAMPTZ, last_message TEXT)
LANGUAGE plpgsql AS $$
BEGIN
    RETURN QUERY
    SELECT c.id, c.type, c.name, c.updated_at,
           (SELECT cm.content FROM chat_messages cm WHERE cm.chat_id = c.id AND cm.deleted_at IS NULL ORDER BY cm.sequence DESC LIMIT 1)
      FROM chats c
      JOIN chat_members m ON m.chat_id = c.id
     WHERE m.user_id = p_user_id
     ORDER BY c.updated_at DESC;
END;
$$;

CREATE OR REPLACE PROCEDURE sp_create_chat(
    p_chat_id UUID, p_type chat_type, p_name VARCHAR, p_creator_id UUID, p_member_ids UUID[]
)
LANGUAGE plpgsql AS $$
DECLARE
    v_uid UUID;
BEGIN
    INSERT INTO chats (id, type, name) VALUES (p_chat_id, p_type, p_name);
    INSERT INTO chat_members (chat_id, user_id, role) VALUES (p_chat_id, p_creator_id, 'Owner') ON CONFLICT DO NOTHING;
    FOREACH v_uid IN ARRAY p_member_ids LOOP
        INSERT INTO chat_members (chat_id, user_id, role) VALUES (p_chat_id, v_uid, 'Member') ON CONFLICT DO NOTHING;
    END LOOP;
END;
$$;

CREATE OR REPLACE FUNCTION fn_get_chat_messages(p_chat_id UUID, p_before_seq BIGINT DEFAULT NULL, p_limit INTEGER DEFAULT 50)
RETURNS TABLE (id UUID, chat_id UUID, sender_id UUID, sender_name VARCHAR, sender_is_agent BOOLEAN, type chat_message_type, content TEXT, sequence BIGINT, is_starred BOOLEAN, forwarded_from TEXT, reply_to_message_id UUID, created_at TIMESTAMPTZ)
LANGUAGE plpgsql AS $$
BEGIN
    RETURN QUERY
    SELECT m.id, m.chat_id, m.sender_id, u.full_name, u.is_agent, m.type, m.content, m.sequence, m.is_starred, m.forwarded_from, m.reply_to_message_id, m.created_at
      FROM chat_messages m
      JOIN users u ON u.id = m.sender_id
     WHERE m.chat_id = p_chat_id
       AND m.deleted_at IS NULL
       AND (p_before_seq IS NULL OR m.sequence < p_before_seq)
     ORDER BY m.sequence ASC
     LIMIT p_limit;
END;
$$;

CREATE OR REPLACE FUNCTION fn_get_messages_after_seq(p_chat_id UUID, p_last_seq BIGINT)
RETURNS TABLE (id UUID, chat_id UUID, sender_id UUID, sender_name VARCHAR, sender_is_agent BOOLEAN, type chat_message_type, content TEXT, sequence BIGINT, is_starred BOOLEAN, created_at TIMESTAMPTZ)
LANGUAGE plpgsql AS $$
BEGIN
    RETURN QUERY
    SELECT m.id, m.chat_id, m.sender_id, u.full_name, u.is_agent, m.type, m.content, m.sequence, m.is_starred, m.created_at
      FROM chat_messages m
      JOIN users u ON u.id = m.sender_id
     WHERE m.chat_id = p_chat_id AND m.deleted_at IS NULL AND m.sequence > p_last_seq
     ORDER BY m.sequence ASC;
END;
$$;

CREATE OR REPLACE PROCEDURE sp_add_chat_message(
    p_id UUID, p_chat_id UUID, p_sender_id UUID, p_type chat_message_type, p_content TEXT,
    p_reply_to_id UUID DEFAULT NULL, p_forwarded_from TEXT DEFAULT NULL, INOUT p_sequence BIGINT DEFAULT 0
)
LANGUAGE plpgsql AS $$
BEGIN
    SELECT COALESCE(MAX(sequence), 0) + 1 INTO p_sequence FROM chat_messages WHERE chat_id = p_chat_id;
    INSERT INTO chat_messages (id, chat_id, sender_id, type, content, reply_to_message_id, forwarded_from, sequence, status)
    VALUES (p_id, p_chat_id, p_sender_id, p_type, p_content, p_reply_to_id, p_forwarded_from, p_sequence, 'Sent');
    UPDATE chats SET last_message_id = p_id, updated_at = NOW() WHERE id = p_chat_id;
END;
$$;

CREATE OR REPLACE PROCEDURE sp_toggle_star_message(p_message_id UUID)
LANGUAGE plpgsql AS $$
BEGIN
    UPDATE chat_messages SET is_starred = NOT is_starred WHERE id = p_message_id;
END;
$$;

CREATE OR REPLACE PROCEDURE sp_delete_chat_message(p_message_id UUID)
LANGUAGE plpgsql AS $$
BEGIN
    UPDATE chat_messages SET deleted_at = NOW() WHERE id = p_message_id;
END;
$$;

CREATE OR REPLACE PROCEDURE sp_clear_chat_messages(p_chat_id UUID)
LANGUAGE plpgsql AS $$
BEGIN
    UPDATE chat_messages SET deleted_at = NOW() WHERE chat_id = p_chat_id AND deleted_at IS NULL;
END;
$$;

CREATE OR REPLACE PROCEDURE sp_delete_chat(p_chat_id UUID)
LANGUAGE plpgsql AS $$
BEGIN
    DELETE FROM chats WHERE id = p_chat_id;
END;
$$;

-- 3. Attachments & BOB Analyses
CREATE OR REPLACE PROCEDURE sp_add_attachment_and_analysis(
    p_att_id UUID, p_analysis_id UUID, p_message_id UUID, p_file_name VARCHAR, p_content_type VARCHAR,
    p_size_bytes BIGINT, p_storage_url TEXT, p_summary TEXT, p_detailed TEXT, p_key_points JSONB, p_actions JSONB, p_model VARCHAR
)
LANGUAGE plpgsql AS $$
BEGIN
    INSERT INTO attachments (id, message_id, file_name, content_type, size_bytes, storage_url, scan_status)
    VALUES (p_att_id, p_message_id, p_file_name, p_content_type, p_size_bytes, p_storage_url, 'Clean');

    INSERT INTO bob_analyses (id, message_id, summary, detailed_analysis, key_points, suggested_actions, model_used)
    VALUES (p_analysis_id, p_message_id, p_summary, p_detailed, p_key_points, p_actions, p_model);
END;
$$;

-- 4. Tasks, Gantt & Workload
CREATE OR REPLACE FUNCTION fn_get_tasks()
RETURNS TABLE (id UUID, title VARCHAR, description TEXT, status task_status, priority task_priority, assignee_id UUID, assignee_name VARCHAR, due_date DATE, estimated_hours NUMERIC)
LANGUAGE plpgsql AS $$
BEGIN
    RETURN QUERY
    SELECT t.id, t.title, t.description, t.status, t.priority, t.assignee_id, u.full_name, t.due_date, t.estimated_hours
      FROM tasks t
      LEFT JOIN users u ON u.id = t.assignee_id
     ORDER BY t.created_at DESC;
END;
$$;

CREATE OR REPLACE PROCEDURE sp_create_task(
    p_id UUID, p_space_id UUID, p_title VARCHAR, p_description TEXT, p_priority task_priority, p_assignee_id UUID, p_estimated_hours NUMERIC
)
LANGUAGE plpgsql AS $$
BEGIN
    INSERT INTO tasks (id, space_id, title, description, status, priority, assignee_id, estimated_hours)
    VALUES (p_id, p_space_id, p_title, p_description, 'open', p_priority, p_assignee_id, p_estimated_hours);
END;
$$;

CREATE OR REPLACE PROCEDURE sp_update_task(
    p_id UUID, p_status task_status, p_description TEXT, p_assignee_id UUID
)
LANGUAGE plpgsql AS $$
BEGIN
    UPDATE tasks
       SET status = COALESCE(p_status, status),
           description = COALESCE(p_description, description),
           assignee_id = COALESCE(p_assignee_id, assignee_id),
           updated_at = NOW()
     WHERE id = p_id;
END;
$$;

-- 5. Agents & Access Keys
CREATE OR REPLACE FUNCTION fn_get_agents()
RETURNS TABLE (id UUID, name VARCHAR, slug VARCHAR, role_area agent_role_area, is_enabled BOOLEAN, model_name VARCHAR, system_prompt TEXT)
LANGUAGE plpgsql AS $$
BEGIN
    RETURN QUERY SELECT a.id, a.name, a.slug, a.role_area, a.is_enabled, a.model_name, a.system_prompt FROM agents a ORDER BY a.name;
END;
$$;

CREATE OR REPLACE PROCEDURE sp_upsert_agent(
    p_id UUID, p_workspace_id UUID, p_name VARCHAR, p_slug VARCHAR, p_role_area agent_role_area, p_is_enabled BOOLEAN, p_prompt TEXT
)
LANGUAGE plpgsql AS $$
BEGIN
    INSERT INTO agents (id, workspace_id, name, slug, role_area, is_enabled, system_prompt)
    VALUES (p_id, p_workspace_id, p_name, p_slug, p_role_area, p_is_enabled, p_prompt)
    ON CONFLICT (id) DO UPDATE
    SET name = EXCLUDED.name, is_enabled = EXCLUDED.is_enabled, system_prompt = EXCLUDED.system_prompt, updated_at = NOW();
END;
$$;

CREATE OR REPLACE PROCEDURE sp_create_access_key(
    p_id UUID, p_agent_id UUID, p_key_name VARCHAR, p_token_hash TEXT, p_token_preview VARCHAR, p_expires_at TIMESTAMPTZ
)
LANGUAGE plpgsql AS $$
BEGIN
    INSERT INTO agent_access_keys (id, agent_id, key_name, token_hash, token_preview, expires_at, status)
    VALUES (p_id, p_agent_id, p_key_name, p_token_hash, p_token_preview, p_expires_at, 'Active');
END;
$$;

CREATE OR REPLACE PROCEDURE sp_revoke_access_key(p_id UUID)
LANGUAGE plpgsql AS $$
BEGIN
    UPDATE agent_access_keys SET status = 'Revoked' WHERE id = p_id;
END;
$$;

CREATE OR REPLACE PROCEDURE sp_delete_access_key(p_id UUID)
LANGUAGE plpgsql AS $$
BEGIN
    DELETE FROM agent_access_keys WHERE id = p_id;
END;
$$;
