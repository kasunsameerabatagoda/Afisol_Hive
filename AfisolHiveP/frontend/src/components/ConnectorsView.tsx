import { useState, type CSSProperties } from 'react';
import { MODULE_LABELS } from './ToolsMcpView';

export interface ConnectorApiItem {
  id: number;
  name: string;
  protocol: string;
  baseUrl: string;
  authType: string;
  accessKeyId?: number | null;
  accessKeyName: string;
  hasSecret: boolean;
  accessMode: string;
  moduleKey: string;
  allowedAgentsJson: string;
  timeoutSeconds: number;
  headersJson: string;
  status: string;
  healthStatus: string;
  description: string;
  createdAt: string;
  updatedAt: string;
}

export interface ConnectorTableMappingItem {
  id?: number;
  dataSourceId?: number;
  sourceTable: string;
  watermarkColumn: string;
  targetTable: string;
  enabled: boolean;
}

export interface ConnectorSyncLogItem {
  id: number;
  dataSourceId: number;
  startedAt: string;
  completedAt: string;
  rowsSynced: number;
  status: string;
  message: string;
}

export interface ConnectorDataSourceItem {
  id: number;
  name: string;
  mode: string;
  moduleKey: string;
  status: string;
  sourceEngine: string;
  sourceHost: string;
  sourcePort: number;
  sourceDatabase: string;
  sourceUsername: string;
  hasSourcePassword: boolean;
  sslMode: string;
  allowedAgentsJson: string;
  targetDestination: string;
  targetEngine: string;
  targetHost: string;
  targetPort: number;
  targetDatabase: string;
  targetUsername: string;
  hasTargetPassword: boolean;
  syncMode: string;
  schedule: string;
  lastSyncStatus: string;
  rowsSynced: number;
  createdAt: string;
  updatedAt: string;
  mappings: ConnectorTableMappingItem[];
  recentLogs: ConnectorSyncLogItem[];
}

export type ConnectorsTab = 'api' | 'ds';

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

function parseAllowedAgentsLabel(json: string): string {
  try {
    const parsed = JSON.parse(json || '[]');
    if (Array.isArray(parsed) && parsed.length > 0) {
      return parsed.join(', ');
    }
  } catch {
    // ignore malformed json
  }
  return 'None';
}

interface ConnectorsViewProps {
  apis: ConnectorApiItem[];
  dataSources: ConnectorDataSourceItem[];
  activeTab: ConnectorsTab;
  onTabChange: (tab: ConnectorsTab) => void;
  onAddApi: () => void;
  onEditApi: (api: ConnectorApiItem) => void;
  onAddDataSource: () => void;
  onEditDataSource: (ds: ConnectorDataSourceItem) => void;
  accessDeniedMessage?: string;
}

export default function ConnectorsView({
  apis,
  dataSources,
  activeTab,
  onTabChange,
  onAddApi,
  onEditApi,
  onAddDataSource,
  onEditDataSource,
  accessDeniedMessage
}: ConnectorsViewProps) {
  const [search, setSearch] = useState('');
  const [filterValue, setFilterValue] = useState('All');

  const pipelineCount = dataSources.filter(d => d.mode === 'DB-to-DB Sync').length;
  const healthyCount =
    apis.filter(a => a.status === 'Healthy').length +
    dataSources.filter(d => d.status === 'Healthy').length;

  function handleTabSwitch(nextTab: ConnectorsTab) {
    setSearch('');
    setFilterValue('All');
    onTabChange(nextTab);
  }

  const q = search.trim().toLowerCase();
  const filteredApis = apis.filter(a =>
    (filterValue === 'All' || a.protocol === filterValue) &&
    (!q ||
      a.name.toLowerCase().includes(q) ||
      a.baseUrl.toLowerCase().includes(q) ||
      (MODULE_LABELS[a.moduleKey] || a.moduleKey).toLowerCase().includes(q))
  );

  const filteredDataSources = dataSources.filter(d =>
    (filterValue === 'All' || d.mode === filterValue || d.sourceEngine === filterValue) &&
    (!q ||
      d.name.toLowerCase().includes(q) ||
      d.sourceHost.toLowerCase().includes(q) ||
      d.sourceDatabase.toLowerCase().includes(q))
  );

  if (accessDeniedMessage) {
    return (
      <section aria-labelledby="connectors-title">
        <div className="page-head">
          <h2 id="connectors-title">Connectors</h2>
        </div>
        <div className="panel" style={{ width: '100%' }}>
          <div style={{ fontSize: 13, color: '#b91c1c' }}>{accessDeniedMessage}</div>
        </div>
      </section>
    );
  }

  return (
    <section aria-labelledby="connectors-title">
      <div className="page-head">
        <h2 id="connectors-title">Connectors</h2>
        <button
          className="btn-white"
          type="button"
          onClick={activeTab === 'api' ? onAddApi : onAddDataSource}
        >
          {activeTab === 'api' ? '+ Add External API' : '+ Add Data Source'}
        </button>
      </div>

      <div className="perm-kpi-grid">
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">External APIs</div>
          <div className="perm-kpi-value">{apis.length}</div>
          <div className="perm-kpi-sub">REST / GraphQL / Webhook</div>
        </div>
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">Data Sources</div>
          <div className="perm-kpi-value">{dataSources.length}</div>
          <div className="perm-kpi-sub">SQL &amp; ERP DB Connections</div>
        </div>
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">DB-to-DB Pipelines</div>
          <div className="perm-kpi-value">{pipelineCount}</div>
          <div className="perm-kpi-sub">Scheduled Sync Active</div>
        </div>
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">Active &amp; Healthy</div>
          <div className="perm-kpi-value">{healthyCount}</div>
          <div className="perm-kpi-sub">Verified Connections</div>
        </div>
      </div>

      <div className="panel" style={{ width: '100%' }}>
        <div style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', justifyContent: 'space-between', gap: 12 }}>
          <div className="chat-filter-tabs" style={{ gridTemplateColumns: 'repeat(2, 1fr)', width: 340 }}>
            <div
              role="tab"
              aria-selected={activeTab === 'api'}
              tabIndex={0}
              className={`chat-filter-tab ${activeTab === 'api' ? 'active' : ''}`}
              onClick={() => handleTabSwitch('api')}
              onKeyDown={e => {
                if (e.key === 'Enter' || e.key === ' ') {
                  e.preventDefault();
                  handleTabSwitch('api');
                }
              }}
            >
              External APIs
            </div>
            <div
              role="tab"
              aria-selected={activeTab === 'ds'}
              tabIndex={0}
              className={`chat-filter-tab ${activeTab === 'ds' ? 'active' : ''}`}
              onClick={() => handleTabSwitch('ds')}
              onKeyDown={e => {
                if (e.key === 'Enter' || e.key === ' ') {
                  e.preventDefault();
                  handleTabSwitch('ds');
                }
              }}
            >
              Application Data Sources
            </div>
          </div>

          <div style={{ display: 'flex', alignItems: 'center', gap: 10, flex: 1, maxWidth: 520 }}>
            <input
              className="chat-search"
              style={{ margin: 0, background: '#fff' }}
              type="text"
              placeholder={activeTab === 'api' ? 'Search API connectors or URLs...' : 'Search data sources or hosts...'}
              value={search}
              onChange={e => setSearch(e.target.value)}
            />
            <select
              className="chat-search"
              style={{ margin: 0, background: '#fff', maxWidth: 200 }}
              value={filterValue}
              onChange={e => setFilterValue(e.target.value)}
            >
              {activeTab === 'api' ? (
                <>
                  <option value="All">All Protocols</option>
                  <option value="REST JSON">REST JSON</option>
                  <option value="GraphQL">GraphQL</option>
                  <option value="OpenAPI">OpenAPI</option>
                  <option value="Webhook">Webhook</option>
                </>
              ) : (
                <>
                  <option value="All">All Modes &amp; Engines</option>
                  <option value="DB-to-DB Sync">DB-to-DB Sync</option>
                  <option value="AI Read Query Source">AI Read Query Source</option>
                  <option value="PostgreSQL">PostgreSQL</option>
                  <option value="SQL Server">SQL Server</option>
                  <option value="MySQL">MySQL</option>
                  <option value="Oracle">Oracle</option>
                </>
              )}
            </select>
          </div>
        </div>
      </div>

      {activeTab === 'api' ? (
        <table className="data-table">
          <thead>
            <tr>
              <th>Connector Name</th>
              <th>Protocol</th>
              <th>Credential</th>
              <th>Module Scope</th>
              <th>Allowed Agents</th>
              <th>Status</th>
            </tr>
          </thead>
          <tbody>
            {filteredApis.length === 0 ? (
              <tr>
                <td colSpan={6} style={{ textAlign: 'center', padding: 24 }}>
                  No external API connectors configured yet. Click &ldquo;+ Add External API&rdquo; to add one.
                </td>
              </tr>
            ) : (
              filteredApis.map(a => {
                const statusStyle = a.status === 'Healthy'
                  ? PILL_ACTIVE_STYLE
                  : a.status === 'Unreachable'
                    ? PILL_WARN_STYLE
                    : PILL_OFF_STYLE;
                const authLabel = a.authType === 'Access Key' && a.accessKeyName !== 'None'
                  ? a.accessKeyName
                  : a.authType;
                return (
                  <tr
                    key={a.id}
                    className="clickable-row"
                    tabIndex={0}
                    onClick={() => onEditApi(a)}
                    onKeyDown={e => {
                      if (e.key === 'Enter' || e.key === ' ') {
                        e.preventDefault();
                        onEditApi(a);
                      }
                    }}
                  >
                    <td>
                      <div>{a.name}</div>
                      <span className="code-chip">{a.baseUrl}</span>
                    </td>
                    <td><span className="status-pill pill-blue">{a.protocol}</span></td>
                    <td>{authLabel}</td>
                    <td>{MODULE_LABELS[a.moduleKey] || a.moduleKey}</td>
                    <td>{parseAllowedAgentsLabel(a.allowedAgentsJson)}</td>
                    <td><span className="status-pill" style={statusStyle}>{a.status}</span></td>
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
              <th>Data Source Name</th>
              <th>Mode &amp; Pipeline</th>
              <th>Engine Pair</th>
              <th>Schedule</th>
              <th>Module Scope</th>
              <th>Status</th>
            </tr>
          </thead>
          <tbody>
            {filteredDataSources.length === 0 ? (
              <tr>
                <td colSpan={6} style={{ textAlign: 'center', padding: 24 }}>
                  No application data sources configured yet. Click &ldquo;+ Add Data Source&rdquo; to add one.
                </td>
              </tr>
            ) : (
              filteredDataSources.map(d => {
                const pair = d.mode === 'DB-to-DB Sync'
                  ? `${d.sourceEngine} → ${d.targetDestination === 'AFISOL Hive DB' ? 'Hive DB' : d.targetEngine}`
                  : `${d.sourceEngine} (Read Only)`;
                const statusStyle = d.status === 'Healthy'
                  ? PILL_ACTIVE_STYLE
                  : d.status === 'Unreachable' || d.status === 'Error'
                    ? PILL_WARN_STYLE
                    : PILL_OFF_STYLE;
                return (
                  <tr
                    key={d.id}
                    className="clickable-row"
                    tabIndex={0}
                    onClick={() => onEditDataSource(d)}
                    onKeyDown={e => {
                      if (e.key === 'Enter' || e.key === ' ') {
                        e.preventDefault();
                        onEditDataSource(d);
                      }
                    }}
                  >
                    <td>
                      <div>{d.name}</div>
                      <span className="code-chip">{d.sourceHost}/{d.sourceDatabase}</span>
                    </td>
                    <td>
                      <span
                        className="status-pill"
                        style={d.mode === 'DB-to-DB Sync' ? { background: '#eef4ff', color: '#1d4ed8' } : PILL_WARN_STYLE}
                      >
                        {d.mode}
                      </span>
                    </td>
                    <td>{pair}</td>
                    <td>{d.mode === 'DB-to-DB Sync' ? d.schedule : 'On-Demand'}</td>
                    <td>{MODULE_LABELS[d.moduleKey] || d.moduleKey}</td>
                    <td><span className="status-pill" style={statusStyle}>{d.status}</span></td>
                  </tr>
                );
              })
            )}
          </tbody>
        </table>
      )}
    </section>
  );
}
