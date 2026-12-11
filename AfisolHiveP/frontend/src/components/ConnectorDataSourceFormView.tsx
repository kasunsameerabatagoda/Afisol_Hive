import { useEffect, useState, type CSSProperties, type FormEvent } from 'react';
import type { ConnectorSyncLogItem, ConnectorTableMappingItem } from './ConnectorsView';
import { MODULE_LABELS } from './ToolsMcpView';

export interface ConnectorDataSourceFormValues {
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
  sourcePassword: string;
  hasSourcePassword: boolean;
  sslMode: string;
  allowedAgentsJson: string;
  targetDestination: string;
  targetEngine: string;
  targetHost: string;
  targetPort: number;
  targetDatabase: string;
  targetUsername: string;
  targetPassword: string;
  hasTargetPassword: boolean;
  syncMode: string;
  schedule: string;
  lastSyncStatus: string;
  rowsSynced: number;
  mappings: ConnectorTableMappingItem[];
  recentLogs: ConnectorSyncLogItem[];
}

interface ConnectorDataSourceFormViewProps {
  initialDataSource: ConnectorDataSourceFormValues;
  agents: { id: number; name: string }[];
  isSaving: boolean;
  onCancel: () => void;
  onSave: (values: ConnectorDataSourceFormValues) => Promise<void> | void;
  onTest?: (values: ConnectorDataSourceFormValues) => Promise<void> | void;
  onRunSync?: (values: ConnectorDataSourceFormValues) => Promise<void> | void;
  onDelete?: (values: ConnectorDataSourceFormValues) => Promise<void> | void;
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

const ROW_GRID_2_STYLE: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
  gap: '14px 18px',
  marginBottom: 14
};

const ROW_GRID_3_STYLE: CSSProperties = {
  display: 'grid',
  gridTemplateColumns: 'repeat(3, minmax(0, 1fr))',
  gap: '12px 16px',
  marginBottom: 14
};

const SECTION_DIVIDER_STYLE: CSSProperties = {
  fontSize: 12.5,
  color: 'var(--navy)',
  padding: '8px 0 6px',
  margin: '10px 0 12px',
  borderBottom: '1px solid var(--border)'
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

const SAFE_SQL_IDENT_REGEX = /^[A-Za-z_][A-Za-z0-9_]{0,63}(\.[A-Za-z_][A-Za-z0-9_]{0,63})?$/;

function parseAgentsArray(json: string): string[] {
  try {
    const parsed = JSON.parse(json || '[]');
    return Array.isArray(parsed) ? parsed.map(String) : [];
  } catch {
    return [];
  }
}

export default function ConnectorDataSourceFormView({
  initialDataSource,
  agents,
  isSaving,
  onCancel,
  onSave,
  onTest,
  onRunSync,
  onDelete
}: ConnectorDataSourceFormViewProps) {
  const [name, setName] = useState(initialDataSource.name);
  const [mode, setMode] = useState(initialDataSource.mode || 'DB-to-DB Sync');
  const [moduleKey, setModuleKey] = useState(initialDataSource.moduleKey || 'finance');
  const [status, setStatus] = useState(initialDataSource.status || 'Healthy');
  const [sourceEngine, setSourceEngine] = useState(initialDataSource.sourceEngine || 'PostgreSQL');
  const [sourceHost, setSourceHost] = useState(initialDataSource.sourceHost);
  const [sourcePort, setSourcePort] = useState(initialDataSource.sourcePort || 5432);
  const [sourceDatabase, setSourceDatabase] = useState(initialDataSource.sourceDatabase);
  const [sourceUsername, setSourceUsername] = useState(initialDataSource.sourceUsername);
  const [sourcePassword, setSourcePassword] = useState('');
  const [sslMode, setSslMode] = useState(initialDataSource.sslMode || 'Require');
  const [selectedAgents, setSelectedAgents] = useState<string[]>(parseAgentsArray(initialDataSource.allowedAgentsJson));

  const [targetDestination, setTargetDestination] = useState(initialDataSource.targetDestination || 'AFISOL Hive DB');
  const [targetEngine, setTargetEngine] = useState(initialDataSource.targetEngine || 'SQL Server');
  const [targetHost, setTargetHost] = useState(initialDataSource.targetHost);
  const [targetPort, setTargetPort] = useState(initialDataSource.targetPort || 1433);
  const [targetDatabase, setTargetDatabase] = useState(initialDataSource.targetDatabase);
  const [targetUsername, setTargetUsername] = useState(initialDataSource.targetUsername);
  const [targetPassword, setTargetPassword] = useState('');
  const [syncMode, setSyncMode] = useState(initialDataSource.syncMode || 'Incremental Watermark');
  const [schedule, setSchedule] = useState(initialDataSource.schedule || 'Every 15 min');
  const [mappings, setMappings] = useState<ConnectorTableMappingItem[]>(
    initialDataSource.mappings.length > 0
      ? initialDataSource.mappings
      : [{ sourceTable: '', watermarkColumn: 'id', targetTable: '', enabled: true }]
  );

  const [formError, setFormError] = useState('');

  useEffect(() => {
    setName(initialDataSource.name);
    setMode(initialDataSource.mode || 'DB-to-DB Sync');
    setModuleKey(initialDataSource.moduleKey || 'finance');
    setStatus(initialDataSource.status || 'Healthy');
    setSourceEngine(initialDataSource.sourceEngine || 'PostgreSQL');
    setSourceHost(initialDataSource.sourceHost);
    setSourcePort(initialDataSource.sourcePort || 5432);
    setSourceDatabase(initialDataSource.sourceDatabase);
    setSourceUsername(initialDataSource.sourceUsername);
    setSourcePassword('');
    setSslMode(initialDataSource.sslMode || 'Require');
    setSelectedAgents(parseAgentsArray(initialDataSource.allowedAgentsJson));
    setTargetDestination(initialDataSource.targetDestination || 'AFISOL Hive DB');
    setTargetEngine(initialDataSource.targetEngine || 'SQL Server');
    setTargetHost(initialDataSource.targetHost);
    setTargetPort(initialDataSource.targetPort || 1433);
    setTargetDatabase(initialDataSource.targetDatabase);
    setTargetUsername(initialDataSource.targetUsername);
    setTargetPassword('');
    setSyncMode(initialDataSource.syncMode || 'Incremental Watermark');
    setSchedule(initialDataSource.schedule || 'Every 15 min');
    setMappings(
      initialDataSource.mappings.length > 0
        ? initialDataSource.mappings
        : [{ sourceTable: '', watermarkColumn: 'id', targetTable: '', enabled: true }]
    );
    setFormError('');
  }, [initialDataSource]);

  const isEdit = initialDataSource.id > 0;
  const isSyncMode = mode === 'DB-to-DB Sync';
  const isExternalTarget = isSyncMode && targetDestination === 'External Target DB';

  function toggleAgent(agentName: string) {
    setSelectedAgents(prev =>
      prev.includes(agentName) ? prev.filter(a => a !== agentName) : [...prev, agentName]
    );
  }

  function updateMapping(idx: number, patch: Partial<ConnectorTableMappingItem>) {
    setMappings(prev => prev.map((m, i) => (i === idx ? { ...m, ...patch } : m)));
  }

  function addMappingRow() {
    setMappings(prev => [...prev, { sourceTable: '', watermarkColumn: 'id', targetTable: '', enabled: true }]);
  }

  function removeMappingRow(idx: number) {
    setMappings(prev => prev.filter((_, i) => i !== idx));
  }

  function buildValues(): ConnectorDataSourceFormValues {
    return {
      ...initialDataSource,
      name: name.trim() || initialDataSource.name,
      mode,
      moduleKey,
      status,
      sourceEngine,
      sourceHost: sourceHost.trim(),
      sourcePort: Number(sourcePort) || 5432,
      sourceDatabase: sourceDatabase.trim(),
      sourceUsername: sourceUsername.trim(),
      sourcePassword: sourcePassword.trim(),
      sslMode,
      allowedAgentsJson: JSON.stringify(selectedAgents),
      targetDestination,
      targetEngine,
      targetHost: targetHost.trim(),
      targetPort: Number(targetPort) || 1433,
      targetDatabase: targetDatabase.trim(),
      targetUsername: targetUsername.trim(),
      targetPassword: targetPassword.trim(),
      syncMode,
      schedule,
      mappings: mappings
        .filter(m => m.sourceTable.trim() || m.targetTable.trim())
        .map(m => ({
          ...m,
          sourceTable: m.sourceTable.trim(),
          watermarkColumn: m.watermarkColumn.trim() || 'id',
          targetTable: m.targetTable.trim()
        }))
    };
  }

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    if (!name.trim() || !sourceHost.trim() || !sourceDatabase.trim() || !sourceUsername.trim()) {
      setFormError('Data Source Name, Source Host, Database Name, and Username are required.');
      return;
    }

    if (isExternalTarget && (!targetHost.trim() || !targetDatabase.trim() || !targetUsername.trim())) {
      setFormError('Target Host, Target Database, and Target Username are required for External Target DB.');
      return;
    }

    const nonEmptyMappings = mappings.filter(m => m.sourceTable.trim() || m.targetTable.trim());
    for (const m of nonEmptyMappings) {
      const src = m.sourceTable.trim();
      const wm = (m.watermarkColumn || 'id').trim();
      const tgt = m.targetTable.trim();
      if (!SAFE_SQL_IDENT_REGEX.test(src) || !SAFE_SQL_IDENT_REGEX.test(wm) || !SAFE_SQL_IDENT_REGEX.test(tgt)) {
        setFormError('Table and column identifiers must use only letters, digits, underscores, and an optional schema prefix (e.g. dbo.invoices).');
        return;
      }
    }

    setFormError('');
    await onSave(buildValues());
  }

  return (
    <section aria-labelledby="ds-form-page-title">
      <div className="page-head">
        <h2 id="ds-form-page-title">{isEdit ? `Edit Data Source — ${initialDataSource.name}` : 'Add Data Source'}</h2>
        <button className="btn-white" type="button" onClick={onCancel} disabled={isSaving}>
          ← Back to Connectors
        </button>
      </div>

      <form className="panel" style={{ width: '100%' }} onSubmit={handleSubmit} noValidate>
        {formError && (
          <div role="alert" style={{ ...ERROR_STYLE, marginBottom: 12, padding: '8px 10px', background: '#fef2f2', border: '1px solid #fecaca', borderRadius: 7 }}>
            {formError}
          </div>
        )}

        <div style={{ ...SECTION_DIVIDER_STYLE, marginTop: 0 }}>General</div>
        <div style={ROW_GRID_2_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="df-name">
              Data Source Name <span style={{ color: '#dc2626' }}>*</span>
            </label>
            <input
              id="df-name"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="e.g. ERP Finance Warehouse Sync"
              value={name}
              onChange={e => setName(e.target.value)}
              required
              autoFocus
            />
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            <div>
              <label style={LABEL_STYLE} htmlFor="df-mode">Mode</label>
              <select
                id="df-mode"
                className="chat-search"
                style={INPUT_STYLE}
                value={mode}
                onChange={e => setMode(e.target.value)}
              >
                <option value="DB-to-DB Sync">DB-to-DB Sync</option>
                <option value="AI Read Query Source">AI Read Query Source</option>
              </select>
            </div>
            <div>
              <label style={LABEL_STYLE} htmlFor="df-module">ScopeEnforcer Module</label>
              <select
                id="df-module"
                className="chat-search"
                style={INPUT_STYLE}
                value={moduleKey}
                onChange={e => setModuleKey(e.target.value)}
              >
                {Object.entries(MODULE_LABELS).map(([k, label]) => (
                  <option key={k} value={k}>{label}</option>
                ))}
              </select>
            </div>
          </div>
        </div>

        <div style={SECTION_DIVIDER_STYLE}>Source Database</div>
        <div style={ROW_GRID_3_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="df-src-engine">Source Engine</label>
            <select
              id="df-src-engine"
              className="chat-search"
              style={INPUT_STYLE}
              value={sourceEngine}
              onChange={e => setSourceEngine(e.target.value)}
            >
              <option value="PostgreSQL">PostgreSQL</option>
              <option value="SQL Server">SQL Server</option>
              <option value="MySQL">MySQL</option>
              <option value="Oracle">Oracle</option>
              <option value="ERP OData Feed">ERP OData Feed</option>
            </select>
          </div>
          <div>
            <label style={LABEL_STYLE} htmlFor="df-src-host">
              Host <span style={{ color: '#dc2626' }}>*</span>
            </label>
            <input
              id="df-src-host"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="db.afisol.internal"
              value={sourceHost}
              onChange={e => setSourceHost(e.target.value)}
              required
            />
          </div>
          <div>
            <label style={LABEL_STYLE} htmlFor="df-src-port">Port</label>
            <input
              id="df-src-port"
              type="number"
              min={1}
              max={65535}
              className="chat-search"
              style={INPUT_STYLE}
              value={sourcePort}
              onChange={e => setSourcePort(Number(e.target.value))}
            />
          </div>
        </div>

        <div style={ROW_GRID_3_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="df-src-db">
              Database Name <span style={{ color: '#dc2626' }}>*</span>
            </label>
            <input
              id="df-src-db"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="erp_prod"
              value={sourceDatabase}
              onChange={e => setSourceDatabase(e.target.value)}
              required
            />
          </div>
          <div>
            <label style={LABEL_STYLE} htmlFor="df-src-user">
              Username <span style={{ color: '#dc2626' }}>*</span>
            </label>
            <input
              id="df-src-user"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="hive_reader"
              value={sourceUsername}
              onChange={e => setSourceUsername(e.target.value)}
              required
            />
          </div>
          <div>
            <label style={LABEL_STYLE} htmlFor="df-src-pass">Password (Write-Only)</label>
            <input
              id="df-src-pass"
              type="password"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder={initialDataSource.hasSourcePassword ? 'Leave blank to keep saved password' : 'Encrypted at rest'}
              value={sourcePassword}
              onChange={e => setSourcePassword(e.target.value)}
              autoComplete="new-password"
            />
            {initialDataSource.hasSourcePassword && (
              <span style={HINT_STYLE}>Has saved credential — leave blank to keep.</span>
            )}
          </div>
        </div>

        <div style={ROW_GRID_2_STYLE}>
          <div>
            <span style={LABEL_STYLE}>SSL Mode &amp; Status</span>
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
              <select
                aria-label="SSL Mode"
                className="chat-search"
                style={INPUT_STYLE}
                value={sslMode}
                onChange={e => setSslMode(e.target.value)}
              >
                <option value="Require">SSL: Require</option>
                <option value="Prefer">SSL: Prefer</option>
                <option value="Disable">SSL: Disable</option>
              </select>
              <select
                aria-label="Status"
                className="chat-search"
                style={INPUT_STYLE}
                value={status}
                onChange={e => setStatus(e.target.value)}
              >
                <option value="Healthy">Active (Healthy)</option>
                <option value="Unreachable">Unreachable</option>
                <option value="Disabled">Disabled</option>
              </select>
            </div>
          </div>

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
        </div>

        {isSyncMode && (
          <div>
            <div style={SECTION_DIVIDER_STYLE}>Target Database &amp; Stream Mapping (DB-to-DB Sync)</div>
            <div style={ROW_GRID_3_STYLE}>
              <div>
                <label style={LABEL_STYLE} htmlFor="df-tgt-dest">Target Destination</label>
                <select
                  id="df-tgt-dest"
                  className="chat-search"
                  style={INPUT_STYLE}
                  value={targetDestination}
                  onChange={e => setTargetDestination(e.target.value)}
                >
                  <option value="AFISOL Hive DB">AFISOL Hive DB</option>
                  <option value="External Target DB">External Target DB</option>
                </select>
              </div>
              <div>
                <label style={LABEL_STYLE} htmlFor="df-sync-mode">Sync Mode</label>
                <select
                  id="df-sync-mode"
                  className="chat-search"
                  style={INPUT_STYLE}
                  value={syncMode}
                  onChange={e => setSyncMode(e.target.value)}
                >
                  <option value="Incremental Watermark">Incremental Watermark</option>
                  <option value="Full Refresh">Full Refresh</option>
                  <option value="Append Only">Append Only</option>
                </select>
              </div>
              <div>
                <label style={LABEL_STYLE} htmlFor="df-schedule">Schedule</label>
                <select
                  id="df-schedule"
                  className="chat-search"
                  style={INPUT_STYLE}
                  value={schedule}
                  onChange={e => setSchedule(e.target.value)}
                >
                  <option value="Every 15 min">Every 15 min</option>
                  <option value="Hourly">Hourly</option>
                  <option value="Daily">Daily</option>
                  <option value="Manual">Manual</option>
                </select>
              </div>
            </div>

            {isExternalTarget && (
              <>
                <div style={ROW_GRID_3_STYLE}>
                  <div>
                    <label style={LABEL_STYLE} htmlFor="df-tgt-engine">Target Engine</label>
                    <select
                      id="df-tgt-engine"
                      className="chat-search"
                      style={INPUT_STYLE}
                      value={targetEngine}
                      onChange={e => setTargetEngine(e.target.value)}
                    >
                      <option value="SQL Server">SQL Server</option>
                      <option value="PostgreSQL">PostgreSQL</option>
                      <option value="MySQL">MySQL</option>
                      <option value="Oracle">Oracle</option>
                    </select>
                  </div>
                  <div>
                    <label style={LABEL_STYLE} htmlFor="df-tgt-host">Target Host *</label>
                    <input
                      id="df-tgt-host"
                      className="chat-search"
                      style={INPUT_STYLE}
                      placeholder="target-db.example.com"
                      value={targetHost}
                      onChange={e => setTargetHost(e.target.value)}
                    />
                  </div>
                  <div>
                    <label style={LABEL_STYLE} htmlFor="df-tgt-port">Target Port</label>
                    <input
                      id="df-tgt-port"
                      type="number"
                      min={1}
                      max={65535}
                      className="chat-search"
                      style={INPUT_STYLE}
                      value={targetPort}
                      onChange={e => setTargetPort(Number(e.target.value))}
                    />
                  </div>
                </div>
                <div style={ROW_GRID_3_STYLE}>
                  <div>
                    <label style={LABEL_STYLE} htmlFor="df-tgt-db">Target DB *</label>
                    <input
                      id="df-tgt-db"
                      className="chat-search"
                      style={INPUT_STYLE}
                      placeholder="afisol_hive"
                      value={targetDatabase}
                      onChange={e => setTargetDatabase(e.target.value)}
                    />
                  </div>
                  <div>
                    <label style={LABEL_STYLE} htmlFor="df-tgt-user">Target Username *</label>
                    <input
                      id="df-tgt-user"
                      className="chat-search"
                      style={INPUT_STYLE}
                      value={targetUsername}
                      onChange={e => setTargetUsername(e.target.value)}
                    />
                  </div>
                  <div>
                    <label style={LABEL_STYLE} htmlFor="df-tgt-pass">Target Password (Write-Only)</label>
                    <input
                      id="df-tgt-pass"
                      type="password"
                      className="chat-search"
                      style={INPUT_STYLE}
                      placeholder={initialDataSource.hasTargetPassword ? 'Leave blank to keep saved password' : 'Write-only'}
                      value={targetPassword}
                      onChange={e => setTargetPassword(e.target.value)}
                      autoComplete="new-password"
                    />
                    {initialDataSource.hasTargetPassword && (
                      <span style={HINT_STYLE}>Has saved credential — leave blank to keep.</span>
                    )}
                  </div>
                </div>
              </>
            )}

            <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', margin: '8px 0' }}>
              <span style={{ fontSize: 12 }}>Table Mapping Grid</span>
              <button className="btn" type="button" onClick={addMappingRow}>+ Add Table Mapping</button>
            </div>
            <table className="data-table">
              <thead>
                <tr>
                  <th>Source Table</th>
                  <th>Watermark / Key Column</th>
                  <th>Target Table</th>
                  <th>Enabled</th>
                  <th>Remove</th>
                </tr>
              </thead>
              <tbody>
                {mappings.length === 0 ? (
                  <tr>
                    <td colSpan={5} style={{ textAlign: 'center', padding: 16 }}>
                      No table mappings yet. Click &ldquo;+ Add Table Mapping&rdquo;.
                    </td>
                  </tr>
                ) : (
                  mappings.map((m, idx) => (
                    <tr key={idx}>
                      <td>
                        <input
                          className="chat-search"
                          style={INPUT_STYLE}
                          placeholder="public.source_table"
                          value={m.sourceTable}
                          onChange={e => updateMapping(idx, { sourceTable: e.target.value })}
                        />
                      </td>
                      <td>
                        <input
                          className="chat-search"
                          style={INPUT_STYLE}
                          placeholder="updated_at"
                          value={m.watermarkColumn}
                          onChange={e => updateMapping(idx, { watermarkColumn: e.target.value })}
                        />
                      </td>
                      <td>
                        <input
                          className="chat-search"
                          style={INPUT_STYLE}
                          placeholder="dbo.target_table"
                          value={m.targetTable}
                          onChange={e => updateMapping(idx, { targetTable: e.target.value })}
                        />
                      </td>
                      <td>
                        <input
                          type="checkbox"
                          checked={m.enabled}
                          onChange={e => updateMapping(idx, { enabled: e.target.checked })}
                        />
                      </td>
                      <td>
                        <button
                          className="btn btn-sm"
                          type="button"
                          style={{ color: '#dc2626' }}
                          onClick={() => removeMappingRow(idx)}
                        >
                          ✕
                        </button>
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        )}

        {isEdit && initialDataSource.recentLogs.length > 0 && (
          <div style={{ marginTop: 14 }}>
            <div style={{ fontSize: 12, marginBottom: 6 }}>Recent Sync History ({initialDataSource.lastSyncStatus})</div>
            <table className="data-table">
              <thead>
                <tr>
                  <th>Completed</th>
                  <th>Rows</th>
                  <th>Status</th>
                  <th>Message</th>
                </tr>
              </thead>
              <tbody>
                {initialDataSource.recentLogs.slice(0, 5).map(l => (
                  <tr key={l.id}>
                    <td>{l.completedAt || l.startedAt}</td>
                    <td>{l.rowsSynced}</td>
                    <td>{l.status}</td>
                    <td>{l.message}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, paddingTop: 12, borderTop: '1px solid var(--border)', marginTop: 14 }}>
          <button type="button" className="btn" onClick={onCancel} disabled={isSaving}>
            Cancel
          </button>
          {isEdit && onTest && (
            <button
              type="button"
              className="btn"
              disabled={isSaving}
              onClick={() => onTest(buildValues())}
            >
              Test Connection
            </button>
          )}
          {isEdit && isSyncMode && onRunSync && (
            <button
              type="button"
              className="btn"
              disabled={isSaving}
              onClick={() => onRunSync(buildValues())}
            >
              Run Sync Now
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
              Delete Data Source
            </button>
          )}
          <button type="submit" className="btn btn-primary" disabled={isSaving}>
            {isSaving ? 'Saving...' : 'Save Data Source'}
          </button>
        </div>
      </form>
    </section>
  );
}
