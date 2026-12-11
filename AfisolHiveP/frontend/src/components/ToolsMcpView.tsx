import { useState, type CSSProperties } from 'react';

export interface McpServerItem {
  id: number;
  name: string;
  transport: string;
  endpointOrCommand: string;
  accessKeyId?: number | null;
  accessKeyName: string;
  defaultModule: string;
  timeoutSeconds: number;
  status: string;
  healthStatus: string;
  lastSyncedAt: string;
  description: string;
  allowedAgentsCsv: string;
  toolCount: number;
  createdAt: string;
  updatedAt: string;
}

export interface McpToolItem {
  id: number;
  serverId?: number | null;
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
  createdAt: string;
  updatedAt: string;
}

export type ToolsMcpTab = 'mcp' | 'tools';

export const MODULE_LABELS: Record<string, string> = {
  tasks: 'Tasks & Workload',
  hr: 'HR Module',
  finance: 'Finance Module',
  it: 'IT Module',
  marketing: 'Marketing Module',
  chat_files: 'Chat & Attachments'
};

export const CAPABILITY_LABELS: Record<string, string> = {
  read: 'Read',
  create: 'Create',
  update: 'Update',
  executeTools: 'Execute Tools',
  accessFiles: 'Access Files'
};

const PILL_ACTIVE_STYLE: CSSProperties = {
  background: '#ecfdf5',
  color: '#065f46',
  border: '1px solid #a7f3d0'
};

const PILL_WARN_STYLE: CSSProperties = {
  background: '#fffbeb',
  color: '#b45309',
  border: '1px solid #fde68a'
};

const PILL_OFF_STYLE: CSSProperties = {
  background: '#f1f5f9',
  color: '#475569',
  border: '1px solid #cbd5e1'
};

interface ToolsMcpViewProps {
  servers: McpServerItem[];
  tools: McpToolItem[];
  activeTab: ToolsMcpTab;
  onTabChange: (tab: ToolsMcpTab) => void;
  onAddServer: () => void;
  onEditServer: (server: McpServerItem) => void;
  onAddTool: () => void;
  onEditTool: (tool: McpToolItem) => void;
  accessDeniedMessage?: string;
}

export default function ToolsMcpView({
  servers,
  tools,
  activeTab,
  onTabChange,
  onAddServer,
  onEditServer,
  onAddTool,
  onEditTool,
  accessDeniedMessage
}: ToolsMcpViewProps) {
  const [search, setSearch] = useState('');
  const [filterValue, setFilterValue] = useState('All');

  const connectedCount = servers.filter(s => s.status === 'Connected').length;
  const builtInCount = tools.filter(t => t.isSystemTool).length;
  const externalCount = tools.length - builtInCount;
  const enabledCount = tools.filter(t => t.enabled).length;

  function handleTabSwitch(nextTab: ToolsMcpTab) {
    setSearch('');
    setFilterValue('All');
    onTabChange(nextTab);
  }

  const q = search.trim().toLowerCase();
  const filteredServers = servers.filter(s =>
    (filterValue === 'All' || s.transport === filterValue) &&
    (!q ||
      s.name.toLowerCase().includes(q) ||
      s.endpointOrCommand.toLowerCase().includes(q) ||
      (MODULE_LABELS[s.defaultModule] || s.defaultModule).toLowerCase().includes(q))
  );

  const filteredTools = tools.filter(t =>
    (filterValue === 'All' || t.moduleKey === filterValue) &&
    (!q ||
      t.toolName.toLowerCase().includes(q) ||
      t.sourceName.toLowerCase().includes(q) ||
      t.description.toLowerCase().includes(q))
  );

  if (accessDeniedMessage) {
    return (
      <section aria-labelledby="tools-mcp-title">
        <div className="page-head">
          <h2 id="tools-mcp-title">Tools &amp; MCP</h2>
        </div>
        <div className="panel" style={{ width: '100%' }}>
          <div style={{ fontSize: 13, color: '#b91c1c' }}>{accessDeniedMessage}</div>
        </div>
      </section>
    );
  }

  return (
    <section aria-labelledby="tools-mcp-title">
      <div className="page-head">
        <h2 id="tools-mcp-title">Tools &amp; MCP</h2>
        <button
          className="btn-white"
          type="button"
          onClick={activeTab === 'mcp' ? onAddServer : onAddTool}
        >
          {activeTab === 'mcp' ? '+ Add MCP Server' : '+ Register Tool'}
        </button>
      </div>

      <div className="perm-kpi-grid">
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">MCP Servers</div>
          <div className="perm-kpi-value">{connectedCount} / {servers.length}</div>
          <div className="perm-kpi-sub">Connected / Total</div>
        </div>
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">Total Tools</div>
          <div className="perm-kpi-value">{tools.length}</div>
          <div className="perm-kpi-sub">{builtInCount} Built-in ERP + {externalCount} MCP</div>
        </div>
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">Active Enabled</div>
          <div className="perm-kpi-value">{enabledCount}</div>
          <div className="perm-kpi-sub">Selectable by scoped agents</div>
        </div>
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">Scoped Modules</div>
          <div className="perm-kpi-value">6</div>
          <div className="perm-kpi-sub">Mapped to ScopeEnforcer</div>
        </div>
      </div>

      <div className="panel" style={{ width: '100%' }}>
        <div style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', justifyContent: 'space-between', gap: 12 }}>
          <div className="chat-filter-tabs" style={{ gridTemplateColumns: 'repeat(2, 1fr)', width: 280 }}>
            <div
              role="tab"
              aria-selected={activeTab === 'mcp'}
              tabIndex={0}
              className={`chat-filter-tab ${activeTab === 'mcp' ? 'active' : ''}`}
              onClick={() => handleTabSwitch('mcp')}
              onKeyDown={e => {
                if (e.key === 'Enter' || e.key === ' ') {
                  e.preventDefault();
                  handleTabSwitch('mcp');
                }
              }}
            >
              MCP Servers
            </div>
            <div
              role="tab"
              aria-selected={activeTab === 'tools'}
              tabIndex={0}
              className={`chat-filter-tab ${activeTab === 'tools' ? 'active' : ''}`}
              onClick={() => handleTabSwitch('tools')}
              onKeyDown={e => {
                if (e.key === 'Enter' || e.key === ' ') {
                  e.preventDefault();
                  handleTabSwitch('tools');
                }
              }}
            >
              Tools Catalog
            </div>
          </div>

          <div style={{ display: 'flex', alignItems: 'center', gap: 10, flex: 1, maxWidth: 520 }}>
            <input
              className="chat-search"
              style={{ margin: 0, background: '#fff' }}
              type="text"
              placeholder={activeTab === 'mcp' ? 'Search MCP servers or endpoints...' : 'Search tools, sources, or descriptions...'}
              value={search}
              onChange={e => setSearch(e.target.value)}
            />
            <select
              className="chat-search"
              style={{ margin: 0, background: '#fff', maxWidth: 190 }}
              value={filterValue}
              onChange={e => setFilterValue(e.target.value)}
            >
              {activeTab === 'mcp' ? (
                <>
                  <option value="All">All Transports</option>
                  <option value="Streamable HTTP">Streamable HTTP</option>
                  <option value="SSE">SSE</option>
                  <option value="Stdio">Stdio</option>
                </>
              ) : (
                <>
                  <option value="All">All Modules</option>
                  {Object.entries(MODULE_LABELS).map(([k, label]) => (
                    <option key={k} value={k}>{label}</option>
                  ))}
                </>
              )}
            </select>
          </div>
        </div>
      </div>

      {activeTab === 'mcp' ? (
        <table className="data-table">
          <thead>
            <tr>
              <th>Server Name</th>
              <th>Transport</th>
              <th>Credential</th>
              <th>Module Scope</th>
              <th>Tools</th>
              <th>Status</th>
            </tr>
          </thead>
          <tbody>
            {filteredServers.length === 0 ? (
              <tr>
                <td colSpan={6} style={{ textAlign: 'center', padding: 24 }}>
                  No MCP servers registered yet. Click &ldquo;+ Add MCP Server&rdquo; to connect one.
                </td>
              </tr>
            ) : (
              filteredServers.map(s => {
                const statusStyle = s.status === 'Connected'
                  ? PILL_ACTIVE_STYLE
                  : s.status === 'Disconnected'
                    ? PILL_WARN_STYLE
                    : PILL_OFF_STYLE;
                return (
                  <tr
                    key={s.id}
                    className="clickable-row"
                    tabIndex={0}
                    onClick={() => onEditServer(s)}
                    onKeyDown={e => {
                      if (e.key === 'Enter' || e.key === ' ') {
                        e.preventDefault();
                        onEditServer(s);
                      }
                    }}
                  >
                    <td>
                      <div>{s.name}</div>
                      <span className="code-chip">{s.endpointOrCommand}</span>
                    </td>
                    <td><span className="status-pill pill-blue">{s.transport}</span></td>
                    <td>{s.accessKeyName || 'None'}</td>
                    <td>{MODULE_LABELS[s.defaultModule] || s.defaultModule}</td>
                    <td>{s.toolCount} tools</td>
                    <td><span className="status-pill" style={statusStyle}>{s.status}</span></td>
                  </tr>
                );
              })
            )}
          </tbody>
        </table>
      ) : (
        <table className="data-table">
          <thead>
            <tr>
              <th>Tool Name</th>
              <th>Source</th>
              <th>Module</th>
              <th>Capability</th>
              <th>Assigned Agents</th>
              <th>Status</th>
            </tr>
          </thead>
          <tbody>
            {filteredTools.length === 0 ? (
              <tr>
                <td colSpan={6} style={{ textAlign: 'center', padding: 24 }}>
                  No tools match the current filter.
                </td>
              </tr>
            ) : (
              filteredTools.map(t => (
                <tr
                  key={t.id}
                  className="clickable-row"
                  tabIndex={0}
                  onClick={() => onEditTool(t)}
                  onKeyDown={e => {
                    if (e.key === 'Enter' || e.key === ' ') {
                      e.preventDefault();
                      onEditTool(t);
                    }
                  }}
                >
                  <td>
                    <span className="code-chip">{t.toolName}</span>
                    {t.description && (
                      <div style={{ fontSize: 11.5, color: '#475569', marginTop: 3 }}>{t.description}</div>
                    )}
                  </td>
                  <td><span className="status-pill pill-blue">{t.sourceName || t.sourceType}</span></td>
                  <td>{MODULE_LABELS[t.moduleKey] || t.moduleKey}</td>
                  <td>{CAPABILITY_LABELS[t.requiredCapability] || t.requiredCapability}</td>
                  <td>{t.assignedAgentsCsv || 'All Scoped / None'}</td>
                  <td>
                    <span className="status-pill" style={t.enabled ? PILL_ACTIVE_STYLE : PILL_OFF_STYLE}>
                      {t.enabled ? 'Enabled' : 'Disabled'}
                    </span>
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      )}
    </section>
  );
}
