-- =========================================================================================
-- AFISOL Hive (HiveP) - Complete Microsoft SQL Server Schema, Triggers, Stored Procedures & Seed
-- Target Server: Microsoft SQL Server 2025 (RTM) - 192.168.0.40,1433
-- Database: afisol_hive
-- Enforces AGENT.md 5-Layer Architecture: Frontend -> Controller -> BLL -> DAL -> Stored Procedures
-- =========================================================================================

IF DB_ID(N'afisol_hive') IS NULL
BEGIN
    CREATE DATABASE [afisol_hive];
END
GO

USE [afisol_hive];
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

-- =========================================================================================
-- 1. Tables & Indexes (Matches HivePDbContext EF Core SQL Server Mapping)
-- =========================================================================================

IF OBJECT_ID(N'dbo.agent_access_keys', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[agent_access_keys] (
        [Id] int NOT NULL IDENTITY(1,1),
        [AgentId] int NOT NULL,
        [AgentName] nvarchar(max) NOT NULL,
        [AgentDescription] nvarchar(max) NOT NULL,
        [KeyName] nvarchar(max) NOT NULL,
        [TokenPreview] nvarchar(max) NOT NULL,
        [SecretKey] nvarchar(max) NULL,
        [CreatedAt] nvarchar(max) NOT NULL,
        [ExpiresAt] nvarchar(max) NOT NULL,
        [Status] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_agent_access_keys] PRIMARY KEY ([Id])
    );
END
GO

IF OBJECT_ID(N'dbo.mcp_servers', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[mcp_servers] (
        [Id] int NOT NULL IDENTITY(1,1),
        [Name] nvarchar(256) NOT NULL,
        [Transport] nvarchar(64) NOT NULL,
        [EndpointOrCommand] nvarchar(max) NOT NULL,
        [AccessKeyId] int NULL,
        [DefaultModule] nvarchar(64) NOT NULL,
        [TimeoutSeconds] int NOT NULL,
        [Status] nvarchar(64) NOT NULL,
        [HealthStatus] nvarchar(256) NOT NULL,
        [LastSyncedAt] nvarchar(128) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [AllowedAgents] nvarchar(max) NOT NULL,
        [CreatedAt] nvarchar(128) NOT NULL,
        [UpdatedAt] nvarchar(128) NOT NULL,
        CONSTRAINT [PK_mcp_servers] PRIMARY KEY ([Id])
    );
END
GO

IF OBJECT_ID(N'dbo.mcp_tools', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[mcp_tools] (
        [Id] int NOT NULL IDENTITY(1,1),
        [ServerId] int NULL,
        [ToolName] nvarchar(256) NOT NULL,
        [SourceType] nvarchar(128) NOT NULL,
        [SourceName] nvarchar(256) NOT NULL,
        [ModuleKey] nvarchar(64) NOT NULL,
        [RequiredCapability] nvarchar(64) NOT NULL,
        [ApprovalPolicy] nvarchar(128) NOT NULL,
        [InputSchemaJson] nvarchar(max) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [IsSystemTool] bit NOT NULL,
        [Enabled] bit NOT NULL,
        [CreatedAt] nvarchar(128) NOT NULL,
        [UpdatedAt] nvarchar(128) NOT NULL,
        CONSTRAINT [PK_mcp_tools] PRIMARY KEY ([Id])
    );
END
GO

IF OBJECT_ID(N'dbo.agent_tool_bindings', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[agent_tool_bindings] (
        [AgentId] int NOT NULL,
        [ToolId] int NOT NULL,
        CONSTRAINT [PK_agent_tool_bindings] PRIMARY KEY ([AgentId], [ToolId])
    );
END
GO

IF OBJECT_ID(N'dbo.connector_apis', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[connector_apis] (
        [Id] int NOT NULL IDENTITY(1,1),
        [Name] nvarchar(256) NOT NULL,
        [Protocol] nvarchar(64) NOT NULL,
        [BaseUrl] nvarchar(max) NOT NULL,
        [AuthType] nvarchar(64) NOT NULL,
        [AccessKeyId] int NULL,
        [SecretCiphertext] nvarchar(max) NULL,
        [AccessMode] nvarchar(64) NOT NULL,
        [ModuleKey] nvarchar(64) NOT NULL,
        [AllowedAgentsJson] nvarchar(max) NOT NULL,
        [TimeoutSeconds] int NOT NULL,
        [HeadersJson] nvarchar(max) NOT NULL,
        [Status] nvarchar(64) NOT NULL,
        [HealthStatus] nvarchar(256) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [CreatedAt] nvarchar(128) NOT NULL,
        [UpdatedAt] nvarchar(128) NOT NULL,
        CONSTRAINT [PK_connector_apis] PRIMARY KEY ([Id])
    );
END
GO

IF OBJECT_ID(N'dbo.connector_data_sources', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[connector_data_sources] (
        [Id] int NOT NULL IDENTITY(1,1),
        [Name] nvarchar(256) NOT NULL,
        [Mode] nvarchar(64) NOT NULL,
        [ModuleKey] nvarchar(64) NOT NULL,
        [Status] nvarchar(64) NOT NULL,
        [SourceEngine] nvarchar(64) NOT NULL,
        [SourceHost] nvarchar(256) NOT NULL,
        [SourcePort] int NOT NULL,
        [SourceDatabase] nvarchar(256) NOT NULL,
        [SourceUsername] nvarchar(256) NOT NULL,
        [SourcePasswordCiphertext] nvarchar(max) NULL,
        [SslMode] nvarchar(32) NOT NULL,
        [AllowedAgentsJson] nvarchar(max) NOT NULL,
        [TargetDestination] nvarchar(64) NOT NULL,
        [TargetEngine] nvarchar(64) NOT NULL,
        [TargetHost] nvarchar(256) NOT NULL,
        [TargetPort] int NOT NULL,
        [TargetDatabase] nvarchar(256) NOT NULL,
        [TargetUsername] nvarchar(256) NOT NULL,
        [TargetPasswordCiphertext] nvarchar(max) NULL,
        [SyncMode] nvarchar(64) NOT NULL,
        [Schedule] nvarchar(64) NOT NULL,
        [LastSyncStatus] nvarchar(256) NOT NULL,
        [RowsSynced] bigint NOT NULL,
        [CreatedAt] nvarchar(128) NOT NULL,
        [UpdatedAt] nvarchar(128) NOT NULL,
        CONSTRAINT [PK_connector_data_sources] PRIMARY KEY ([Id])
    );
END
GO

IF OBJECT_ID(N'dbo.connector_table_mappings', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[connector_table_mappings] (
        [Id] int NOT NULL IDENTITY(1,1),
        [DataSourceId] int NOT NULL,
        [SourceTable] nvarchar(256) NOT NULL,
        [WatermarkColumn] nvarchar(256) NOT NULL,
        [TargetTable] nvarchar(256) NOT NULL,
        [Enabled] bit NOT NULL,
        CONSTRAINT [PK_connector_table_mappings] PRIMARY KEY ([Id])
    );
END
GO

IF OBJECT_ID(N'dbo.connector_sync_logs', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[connector_sync_logs] (
        [Id] int NOT NULL IDENTITY(1,1),
        [DataSourceId] int NOT NULL,
        [StartedAt] nvarchar(128) NOT NULL,
        [CompletedAt] nvarchar(128) NOT NULL,
        [RowsSynced] bigint NOT NULL,
        [Status] nvarchar(64) NOT NULL,
        [Message] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_connector_sync_logs] PRIMARY KEY ([Id])
    );
END
GO

IF OBJECT_ID(N'dbo.agents', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[agents] (
        [Id] int NOT NULL IDENTITY(1,1),
        [Name] nvarchar(max) NOT NULL,
        [AgentType] nvarchar(max) NOT NULL,
        [OwnerName] nvarchar(max) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [Provider] nvarchar(max) NOT NULL,
        [EndpointUrl] nvarchar(max) NOT NULL,
        [IsEnabled] bit NOT NULL,
        CONSTRAINT [PK_agents] PRIMARY KEY ([Id])
    );
END
GO

IF OBJECT_ID(N'dbo.chats', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[chats] (
        [Id] int NOT NULL IDENTITY(1,1),
        [Type] int NOT NULL,
        [Name] nvarchar(max) NOT NULL,
        [AvatarUrl] nvarchar(max) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        [LastMessageId] int NULL,
        CONSTRAINT [PK_chats] PRIMARY KEY ([Id])
    );
END
GO

IF OBJECT_ID(N'dbo.departments', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[departments] (
        [Id] int NOT NULL IDENTITY(1,1),
        [Name] nvarchar(450) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_departments] PRIMARY KEY ([Id])
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_departments_Name' AND object_id = OBJECT_ID(N'dbo.departments'))
    CREATE UNIQUE INDEX [IX_departments_Name] ON [dbo].[departments] ([Name]);
GO

IF OBJECT_ID(N'dbo.permission_scopes', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[permission_scopes] (
        [Id] int NOT NULL IDENTITY(1,1),
        [TargetType] nvarchar(16) NOT NULL,
        [TargetId] int NOT NULL,
        [PresetName] nvarchar(64) NOT NULL,
        [AllowedDepartments] nvarchar(max) NOT NULL,
        [StrictScopeEnforcement] bit NOT NULL,
        [BlockedResponseTemplate] nvarchar(max) NOT NULL,
        [ModuleCapabilitiesJson] nvarchar(max) NOT NULL,
        [IsActive] bit NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_permission_scopes] PRIMARY KEY ([Id])
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_permission_scopes_TargetType_TargetId' AND object_id = OBJECT_ID(N'dbo.permission_scopes'))
    CREATE UNIQUE INDEX [IX_permission_scopes_TargetType_TargetId] ON [dbo].[permission_scopes] ([TargetType], [TargetId]);
GO

IF OBJECT_ID(N'dbo.project_tasks', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[project_tasks] (
        [Id] int NOT NULL IDENTITY(1,1),
        [Title] nvarchar(max) NOT NULL,
        [Status] int NOT NULL,
        [Priority] int NOT NULL,
        [AssigneeId] int NULL,
        [SourceMessageId] int NULL,
        [StartDay] int NOT NULL,
        [DurationDays] int NOT NULL,
        [EstimatedHours] int NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_project_tasks] PRIMARY KEY ([Id])
    );
END
GO

IF OBJECT_ID(N'dbo.scope_audit_logs', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[scope_audit_logs] (
        [Id] int NOT NULL IDENTITY(1,1),
        [TargetType] nvarchar(16) NOT NULL,
        [TargetId] int NOT NULL,
        [ActorUserId] int NULL,
        [AttemptedAction] nvarchar(max) NOT NULL,
        [RequiredDepartment] nvarchar(64) NULL,
        [Outcome] nvarchar(16) NOT NULL,
        [Reason] nvarchar(max) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_scope_audit_logs] PRIMARY KEY ([Id])
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_scope_audit_logs_CreatedAt' AND object_id = OBJECT_ID(N'dbo.scope_audit_logs'))
    CREATE INDEX [IX_scope_audit_logs_CreatedAt] ON [dbo].[scope_audit_logs] ([CreatedAt]);
GO

IF OBJECT_ID(N'dbo.users', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[users] (
        [Id] int NOT NULL IDENTITY(1,1),
        [Username] nvarchar(max) NOT NULL,
        [DisplayName] nvarchar(max) NOT NULL,
        [Email] nvarchar(450) NOT NULL,
        [AvatarUrl] nvarchar(max) NULL,
        [Status] int NOT NULL,
        [LastSeenAt] datetimeoffset NOT NULL,
        [Role] int NOT NULL,
        [IsAgent] bit NOT NULL,
        [AgentKind] int NULL,
        [PasswordHash] nvarchar(max) NULL,
        CONSTRAINT [PK_users] PRIMARY KEY ([Id])
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_users_Email' AND object_id = OBJECT_ID(N'dbo.users'))
    CREATE UNIQUE INDEX [IX_users_Email] ON [dbo].[users] ([Email]);
GO

IF OBJECT_ID(N'dbo.chat_members', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[chat_members] (
        [ChatId] int NOT NULL,
        [UserId] int NOT NULL,
        [Role] int NOT NULL,
        [JoinedAt] datetimeoffset NOT NULL,
        [LastReadAt] datetimeoffset NULL,
        [IsMuted] bit NOT NULL,
        CONSTRAINT [PK_chat_members] PRIMARY KEY ([ChatId], [UserId]),
        CONSTRAINT [FK_chat_members_chats_ChatId] FOREIGN KEY ([ChatId]) REFERENCES [dbo].[chats] ([Id]) ON DELETE CASCADE
    );
END
GO

IF OBJECT_ID(N'dbo.chat_messages', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[chat_messages] (
        [Id] int NOT NULL IDENTITY(1,1),
        [ChatId] int NOT NULL,
        [SenderId] int NOT NULL,
        [Type] int NOT NULL,
        [Content] nvarchar(max) NOT NULL,
        [ReplyToMessageId] int NULL,
        [ForwardedFrom] nvarchar(max) NULL,
        [Sequence] bigint NOT NULL,
        [Status] int NOT NULL,
        [IsStarred] bit NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [EditedAt] datetimeoffset NULL,
        [DeletedAt] datetimeoffset NULL,
        CONSTRAINT [PK_chat_messages] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_chat_messages_chats_ChatId] FOREIGN KEY ([ChatId]) REFERENCES [dbo].[chats] ([Id]) ON DELETE CASCADE
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_chat_messages_ChatId_Sequence' AND object_id = OBJECT_ID(N'dbo.chat_messages'))
    CREATE UNIQUE INDEX [IX_chat_messages_ChatId_Sequence] ON [dbo].[chat_messages] ([ChatId], [Sequence]);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_chat_messages_SenderId_CreatedAt' AND object_id = OBJECT_ID(N'dbo.chat_messages'))
    CREATE INDEX [IX_chat_messages_SenderId_CreatedAt] ON [dbo].[chat_messages] ([SenderId], [CreatedAt]);
GO

IF OBJECT_ID(N'dbo.attachments', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[attachments] (
        [Id] int NOT NULL IDENTITY(1,1),
        [MessageId] int NOT NULL,
        [FileName] nvarchar(max) NOT NULL,
        [ContentType] nvarchar(max) NOT NULL,
        [SizeBytes] bigint NOT NULL,
        [StorageUrl] nvarchar(max) NOT NULL,
        [ThumbnailUrl] nvarchar(max) NULL,
        [Checksum] nvarchar(max) NOT NULL,
        [ScanStatus] int NOT NULL,
        CONSTRAINT [PK_attachments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_attachments_chat_messages_MessageId] FOREIGN KEY ([MessageId]) REFERENCES [dbo].[chat_messages] ([Id]) ON DELETE CASCADE
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_attachments_MessageId' AND object_id = OBJECT_ID(N'dbo.attachments'))
    CREATE INDEX [IX_attachments_MessageId] ON [dbo].[attachments] ([MessageId]);
GO

IF OBJECT_ID(N'dbo.bob_analyses', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[bob_analyses] (
        [Id] int NOT NULL IDENTITY(1,1),
        [MessageId] int NOT NULL,
        [Summary] nvarchar(max) NOT NULL,
        [DetailedAnalysis] nvarchar(max) NOT NULL,
        [KeyPoints] nvarchar(max) NOT NULL,
        [Sentiment] nvarchar(max) NOT NULL,
        [SuggestedActions] nvarchar(max) NOT NULL,
        [ModelUsed] nvarchar(max) NOT NULL,
        [TokensUsed] int NOT NULL,
        [AnalysedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_bob_analyses] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_bob_analyses_chat_messages_MessageId] FOREIGN KEY ([MessageId]) REFERENCES [dbo].[chat_messages] ([Id]) ON DELETE CASCADE
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_bob_analyses_MessageId' AND object_id = OBJECT_ID(N'dbo.bob_analyses'))
    CREATE UNIQUE INDEX [IX_bob_analyses_MessageId] ON [dbo].[bob_analyses] ([MessageId]);
GO

IF OBJECT_ID(N'dbo.message_reactions', N'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[message_reactions] (
        [Id] int NOT NULL IDENTITY(1,1),
        [MessageId] int NOT NULL,
        [UserId] int NOT NULL,
        [Emoji] nvarchar(16) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_message_reactions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_message_reactions_chat_messages_MessageId] FOREIGN KEY ([MessageId]) REFERENCES [dbo].[chat_messages] ([Id]) ON DELETE CASCADE
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_message_reactions_MessageId_UserId_Emoji' AND object_id = OBJECT_ID(N'dbo.message_reactions'))
    CREATE UNIQUE INDEX [IX_message_reactions_MessageId_UserId_Emoji] ON [dbo].[message_reactions] ([MessageId], [UserId], [Emoji]);
GO

-- =========================================================================================
-- 2. Append-Only Immutability Trigger on scope_audit_logs
-- =========================================================================================

CREATE OR ALTER TRIGGER [dbo].[trg_scope_audit_logs_immutable]
ON [dbo].[scope_audit_logs]
AFTER UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    RAISERROR(N'scope_audit_logs is append-only: UPDATE and DELETE are forbidden.', 16, 1);
    ROLLBACK TRANSACTION;
END
GO

-- =========================================================================================
-- 3. Stored Procedures (Prefix all parameters with @p_)
-- =========================================================================================

-- 3.1 Upsert Permission Scope
CREATE OR ALTER PROCEDURE [dbo].[sp_upsert_permission_scope]
    @p_target_type nvarchar(16),
    @p_target_id int,
    @p_preset_name nvarchar(64),
    @p_allowed_departments nvarchar(max),
    @p_strict_enforcement bit,
    @p_blocked_template nvarchar(max),
    @p_module_capabilities_json nvarchar(max),
    @p_is_active bit
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    UPDATE [dbo].[permission_scopes] WITH (UPDLOCK, HOLDLOCK)
    SET
        [PresetName] = @p_preset_name,
        [AllowedDepartments] = @p_allowed_departments,
        [StrictScopeEnforcement] = @p_strict_enforcement,
        [BlockedResponseTemplate] = @p_blocked_template,
        [ModuleCapabilitiesJson] = @p_module_capabilities_json,
        [IsActive] = @p_is_active,
        [UpdatedAt] = SYSDATETIMEOFFSET()
    WHERE [TargetType] = @p_target_type
      AND [TargetId] = @p_target_id;

    IF @@ROWCOUNT = 0
    BEGIN
        INSERT INTO [dbo].[permission_scopes] (
            [TargetType],
            [TargetId],
            [PresetName],
            [AllowedDepartments],
            [StrictScopeEnforcement],
            [BlockedResponseTemplate],
            [ModuleCapabilitiesJson],
            [IsActive],
            [UpdatedAt]
        )
        VALUES (
            @p_target_type,
            @p_target_id,
            @p_preset_name,
            @p_allowed_departments,
            @p_strict_enforcement,
            @p_blocked_template,
            @p_module_capabilities_json,
            @p_is_active,
            SYSDATETIMEOFFSET()
        );
    END

    COMMIT TRANSACTION;
END
GO

-- 3.2 List Permission Scopes
CREATE OR ALTER PROCEDURE [dbo].[sp_get_permission_scopes]
    @p_target_type nvarchar(16)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_agent_default_caps nvarchar(max) = N'{"hr":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"finance":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"it":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"marketing":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"tasks":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"chat_files":{"read":true,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false}}';
    DECLARE @v_user_default_caps nvarchar(max) = N'{"hr":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"finance":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"it":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"marketing":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"tasks":{"read":true,"create":true,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"chat_files":{"read":true,"create":true,"update":false,"executeTools":false,"accessFiles":true,"crossDepartment":false}}';
    DECLARE @v_admin_caps nvarchar(max) = N'{"hr":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true},"finance":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true},"it":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true},"marketing":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true},"tasks":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true},"chat_files":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true}}';

    IF @p_target_type = N'Agent'
    BEGIN
        SELECT
            a.[Id] AS target_id,
            CAST(N'Agent' AS nvarchar(16)) AS target_type,
            a.[Name] AS display_name,
            CONCAT(a.[AgentType], N' · ', a.[Provider]) AS subtitle,
            CAST(COALESCE(ps.[IsActive], a.[IsEnabled]) AS bit) AS is_active,
            CAST(CASE WHEN ps.[Id] IS NOT NULL THEN 1 ELSE 0 END AS bit) AS is_configured,
            COALESCE(ps.[PresetName], N'Default (Unconfigured)') AS preset_name,
            COALESCE(ps.[AllowedDepartments], N'[]') AS allowed_departments,
            CAST(COALESCE(ps.[StrictScopeEnforcement], 1) AS bit) AS strict_enforcement,
            COALESCE(ps.[BlockedResponseTemplate], N'Security Scope Policy: This AI Agent has no configured permission scope (default-deny).') AS blocked_template,
            COALESCE(ps.[ModuleCapabilitiesJson], @v_agent_default_caps) AS module_capabilities_json,
            COALESCE(ps.[UpdatedAt], SYSDATETIMEOFFSET()) AS updated_at
        FROM [dbo].[agents] a
        LEFT JOIN [dbo].[permission_scopes] ps
            ON ps.[TargetType] = N'Agent' AND ps.[TargetId] = a.[Id]
        ORDER BY a.[Name];
    END
    ELSE
    BEGIN
        SELECT
            u.[Id] AS target_id,
            CAST(N'User' AS nvarchar(16)) AS target_type,
            u.[DisplayName] AS display_name,
            CONCAT(
                CASE u.[Role]
                    WHEN 0 THEN N'ADMIN'
                    WHEN 1 THEN N'BUSINESS ANALYST'
                    WHEN 2 THEN N'DEVELOPER'
                    WHEN 3 THEN N'SALES'
                    ELSE N'USER'
                END,
                N' · ',
                u.[Email]
            ) AS subtitle,
            CAST(COALESCE(ps.[IsActive], 1) AS bit) AS is_active,
            CAST(CASE WHEN ps.[Id] IS NOT NULL THEN 1 ELSE 0 END AS bit) AS is_configured,
            COALESCE(ps.[PresetName], CASE WHEN u.[Role] = 0 THEN N'Full Admin' ELSE N'Default (Unconfigured)' END) AS preset_name,
            COALESCE(ps.[AllowedDepartments], CASE WHEN u.[Role] = 0 THEN N'["HR Department","Finance Department","IT Department","Marketing Department"]' ELSE N'[]' END) AS allowed_departments,
            CAST(COALESCE(ps.[StrictScopeEnforcement], 0) AS bit) AS strict_enforcement,
            COALESCE(ps.[BlockedResponseTemplate], N'Security Scope Policy: Your user account is not authorized for this department or capability.') AS blocked_template,
            COALESCE(ps.[ModuleCapabilitiesJson], CASE WHEN u.[Role] = 0 THEN @v_admin_caps ELSE @v_user_default_caps END) AS module_capabilities_json,
            COALESCE(ps.[UpdatedAt], SYSDATETIMEOFFSET()) AS updated_at
        FROM [dbo].[users] u
        LEFT JOIN [dbo].[permission_scopes] ps
            ON ps.[TargetType] = N'User' AND ps.[TargetId] = u.[Id]
        WHERE u.[IsAgent] = 0
        ORDER BY u.[DisplayName];
    END
END
GO

-- 3.3 Resolve Agent Definition ID by Display Name
CREATE OR ALTER PROCEDURE [dbo].[sp_resolve_agent_id_by_name]
    @p_name nvarchar(256)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_id int = NULL;
    DECLARE @v_clean nvarchar(256) = LOWER(LTRIM(RTRIM(ISNULL(@p_name, N''))));

    IF @v_clean = N''
    BEGIN
        SELECT CAST(NULL AS int) AS agent_id;
        RETURN;
    END

    SELECT TOP (1) @v_id = a.[Id]
    FROM [dbo].[agents] a
    WHERE LOWER(LTRIM(RTRIM(a.[Name]))) = @v_clean;

    IF @v_id IS NULL
    BEGIN
        IF @v_clean = N'sam'
            SELECT TOP (1) @v_id = a.[Id] FROM [dbo].[agents] a WHERE LOWER(LTRIM(RTRIM(a.[Name]))) = N'bob';
        ELSE IF @v_clean = N'bob'
            SELECT TOP (1) @v_id = a.[Id] FROM [dbo].[agents] a WHERE LOWER(LTRIM(RTRIM(a.[Name]))) = N'sam';
    END

    SELECT @v_id AS agent_id;
END
GO

-- 3.4 Atomic Scope Evaluation & Audit Log Procedure
CREATE OR ALTER PROCEDURE [dbo].[sp_check_and_log_scope]
    @p_target_type nvarchar(16),
    @p_target_id int,
    @p_actor_user_id int = NULL,
    @p_required_department nvarchar(64) = NULL,
    @p_module nvarchar(64) = NULL,
    @p_capability nvarchar(64) = NULL,
    @p_attempted_action nvarchar(max) = N'',
    @p_dry_run bit = 0
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_ps_id int = NULL;
    DECLARE @v_is_active bit = 0;
    DECLARE @v_strict bit = 1;
    DECLARE @v_blocked_template nvarchar(max) = N'';
    DECLARE @v_depts nvarchar(max) = N'[]';
    DECLARE @v_caps nvarchar(max) = N'{}';
    DECLARE @v_depts_valid bit = 0;
    DECLARE @v_depts_count int = 0;

    DECLARE @v_allowed bit = 1;
    DECLARE @v_blocked_msg nvarchar(max) = N'';
    DECLARE @v_reason nvarchar(max) = N'';

    DECLARE @v_req_dept nvarchar(64) = NULLIF(LTRIM(RTRIM(ISNULL(@p_required_department, N''))), N'');
    DECLARE @v_mod nvarchar(64) = NULLIF(LTRIM(RTRIM(ISNULL(@p_module, N''))), N'');
    DECLARE @v_cap nvarchar(64) = NULLIF(LTRIM(RTRIM(ISNULL(@p_capability, N''))), N'');
    DECLARE @v_user_role int = NULL;
    DECLARE @v_cross bit = 0;
    DECLARE @v_cap_val bit = 0;
    DECLARE @v_json_val nvarchar(32) = NULL;

    SELECT TOP (1)
        @v_ps_id = ps.[Id],
        @v_is_active = ps.[IsActive],
        @v_strict = ps.[StrictScopeEnforcement],
        @v_blocked_template = ISNULL(ps.[BlockedResponseTemplate], N''),
        @v_depts = NULLIF(LTRIM(RTRIM(ISNULL(ps.[AllowedDepartments], N''))), N''),
        @v_caps = NULLIF(LTRIM(RTRIM(ISNULL(ps.[ModuleCapabilitiesJson], N''))), N'')
    FROM [dbo].[permission_scopes] ps
    WHERE ps.[TargetType] = @p_target_type
      AND ps.[TargetId] = @p_target_id;

    IF @v_ps_id IS NOT NULL
    BEGIN
        IF @v_is_active = 0
        BEGIN
            SET @v_allowed = 0;
            SET @v_blocked_msg = COALESCE(NULLIF(LTRIM(RTRIM(@v_blocked_template)), N''), N'Security Scope Policy: This entity scope is currently disabled.');
            SET @v_reason = CONCAT(@p_target_type, N' #', COALESCE(CAST(@p_target_id AS nvarchar(16)), N'?'), N' scope is inactive');
        END
        ELSE
        BEGIN
            IF @v_depts IS NULL OR ISJSON(@v_depts) <> 1 OR LEFT(@v_depts, 1) <> N'['
                SET @v_depts = N'[]';
            IF @v_caps IS NULL OR ISJSON(@v_caps) <> 1 OR LEFT(@v_caps, 1) <> N'{'
                SET @v_caps = N'{}';

            SELECT @v_depts_count = COUNT(*) FROM OPENJSON(@v_depts);

            IF @v_strict = 1 AND @v_depts_count = 0
            BEGIN
                SET @v_allowed = 0;
                SET @v_reason = N'Strict enforcement enabled with zero allowed departments';
            END

            -- N4: Unclassifiable / non-department requests to a strict department-locked agent are denied
            IF @v_allowed = 1 AND @v_req_dept IS NULL AND @p_target_type = N'Agent' AND @v_strict = 1 AND @v_depts_count < 4
            BEGIN
                SET @v_allowed = 0;
                SET @v_reason = N'Strict department-locked Agent denied unclassifiable or out-of-domain request (N4)';
            END

            IF @v_allowed = 1 AND @v_req_dept IS NOT NULL
            BEGIN
                IF NOT EXISTS (SELECT 1 FROM OPENJSON(@v_depts) WHERE [value] = @v_req_dept)
                BEGIN
                    IF @v_strict = 1
                    BEGIN
                        SET @v_allowed = 0;
                        SET @v_reason = CONCAT(N'Department "', @v_req_dept, N'" is outside strict scope for ', @p_target_type, N' #', @p_target_id);
                    END
                    ELSE
                    BEGIN
                        SET @v_cross = 0;
                        IF @v_mod IN (N'hr', N'finance', N'it', N'marketing', N'tasks', N'chat_files')
                        BEGIN
                            SET @v_json_val = CASE @v_mod
                                WHEN N'hr' THEN JSON_VALUE(@v_caps, '$.hr.crossDepartment')
                                WHEN N'finance' THEN JSON_VALUE(@v_caps, '$.finance.crossDepartment')
                                WHEN N'it' THEN JSON_VALUE(@v_caps, '$.it.crossDepartment')
                                WHEN N'marketing' THEN JSON_VALUE(@v_caps, '$.marketing.crossDepartment')
                                WHEN N'tasks' THEN JSON_VALUE(@v_caps, '$.tasks.crossDepartment')
                                WHEN N'chat_files' THEN JSON_VALUE(@v_caps, '$.chat_files.crossDepartment')
                                ELSE N'false'
                            END;
                            IF LOWER(ISNULL(@v_json_val, N'false')) IN (N'true', N'1')
                                SET @v_cross = 1;
                        END

                        IF @v_cross = 0
                        BEGIN
                            SET @v_allowed = 0;
                            SET @v_reason = CONCAT(N'Department "', @v_req_dept, N'" not in allowed scope and crossDepartment is disabled');
                        END
                    END
                END
            END

            IF @v_allowed = 1 AND @v_mod IS NOT NULL AND @v_cap IS NOT NULL
            BEGIN
                SET @v_cap_val = 0;
                IF @v_mod IN (N'hr', N'finance', N'it', N'marketing', N'tasks', N'chat_files')
                   AND @v_cap IN (N'read', N'create', N'update', N'executeTools', N'accessFiles', N'crossDepartment')
                BEGIN
                    SET @v_json_val = CASE CONCAT(@v_mod, N'.', @v_cap)
                        WHEN N'hr.read' THEN JSON_VALUE(@v_caps, '$.hr.read')
                        WHEN N'hr.create' THEN JSON_VALUE(@v_caps, '$.hr.create')
                        WHEN N'hr.update' THEN JSON_VALUE(@v_caps, '$.hr.update')
                        WHEN N'hr.executeTools' THEN JSON_VALUE(@v_caps, '$.hr.executeTools')
                        WHEN N'hr.accessFiles' THEN JSON_VALUE(@v_caps, '$.hr.accessFiles')
                        WHEN N'hr.crossDepartment' THEN JSON_VALUE(@v_caps, '$.hr.crossDepartment')
                        WHEN N'finance.read' THEN JSON_VALUE(@v_caps, '$.finance.read')
                        WHEN N'finance.create' THEN JSON_VALUE(@v_caps, '$.finance.create')
                        WHEN N'finance.update' THEN JSON_VALUE(@v_caps, '$.finance.update')
                        WHEN N'finance.executeTools' THEN JSON_VALUE(@v_caps, '$.finance.executeTools')
                        WHEN N'finance.accessFiles' THEN JSON_VALUE(@v_caps, '$.finance.accessFiles')
                        WHEN N'finance.crossDepartment' THEN JSON_VALUE(@v_caps, '$.finance.crossDepartment')
                        WHEN N'it.read' THEN JSON_VALUE(@v_caps, '$.it.read')
                        WHEN N'it.create' THEN JSON_VALUE(@v_caps, '$.it.create')
                        WHEN N'it.update' THEN JSON_VALUE(@v_caps, '$.it.update')
                        WHEN N'it.executeTools' THEN JSON_VALUE(@v_caps, '$.it.executeTools')
                        WHEN N'it.accessFiles' THEN JSON_VALUE(@v_caps, '$.it.accessFiles')
                        WHEN N'it.crossDepartment' THEN JSON_VALUE(@v_caps, '$.it.crossDepartment')
                        WHEN N'marketing.read' THEN JSON_VALUE(@v_caps, '$.marketing.read')
                        WHEN N'marketing.create' THEN JSON_VALUE(@v_caps, '$.marketing.create')
                        WHEN N'marketing.update' THEN JSON_VALUE(@v_caps, '$.marketing.update')
                        WHEN N'marketing.executeTools' THEN JSON_VALUE(@v_caps, '$.marketing.executeTools')
                        WHEN N'marketing.accessFiles' THEN JSON_VALUE(@v_caps, '$.marketing.accessFiles')
                        WHEN N'marketing.crossDepartment' THEN JSON_VALUE(@v_caps, '$.marketing.crossDepartment')
                        WHEN N'tasks.read' THEN JSON_VALUE(@v_caps, '$.tasks.read')
                        WHEN N'tasks.create' THEN JSON_VALUE(@v_caps, '$.tasks.create')
                        WHEN N'tasks.update' THEN JSON_VALUE(@v_caps, '$.tasks.update')
                        WHEN N'tasks.executeTools' THEN JSON_VALUE(@v_caps, '$.tasks.executeTools')
                        WHEN N'tasks.accessFiles' THEN JSON_VALUE(@v_caps, '$.tasks.accessFiles')
                        WHEN N'tasks.crossDepartment' THEN JSON_VALUE(@v_caps, '$.tasks.crossDepartment')
                        WHEN N'chat_files.read' THEN JSON_VALUE(@v_caps, '$.chat_files.read')
                        WHEN N'chat_files.create' THEN JSON_VALUE(@v_caps, '$.chat_files.create')
                        WHEN N'chat_files.update' THEN JSON_VALUE(@v_caps, '$.chat_files.update')
                        WHEN N'chat_files.executeTools' THEN JSON_VALUE(@v_caps, '$.chat_files.executeTools')
                        WHEN N'chat_files.accessFiles' THEN JSON_VALUE(@v_caps, '$.chat_files.accessFiles')
                        WHEN N'chat_files.crossDepartment' THEN JSON_VALUE(@v_caps, '$.chat_files.crossDepartment')
                        ELSE N'false'
                    END;
                    IF LOWER(ISNULL(@v_json_val, N'false')) IN (N'true', N'1')
                        SET @v_cap_val = 1;
                END

                IF @v_cap_val = 0
                BEGIN
                    SET @v_allowed = 0;
                    SET @v_reason = CONCAT(N'Capability ', @v_mod, N'.', @v_cap, N' is denied for ', @p_target_type, N' #', @p_target_id);
                END
                ELSE
                BEGIN
                    SET @v_reason = CONCAT(N'Allowed (', @v_mod, N'.', @v_cap, COALESCE(N' in ' + @v_req_dept, N''), N')');
                END
            END
            ELSE IF @v_allowed = 1
            BEGIN
                SET @v_reason = CONCAT(N'Allowed by configured scope', COALESCE(N' (' + @v_req_dept + N')', N''));
            END

            IF @v_allowed = 0
            BEGIN
                SET @v_blocked_msg = COALESCE(NULLIF(LTRIM(RTRIM(@v_blocked_template)), N''), N'Action blocked by Permission & Scope policy.');
            END
        END
    END
    ELSE
    BEGIN
        -- N5: Default-Deny for unconfigured Agents; Role-based baseline for unconfigured Users
        IF @p_target_type = N'Agent'
        BEGIN
            IF @v_req_dept IS NULL
               AND COALESCE(@v_mod, N'chat_files') = N'chat_files'
               AND COALESCE(@v_cap, N'read') = N'read'
            BEGIN
                SET @v_allowed = 1;
                SET @v_reason = N'Unconfigured agent chat-only read baseline';
            END
            ELSE
            BEGIN
                SET @v_allowed = 0;
                SET @v_blocked_msg = N'Security Scope Policy: This AI Agent has no configured permission scope (default-deny).';
                SET @v_reason = CONCAT(N'Default-deny for unconfigured Agent #', COALESCE(CAST(@p_target_id AS nvarchar(16)), N'?'), N' on ', COALESCE(@v_mod, N'dept'), N'.', COALESCE(@v_cap, N'access'));
            END
        END
        ELSE
        BEGIN
            SELECT TOP (1) @v_user_role = u.[Role]
            FROM [dbo].[users] u
            WHERE u.[Id] = @p_target_id AND u.[IsAgent] = 0;

            IF @v_user_role IS NULL
            BEGIN
                SET @v_allowed = 0;
                SET @v_blocked_msg = N'Security Scope Policy: User account not found or invalid.';
                SET @v_reason = CONCAT(N'Unknown human user #', COALESCE(CAST(@p_target_id AS nvarchar(16)), N'?'));
            END
            ELSE IF @v_user_role = 0
            BEGIN
                SET @v_allowed = 1;
                SET @v_reason = N'Admin user baseline scope';
            END
            ELSE
            BEGIN
                IF @v_req_dept IS NULL
                   AND (
                       (COALESCE(@v_mod, N'chat_files') = N'chat_files' AND COALESCE(@v_cap, N'read') IN (N'read', N'create', N'accessFiles'))
                       OR (@v_mod = N'tasks' AND @v_cap IN (N'read', N'create'))
                   )
                BEGIN
                    SET @v_allowed = 1;
                    SET @v_reason = CONCAT(N'Non-admin user baseline (', COALESCE(@v_mod, N'chat_files'), N'.', COALESCE(@v_cap, N'read'), N')');
                END
                ELSE
                BEGIN
                    SET @v_allowed = 0;
                    SET @v_blocked_msg = N'Security Scope Policy: Your user account is not authorized for this department or capability.';
                    SET @v_reason = CONCAT(N'Unconfigured non-admin user denied ', COALESCE(@v_req_dept + N' / ', N''), COALESCE(@v_mod, N'module'), N'.', COALESCE(@v_cap, N'action'));
                END
            END
        END
    END

    IF ISNULL(@p_dry_run, 0) = 0
    BEGIN
        INSERT INTO [dbo].[scope_audit_logs] (
            [TargetType],
            [TargetId],
            [ActorUserId],
            [AttemptedAction],
            [RequiredDepartment],
            [Outcome],
            [Reason],
            [CreatedAt]
        )
        VALUES (
            @p_target_type,
            COALESCE(@p_target_id, 0),
            @p_actor_user_id,
            LEFT(ISNULL(@p_attempted_action, N''), 200),
            @v_req_dept,
            CASE WHEN @v_allowed = 1 THEN N'Allowed' ELSE N'Blocked' END,
            @v_reason,
            SYSDATETIMEOFFSET()
        );
    END

    SELECT
        CAST(@v_allowed AS bit) AS is_allowed,
        @v_blocked_msg AS blocked_response,
        @v_reason AS reason;
END
GO

-- 3.5 Scope KPIs Summary Procedure
CREATE OR ALTER PROCEDURE [dbo].[sp_get_scope_kpis]
    @p_hours int = 24
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_hours int = CASE WHEN ISNULL(@p_hours, 24) < 1 THEN 1 ELSE ISNULL(@p_hours, 24) END;
    DECLARE @v_since datetimeoffset = DATEADD(HOUR, -@v_hours, SYSDATETIMEOFFSET());

    SELECT
        (SELECT COUNT(*) FROM [dbo].[permission_scopes] ps WHERE ps.[TargetType] = N'Agent' AND ps.[IsActive] = 1) AS scoped_agents,
        (SELECT COUNT(*) FROM [dbo].[permission_scopes] ps WHERE ps.[TargetType] = N'Agent' AND ps.[IsActive] = 1 AND ps.[StrictScopeEnforcement] = 1) AS strict_agents,
        (SELECT COUNT(*) FROM [dbo].[permission_scopes] ps WHERE ps.[TargetType] = N'Agent' AND ps.[IsActive] = 1 AND ps.[StrictScopeEnforcement] = 0) AS flexible_agents,
        (SELECT COUNT(*) FROM [dbo].[permission_scopes] ps WHERE ps.[TargetType] = N'User' AND ps.[IsActive] = 1) AS scoped_users,
        (SELECT COUNT(*) FROM [dbo].[permission_scopes] ps WHERE ps.[IsActive] = 1 AND ps.[StrictScopeEnforcement] = 1) AS strict_entities,
        (SELECT COUNT(*) FROM [dbo].[scope_audit_logs] l WHERE l.[Outcome] = N'Blocked' AND l.[CreatedAt] >= @v_since) AS blocked_recent;
END
GO

-- 3.6 Recent Scope Audit Logs Procedure
CREATE OR ALTER PROCEDURE [dbo].[sp_get_scope_audit_logs]
    @p_limit int = 50
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_lim int = ISNULL(@p_limit, 50);
    IF @v_lim < 1 SET @v_lim = 1;
    IF @v_lim > 500 SET @v_lim = 500;

    SELECT TOP (@v_lim)
        l.[Id] AS id,
        l.[TargetType] AS target_type,
        l.[TargetId] AS target_id,
        COALESCE(
            CASE WHEN l.[TargetType] = N'Agent' THEN a.[Name] ELSE tu.[DisplayName] END,
            CONCAT(l.[TargetType], N' #', CAST(l.[TargetId] AS nvarchar(16)))
        ) AS target_name,
        l.[ActorUserId] AS actor_user_id,
        COALESCE(au.[DisplayName], N'System') AS actor_name,
        l.[AttemptedAction] AS attempted_action,
        l.[RequiredDepartment] AS required_department,
        l.[Outcome] AS outcome,
        l.[Reason] AS reason,
        l.[CreatedAt] AS created_at
    FROM [dbo].[scope_audit_logs] l
    LEFT JOIN [dbo].[agents] a
        ON l.[TargetType] = N'Agent' AND a.[Id] = l.[TargetId]
    LEFT JOIN [dbo].[users] tu
        ON l.[TargetType] = N'User' AND tu.[Id] = l.[TargetId]
    LEFT JOIN [dbo].[users] au
        ON au.[Id] = l.[ActorUserId]
    ORDER BY l.[CreatedAt] DESC, l.[Id] DESC;
END
GO

-- 3.7 Valid Departments & Last-Admin Protection
CREATE OR ALTER PROCEDURE [dbo].[sp_get_valid_departments]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT d.[Name] AS dept_name
    FROM [dbo].[departments] d
    ORDER BY d.[Id];
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_count_active_admins]
    @p_exclude_user_id int = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT COUNT(*) AS admin_count
    FROM [dbo].[users] u
    LEFT JOIN [dbo].[permission_scopes] ps
        ON ps.[TargetType] = N'User' AND ps.[TargetId] = u.[Id]
    WHERE u.[IsAgent] = 0
      AND u.[Role] = 0
      AND (@p_exclude_user_id IS NULL OR u.[Id] <> @p_exclude_user_id)
      AND COALESCE(ps.[IsActive], 1) = 1
      AND (
          ps.[Id] IS NULL
          OR (ps.[StrictScopeEnforcement] = 0 AND ps.[PresetName] = N'Full Admin')
      );
END
GO

-- 3.8 Authentication Procedures
CREATE OR ALTER PROCEDURE [dbo].[sp_get_user_auth_by_email]
    @p_email nvarchar(450)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_clean nvarchar(450) = LOWER(LTRIM(RTRIM(ISNULL(@p_email, N''))));

    SELECT TOP (1)
        u.[Id] AS user_id,
        u.[Username] AS username,
        u.[DisplayName] AS display_name,
        u.[Email] AS email,
        u.[Role] AS role_int,
        u.[PasswordHash] AS password_hash
    FROM [dbo].[users] u
    WHERE u.[IsAgent] = 0
      AND (
          LOWER(LTRIM(RTRIM(u.[Email]))) = @v_clean
          OR LOWER(LTRIM(RTRIM(u.[Username]))) = @v_clean
          OR LOWER(LTRIM(RTRIM(u.[DisplayName]))) = @v_clean
      )
    ORDER BY
        CASE WHEN LOWER(LTRIM(RTRIM(u.[Email]))) = @v_clean THEN 0 ELSE 1 END,
        u.[Id];
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_get_user_role_by_id]
    @p_user_id int
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (1)
        u.[Id] AS user_id,
        u.[Role] AS role_int,
        u.[IsAgent] AS is_agent,
        u.[DisplayName] AS display_name
    FROM [dbo].[users] u
    WHERE u.[Id] = @p_user_id;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_set_user_password_hash]
    @p_user_id int,
    @p_password_hash nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[users]
    SET [PasswordHash] = @p_password_hash
    WHERE [Id] = @p_user_id
      AND [IsAgent] = 0;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_get_users_without_password_hash]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT u.[Id] AS user_id
    FROM [dbo].[users] u
    WHERE u.[IsAgent] = 0
      AND (u.[PasswordHash] IS NULL OR LTRIM(RTRIM(u.[PasswordHash])) = N'')
    ORDER BY u.[Id];
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_register_user]
    @p_username nvarchar(128),
    @p_display_name nvarchar(256),
    @p_email nvarchar(450),
    @p_password_hash nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (SELECT 1 FROM [dbo].[users] u WHERE LOWER(LTRIM(RTRIM(u.[Email]))) = LOWER(LTRIM(RTRIM(@p_email))))
    BEGIN
        SELECT CAST(-1 AS int) AS new_id;
        RETURN;
    END

    -- E2: Force Role = 2 (Developer) regardless of client input
    INSERT INTO [dbo].[users] (
        [Username],
        [DisplayName],
        [Email],
        [Status],
        [LastSeenAt],
        [Role],
        [IsAgent],
        [PasswordHash]
    )
    VALUES (
        LTRIM(RTRIM(@p_username)),
        LTRIM(RTRIM(@p_display_name)),
        LTRIM(RTRIM(@p_email)),
        0,
        SYSDATETIMEOFFSET(),
        2,
        0,
        @p_password_hash
    );

    SELECT CAST(SCOPE_IDENTITY() AS int) AS new_id;
END
GO

-- 3.9 Chat & Task Stored Procedures for StoredProcRepository
CREATE OR ALTER PROCEDURE [dbo].[sp_get_user_by_email]
    @p_email nvarchar(450)
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (1)
        u.[Id] AS id,
        u.[Username] AS username,
        u.[DisplayName] AS full_name,
        u.[Email] AS email,
        CASE u.[Role]
            WHEN 0 THEN N'Admin'
            WHEN 1 THEN N'BusinessAnalyst'
            WHEN 2 THEN N'Developer'
            WHEN 3 THEN N'Sales'
            ELSE N'Developer'
        END AS role_text,
        u.[IsAgent] AS is_agent
    FROM [dbo].[users] u
    WHERE LOWER(LTRIM(RTRIM(u.[Email]))) = LOWER(LTRIM(RTRIM(ISNULL(@p_email, N''))));
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_get_user_chats]
    @p_user_id int
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        c.[Id] AS id,
        CASE c.[Type]
            WHEN 0 THEN N'Direct'
            ELSE N'Group'
        END AS [type],
        c.[Name] AS name,
        c.[UpdatedAt] AS updated_at
    FROM [dbo].[chats] c
    INNER JOIN [dbo].[chat_members] cm ON cm.[ChatId] = c.[Id]
    WHERE cm.[UserId] = @p_user_id
    ORDER BY c.[UpdatedAt] DESC, c.[Id] DESC;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_create_chat]
    @p_chat_id int,
    @p_type nvarchar(32),
    @p_name nvarchar(max),
    @p_creator_id int,
    @p_member_ids_json nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @v_type int = CASE WHEN LOWER(@p_type) = N'direct' THEN 0 ELSE 1 END;
    DECLARE @v_now datetimeoffset = SYSDATETIMEOFFSET();
    DECLARE @v_chat_id int;

    BEGIN TRANSACTION;

    INSERT INTO [dbo].[chats] ([Type], [Name], [CreatedAt], [UpdatedAt])
    VALUES (@v_type, @p_name, @v_now, @v_now);

    SET @v_chat_id = SCOPE_IDENTITY();

    INSERT INTO [dbo].[chat_members] ([ChatId], [UserId], [Role], [JoinedAt], [IsMuted])
    VALUES (@v_chat_id, @p_creator_id, 0, @v_now, 0);

    IF ISJSON(@p_member_ids_json) = 1
    BEGIN
        INSERT INTO [dbo].[chat_members] ([ChatId], [UserId], [Role], [JoinedAt], [IsMuted])
        SELECT DISTINCT @v_chat_id, CAST([value] AS int), 2, @v_now, 0
        FROM OPENJSON(@p_member_ids_json)
        WHERE CAST([value] AS int) <> @p_creator_id;
    END

    COMMIT TRANSACTION;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_add_chat_message]
    @p_id int,
    @p_chat_id int,
    @p_sender_id int,
    @p_type nvarchar(32),
    @p_content nvarchar(max),
    @p_reply_to_id int = NULL,
    @p_forwarded_from nvarchar(max) = NULL,
    @p_sequence bigint OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @v_type int = CASE LOWER(ISNULL(@p_type, N'text'))
        WHEN N'image' THEN 1
        WHEN N'file' THEN 2
        WHEN N'system' THEN 3
        ELSE 0
    END;
    DECLARE @v_now datetimeoffset = SYSDATETIMEOFFSET();
    DECLARE @v_msg_id int;

    BEGIN TRANSACTION;

    SELECT @p_sequence = ISNULL(MAX([Sequence]), 0) + 1
    FROM [dbo].[chat_messages] WITH (UPDLOCK, HOLDLOCK)
    WHERE [ChatId] = @p_chat_id;

    INSERT INTO [dbo].[chat_messages] (
        [ChatId], [SenderId], [Type], [Content], [ReplyToMessageId], [ForwardedFrom],
        [Sequence], [Status], [IsStarred], [CreatedAt]
    )
    VALUES (
        @p_chat_id, @p_sender_id, @v_type, @p_content, @p_reply_to_id, @p_forwarded_from,
        @p_sequence, 0, 0, @v_now
    );

    SET @v_msg_id = SCOPE_IDENTITY();

    UPDATE [dbo].[chats]
    SET [LastMessageId] = @v_msg_id, [UpdatedAt] = @v_now
    WHERE [Id] = @p_chat_id;

    COMMIT TRANSACTION;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_toggle_star_message]
    @p_message_id int
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[chat_messages]
    SET [IsStarred] = CASE WHEN [IsStarred] = 1 THEN 0 ELSE 1 END
    WHERE [Id] = @p_message_id;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_delete_chat_message]
    @p_message_id int
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[chat_messages]
    SET [DeletedAt] = SYSDATETIMEOFFSET(),
        [Content] = N'[Message deleted]'
    WHERE [Id] = @p_message_id;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_clear_chat_messages]
    @p_chat_id int
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM [dbo].[chat_messages] WHERE [ChatId] = @p_chat_id;
    UPDATE [dbo].[chats] SET [LastMessageId] = NULL WHERE [Id] = @p_chat_id;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_delete_chat]
    @p_chat_id int
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM [dbo].[chats] WHERE [Id] = @p_chat_id;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_add_attachment_and_analysis]
    @p_att_id int,
    @p_analysis_id int,
    @p_message_id int,
    @p_file_name nvarchar(max),
    @p_content_type nvarchar(max),
    @p_size_bytes bigint,
    @p_storage_url nvarchar(max),
    @p_summary nvarchar(max),
    @p_detailed nvarchar(max),
    @p_key_points nvarchar(max),
    @p_actions nvarchar(max),
    @p_model nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    INSERT INTO [dbo].[attachments] (
        [MessageId], [FileName], [ContentType], [SizeBytes], [StorageUrl], [Checksum], [ScanStatus]
    )
    VALUES (
        @p_message_id, @p_file_name, @p_content_type, @p_size_bytes, @p_storage_url, N'', 1
    );

    INSERT INTO [dbo].[bob_analyses] (
        [MessageId], [Summary], [DetailedAnalysis], [KeyPoints], [Sentiment], [SuggestedActions],
        [ModelUsed], [TokensUsed], [AnalysedAt]
    )
    VALUES (
        @p_message_id, @p_summary, @p_detailed, @p_key_points, N'Neutral', @p_actions,
        @p_model, 0, SYSDATETIMEOFFSET()
    );

    COMMIT TRANSACTION;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_update_task]
    @p_id int,
    @p_status nvarchar(32) = NULL,
    @p_description nvarchar(max) = NULL,
    @p_assignee_id int = NULL
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[project_tasks]
    SET
        [Status] = CASE
            WHEN @p_status IS NULL THEN [Status]
            WHEN LOWER(@p_status) = N'open' THEN 0
            WHEN LOWER(@p_status) = N'inprogress' THEN 1
            WHEN LOWER(@p_status) = N'review' THEN 2
            WHEN LOWER(@p_status) = N'done' THEN 3
            ELSE [Status]
        END,
        [Title] = COALESCE(@p_description, [Title]),
        [AssigneeId] = COALESCE(@p_assignee_id, [AssigneeId])
    WHERE [Id] = @p_id;
END
GO

-- 3.10 AI Agents CRUD Stored Procedures
CREATE OR ALTER PROCEDURE [dbo].[sp_get_agents]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        a.[Id],
        a.[Name],
        a.[AgentType],
        a.[OwnerName],
        a.[Description],
        a.[Provider],
        a.[EndpointUrl],
        a.[IsEnabled]
    FROM [dbo].[agents] a
    ORDER BY a.[Name];
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_upsert_agent]
    @p_id int = 0,
    @p_name nvarchar(256),
    @p_agent_type nvarchar(128),
    @p_owner_name nvarchar(256),
    @p_description nvarchar(max),
    @p_provider nvarchar(128),
    @p_endpoint_url nvarchar(max),
    @p_is_enabled bit
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @id int = 0;

    IF COALESCE(@p_id, 0) <= 0
    BEGIN
        INSERT INTO [dbo].[agents] (
            [Name],
            [AgentType],
            [OwnerName],
            [Description],
            [Provider],
            [EndpointUrl],
            [IsEnabled]
        )
        VALUES (
            LTRIM(RTRIM(ISNULL(@p_name, N''))),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_agent_type)), N''), N'System Agent'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_owner_name)), N''), N'Kasun'),
            ISNULL(@p_description, N''),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_provider)), N''), N'AFISOL AI'),
            LTRIM(RTRIM(ISNULL(@p_endpoint_url, N''))),
            ISNULL(@p_is_enabled, 1)
        );

        SET @id = CAST(SCOPE_IDENTITY() AS int);
    END
    ELSE
    BEGIN
        UPDATE [dbo].[agents]
        SET
            [Name] = LTRIM(RTRIM(ISNULL(@p_name, N''))),
            [AgentType] = COALESCE(NULLIF(LTRIM(RTRIM(@p_agent_type)), N''), N'System Agent'),
            [OwnerName] = COALESCE(NULLIF(LTRIM(RTRIM(@p_owner_name)), N''), N'Kasun'),
            [Description] = ISNULL(@p_description, N''),
            [Provider] = COALESCE(NULLIF(LTRIM(RTRIM(@p_provider)), N''), N'AFISOL AI'),
            [EndpointUrl] = LTRIM(RTRIM(ISNULL(@p_endpoint_url, N''))),
            [IsEnabled] = ISNULL(@p_is_enabled, 1)
        WHERE [Id] = @p_id;

        IF @@ROWCOUNT > 0
            SET @id = @p_id;
    END

    SELECT @id AS agent_id;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_delete_agent]
    @p_id int
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM [dbo].[agents] WHERE [Id] = @p_id;
END
GO

-- 3.11 Agent Access Keys CRUD Stored Procedures
CREATE OR ALTER PROCEDURE [dbo].[sp_get_access_keys]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        k.[Id],
        k.[AgentId],
        k.[AgentName],
        k.[AgentDescription],
        k.[KeyName],
        k.[TokenPreview],
        k.[CreatedAt],
        k.[ExpiresAt],
        k.[Status]
    FROM [dbo].[agent_access_keys] k
    ORDER BY k.[Id] DESC;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_upsert_access_key]
    @p_id int = 0,
    @p_agent_id int,
    @p_agent_name nvarchar(256) = N'',
    @p_agent_description nvarchar(max) = N'',
    @p_key_name nvarchar(256),
    @p_token_preview nvarchar(256) = NULL,
    @p_secret_key nvarchar(max) = NULL,
    @p_created_at nvarchar(128) = NULL,
    @p_expires_at nvarchar(128) = N'',
    @p_status nvarchar(32) = N'Active'
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_agent_name nvarchar(256) = NULL;
    DECLARE @v_agent_desc nvarchar(max) = NULL;
    DECLARE @v_secret nvarchar(max) = NULLIF(LTRIM(RTRIM(ISNULL(@p_secret_key, N''))), N'');
    DECLARE @v_preview nvarchar(256) = NULLIF(LTRIM(RTRIM(ISNULL(@p_token_preview, N''))), N'');
    DECLARE @v_key_name nvarchar(256) = LTRIM(RTRIM(ISNULL(@p_key_name, N'')));
    DECLARE @v_created nvarchar(128) = COALESCE(NULLIF(LTRIM(RTRIM(ISNULL(@p_created_at, N''))), N''), FORMAT(GETUTCDATE(), 'MM/dd/yyyy, hh:mm tt'));
    DECLARE @v_expires nvarchar(128) = LTRIM(RTRIM(ISNULL(@p_expires_at, N'')));
    DECLARE @v_status nvarchar(32) = CASE WHEN LOWER(LTRIM(RTRIM(ISNULL(@p_status, N'')))) = N'revoked' THEN N'Revoked' ELSE N'Active' END;
    DECLARE @v_target_id int = NULL;

    SELECT TOP (1)
        @v_agent_name = a.[Name],
        @v_agent_desc = a.[Description]
    FROM [dbo].[agents] a
    WHERE a.[Id] = @p_agent_id;

    SET @v_agent_name = COALESCE(NULLIF(LTRIM(RTRIM(@v_agent_name)), N''), NULLIF(LTRIM(RTRIM(ISNULL(@p_agent_name, N''))), N''), N'AI Agent');
    SET @v_agent_desc = COALESCE(@v_agent_desc, @p_agent_description, N'');

    IF COALESCE(@p_id, 0) <= 0
    BEGIN
        INSERT INTO [dbo].[agent_access_keys] (
            [AgentId],
            [AgentName],
            [AgentDescription],
            [KeyName],
            [TokenPreview],
            [SecretKey],
            [CreatedAt],
            [ExpiresAt],
            [Status]
        )
        VALUES (
            @p_agent_id,
            @v_agent_name,
            @v_agent_desc,
            @v_key_name,
            COALESCE(@v_preview, N''),
            @v_secret,
            @v_created,
            @v_expires,
            @v_status
        );

        SET @v_target_id = CAST(SCOPE_IDENTITY() AS int);
    END
    ELSE
    BEGIN
        UPDATE [dbo].[agent_access_keys]
        SET
            [AgentId] = @p_agent_id,
            [AgentName] = @v_agent_name,
            [AgentDescription] = @v_agent_desc,
            [KeyName] = @v_key_name,
            [TokenPreview] = CASE WHEN @v_secret IS NULL THEN [TokenPreview] ELSE COALESCE(@v_preview, [TokenPreview]) END,
            [SecretKey] = CASE WHEN @v_secret IS NULL THEN [SecretKey] ELSE @v_secret END,
            [ExpiresAt] = @v_expires,
            [Status] = @v_status
        WHERE [Id] = @p_id;

        IF @@ROWCOUNT > 0
            SET @v_target_id = @p_id;
    END

    IF @v_target_id IS NOT NULL
    BEGIN
        SELECT
            k.[Id],
            k.[AgentId],
            k.[AgentName],
            k.[AgentDescription],
            k.[KeyName],
            k.[TokenPreview],
            k.[CreatedAt],
            k.[ExpiresAt],
            k.[Status]
        FROM [dbo].[agent_access_keys] k
        WHERE k.[Id] = @v_target_id;
    END
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_revoke_access_key]
    @p_id int
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[agent_access_keys]
    SET [Status] = N'Revoked'
    WHERE [Id] = @p_id;
    SELECT @@ROWCOUNT AS affected_rows;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_delete_access_key]
    @p_id int
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM [dbo].[agent_access_keys]
    WHERE [Id] = @p_id;
    SELECT @@ROWCOUNT AS affected_rows;
END
GO

-- 3.12 Tools & MCP Stored Procedures
CREATE OR ALTER PROCEDURE [dbo].[sp_get_mcp_servers]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        s.[Id],
        s.[Name],
        s.[Transport],
        s.[EndpointOrCommand],
        s.[AccessKeyId],
        COALESCE(k.[KeyName], N'None') AS [AccessKeyName],
        s.[DefaultModule],
        s.[TimeoutSeconds],
        s.[Status],
        s.[HealthStatus],
        s.[LastSyncedAt],
        s.[Description],
        s.[AllowedAgents],
        (SELECT COUNT(*) FROM [dbo].[mcp_tools] t WHERE t.[ServerId] = s.[Id]) AS [ToolCount],
        s.[CreatedAt],
        s.[UpdatedAt]
    FROM [dbo].[mcp_servers] s
    LEFT JOIN [dbo].[agent_access_keys] k ON k.[Id] = s.[AccessKeyId]
    ORDER BY s.[Id] DESC;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_upsert_mcp_server]
    @p_id int = 0,
    @p_name nvarchar(256),
    @p_transport nvarchar(64),
    @p_endpoint_or_command nvarchar(max),
    @p_access_key_id int = NULL,
    @p_default_module nvarchar(64),
    @p_timeout_seconds int = 30,
    @p_status nvarchar(64),
    @p_description nvarchar(max),
    @p_allowed_agents nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_now nvarchar(128) = CONCAT(CONVERT(nvarchar(19), GETUTCDATE(), 120), N' UTC');
    DECLARE @v_id int = NULL;
    DECLARE @v_timeout int = CASE WHEN ISNULL(@p_timeout_seconds, 30) < 5 THEN 5 WHEN ISNULL(@p_timeout_seconds, 30) > 120 THEN 120 ELSE ISNULL(@p_timeout_seconds, 30) END;
    DECLARE @v_key_id int = CASE WHEN ISNULL(@p_access_key_id, 0) > 0 THEN @p_access_key_id ELSE NULL END;

    IF COALESCE(@p_id, 0) <= 0
    BEGIN
        INSERT INTO [dbo].[mcp_servers] (
            [Name], [Transport], [EndpointOrCommand], [AccessKeyId], [DefaultModule],
            [TimeoutSeconds], [Status], [HealthStatus], [LastSyncedAt], [Description],
            [AllowedAgents], [CreatedAt], [UpdatedAt]
        )
        VALUES (
            LTRIM(RTRIM(ISNULL(@p_name, N''))),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_transport)), N''), N'Streamable HTTP'),
            LTRIM(RTRIM(ISNULL(@p_endpoint_or_command, N''))),
            @v_key_id,
            COALESCE(NULLIF(LTRIM(RTRIM(@p_default_module)), N''), N'tasks'),
            @v_timeout,
            COALESCE(NULLIF(LTRIM(RTRIM(@p_status)), N''), N'Disconnected'),
            N'Not verified',
            N'',
            ISNULL(@p_description, N''),
            ISNULL(@p_allowed_agents, N''),
            @v_now,
            @v_now
        );
        SET @v_id = CAST(SCOPE_IDENTITY() AS int);
    END
    ELSE
    BEGIN
        UPDATE [dbo].[mcp_servers]
        SET
            [Name] = LTRIM(RTRIM(ISNULL(@p_name, N''))),
            [Transport] = COALESCE(NULLIF(LTRIM(RTRIM(@p_transport)), N''), N'Streamable HTTP'),
            [EndpointOrCommand] = LTRIM(RTRIM(ISNULL(@p_endpoint_or_command, N''))),
            [AccessKeyId] = @v_key_id,
            [DefaultModule] = COALESCE(NULLIF(LTRIM(RTRIM(@p_default_module)), N''), N'tasks'),
            [TimeoutSeconds] = @v_timeout,
            [Status] = COALESCE(NULLIF(LTRIM(RTRIM(@p_status)), N''), [Status]),
            [Description] = ISNULL(@p_description, N''),
            [AllowedAgents] = ISNULL(@p_allowed_agents, N''),
            [UpdatedAt] = @v_now
        WHERE [Id] = @p_id;

        IF @@ROWCOUNT > 0
            SET @v_id = @p_id;
    END

    IF @v_id IS NOT NULL
    BEGIN
        SELECT
            s.[Id], s.[Name], s.[Transport], s.[EndpointOrCommand], s.[AccessKeyId],
            COALESCE(k.[KeyName], N'None') AS [AccessKeyName],
            s.[DefaultModule], s.[TimeoutSeconds], s.[Status], s.[HealthStatus],
            s.[LastSyncedAt], s.[Description], s.[AllowedAgents],
            (SELECT COUNT(*) FROM [dbo].[mcp_tools] t WHERE t.[ServerId] = s.[Id]) AS [ToolCount],
            s.[CreatedAt], s.[UpdatedAt]
        FROM [dbo].[mcp_servers] s
        LEFT JOIN [dbo].[agent_access_keys] k ON k.[Id] = s.[AccessKeyId]
        WHERE s.[Id] = @v_id;
    END
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_update_mcp_server_health]
    @p_id int,
    @p_status nvarchar(64),
    @p_health_status nvarchar(256),
    @p_last_synced_at nvarchar(128)
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @v_now nvarchar(128) = CONCAT(CONVERT(nvarchar(19), GETUTCDATE(), 120), N' UTC');

    UPDATE [dbo].[mcp_servers]
    SET
        [Status] = COALESCE(NULLIF(LTRIM(RTRIM(@p_status)), N''), [Status]),
        [HealthStatus] = ISNULL(@p_health_status, N''),
        [LastSyncedAt] = ISNULL(@p_last_synced_at, N''),
        [UpdatedAt] = @v_now
    WHERE [Id] = @p_id;

    SELECT @@ROWCOUNT AS affected_rows;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_delete_mcp_server]
    @p_id int
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @v_rows int = 0;

    BEGIN TRANSACTION;
    DELETE b
    FROM [dbo].[agent_tool_bindings] b
    INNER JOIN [dbo].[mcp_tools] t ON t.[Id] = b.[ToolId]
    WHERE t.[ServerId] = @p_id;

    DELETE FROM [dbo].[mcp_tools] WHERE [ServerId] = @p_id;
    DELETE FROM [dbo].[mcp_servers] WHERE [Id] = @p_id;
    SET @v_rows = @@ROWCOUNT;
    COMMIT TRANSACTION;

    SELECT @v_rows AS affected_rows;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_get_mcp_tools]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        t.[Id],
        t.[ServerId],
        t.[ToolName],
        t.[SourceType],
        COALESCE(s.[Name], t.[SourceName]) AS [SourceName],
        t.[ModuleKey],
        t.[RequiredCapability],
        t.[ApprovalPolicy],
        t.[InputSchemaJson],
        t.[Description],
        t.[IsSystemTool],
        t.[Enabled],
        COALESCE(STRING_AGG(a.[Name], N', ') WITHIN GROUP (ORDER BY a.[Name]), N'') AS [AssignedAgents],
        t.[CreatedAt],
        t.[UpdatedAt]
    FROM [dbo].[mcp_tools] t
    LEFT JOIN [dbo].[mcp_servers] s ON s.[Id] = t.[ServerId]
    LEFT JOIN [dbo].[agent_tool_bindings] b ON b.[ToolId] = t.[Id]
    LEFT JOIN [dbo].[agents] a ON a.[Id] = b.[AgentId]
    GROUP BY
        t.[Id], t.[ServerId], t.[ToolName], t.[SourceType], s.[Name], t.[SourceName],
        t.[ModuleKey], t.[RequiredCapability], t.[ApprovalPolicy], t.[InputSchemaJson],
        t.[Description], t.[IsSystemTool], t.[Enabled], t.[CreatedAt], t.[UpdatedAt]
    ORDER BY t.[IsSystemTool] DESC, t.[ToolName];
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_upsert_mcp_tool]
    @p_id int = 0,
    @p_server_id int = NULL,
    @p_tool_name nvarchar(256),
    @p_source_type nvarchar(128),
    @p_source_name nvarchar(256),
    @p_module_key nvarchar(64),
    @p_required_capability nvarchar(64),
    @p_approval_policy nvarchar(128),
    @p_input_schema_json nvarchar(max),
    @p_description nvarchar(max),
    @p_enabled bit = 1
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_now nvarchar(128) = CONCAT(CONVERT(nvarchar(19), GETUTCDATE(), 120), N' UTC');
    DECLARE @v_id int = NULL;
    DECLARE @v_server_id int = CASE WHEN ISNULL(@p_server_id, 0) > 0 THEN @p_server_id ELSE NULL END;
    DECLARE @v_server_name nvarchar(256) = NULL;
    DECLARE @v_source_name nvarchar(256);

    IF @v_server_id IS NOT NULL
        SELECT TOP (1) @v_server_name = s.[Name] FROM [dbo].[mcp_servers] s WHERE s.[Id] = @v_server_id;

    SET @v_source_name = COALESCE(NULLIF(LTRIM(RTRIM(@v_server_name)), N''), NULLIF(LTRIM(RTRIM(ISNULL(@p_source_name, N''))), N''), NULLIF(LTRIM(RTRIM(ISNULL(@p_source_type, N''))), N''), N'Custom Webhook Tool');

    IF COALESCE(@p_id, 0) <= 0
    BEGIN
        INSERT INTO [dbo].[mcp_tools] (
            [ServerId], [ToolName], [SourceType], [SourceName], [ModuleKey],
            [RequiredCapability], [ApprovalPolicy], [InputSchemaJson], [Description],
            [IsSystemTool], [Enabled], [CreatedAt], [UpdatedAt]
        )
        VALUES (
            @v_server_id,
            LTRIM(RTRIM(ISNULL(@p_tool_name, N''))),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_source_type)), N''), N'Custom Webhook Tool'),
            @v_source_name,
            COALESCE(NULLIF(LTRIM(RTRIM(@p_module_key)), N''), N'tasks'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_required_capability)), N''), N'executeTools'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_approval_policy)), N''), N'Require User Confirmation in Chat'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_input_schema_json)), N''), N'{}'),
            ISNULL(@p_description, N''),
            0,
            ISNULL(@p_enabled, 1),
            @v_now,
            @v_now
        );
        SET @v_id = CAST(SCOPE_IDENTITY() AS int);
    END
    ELSE
    BEGIN
        UPDATE [dbo].[mcp_tools]
        SET
            [ServerId] = CASE WHEN [IsSystemTool] = 1 THEN NULL ELSE @v_server_id END,
            [ToolName] = CASE WHEN [IsSystemTool] = 1 THEN [ToolName] ELSE LTRIM(RTRIM(ISNULL(@p_tool_name, N''))) END,
            [SourceType] = CASE WHEN [IsSystemTool] = 1 THEN N'Built-in ERP' ELSE COALESCE(NULLIF(LTRIM(RTRIM(@p_source_type)), N''), [SourceType]) END,
            [SourceName] = CASE WHEN [IsSystemTool] = 1 THEN N'Built-in ERP' ELSE @v_source_name END,
            [ModuleKey] = COALESCE(NULLIF(LTRIM(RTRIM(@p_module_key)), N''), [ModuleKey]),
            [RequiredCapability] = COALESCE(NULLIF(LTRIM(RTRIM(@p_required_capability)), N''), [RequiredCapability]),
            [ApprovalPolicy] = COALESCE(NULLIF(LTRIM(RTRIM(@p_approval_policy)), N''), [ApprovalPolicy]),
            [InputSchemaJson] = COALESCE(NULLIF(LTRIM(RTRIM(@p_input_schema_json)), N''), N'{}'),
            [Description] = ISNULL(@p_description, N''),
            [Enabled] = ISNULL(@p_enabled, 1),
            [UpdatedAt] = @v_now
        WHERE [Id] = @p_id;

        IF @@ROWCOUNT > 0
            SET @v_id = @p_id;
    END

    IF @v_id IS NOT NULL
    BEGIN
        SELECT
            t.[Id], t.[ServerId], t.[ToolName], t.[SourceType],
            COALESCE(s.[Name], t.[SourceName]) AS [SourceName],
            t.[ModuleKey], t.[RequiredCapability], t.[ApprovalPolicy], t.[InputSchemaJson],
            t.[Description], t.[IsSystemTool], t.[Enabled],
            COALESCE(STRING_AGG(a.[Name], N', ') WITHIN GROUP (ORDER BY a.[Name]), N'') AS [AssignedAgents],
            t.[CreatedAt], t.[UpdatedAt]
        FROM [dbo].[mcp_tools] t
        LEFT JOIN [dbo].[mcp_servers] s ON s.[Id] = t.[ServerId]
        LEFT JOIN [dbo].[agent_tool_bindings] b ON b.[ToolId] = t.[Id]
        LEFT JOIN [dbo].[agents] a ON a.[Id] = b.[AgentId]
        WHERE t.[Id] = @v_id
        GROUP BY
            t.[Id], t.[ServerId], t.[ToolName], t.[SourceType], s.[Name], t.[SourceName],
            t.[ModuleKey], t.[RequiredCapability], t.[ApprovalPolicy], t.[InputSchemaJson],
            t.[Description], t.[IsSystemTool], t.[Enabled], t.[CreatedAt], t.[UpdatedAt];
    END
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_set_tool_agent_bindings]
    @p_tool_id int,
    @p_agent_ids_csv nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;
    DELETE FROM [dbo].[agent_tool_bindings] WHERE [ToolId] = @p_tool_id;

    IF NULLIF(LTRIM(RTRIM(ISNULL(@p_agent_ids_csv, N''))), N'') IS NOT NULL
    BEGIN
        INSERT INTO [dbo].[agent_tool_bindings] ([AgentId], [ToolId])
        SELECT DISTINCT a.[Id], @p_tool_id
        FROM STRING_SPLIT(@p_agent_ids_csv, N',') s
        INNER JOIN [dbo].[agents] a
            ON TRY_CAST(LTRIM(RTRIM(s.[value])) AS int) = a.[Id];
    END
    COMMIT TRANSACTION;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_delete_mcp_tool]
    @p_id int
AS
BEGIN
    SET NOCOUNT ON;

    IF EXISTS (SELECT 1 FROM [dbo].[mcp_tools] WHERE [Id] = @p_id AND [IsSystemTool] = 1)
    BEGIN
        RAISERROR(N'Built-in ERP system tools cannot be deleted.', 16, 1);
        RETURN;
    END

    DELETE FROM [dbo].[agent_tool_bindings] WHERE [ToolId] = @p_id;
    DELETE FROM [dbo].[mcp_tools] WHERE [Id] = @p_id;
    SELECT @@ROWCOUNT AS affected_rows;
END
GO

-- 3.13 Connectors (External APIs & Application Data Sources) Stored Procedures
CREATE OR ALTER PROCEDURE [dbo].[sp_get_connector_apis]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        a.[Id],
        a.[Name],
        a.[Protocol],
        a.[BaseUrl],
        a.[AuthType],
        a.[AccessKeyId],
        COALESCE(k.[KeyName], N'None') AS [AccessKeyName],
        CAST(CASE WHEN NULLIF(LTRIM(RTRIM(ISNULL(a.[SecretCiphertext], N''))), N'') IS NOT NULL THEN 1 ELSE 0 END AS bit) AS [HasSecret],
        a.[AccessMode],
        a.[ModuleKey],
        a.[AllowedAgentsJson],
        a.[TimeoutSeconds],
        a.[HeadersJson],
        a.[Status],
        a.[HealthStatus],
        a.[Description],
        a.[CreatedAt],
        a.[UpdatedAt]
    FROM [dbo].[connector_apis] a
    LEFT JOIN [dbo].[agent_access_keys] k ON k.[Id] = a.[AccessKeyId]
    ORDER BY a.[Id] DESC;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_upsert_connector_api]
    @p_id int = 0,
    @p_name nvarchar(256),
    @p_protocol nvarchar(64),
    @p_base_url nvarchar(max),
    @p_auth_type nvarchar(64),
    @p_access_key_id int = NULL,
    @p_secret_ciphertext nvarchar(max) = NULL,
    @p_access_mode nvarchar(64),
    @p_module_key nvarchar(64),
    @p_allowed_agents_json nvarchar(max),
    @p_timeout_seconds int = 30,
    @p_headers_json nvarchar(max),
    @p_status nvarchar(64),
    @p_description nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_now nvarchar(128) = CONCAT(CONVERT(nvarchar(19), GETUTCDATE(), 120), N' UTC');
    DECLARE @v_id int = NULL;
    DECLARE @v_secret nvarchar(max) = NULLIF(LTRIM(RTRIM(ISNULL(@p_secret_ciphertext, N''))), N'');
    DECLARE @v_key_id int = CASE WHEN ISNULL(@p_access_key_id, 0) > 0 THEN @p_access_key_id ELSE NULL END;
    DECLARE @v_timeout int = CASE WHEN ISNULL(@p_timeout_seconds, 30) < 5 THEN 5 WHEN ISNULL(@p_timeout_seconds, 30) > 120 THEN 120 ELSE ISNULL(@p_timeout_seconds, 30) END;

    IF COALESCE(@p_id, 0) <= 0
    BEGIN
        INSERT INTO [dbo].[connector_apis] (
            [Name], [Protocol], [BaseUrl], [AuthType], [AccessKeyId], [SecretCiphertext],
            [AccessMode], [ModuleKey], [AllowedAgentsJson], [TimeoutSeconds], [HeadersJson],
            [Status], [HealthStatus], [Description], [CreatedAt], [UpdatedAt]
        )
        VALUES (
            LTRIM(RTRIM(ISNULL(@p_name, N''))),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_protocol)), N''), N'REST JSON'),
            LTRIM(RTRIM(ISNULL(@p_base_url, N''))),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_auth_type)), N''), N'None'),
            @v_key_id,
            @v_secret,
            COALESCE(NULLIF(LTRIM(RTRIM(@p_access_mode)), N''), N'Read-Only GET'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_module_key)), N''), N'tasks'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_allowed_agents_json)), N''), N'[]'),
            @v_timeout,
            COALESCE(NULLIF(LTRIM(RTRIM(@p_headers_json)), N''), N'{}'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_status)), N''), N'Healthy'),
            N'Not verified',
            ISNULL(@p_description, N''),
            @v_now,
            @v_now
        );
        SET @v_id = CAST(SCOPE_IDENTITY() AS int);
    END
    ELSE
    BEGIN
        UPDATE [dbo].[connector_apis]
        SET
            [Name] = LTRIM(RTRIM(ISNULL(@p_name, N''))),
            [Protocol] = COALESCE(NULLIF(LTRIM(RTRIM(@p_protocol)), N''), N'REST JSON'),
            [BaseUrl] = LTRIM(RTRIM(ISNULL(@p_base_url, N''))),
            [AuthType] = COALESCE(NULLIF(LTRIM(RTRIM(@p_auth_type)), N''), N'None'),
            [AccessKeyId] = @v_key_id,
            [SecretCiphertext] = CASE WHEN @v_secret IS NULL THEN [SecretCiphertext] ELSE @v_secret END,
            [AccessMode] = COALESCE(NULLIF(LTRIM(RTRIM(@p_access_mode)), N''), N'Read-Only GET'),
            [ModuleKey] = COALESCE(NULLIF(LTRIM(RTRIM(@p_module_key)), N''), N'tasks'),
            [AllowedAgentsJson] = COALESCE(NULLIF(LTRIM(RTRIM(@p_allowed_agents_json)), N''), N'[]'),
            [TimeoutSeconds] = @v_timeout,
            [HeadersJson] = COALESCE(NULLIF(LTRIM(RTRIM(@p_headers_json)), N''), N'{}'),
            [Status] = COALESCE(NULLIF(LTRIM(RTRIM(@p_status)), N''), [Status]),
            [Description] = ISNULL(@p_description, N''),
            [UpdatedAt] = @v_now
        WHERE [Id] = @p_id;

        IF @@ROWCOUNT > 0
            SET @v_id = @p_id;
    END

    IF @v_id IS NOT NULL
    BEGIN
        SELECT
            a.[Id], a.[Name], a.[Protocol], a.[BaseUrl], a.[AuthType], a.[AccessKeyId],
            COALESCE(k.[KeyName], N'None') AS [AccessKeyName],
            CAST(CASE WHEN NULLIF(LTRIM(RTRIM(ISNULL(a.[SecretCiphertext], N''))), N'') IS NOT NULL THEN 1 ELSE 0 END AS bit) AS [HasSecret],
            a.[AccessMode], a.[ModuleKey], a.[AllowedAgentsJson], a.[TimeoutSeconds], a.[HeadersJson],
            a.[Status], a.[HealthStatus], a.[Description], a.[CreatedAt], a.[UpdatedAt]
        FROM [dbo].[connector_apis] a
        LEFT JOIN [dbo].[agent_access_keys] k ON k.[Id] = a.[AccessKeyId]
        WHERE a.[Id] = @v_id;
    END
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_update_connector_api_health]
    @p_id int,
    @p_status nvarchar(64),
    @p_health_status nvarchar(256)
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE [dbo].[connector_apis]
    SET
        [Status] = COALESCE(NULLIF(LTRIM(RTRIM(@p_status)), N''), [Status]),
        [HealthStatus] = ISNULL(@p_health_status, N''),
        [UpdatedAt] = CONCAT(CONVERT(nvarchar(19), GETUTCDATE(), 120), N' UTC')
    WHERE [Id] = @p_id;
    SELECT @@ROWCOUNT AS affected_rows;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_get_connector_api_secret]
    @p_id int
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (1) a.[SecretCiphertext]
    FROM [dbo].[connector_apis] a
    WHERE a.[Id] = @p_id;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_delete_connector_api]
    @p_id int
AS
BEGIN
    SET NOCOUNT ON;
    DELETE FROM [dbo].[connector_apis] WHERE [Id] = @p_id;
    SELECT @@ROWCOUNT AS affected_rows;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_get_connector_data_sources]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        d.[Id], d.[Name], d.[Mode], d.[ModuleKey], d.[Status],
        d.[SourceEngine], d.[SourceHost], d.[SourcePort], d.[SourceDatabase], d.[SourceUsername],
        CAST(CASE WHEN NULLIF(LTRIM(RTRIM(ISNULL(d.[SourcePasswordCiphertext], N''))), N'') IS NOT NULL THEN 1 ELSE 0 END AS bit) AS [HasSourcePassword],
        d.[SslMode], d.[AllowedAgentsJson],
        d.[TargetDestination], d.[TargetEngine], d.[TargetHost], d.[TargetPort], d.[TargetDatabase], d.[TargetUsername],
        CAST(CASE WHEN NULLIF(LTRIM(RTRIM(ISNULL(d.[TargetPasswordCiphertext], N''))), N'') IS NOT NULL THEN 1 ELSE 0 END AS bit) AS [HasTargetPassword],
        d.[SyncMode], d.[Schedule], d.[LastSyncStatus], d.[RowsSynced], d.[CreatedAt], d.[UpdatedAt]
    FROM [dbo].[connector_data_sources] d
    ORDER BY d.[Id] DESC;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_upsert_connector_data_source]
    @p_id int = 0,
    @p_name nvarchar(256),
    @p_mode nvarchar(64),
    @p_module_key nvarchar(64),
    @p_status nvarchar(64),
    @p_source_engine nvarchar(64),
    @p_source_host nvarchar(256),
    @p_source_port int = 5432,
    @p_source_database nvarchar(256),
    @p_source_username nvarchar(256),
    @p_source_password_ciphertext nvarchar(max) = NULL,
    @p_ssl_mode nvarchar(32),
    @p_allowed_agents_json nvarchar(max),
    @p_target_destination nvarchar(64),
    @p_target_engine nvarchar(64),
    @p_target_host nvarchar(256),
    @p_target_port int = 1433,
    @p_target_database nvarchar(256),
    @p_target_username nvarchar(256),
    @p_target_password_ciphertext nvarchar(max) = NULL,
    @p_sync_mode nvarchar(64),
    @p_schedule nvarchar(64)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_now nvarchar(128) = CONCAT(CONVERT(nvarchar(19), GETUTCDATE(), 120), N' UTC');
    DECLARE @v_id int = NULL;
    DECLARE @v_src_pwd nvarchar(max) = NULLIF(LTRIM(RTRIM(ISNULL(@p_source_password_ciphertext, N''))), N'');
    DECLARE @v_tgt_pwd nvarchar(max) = NULLIF(LTRIM(RTRIM(ISNULL(@p_target_password_ciphertext, N''))), N'');

    IF COALESCE(@p_id, 0) <= 0
    BEGIN
        INSERT INTO [dbo].[connector_data_sources] (
            [Name], [Mode], [ModuleKey], [Status], [SourceEngine], [SourceHost], [SourcePort],
            [SourceDatabase], [SourceUsername], [SourcePasswordCiphertext], [SslMode],
            [AllowedAgentsJson], [TargetDestination], [TargetEngine], [TargetHost], [TargetPort],
            [TargetDatabase], [TargetUsername], [TargetPasswordCiphertext], [SyncMode], [Schedule],
            [LastSyncStatus], [RowsSynced], [CreatedAt], [UpdatedAt]
        )
        VALUES (
            LTRIM(RTRIM(ISNULL(@p_name, N''))),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_mode)), N''), N'DB-to-DB Sync'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_module_key)), N''), N'finance'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_status)), N''), N'Healthy'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_source_engine)), N''), N'PostgreSQL'),
            LTRIM(RTRIM(ISNULL(@p_source_host, N''))),
            ISNULL(@p_source_port, 5432),
            LTRIM(RTRIM(ISNULL(@p_source_database, N''))),
            LTRIM(RTRIM(ISNULL(@p_source_username, N''))),
            @v_src_pwd,
            COALESCE(NULLIF(LTRIM(RTRIM(@p_ssl_mode)), N''), N'Require'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_allowed_agents_json)), N''), N'[]'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_target_destination)), N''), N'AFISOL Hive DB'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_target_engine)), N''), N'PostgreSQL'),
            LTRIM(RTRIM(ISNULL(@p_target_host, N''))),
            ISNULL(@p_target_port, 1433),
            LTRIM(RTRIM(ISNULL(@p_target_database, N''))),
            LTRIM(RTRIM(ISNULL(@p_target_username, N''))),
            @v_tgt_pwd,
            COALESCE(NULLIF(LTRIM(RTRIM(@p_sync_mode)), N''), N'Incremental Watermark'),
            COALESCE(NULLIF(LTRIM(RTRIM(@p_schedule)), N''), N'Manual'),
            N'Never synced',
            0,
            @v_now,
            @v_now
        );
        SET @v_id = CAST(SCOPE_IDENTITY() AS int);
    END
    ELSE
    BEGIN
        UPDATE [dbo].[connector_data_sources]
        SET
            [Name] = LTRIM(RTRIM(ISNULL(@p_name, N''))),
            [Mode] = COALESCE(NULLIF(LTRIM(RTRIM(@p_mode)), N''), N'DB-to-DB Sync'),
            [ModuleKey] = COALESCE(NULLIF(LTRIM(RTRIM(@p_module_key)), N''), N'finance'),
            [Status] = COALESCE(NULLIF(LTRIM(RTRIM(@p_status)), N''), [Status]),
            [SourceEngine] = COALESCE(NULLIF(LTRIM(RTRIM(@p_source_engine)), N''), N'PostgreSQL'),
            [SourceHost] = LTRIM(RTRIM(ISNULL(@p_source_host, N''))),
            [SourcePort] = ISNULL(@p_source_port, 5432),
            [SourceDatabase] = LTRIM(RTRIM(ISNULL(@p_source_database, N''))),
            [SourceUsername] = LTRIM(RTRIM(ISNULL(@p_source_username, N''))),
            [SourcePasswordCiphertext] = CASE WHEN @v_src_pwd IS NULL THEN [SourcePasswordCiphertext] ELSE @v_src_pwd END,
            [SslMode] = COALESCE(NULLIF(LTRIM(RTRIM(@p_ssl_mode)), N''), N'Require'),
            [AllowedAgentsJson] = COALESCE(NULLIF(LTRIM(RTRIM(@p_allowed_agents_json)), N''), N'[]'),
            [TargetDestination] = COALESCE(NULLIF(LTRIM(RTRIM(@p_target_destination)), N''), N'AFISOL Hive DB'),
            [TargetEngine] = COALESCE(NULLIF(LTRIM(RTRIM(@p_target_engine)), N''), N'PostgreSQL'),
            [TargetHost] = LTRIM(RTRIM(ISNULL(@p_target_host, N''))),
            [TargetPort] = ISNULL(@p_target_port, 1433),
            [TargetDatabase] = LTRIM(RTRIM(ISNULL(@p_target_database, N''))),
            [TargetUsername] = LTRIM(RTRIM(ISNULL(@p_target_username, N''))),
            [TargetPasswordCiphertext] = CASE WHEN @v_tgt_pwd IS NULL THEN [TargetPasswordCiphertext] ELSE @v_tgt_pwd END,
            [SyncMode] = COALESCE(NULLIF(LTRIM(RTRIM(@p_sync_mode)), N''), N'Incremental Watermark'),
            [Schedule] = COALESCE(NULLIF(LTRIM(RTRIM(@p_schedule)), N''), N'Manual'),
            [UpdatedAt] = @v_now
        WHERE [Id] = @p_id;

        IF @@ROWCOUNT > 0
            SET @v_id = @p_id;
    END

    IF @v_id IS NOT NULL
    BEGIN
        SELECT
            d.[Id], d.[Name], d.[Mode], d.[ModuleKey], d.[Status],
            d.[SourceEngine], d.[SourceHost], d.[SourcePort], d.[SourceDatabase], d.[SourceUsername],
            CAST(CASE WHEN NULLIF(LTRIM(RTRIM(ISNULL(d.[SourcePasswordCiphertext], N''))), N'') IS NOT NULL THEN 1 ELSE 0 END AS bit) AS [HasSourcePassword],
            d.[SslMode], d.[AllowedAgentsJson],
            d.[TargetDestination], d.[TargetEngine], d.[TargetHost], d.[TargetPort], d.[TargetDatabase], d.[TargetUsername],
            CAST(CASE WHEN NULLIF(LTRIM(RTRIM(ISNULL(d.[TargetPasswordCiphertext], N''))), N'') IS NOT NULL THEN 1 ELSE 0 END AS bit) AS [HasTargetPassword],
            d.[SyncMode], d.[Schedule], d.[LastSyncStatus], d.[RowsSynced], d.[CreatedAt], d.[UpdatedAt]
        FROM [dbo].[connector_data_sources] d
        WHERE d.[Id] = @v_id;
    END
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_get_connector_table_mappings]
    @p_data_source_id int
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Id], [DataSourceId], [SourceTable], [WatermarkColumn], [TargetTable], [Enabled]
    FROM [dbo].[connector_table_mappings]
    WHERE [DataSourceId] = @p_data_source_id
    ORDER BY [Id];
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_set_connector_table_mappings]
    @p_data_source_id int,
    @p_mappings_json nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @v_json nvarchar(max) = COALESCE(NULLIF(LTRIM(RTRIM(ISNULL(@p_mappings_json, N''))), N''), N'[]');

    BEGIN TRANSACTION;
    DELETE FROM [dbo].[connector_table_mappings] WHERE [DataSourceId] = @p_data_source_id;

    IF ISJSON(@v_json) = 1
    BEGIN
        INSERT INTO [dbo].[connector_table_mappings] ([DataSourceId], [SourceTable], [WatermarkColumn], [TargetTable], [Enabled])
        SELECT
            @p_data_source_id,
            LTRIM(RTRIM(ISNULL(x.[SourceTable], N''))),
            COALESCE(NULLIF(LTRIM(RTRIM(ISNULL(x.[WatermarkColumn], N''))), N''), N'id'),
            LTRIM(RTRIM(ISNULL(x.[TargetTable], N''))),
            ISNULL(x.[Enabled], 1)
        FROM OPENJSON(@v_json) WITH (
            [SourceTable] nvarchar(256) '$.SourceTable',
            [WatermarkColumn] nvarchar(256) '$.WatermarkColumn',
            [TargetTable] nvarchar(256) '$.TargetTable',
            [Enabled] bit '$.Enabled'
        ) x
        WHERE LTRIM(RTRIM(ISNULL(x.[SourceTable], N''))) <> N''
          AND LTRIM(RTRIM(ISNULL(x.[TargetTable], N''))) <> N'';
    END
    COMMIT TRANSACTION;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_update_connector_ds_sync_status]
    @p_id int,
    @p_status nvarchar(64),
    @p_last_sync_status nvarchar(256),
    @p_rows_synced bigint,
    @p_started_at nvarchar(128),
    @p_completed_at nvarchar(128),
    @p_log_status nvarchar(64),
    @p_log_message nvarchar(max)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @v_now nvarchar(128) = COALESCE(NULLIF(LTRIM(RTRIM(ISNULL(@p_completed_at, N''))), N''), CONCAT(CONVERT(nvarchar(19), GETUTCDATE(), 120), N' UTC'));
    DECLARE @v_rows int = 0;

    BEGIN TRANSACTION;
    UPDATE [dbo].[connector_data_sources]
    SET
        [Status] = COALESCE(NULLIF(LTRIM(RTRIM(@p_status)), N''), [Status]),
        [LastSyncStatus] = ISNULL(@p_last_sync_status, N''),
        [RowsSynced] = [RowsSynced] + CASE WHEN ISNULL(@p_rows_synced, 0) > 0 THEN @p_rows_synced ELSE 0 END,
        [UpdatedAt] = @v_now
    WHERE [Id] = @p_id;

    SET @v_rows = @@ROWCOUNT;

    IF @v_rows > 0
    BEGIN
        INSERT INTO [dbo].[connector_sync_logs] ([DataSourceId], [StartedAt], [CompletedAt], [RowsSynced], [Status], [Message])
        VALUES (@p_id, ISNULL(@p_started_at, N''), @v_now, CASE WHEN ISNULL(@p_rows_synced, 0) > 0 THEN @p_rows_synced ELSE 0 END, ISNULL(@p_log_status, N'Success'), ISNULL(@p_log_message, N''));
    END
    COMMIT TRANSACTION;

    SELECT @v_rows AS affected_rows;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_get_connector_sync_logs]
    @p_data_source_id int
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (20) [Id], [DataSourceId], [StartedAt], [CompletedAt], [RowsSynced], [Status], [Message]
    FROM [dbo].[connector_sync_logs]
    WHERE [DataSourceId] = @p_data_source_id
    ORDER BY [Id] DESC;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_get_connector_ds_secrets]
    @p_id int
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (1) [SourcePasswordCiphertext], [TargetPasswordCiphertext]
    FROM [dbo].[connector_data_sources]
    WHERE [Id] = @p_id;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_delete_connector_data_source]
    @p_id int
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @v_rows int = 0;

    BEGIN TRANSACTION;
    DELETE FROM [dbo].[connector_table_mappings] WHERE [DataSourceId] = @p_id;
    DELETE FROM [dbo].[connector_sync_logs] WHERE [DataSourceId] = @p_id;
    DELETE FROM [dbo].[connector_data_sources] WHERE [Id] = @p_id;
    SET @v_rows = @@ROWCOUNT;
    COMMIT TRANSACTION;

    SELECT @v_rows AS affected_rows;
END
GO

-- 3.14 MCP Runtime Secret Lookup & Tool Sync Stored Procedures
CREATE OR ALTER PROCEDURE [dbo].[sp_get_access_key_secret]
    @p_id int
AS
BEGIN
    SET NOCOUNT ON;
    SELECT TOP (1)
        k.[Id],
        k.[AgentId],
        k.[SecretKey],
        k.[ExpiresAt],
        k.[Status]
    FROM [dbo].[agent_access_keys] k
    WHERE k.[Id] = @p_id;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_get_active_access_key_secrets]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT
        k.[Id],
        k.[AgentId],
        k.[AgentName],
        k.[SecretKey],
        k.[ExpiresAt],
        k.[Status]
    FROM [dbo].[agent_access_keys] k
    WHERE k.[Status] = N'Active'
      AND NULLIF(LTRIM(RTRIM(ISNULL(k.[SecretKey], N''))), N'') IS NOT NULL
    ORDER BY k.[Id] DESC;
END
GO

CREATE OR ALTER PROCEDURE [dbo].[sp_upsert_mcp_tool_from_sync]
    @p_server_id int,
    @p_source_name nvarchar(256) = N'',
    @p_tool_name nvarchar(256),
    @p_description nvarchar(max) = N'',
    @p_input_schema_json nvarchar(max) = N'{}',
    @p_default_module nvarchar(64) = N'tasks',
    @p_allowed_agents_csv nvarchar(max) = N''
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @v_now nvarchar(128) = CONCAT(CONVERT(nvarchar(19), GETUTCDATE(), 120), N' UTC');
    DECLARE @v_id int = NULL;
    DECLARE @v_tool_name nvarchar(256) = LTRIM(RTRIM(ISNULL(@p_tool_name, N'')));
    DECLARE @v_server_name nvarchar(256) = NULL;
    DECLARE @v_source_name nvarchar(256);
    DECLARE @v_schema nvarchar(max) = COALESCE(NULLIF(LTRIM(RTRIM(ISNULL(@p_input_schema_json, N''))), N''), N'{}');
    DECLARE @v_module nvarchar(64) = COALESCE(NULLIF(LTRIM(RTRIM(ISNULL(@p_default_module, N''))), N''), N'tasks');

    IF ISNULL(@p_server_id, 0) <= 0 OR @v_tool_name = N''
        RETURN;

    SELECT TOP (1) @v_server_name = s.[Name] FROM [dbo].[mcp_servers] s WHERE s.[Id] = @p_server_id;
    SET @v_source_name = COALESCE(NULLIF(LTRIM(RTRIM(@v_server_name)), N''), NULLIF(LTRIM(RTRIM(ISNULL(@p_source_name, N''))), N''), N'MCP Server');

    SELECT TOP (1) @v_id = t.[Id]
    FROM [dbo].[mcp_tools] t
    WHERE t.[ServerId] = @p_server_id
      AND LOWER(t.[ToolName]) = LOWER(@v_tool_name);

    BEGIN TRANSACTION;
    IF @v_id IS NOT NULL
    BEGIN
        UPDATE [dbo].[mcp_tools]
        SET
            [Description] = ISNULL(@p_description, N''),
            [InputSchemaJson] = @v_schema,
            [SourceName] = @v_source_name,
            [UpdatedAt] = @v_now
        WHERE [Id] = @v_id;
    END
    ELSE
    BEGIN
        INSERT INTO [dbo].[mcp_tools] (
            [ServerId], [ToolName], [SourceType], [SourceName], [ModuleKey],
            [RequiredCapability], [ApprovalPolicy], [InputSchemaJson], [Description],
            [IsSystemTool], [Enabled], [CreatedAt], [UpdatedAt]
        )
        VALUES (
            @p_server_id,
            @v_tool_name,
            N'MCP Server',
            @v_source_name,
            @v_module,
            N'executeTools',
            N'Require User Confirmation in Chat',
            @v_schema,
            ISNULL(@p_description, N''),
            0,
            1,
            @v_now,
            @v_now
        );
        SET @v_id = CAST(SCOPE_IDENTITY() AS int);

        IF @v_id IS NOT NULL AND NULLIF(LTRIM(RTRIM(ISNULL(@p_allowed_agents_csv, N''))), N'') IS NOT NULL
        BEGIN
            INSERT INTO [dbo].[agent_tool_bindings] ([AgentId], [ToolId])
            SELECT DISTINCT a.[Id], @v_id
            FROM STRING_SPLIT(@p_allowed_agents_csv, N',') sp
            INNER JOIN [dbo].[agents] a
                ON LOWER(LTRIM(RTRIM(a.[Name]))) = LOWER(LTRIM(RTRIM(sp.[value])))
            WHERE LTRIM(RTRIM(sp.[value])) <> N''
              AND NOT EXISTS (
                  SELECT 1 FROM [dbo].[agent_tool_bindings] b
                  WHERE b.[AgentId] = a.[Id] AND b.[ToolId] = @v_id
              );
        END
    END
    COMMIT TRANSACTION;

    IF @v_id IS NOT NULL
    BEGIN
        SELECT
            t.[Id], t.[ServerId], t.[ToolName], t.[SourceType],
            COALESCE(s.[Name], t.[SourceName]) AS [SourceName],
            t.[ModuleKey], t.[RequiredCapability], t.[ApprovalPolicy], t.[InputSchemaJson],
            t.[Description], t.[IsSystemTool], t.[Enabled],
            COALESCE(STRING_AGG(a.[Name], N', ') WITHIN GROUP (ORDER BY a.[Name]), N'') AS [AssignedAgents],
            t.[CreatedAt], t.[UpdatedAt]
        FROM [dbo].[mcp_tools] t
        LEFT JOIN [dbo].[mcp_servers] s ON s.[Id] = t.[ServerId]
        LEFT JOIN [dbo].[agent_tool_bindings] b ON b.[ToolId] = t.[Id]
        LEFT JOIN [dbo].[agents] a ON a.[Id] = b.[AgentId]
        WHERE t.[Id] = @v_id
        GROUP BY
            t.[Id], t.[ServerId], t.[ToolName], t.[SourceType], s.[Name], t.[SourceName],
            t.[ModuleKey], t.[RequiredCapability], t.[ApprovalPolicy], t.[InputSchemaJson],
            t.[Description], t.[IsSystemTool], t.[Enabled], t.[CreatedAt], t.[UpdatedAt];
    END
END
GO

-- =========================================================================================
-- 4. Seed Reference Data (Departments, Users, Agents, Chats, Tasks, Permission Scopes)
-- =========================================================================================
BEGIN
    SET NOCOUNT ON;

    DECLARE @v_now datetimeoffset = SYSDATETIMEOFFSET();
    DECLARE @v_caps_hr nvarchar(max) = N'{"hr":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":false},"finance":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"it":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"marketing":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"tasks":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":false},"chat_files":{"read":true,"create":true,"update":false,"executeTools":true,"accessFiles":true,"crossDepartment":false}}';
    DECLARE @v_caps_fin nvarchar(max) = N'{"hr":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"finance":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":false},"it":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"marketing":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"tasks":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":false},"chat_files":{"read":true,"create":true,"update":false,"executeTools":true,"accessFiles":true,"crossDepartment":false}}';
    DECLARE @v_caps_it nvarchar(max) = N'{"hr":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"finance":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"it":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":false},"marketing":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"tasks":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":false},"chat_files":{"read":true,"create":true,"update":false,"executeTools":true,"accessFiles":true,"crossDepartment":false}}';
    DECLARE @v_caps_it_hr nvarchar(max) = N'{"hr":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":false},"finance":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"it":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":false},"marketing":{"read":false,"create":false,"update":false,"executeTools":false,"accessFiles":false,"crossDepartment":false},"tasks":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":false},"chat_files":{"read":true,"create":true,"update":false,"executeTools":true,"accessFiles":true,"crossDepartment":false}}';
    DECLARE @v_caps_admin nvarchar(max) = N'{"hr":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true},"finance":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true},"it":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true},"marketing":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true},"tasks":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true},"chat_files":{"read":true,"create":true,"update":true,"executeTools":true,"accessFiles":true,"crossDepartment":true}}';

    -- Canonical Departments
    INSERT INTO [dbo].[departments] ([Name], [CreatedAt])
    SELECT d.[Name], @v_now
    FROM (VALUES
        (N'HR Department'),
        (N'Finance Department'),
        (N'IT Department'),
        (N'Marketing Department')
    ) AS d([Name])
    WHERE NOT EXISTS (SELECT 1 FROM [dbo].[departments] x WHERE x.[Name] = d.[Name]);

    -- Seed Agent Chat Users (BOB, Gemini, Dos, Nish, Luna, HR Agent, Finance Agent)
    IF NOT EXISTS (SELECT 1 FROM [dbo].[users] WHERE [Email] = N'bob@afisol.internal')
        INSERT INTO [dbo].[users] ([Username], [DisplayName], [Email], [Status], [LastSeenAt], [Role], [IsAgent], [AgentKind])
        VALUES (N'bob', N'BOB', N'bob@afisol.internal', 0, @v_now, 2, 1, 0);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[users] WHERE [Email] = N'gemini@afisol.internal')
        INSERT INTO [dbo].[users] ([Username], [DisplayName], [Email], [Status], [LastSeenAt], [Role], [IsAgent], [AgentKind])
        VALUES (N'gemini', N'Gemini', N'gemini@afisol.internal', 0, @v_now, 2, 1, 4);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[users] WHERE [Email] = N'dos@afisol.internal')
        INSERT INTO [dbo].[users] ([Username], [DisplayName], [Email], [Status], [LastSeenAt], [Role], [IsAgent], [AgentKind])
        VALUES (N'dos', N'Dos', N'dos@afisol.internal', 0, @v_now, 2, 1, 0);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[users] WHERE [Email] = N'nish@afisol.internal')
        INSERT INTO [dbo].[users] ([Username], [DisplayName], [Email], [Status], [LastSeenAt], [Role], [IsAgent], [AgentKind])
        VALUES (N'nish', N'Nish', N'nish@afisol.internal', 0, @v_now, 2, 1, 0);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[users] WHERE [Email] = N'luna@afisol.internal')
        INSERT INTO [dbo].[users] ([Username], [DisplayName], [Email], [Status], [LastSeenAt], [Role], [IsAgent], [AgentKind])
        VALUES (N'luna', N'Luna', N'luna@afisol.internal', 0, @v_now, 2, 1, 0);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[users] WHERE [Email] = N'hr.agent@afisol.internal')
        INSERT INTO [dbo].[users] ([Username], [DisplayName], [Email], [Status], [LastSeenAt], [Role], [IsAgent], [AgentKind])
        VALUES (N'hr_agent', N'HR Agent', N'hr.agent@afisol.internal', 0, @v_now, 2, 1, 0);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[users] WHERE [Email] = N'finance.agent@afisol.internal')
        INSERT INTO [dbo].[users] ([Username], [DisplayName], [Email], [Status], [LastSeenAt], [Role], [IsAgent], [AgentKind])
        VALUES (N'finance_agent', N'Finance Agent', N'finance.agent@afisol.internal', 0, @v_now, 2, 1, 0);

    -- Seed Human Users
    IF NOT EXISTS (SELECT 1 FROM [dbo].[users] WHERE [IsAgent] = 0)
    BEGIN
        INSERT INTO [dbo].[users] ([Username], [DisplayName], [Email], [Status], [LastSeenAt], [Role], [IsAgent])
        VALUES
            (N'lasitha', N'Lasitha', N'lasitha@hiveo.com', 0, @v_now, 0, 0),
            (N'kasun', N'Kasun', N'kasun@hiveo.com', 0, @v_now, 0, 0),
            (N'sameera', N'Sameera', N'sameera@hiveo.com', 0, @v_now, 2, 0),
            (N'geethal', N'Geethal', N'geethal@hiveo.com', 0, @v_now, 2, 0),
            (N'danushka', N'Danushka', N'danushka@hiveo.com', 0, @v_now, 1, 0),
            (N'nimesh', N'Nimesh', N'nimesh@hiveo.com', 1, @v_now, 3, 0);
    END

    -- Seed Agent Definitions
    IF NOT EXISTS (SELECT 1 FROM [dbo].[agents] WHERE LOWER([Name]) = N'bob')
        INSERT INTO [dbo].[agents] ([Name], [AgentType], [OwnerName], [Description], [Provider], [EndpointUrl], [IsEnabled])
        VALUES (N'BOB', N'System Agent', N'Kasun', N'Create/update/query tasks and analyse attached images & documents in chat.', N'AFISOL AI', N'https://api.afisol.internal/agents/bob', 1);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[agents] WHERE LOWER([Name]) = N'gemini')
        INSERT INTO [dbo].[agents] ([Name], [AgentType], [OwnerName], [Description], [Provider], [EndpointUrl], [IsEnabled])
        VALUES (N'Gemini', N'External AI Agent', N'Kasun', N'Google Gemini multimodal AI chat agent for Q&A, images, PDFs, and tasks.', N'Google Gemini', N'https://generativelanguage.googleapis.com/v1beta/models/gemini-flash-lite-latest:generateContent', 1);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[agents] WHERE LOWER([Name]) = N'hr agent')
        INSERT INTO [dbo].[agents] ([Name], [AgentType], [OwnerName], [Description], [Provider], [EndpointUrl], [IsEnabled])
        VALUES (N'HR Agent', N'System Agent', N'Admin', N'HR Department specialist for leave, onboarding, and employee workflows.', N'AFISOL AI', N'https://api.afisol.internal/agents/hr', 1);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[agents] WHERE LOWER([Name]) = N'finance agent')
        INSERT INTO [dbo].[agents] ([Name], [AgentType], [OwnerName], [Description], [Provider], [EndpointUrl], [IsEnabled])
        VALUES (N'Finance Agent', N'System Agent', N'Admin', N'Finance Department specialist for invoices, budgets, expenses, and accounting.', N'AFISOL AI', N'https://api.afisol.internal/agents/finance', 1);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[agents] WHERE LOWER([Name]) = N'business analyst agent')
        INSERT INTO [dbo].[agents] ([Name], [AgentType], [OwnerName], [Description], [Provider], [EndpointUrl], [IsEnabled])
        VALUES (N'Business Analyst Agent', N'System Agent', N'Kasun', N'Break down requirements into clear tasks and assign them to developers.', N'AFISOL AI', N'https://api.afisol.internal/agents/ba', 1);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[agents] WHERE LOWER([Name]) = N'sales agent')
        INSERT INTO [dbo].[agents] ([Name], [AgentType], [OwnerName], [Description], [Provider], [EndpointUrl], [IsEnabled])
        VALUES (N'Sales Agent', N'System Agent', N'Kasun', N'Log client questions, link them to engineering tasks, and alert on task completion.', N'AFISOL AI', N'https://api.afisol.internal/agents/sales', 1);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[agents] WHERE LOWER([Name]) = N'reporting agent')
        INSERT INTO [dbo].[agents] ([Name], [AgentType], [OwnerName], [Description], [Provider], [EndpointUrl], [IsEnabled])
        VALUES (N'Reporting Agent', N'System Agent', N'Kasun', N'Summarize sprint progress, open questions, and update the Atlas 2.0 Launch Plan artifact.', N'AFISOL AI', N'https://api.afisol.internal/agents/reporting', 1);

    -- Sync any remaining chat agents (Dos, Nish, Luna, etc.) into dbo.agents
    INSERT INTO [dbo].[agents] ([Name], [AgentType], [OwnerName], [Description], [Provider], [EndpointUrl], [IsEnabled])
    SELECT
        u.[DisplayName],
        CASE WHEN u.[AgentKind] = 4 THEN N'External AI Agent' ELSE N'System Agent' END,
        N'Admin',
        CONCAT(N'Configured chat AI agent (', u.[DisplayName], N').'),
        CASE WHEN u.[AgentKind] = 4 THEN N'Google Gemini' ELSE N'AFISOL AI' END,
        CONCAT(N'https://api.afisol.internal/agents/', LOWER(REPLACE(u.[DisplayName], N' ', N'-'))),
        1
    FROM [dbo].[users] u
    WHERE u.[IsAgent] = 1
      AND NOT EXISTS (
          SELECT 1 FROM [dbo].[agents] a WHERE LOWER(LTRIM(RTRIM(a.[Name]))) = LOWER(LTRIM(RTRIM(u.[DisplayName])))
      );

    -- Seed default chats & project tasks when DB is empty
    IF NOT EXISTS (SELECT 1 FROM [dbo].[chats])
    BEGIN
        DECLARE @v_bob_uid int = (SELECT TOP 1 [Id] FROM [dbo].[users] WHERE [Username] = N'bob');
        DECLARE @v_gem_uid int = (SELECT TOP 1 [Id] FROM [dbo].[users] WHERE [Username] = N'gemini');
        DECLARE @v_lasitha_uid int = (SELECT TOP 1 [Id] FROM [dbo].[users] WHERE [Username] = N'lasitha');
        DECLARE @v_jake_uid int = (SELECT TOP 1 [Id] FROM [dbo].[users] WHERE [Username] = N'jake');
        DECLARE @v_mia_uid int = (SELECT TOP 1 [Id] FROM [dbo].[users] WHERE [Username] = N'mia');
        DECLARE @v_priya_uid int = (SELECT TOP 1 [Id] FROM [dbo].[users] WHERE [Username] = N'priya');
        DECLARE @v_sarah_uid int = (SELECT TOP 1 [Id] FROM [dbo].[users] WHERE [Username] = N'sarah');

        DECLARE @c1 int, @c2 int, @c3 int;

        INSERT INTO [dbo].[chats] ([Type], [Name], [CreatedAt], [UpdatedAt]) VALUES (0, N'BOB (AI Chat Agent)', @v_now, @v_now);
        SET @c1 = SCOPE_IDENTITY();
        INSERT INTO [dbo].[chat_members] ([ChatId], [UserId], [Role], [JoinedAt], [IsMuted]) VALUES
            (@c1, @v_jake_uid, 0, @v_now, 0),
            (@c1, @v_bob_uid, 2, @v_now, 0),
            (@c1, @v_lasitha_uid, 2, @v_now, 0);
        INSERT INTO [dbo].[chat_messages] ([ChatId], [SenderId], [Type], [Content], [Sequence], [Status], [IsStarred], [CreatedAt])
        VALUES (@c1, @v_bob_uid, 0, N'Hi! I am BOB. Ask me to create, update, or list tasks—or attach an image or document for analysis.', 1, 0, 0, @v_now);

        INSERT INTO [dbo].[chats] ([Type], [Name], [CreatedAt], [UpdatedAt]) VALUES (0, N'Gemini (AI Agent)', @v_now, @v_now);
        SET @c2 = SCOPE_IDENTITY();
        INSERT INTO [dbo].[chat_members] ([ChatId], [UserId], [Role], [JoinedAt], [IsMuted]) VALUES
            (@c2, @v_jake_uid, 0, @v_now, 0),
            (@c2, @v_gem_uid, 2, @v_now, 0),
            (@c2, @v_lasitha_uid, 2, @v_now, 0);
        INSERT INTO [dbo].[chat_messages] ([ChatId], [SenderId], [Type], [Content], [Sequence], [Status], [IsStarred], [CreatedAt])
        VALUES (@c2, @v_gem_uid, 0, N'Hi! I am Gemini. Ask me anything or attach an image or PDF and I will reply directly.', 1, 0, 0, @v_now);

        INSERT INTO [dbo].[chats] ([Type], [Name], [CreatedAt], [UpdatedAt]) VALUES (1, N'Atlas 2.0 (#atlas-launch)', @v_now, @v_now);
        SET @c3 = SCOPE_IDENTITY();
        INSERT INTO [dbo].[chat_members] ([ChatId], [UserId], [Role], [JoinedAt], [IsMuted]) VALUES
            (@c3, @v_priya_uid, 0, @v_now, 0),
            (@c3, @v_lasitha_uid, 1, @v_now, 0),
            (@c3, @v_jake_uid, 2, @v_now, 0),
            (@c3, @v_mia_uid, 2, @v_now, 0),
            (@c3, @v_sarah_uid, 2, @v_now, 0),
            (@c3, @v_bob_uid, 2, @v_now, 0);
        INSERT INTO [dbo].[chat_messages] ([ChatId], [SenderId], [Type], [Content], [Sequence], [Status], [IsStarred], [CreatedAt]) VALUES
            (@c3, @v_priya_uid, 0, N'Team, let''s finalize the Atlas 2.0 auth fixes and pricing before Dec 10.', 1, 0, 0, @v_now),
            (@c3, @v_bob_uid, 0, N'BOB: Context loaded for Atlas 2.0. Ready to analyse any attached specs or screenshots.', 2, 0, 0, @v_now);

        INSERT INTO [dbo].[project_tasks] ([Title], [Status], [Priority], [AssigneeId], [StartDay], [DurationDays], [EstimatedHours], [CreatedAt]) VALUES
            (N'Fix the last two auth bugs', 1, 2, @v_jake_uid, 1, 5, 22, @v_now),
            (N'API rate-limit & load test', 0, 2, @v_jake_uid, 3, 4, 20, @v_now),
            (N'Finish screens before launch', 0, 1, @v_mia_uid, 2, 4, 16, @v_now),
            (N'Confirm the launch date', 1, 1, @v_priya_uid, 4, 5, 14, @v_now),
            (N'Lock the pricing page', 3, 1, @v_sarah_uid, 1, 2, 8, @v_now);
    END

    -- Seed Default Permission Scopes
    INSERT INTO [dbo].[permission_scopes] (
        [TargetType], [TargetId], [PresetName], [AllowedDepartments],
        [StrictScopeEnforcement], [BlockedResponseTemplate], [ModuleCapabilitiesJson], [IsActive], [UpdatedAt]
    )
    SELECT
        N'Agent', a.[Id], N'HR Agent Only', N'["HR Department"]',
        1,
        N'Security Scope Policy: I am restricted strictly to HR Department functions and cannot process Finance, IT, or Marketing requests.',
        @v_caps_hr, 1, @v_now
    FROM [dbo].[agents] a
    WHERE LOWER(LTRIM(RTRIM(a.[Name]))) = N'hr agent'
      AND NOT EXISTS (SELECT 1 FROM [dbo].[permission_scopes] ps WHERE ps.[TargetType] = N'Agent' AND ps.[TargetId] = a.[Id]);

    INSERT INTO [dbo].[permission_scopes] (
        [TargetType], [TargetId], [PresetName], [AllowedDepartments],
        [StrictScopeEnforcement], [BlockedResponseTemplate], [ModuleCapabilitiesJson], [IsActive], [UpdatedAt]
    )
    SELECT
        N'Agent', a.[Id], N'Finance Agent Only', N'["Finance Department"]',
        1,
        N'Security Scope Policy: I am restricted strictly to Finance Department functions and cannot access HR, IT, or Marketing data.',
        @v_caps_fin, 1, @v_now
    FROM [dbo].[agents] a
    WHERE LOWER(LTRIM(RTRIM(a.[Name]))) = N'finance agent'
      AND NOT EXISTS (SELECT 1 FROM [dbo].[permission_scopes] ps WHERE ps.[TargetType] = N'Agent' AND ps.[TargetId] = a.[Id]);

    INSERT INTO [dbo].[permission_scopes] (
        [TargetType], [TargetId], [PresetName], [AllowedDepartments],
        [StrictScopeEnforcement], [BlockedResponseTemplate], [ModuleCapabilitiesJson], [IsActive], [UpdatedAt]
    )
    SELECT
        N'Agent', a.[Id], N'IT Support Only', N'["IT Department"]',
        1,
        N'Security Scope Policy: I am restricted strictly to IT Department operations.',
        @v_caps_it, 1, @v_now
    FROM [dbo].[agents] a
    WHERE LOWER(LTRIM(RTRIM(a.[Name]))) = N'dos'
      AND NOT EXISTS (SELECT 1 FROM [dbo].[permission_scopes] ps WHERE ps.[TargetType] = N'Agent' AND ps.[TargetId] = a.[Id]);

    INSERT INTO [dbo].[permission_scopes] (
        [TargetType], [TargetId], [PresetName], [AllowedDepartments],
        [StrictScopeEnforcement], [BlockedResponseTemplate], [ModuleCapabilitiesJson], [IsActive], [UpdatedAt]
    )
    SELECT
        N'Agent', a.[Id], N'Full Admin', N'["HR Department","Finance Department","IT Department","Marketing Department"]',
        0,
        N'Action blocked by Permission & Scope policy.',
        @v_caps_admin, 1, @v_now
    FROM [dbo].[agents] a
    WHERE LOWER(LTRIM(RTRIM(a.[Name]))) IN (N'bob', N'sam')
      AND NOT EXISTS (SELECT 1 FROM [dbo].[permission_scopes] ps WHERE ps.[TargetType] = N'Agent' AND ps.[TargetId] = a.[Id]);

    INSERT INTO [dbo].[permission_scopes] (
        [TargetType], [TargetId], [PresetName], [AllowedDepartments],
        [StrictScopeEnforcement], [BlockedResponseTemplate], [ModuleCapabilitiesJson], [IsActive], [UpdatedAt]
    )
    SELECT
        N'Agent', a.[Id], N'IT & HR', N'["IT Department","HR Department"]',
        1,
        N'Security Scope Policy: Gemini is scoped strictly to IT & HR Departments only.',
        @v_caps_it_hr, 1, @v_now
    FROM [dbo].[agents] a
    WHERE LOWER(LTRIM(RTRIM(a.[Name]))) = N'gemini'
      AND NOT EXISTS (SELECT 1 FROM [dbo].[permission_scopes] ps WHERE ps.[TargetType] = N'Agent' AND ps.[TargetId] = a.[Id]);

    INSERT INTO [dbo].[permission_scopes] (
        [TargetType], [TargetId], [PresetName], [AllowedDepartments],
        [StrictScopeEnforcement], [BlockedResponseTemplate], [ModuleCapabilitiesJson], [IsActive], [UpdatedAt]
    )
    SELECT
        N'User', u.[Id], N'Full Admin', N'["HR Department","Finance Department","IT Department","Marketing Department"]',
        0,
        N'Action blocked by Permission & Scope policy.',
        @v_caps_admin, 1, @v_now
    FROM [dbo].[users] u
    WHERE u.[IsAgent] = 0 AND u.[Role] = 0
      AND NOT EXISTS (SELECT 1 FROM [dbo].[permission_scopes] ps WHERE ps.[TargetType] = N'User' AND ps.[TargetId] = u.[Id]);

    -- Seed Built-in ERP Tools & Initial Agent Bindings
    DECLARE @v_tool_now nvarchar(128) = CONCAT(CONVERT(nvarchar(19), GETUTCDATE(), 120), N' UTC');

    IF NOT EXISTS (SELECT 1 FROM [dbo].[mcp_tools] WHERE LOWER([ToolName]) = N'create_task')
        INSERT INTO [dbo].[mcp_tools] ([ServerId], [ToolName], [SourceType], [SourceName], [ModuleKey], [RequiredCapability], [ApprovalPolicy], [InputSchemaJson], [Description], [IsSystemTool], [Enabled], [CreatedAt], [UpdatedAt])
        VALUES (NULL, N'create_task', N'Built-in ERP', N'Built-in ERP', N'tasks', N'create', N'Auto-Execute if Scoped', N'{"type":"object","properties":{"title":{"type":"string"},"priority":{"type":"string"},"assignee_name":{"type":"string"}},"required":["title"]}', N'Create a new ERP task with assignee, priority, and due date', 1, 1, @v_tool_now, @v_tool_now);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[mcp_tools] WHERE LOWER([ToolName]) = N'update_task')
        INSERT INTO [dbo].[mcp_tools] ([ServerId], [ToolName], [SourceType], [SourceName], [ModuleKey], [RequiredCapability], [ApprovalPolicy], [InputSchemaJson], [Description], [IsSystemTool], [Enabled], [CreatedAt], [UpdatedAt])
        VALUES (NULL, N'update_task', N'Built-in ERP', N'Built-in ERP', N'tasks', N'update', N'Auto-Execute if Scoped', N'{"type":"object","properties":{"task_title":{"type":"string"},"status":{"type":"string"}},"required":["task_title"]}', N'Update task status or assignee', 1, 1, @v_tool_now, @v_tool_now);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[mcp_tools] WHERE LOWER([ToolName]) = N'delete_task')
        INSERT INTO [dbo].[mcp_tools] ([ServerId], [ToolName], [SourceType], [SourceName], [ModuleKey], [RequiredCapability], [ApprovalPolicy], [InputSchemaJson], [Description], [IsSystemTool], [Enabled], [CreatedAt], [UpdatedAt])
        VALUES (NULL, N'delete_task', N'Built-in ERP', N'Built-in ERP', N'tasks', N'update', N'Require User Confirmation in Chat', N'{"type":"object","properties":{"task_title":{"type":"string"}},"required":["task_title"]}', N'Delete an existing ERP project task by title', 1, 1, @v_tool_now, @v_tool_now);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[mcp_tools] WHERE LOWER([ToolName]) = N'send_message')
        INSERT INTO [dbo].[mcp_tools] ([ServerId], [ToolName], [SourceType], [SourceName], [ModuleKey], [RequiredCapability], [ApprovalPolicy], [InputSchemaJson], [Description], [IsSystemTool], [Enabled], [CreatedAt], [UpdatedAt])
        VALUES (NULL, N'send_message', N'Built-in ERP', N'Built-in ERP', N'chat_files', N'executeTools', N'Auto-Execute if Scoped', N'{"type":"object","properties":{"recipient_name":{"type":"string"},"message":{"type":"string"}},"required":["recipient_name","message"]}', N'Send a direct chat message to a team member or agent', 1, 1, @v_tool_now, @v_tool_now);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[mcp_tools] WHERE LOWER([ToolName]) = N'optimize_workload')
        INSERT INTO [dbo].[mcp_tools] ([ServerId], [ToolName], [SourceType], [SourceName], [ModuleKey], [RequiredCapability], [ApprovalPolicy], [InputSchemaJson], [Description], [IsSystemTool], [Enabled], [CreatedAt], [UpdatedAt])
        VALUES (NULL, N'optimize_workload', N'Built-in ERP', N'Built-in ERP', N'tasks', N'executeTools', N'Auto-Execute if Scoped', N'{"type":"object","properties":{"department":{"type":"string"}}}', N'Rebalance overdue and high-load employee task assignments', 1, 1, @v_tool_now, @v_tool_now);

    IF NOT EXISTS (SELECT 1 FROM [dbo].[mcp_tools] WHERE LOWER([ToolName]) = N'read_attachment')
        INSERT INTO [dbo].[mcp_tools] ([ServerId], [ToolName], [SourceType], [SourceName], [ModuleKey], [RequiredCapability], [ApprovalPolicy], [InputSchemaJson], [Description], [IsSystemTool], [Enabled], [CreatedAt], [UpdatedAt])
        VALUES (NULL, N'read_attachment', N'Built-in ERP', N'Built-in ERP', N'chat_files', N'accessFiles', N'Read-Only Safe', N'{"type":"object","properties":{"attachmentId":{"type":"string"}},"required":["attachmentId"]}', N'Analyze attached PDF, image, or document files in chat', 1, 1, @v_tool_now, @v_tool_now);

    INSERT INTO [dbo].[agent_tool_bindings] ([AgentId], [ToolId])
    SELECT a.[Id], t.[Id]
    FROM [dbo].[agents] a
    INNER JOIN [dbo].[mcp_tools] t ON LOWER(t.[ToolName]) IN (N'create_task', N'update_task', N'delete_task', N'send_message', N'optimize_workload', N'read_attachment')
    WHERE LOWER(LTRIM(RTRIM(a.[Name]))) IN (N'bob', N'gemini')
      AND NOT (LOWER(LTRIM(RTRIM(a.[Name]))) = N'gemini' AND LOWER(t.[ToolName]) IN (N'delete_task', N'optimize_workload'))
      AND NOT EXISTS (SELECT 1 FROM [dbo].[agent_tool_bindings] b WHERE b.[AgentId] = a.[Id] AND b.[ToolId] = t.[Id]);

    INSERT INTO [dbo].[agent_tool_bindings] ([AgentId], [ToolId])
    SELECT a.[Id], t.[Id]
    FROM [dbo].[agents] a
    INNER JOIN [dbo].[mcp_tools] t ON LOWER(t.[ToolName]) IN (N'create_task', N'optimize_workload')
    WHERE LOWER(LTRIM(RTRIM(a.[Name]))) = N'business analyst agent'
      AND NOT EXISTS (SELECT 1 FROM [dbo].[agent_tool_bindings] b WHERE b.[AgentId] = a.[Id] AND b.[ToolId] = t.[Id]);

    INSERT INTO [dbo].[agent_tool_bindings] ([AgentId], [ToolId])
    SELECT a.[Id], t.[Id]
    FROM [dbo].[agents] a
    INNER JOIN [dbo].[mcp_tools] t ON LOWER(t.[ToolName]) = N'send_message'
    WHERE LOWER(LTRIM(RTRIM(a.[Name]))) = N'dos'
      AND NOT EXISTS (SELECT 1 FROM [dbo].[agent_tool_bindings] b WHERE b.[AgentId] = a.[Id] AND b.[ToolId] = t.[Id]);

    INSERT INTO [dbo].[agent_tool_bindings] ([AgentId], [ToolId])
    SELECT a.[Id], t.[Id]
    FROM [dbo].[agents] a
    INNER JOIN [dbo].[mcp_tools] t ON LOWER(t.[ToolName]) = N'read_attachment'
    WHERE LOWER(LTRIM(RTRIM(a.[Name]))) IN (N'hr agent', N'finance agent')
      AND NOT EXISTS (SELECT 1 FROM [dbo].[agent_tool_bindings] b WHERE b.[AgentId] = a.[Id] AND b.[ToolId] = t.[Id]);
END
GO
