import { useEffect, useState, type CSSProperties, type FormEvent } from 'react';
import { CAPABILITY_LABELS, MODULE_LABELS, type McpServerItem, type McpToolItem } from './ToolsMcpView';

export interface McpServerFormValues {
  id: number;
  name: string;
  transport: string;
  endpointOrCommand: string;
  accessKeyId: number | null;
  defaultModule: string;
  timeoutSeconds: number;
  status: string;
  healthStatus: string;
  lastSyncedAt: string;
  description: string;
  allowedAgentsCsv: string;
}

interface McpServerFormViewProps {
  initialServer: McpServerFormValues;
  agents: { id: number; name: string }[];
  accessKeys: { id: number; keyName: string; tokenPreview: string; status: string }[];
  discoveredTools: McpToolItem[];
  isSaving: boolean;
  onCancel: () => void;
  onSave: (values: McpServerFormValues) => Promise<void> | void;
  onTestSync?: (server: McpServerFormValues) => Promise<void> | void;
  onDelete?: (server: McpServerFormValues) => Promise<void> | void;
  onToggleToolEnabled?: (tool: McpToolItem, enabled: boolean) => Promise<void> | void;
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

const HINT_STYLE: CSSProperties = {
  fontSize: 11,
  color: '#475569',
  marginTop: 4,
  display: 'block'
};

const ERROR_STYLE: CSSProperties = {
  color: '#dc2626',
  fontSize: 11.5,
  marginTop: 4
};

function parseCsvNames(csv: string): string[] {
  return (csv || '')
    .split(',')
    .map(s => s.trim())
    .filter(Boolean);
}

export default function McpServerFormView({
  initialServer,
  agents,
  accessKeys,
  discoveredTools,
  isSaving,
  onCancel,
  onSave,
  onTestSync,
  onDelete,
  onToggleToolEnabled
}: McpServerFormViewProps) {
  const [name, setName] = useState(initialServer.name);
  const [transport, setTransport] = useState(initialServer.transport || 'Streamable HTTP');
  const [endpointOrCommand, setEndpointOrCommand] = useState(initialServer.endpointOrCommand);
  const [accessKeyId, setAccessKeyId] = useState<number | null>(initialServer.accessKeyId ?? null);
  const [defaultModule, setDefaultModule] = useState(initialServer.defaultModule || 'tasks');
  const [status, setStatus] = useState(initialServer.status || 'Disconnected');
  const [timeoutSeconds, setTimeoutSeconds] = useState(initialServer.timeoutSeconds || 30);
  const [description, setDescription] = useState(initialServer.description);
  const [selectedAgents, setSelectedAgents] = useState<string[]>(parseCsvNames(initialServer.allowedAgentsCsv));
  const [nameError, setNameError] = useState('');
  const [endpointError, setEndpointError] = useState('');
  const [timeoutError, setTimeoutError] = useState('');

  useEffect(() => {
    setName(initialServer.name);
    setTransport(initialServer.transport || 'Streamable HTTP');
    setEndpointOrCommand(initialServer.endpointOrCommand);
    setAccessKeyId(initialServer.accessKeyId ?? null);
    setDefaultModule(initialServer.defaultModule || 'tasks');
    setStatus(initialServer.status || 'Disconnected');
    setTimeoutSeconds(initialServer.timeoutSeconds || 30);
    setDescription(initialServer.description);
    setSelectedAgents(parseCsvNames(initialServer.allowedAgentsCsv));
    setNameError('');
    setEndpointError('');
    setTimeoutError('');
  }, [initialServer]);

  const isEdit = initialServer.id > 0;

  function toggleAgent(agentName: string) {
    setSelectedAgents(prev =>
      prev.includes(agentName) ? prev.filter(a => a !== agentName) : [...prev, agentName]
    );
  }

  function buildValues(): McpServerFormValues {
    return {
      ...initialServer,
      name: name.trim() || initialServer.name,
      transport,
      endpointOrCommand: endpointOrCommand.trim(),
      accessKeyId,
      defaultModule,
      timeoutSeconds: Number(timeoutSeconds) || 30,
      status,
      description: description.trim(),
      allowedAgentsCsv: selectedAgents.join(', ')
    };
  }

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const trimmedName = name.trim();
    const trimmedEndpoint = endpointOrCommand.trim();
    const numericTimeout = Number(timeoutSeconds);
    let ok = true;

    if (!trimmedName) {
      setNameError('Server Name is required.');
      ok = false;
    } else if (trimmedName.length > 150) {
      setNameError('Server Name cannot exceed 150 characters.');
      ok = false;
    } else {
      setNameError('');
    }

    if (!trimmedEndpoint) {
      setEndpointError('Endpoint URL or Stdio command is required.');
      ok = false;
    } else if (transport !== 'Stdio' && !/^https?:\/\/.+/i.test(trimmedEndpoint)) {
      setEndpointError('Enter a valid http:// or https:// endpoint URL.');
      ok = false;
    } else {
      setEndpointError('');
    }

    if (Number.isNaN(numericTimeout) || numericTimeout < 5 || numericTimeout > 120) {
      setTimeoutError('Timeout must be between 5 and 120 seconds.');
      ok = false;
    } else {
      setTimeoutError('');
    }

    if (!ok) return;
    await onSave(buildValues());
  }

  return (
    <section aria-labelledby="mcp-form-page-title">
      <div className="page-head">
        <h2 id="mcp-form-page-title">{isEdit ? 'Edit MCP Server' : 'Add MCP Server'}</h2>
        <button className="btn-white" type="button" onClick={onCancel} disabled={isSaving}>
          ← Back to Tools &amp; MCP
        </button>
      </div>

      <form className="panel" style={{ width: '100%' }} onSubmit={handleSubmit} noValidate>
        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="mf-name">
              Server Name <span style={{ color: '#dc2626' }}>*</span>
            </label>
            <input
              id="mf-name"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="e.g. AFISOL Finance MCP"
              value={name}
              onChange={e => {
                setName(e.target.value);
                if (nameError && e.target.value.trim()) setNameError('');
              }}
              aria-invalid={Boolean(nameError)}
              required
              autoFocus
            />
            {nameError && <div role="alert" style={ERROR_STYLE}>{nameError}</div>}
          </div>

          <div>
            <label style={LABEL_STYLE} htmlFor="mf-transport">Transport</label>
            <select
              id="mf-transport"
              className="chat-search"
              style={INPUT_STYLE}
              value={transport}
              onChange={e => {
                setTransport(e.target.value);
                setEndpointError('');
              }}
            >
              <option value="Streamable HTTP">Streamable HTTP</option>
              <option value="SSE">SSE</option>
              <option value="Stdio">Stdio</option>
            </select>
          </div>
        </div>

        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="mf-endpoint">
              Endpoint URL / Stdio Command <span style={{ color: '#dc2626' }}>*</span>
            </label>
            <input
              id="mf-endpoint"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder={transport === 'Stdio' ? 'npx -y @afisol/mcp-postgres-logs' : 'https://mcp.afisol.internal/finance'}
              value={endpointOrCommand}
              onChange={e => {
                setEndpointOrCommand(e.target.value);
                if (endpointError) setEndpointError('');
              }}
              aria-invalid={Boolean(endpointError)}
              required
            />
            {endpointError && <div role="alert" style={ERROR_STYLE}>{endpointError}</div>}
          </div>

          <div>
            <label style={LABEL_STYLE} htmlFor="mf-auth">Auth / Credential &amp; Secret</label>
            <select
              id="mf-auth"
              className="chat-search"
              style={INPUT_STYLE}
              value={accessKeyId ?? ''}
              onChange={e => setAccessKeyId(e.target.value ? Number(e.target.value) : null)}
            >
              <option value="">None</option>
              {accessKeys.map(k => (
                <option key={k.id} value={k.id}>
                  Credential: {k.keyName} ({k.tokenPreview})
                </option>
              ))}
            </select>
          </div>
        </div>

        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="mf-module">Default Module Scope</label>
            <select
              id="mf-module"
              className="chat-search"
              style={INPUT_STYLE}
              value={defaultModule}
              onChange={e => setDefaultModule(e.target.value)}
            >
              {Object.entries(MODULE_LABELS).map(([k, label]) => (
                <option key={k} value={k}>{label}</option>
              ))}
            </select>
          </div>

          <div>
            <label style={LABEL_STYLE} htmlFor="mf-status">Status</label>
            <select
              id="mf-status"
              className="chat-search"
              style={INPUT_STYLE}
              value={status}
              onChange={e => setStatus(e.target.value)}
            >
              <option value="Connected">Active (Connected)</option>
              <option value="Disconnected">Disconnected</option>
              <option value="Disabled">Disabled</option>
            </select>
          </div>
        </div>

        <div style={ROW_GRID_STYLE}>
          <div>
            <span style={LABEL_STYLE}>Allowed AI Agents</span>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8, marginTop: 2 }}>
              {agents.map(a => {
                const checked = selectedAgents.includes(a.name);
                return (
                  <label
                    key={a.id}
                    className={`perm-dept-check ${checked ? 'checked' : ''}`}
                    style={{ padding: '6px 10px' }}
                  >
                    <input
                      type="checkbox"
                      checked={checked}
                      onChange={() => toggleAgent(a.name)}
                    />
                    <span>{a.name}</span>
                  </label>
                );
              })}
            </div>
          </div>

          <div>
            <label style={LABEL_STYLE} htmlFor="mf-timeout">Health &amp; Timeout (seconds)</label>
            <input
              id="mf-timeout"
              type="number"
              min={5}
              max={120}
              className="chat-search"
              style={INPUT_STYLE}
              value={timeoutSeconds}
              onChange={e => {
                setTimeoutSeconds(Number(e.target.value));
                if (timeoutError) setTimeoutError('');
              }}
              aria-invalid={Boolean(timeoutError)}
            />
            {timeoutError && <div role="alert" style={ERROR_STYLE}>{timeoutError}</div>}
            <span style={HINT_STYLE}>
              {isEdit
                ? `Health: ${initialServer.healthStatus || 'Not verified'}${initialServer.lastSyncedAt ? ` (${initialServer.lastSyncedAt})` : ''}`
                : 'Connection can be verified using Test & Sync Tools after saving.'}
            </span>
          </div>
        </div>

        <div style={{ marginBottom: 14 }}>
          <label style={LABEL_STYLE} htmlFor="mf-desc">Description</label>
          <textarea
            id="mf-desc"
            className="chat-search"
            style={{ ...INPUT_STYLE, height: 64, resize: 'vertical' }}
            placeholder="Describe the MCP server domain and tools exposed..."
            value={description}
            onChange={e => setDescription(e.target.value)}
          />
        </div>

        {isEdit && (
          <div style={{ marginTop: 12, marginBottom: 14 }}>
            <div style={{ fontSize: 12, marginBottom: 6 }}>Discovered Tools from this MCP Server</div>
            <table className="data-table">
              <thead>
                <tr>
                  <th>Tool Name</th>
                  <th>Capability</th>
                  <th>Enabled</th>
                </tr>
              </thead>
              <tbody>
                {discoveredTools.length === 0 ? (
                  <tr>
                    <td colSpan={3} style={{ textAlign: 'center', padding: 16 }}>
                      No tools linked to this server yet. Register a tool or click &ldquo;Test &amp; Sync Tools&rdquo;.
                    </td>
                  </tr>
                ) : (
                  discoveredTools.map(t => (
                    <tr key={t.id}>
                      <td><span className="code-chip">{t.toolName}</span></td>
                      <td>{CAPABILITY_LABELS[t.requiredCapability] || t.requiredCapability}</td>
                      <td>
                        <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, cursor: 'pointer' }}>
                          <input
                            type="checkbox"
                            checked={t.enabled}
                            disabled={isSaving}
                            onChange={e => onToggleToolEnabled?.(t, e.target.checked)}
                          />
                          <span>{t.enabled ? 'Enabled' : 'Disabled'}</span>
                        </label>
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        )}

        <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, paddingTop: 12, borderTop: '1px solid var(--border)', marginTop: 14 }}>
          <button type="button" className="btn" onClick={onCancel} disabled={isSaving}>
            Cancel
          </button>
          {isEdit && onTestSync && (
            <button
              type="button"
              className="btn"
              disabled={isSaving}
              onClick={() => onTestSync(buildValues())}
            >
              Test &amp; Sync Tools
            </button>
          )}
          {isEdit && onDelete && (
            <button
              type="button"
              className="btn"
              style={{ color: '#dc2626', borderColor: '#fecaca' }}
              disabled={isSaving}
              onClick={() => onDelete(buildValues())}
            >
              Delete Server
            </button>
          )}
          <button type="submit" className="btn btn-primary" disabled={isSaving}>
            {isSaving ? 'Saving...' : 'Save MCP Server'}
          </button>
        </div>
      </form>
    </section>
  );
}
