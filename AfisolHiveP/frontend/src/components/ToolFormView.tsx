import { useEffect, useState, type CSSProperties, type FormEvent } from 'react';
import { CAPABILITY_LABELS, MODULE_LABELS, type McpServerItem } from './ToolsMcpView';

export interface ToolFormValues {
  id: number;
  serverId: number | null;
  toolName: string;
  sourceType: string;
  sourceName: string;
  moduleKey: string;
  requiredCapability: string;
  approvalPolicy: string;
  inputSchemaJson: string;
  description: string;
  isSystemTool: boolean;
  enabled: boolean;
  assignedAgentsCsv: string;
}

interface ToolFormViewProps {
  initialTool: ToolFormValues;
  agents: { id: number; name: string }[];
  servers: McpServerItem[];
  isSaving: boolean;
  onCancel: () => void;
  onSave: (values: ToolFormValues, agentIds: number[]) => Promise<void> | void;
  onDelete?: (tool: ToolFormValues) => Promise<void> | void;
}

const LABEL_STYLE: CSSProperties = {
  display: 'block',
  fontSize: 12,
  color: '#000000',
  marginBottom: 4
};

const INPUT_STYLE: CSSProperties = {
  margin: 0,
  background: '#fff'
};

const ROW_GRID_STYLE: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
  gap: '14px 18px',
  marginBottom: 14
};

const ERROR_STYLE: CSSProperties = {
  color: '#dc2626',
  fontSize: 11.5,
  marginTop: 4
};

const APPROVAL_POLICIES = [
  'Auto-Execute if Scoped',
  'Require User Confirmation in Chat',
  'Read-Only Safe'
];

function resolveInitialAgentIds(csv: string, agents: { id: number; name: string }[]): number[] {
  const names = (csv || '')
    .split(',')
    .map(s => s.trim().toLowerCase())
    .filter(Boolean);
  return agents.filter(a => names.includes(a.name.trim().toLowerCase())).map(a => a.id);
}

export default function ToolFormView({
  initialTool,
  agents,
  servers,
  isSaving,
  onCancel,
  onSave,
  onDelete
}: ToolFormViewProps) {
  const [toolName, setToolName] = useState(initialTool.toolName);
  const [sourceType, setSourceType] = useState(initialTool.sourceType || 'Custom Webhook Tool');
  const [serverId, setServerId] = useState<number | null>(initialTool.serverId ?? null);
  const [moduleKey, setModuleKey] = useState(initialTool.moduleKey || 'tasks');
  const [requiredCapability, setRequiredCapability] = useState(initialTool.requiredCapability || 'executeTools');
  const [approvalPolicy, setApprovalPolicy] = useState(initialTool.approvalPolicy || 'Require User Confirmation in Chat');
  const [enabled, setEnabled] = useState(initialTool.enabled);
  const [selectedAgentIds, setSelectedAgentIds] = useState<number[]>(resolveInitialAgentIds(initialTool.assignedAgentsCsv, agents));
  const [inputSchemaJson, setInputSchemaJson] = useState(initialTool.inputSchemaJson || '{\n  "type": "object",\n  "properties": {},\n  "required": []\n}');
  const [description, setDescription] = useState(initialTool.description);
  const [nameError, setNameError] = useState('');
  const [schemaError, setSchemaError] = useState('');

  useEffect(() => {
    setToolName(initialTool.toolName);
    setSourceType(initialTool.sourceType || 'Custom Webhook Tool');
    setServerId(initialTool.serverId ?? null);
    setModuleKey(initialTool.moduleKey || 'tasks');
    setRequiredCapability(initialTool.requiredCapability || 'executeTools');
    setApprovalPolicy(initialTool.approvalPolicy || 'Require User Confirmation in Chat');
    setEnabled(initialTool.enabled);
    setSelectedAgentIds(resolveInitialAgentIds(initialTool.assignedAgentsCsv, agents));
    setInputSchemaJson(initialTool.inputSchemaJson || '{\n  "type": "object",\n  "properties": {},\n  "required": []\n}');
    setNameError('');
    setSchemaError('');
  }, [initialTool, agents]);

  const isEdit = initialTool.id > 0;
  const isSystemTool = initialTool.isSystemTool;

  function toggleAgent(agentId: number) {
    setSelectedAgentIds(prev =>
      prev.includes(agentId) ? prev.filter(id => id !== agentId) : [...prev, agentId]
    );
  }

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const trimmedName = toolName.trim();
    let ok = true;

    if (!trimmedName || !/^[a-zA-Z0-9_\-.]{1,100}$/.test(trimmedName)) {
      setNameError('Tool Name is required (1-100 chars: letters, digits, _, -, .).');
      ok = false;
    } else {
      setNameError('');
    }

    const schemaText = inputSchemaJson.trim() || '{}';
    try {
      const parsed = JSON.parse(schemaText);
      if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
        setSchemaError('Input Schema must be a valid JSON object.');
        ok = false;
      } else {
        setSchemaError('');
      }
    } catch {
      setSchemaError('Input Schema must be valid JSON.');
      ok = false;
    }

    if (!ok) return;

    const linkedServer = sourceType === 'MCP Server' && serverId
      ? servers.find(s => s.id === serverId)
      : undefined;

    await onSave(
      {
        ...initialTool,
        serverId: sourceType === 'MCP Server' ? serverId : null,
        toolName: isSystemTool ? initialTool.toolName : trimmedName,
        sourceType: isSystemTool ? 'Built-in ERP' : sourceType,
        sourceName: isSystemTool ? 'Built-in ERP' : (linkedServer?.name || sourceType),
        moduleKey,
        requiredCapability,
        approvalPolicy,
        inputSchemaJson: schemaText,
        description: description.trim(),
        enabled
      },
      selectedAgentIds
    );
  }

  return (
    <section aria-labelledby="tool-form-page-title">
      <div className="page-head">
        <h2 id="tool-form-page-title">{isEdit ? `Edit Tool — ${initialTool.toolName}` : 'Register Tool'}</h2>
        <button className="btn-white" type="button" onClick={onCancel} disabled={isSaving}>
          ← Back to Tools &amp; MCP
        </button>
      </div>

      <form className="panel" style={{ width: '100%' }} onSubmit={handleSubmit} noValidate>
        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="tf-name">
              Tool Name <span style={{ color: '#dc2626' }}>*</span>
            </label>
            <input
              id="tf-name"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="e.g. create_task"
              value={toolName}
              disabled={isSystemTool}
              onChange={e => {
                setToolName(e.target.value);
                if (nameError) setNameError('');
              }}
              aria-invalid={Boolean(nameError)}
              required
              autoFocus={!isSystemTool}
            />
            {nameError && <div role="alert" style={ERROR_STYLE}>{nameError}</div>}
          </div>

          <div>
            <label style={LABEL_STYLE} htmlFor="tf-source-type">Source Type</label>
            <select
              id="tf-source-type"
              className="chat-search"
              style={INPUT_STYLE}
              value={sourceType}
              disabled={isSystemTool}
              onChange={e => setSourceType(e.target.value)}
            >
              {isSystemTool && <option value="Built-in ERP">Built-in ERP</option>}
              <option value="MCP Server">MCP Server</option>
              <option value="Custom Webhook Tool">Custom Webhook Tool</option>
            </select>
          </div>
        </div>

        {!isSystemTool && sourceType === 'MCP Server' && (
          <div style={{ marginBottom: 14 }}>
            <label style={LABEL_STYLE} htmlFor="tf-server">Linked MCP Server</label>
            <select
              id="tf-server"
              className="chat-search"
              style={INPUT_STYLE}
              value={serverId ?? ''}
              onChange={e => setServerId(e.target.value ? Number(e.target.value) : null)}
            >
              <option value="">Unlinked / Standalone MCP Tool</option>
              {servers.map(s => (
                <option key={s.id} value={s.id}>{s.name} ({s.transport})</option>
              ))}
            </select>
          </div>
        )}

        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="tf-module">ScopeEnforcer Module</label>
            <select
              id="tf-module"
              className="chat-search"
              style={INPUT_STYLE}
              value={moduleKey}
              onChange={e => setModuleKey(e.target.value)}
            >
              {Object.entries(MODULE_LABELS).map(([k, label]) => (
                <option key={k} value={k}>{k} ({label})</option>
              ))}
            </select>
          </div>

          <div>
            <label style={LABEL_STYLE} htmlFor="tf-cap">Required Capability</label>
            <select
              id="tf-cap"
              className="chat-search"
              style={INPUT_STYLE}
              value={requiredCapability}
              onChange={e => setRequiredCapability(e.target.value)}
            >
              {Object.entries(CAPABILITY_LABELS).map(([k, label]) => (
                <option key={k} value={k}>{k} ({label})</option>
              ))}
            </select>
          </div>
        </div>

        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="tf-policy">Approval Policy</label>
            <select
              id="tf-policy"
              className="chat-search"
              style={INPUT_STYLE}
              value={approvalPolicy}
              onChange={e => setApprovalPolicy(e.target.value)}
            >
              {APPROVAL_POLICIES.map(p => (
                <option key={p} value={p}>{p}</option>
              ))}
            </select>
          </div>

          <div>
            <label style={LABEL_STYLE} htmlFor="tf-status">Status</label>
            <select
              id="tf-status"
              className="chat-search"
              style={INPUT_STYLE}
              value={enabled ? 'Enabled' : 'Disabled'}
              onChange={e => setEnabled(e.target.value === 'Enabled')}
            >
              <option value="Enabled">Enabled</option>
              <option value="Disabled">Disabled</option>
            </select>
          </div>
        </div>

        <div style={{ marginBottom: 14 }}>
          <span style={LABEL_STYLE}>Assigned AI Agents</span>
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8, marginTop: 2 }}>
            {agents.map(a => {
              const checked = selectedAgentIds.includes(a.id);
              return (
                <label
                  key={a.id}
                  className={`perm-dept-check ${checked ? 'checked' : ''}`}
                  style={{ padding: '6px 10px' }}
                >
                  <input
                    type="checkbox"
                    checked={checked}
                    onChange={() => toggleAgent(a.id)}
                  />
                  <span>{a.name}</span>
                </label>
              );
            })}
          </div>
        </div>

        <div style={{ marginBottom: 14 }}>
          <label style={LABEL_STYLE} htmlFor="tf-schema">Input Parameters Schema (JSON)</label>
          <textarea
            id="tf-schema"
            className="chat-search"
            style={{
              ...INPUT_STYLE,
              height: 96,
              resize: 'vertical',
              fontFamily: 'ui-monospace, SFMono-Regular, Menlo, monospace'
            }}
            value={inputSchemaJson}
            onChange={e => {
              setInputSchemaJson(e.target.value);
              if (schemaError) setSchemaError('');
            }}
            aria-invalid={Boolean(schemaError)}
          />
          {schemaError && <div role="alert" style={ERROR_STYLE}>{schemaError}</div>}
        </div>

        <div style={{ marginBottom: 14 }}>
          <label style={LABEL_STYLE} htmlFor="tf-desc">Description</label>
          <textarea
            id="tf-desc"
            className="chat-search"
            style={{ ...INPUT_STYLE, height: 64, resize: 'vertical' }}
            value={description}
            onChange={e => setDescription(e.target.value)}
          />
        </div>

        <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, paddingTop: 12, borderTop: '1px solid var(--border)', marginTop: 14 }}>
          <button type="button" className="btn" onClick={onCancel} disabled={isSaving}>
            Cancel
          </button>
          {isEdit && !isSystemTool && onDelete && (
            <button
              type="button"
              className="btn"
              style={{ color: '#dc2626', borderColor: '#fecaca' }}
              disabled={isSaving}
              onClick={() => onDelete(initialTool)}
            >
              Delete Tool
            </button>
          )}
          <button type="submit" className="btn btn-primary" disabled={isSaving}>
            {isSaving ? 'Saving...' : 'Save Tool'}
          </button>
        </div>
      </form>
    </section>
  );
}
