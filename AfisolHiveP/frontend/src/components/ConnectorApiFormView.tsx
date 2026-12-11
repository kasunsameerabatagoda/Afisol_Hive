import { useEffect, useState, type CSSProperties, type FormEvent } from 'react';
import { MODULE_LABELS } from './ToolsMcpView';

export interface ConnectorApiFormValues {
  id: number;
  name: string;
  protocol: string;
  baseUrl: string;
  authType: string;
  accessKeyId: number | null;
  secret: string;
  hasSecret: boolean;
  accessMode: string;
  moduleKey: string;
  allowedAgentsJson: string;
  timeoutSeconds: number;
  headersJson: string;
  status: string;
  healthStatus: string;
  description: string;
}

interface ConnectorApiFormViewProps {
  initialApi: ConnectorApiFormValues;
  agents: { id: number; name: string }[];
  accessKeys: { id: number; keyName: string; tokenPreview: string; status: string }[];
  isSaving: boolean;
  onCancel: () => void;
  onSave: (values: ConnectorApiFormValues) => Promise<void> | void;
  onTest?: (values: ConnectorApiFormValues) => Promise<void> | void;
  onDelete?: (values: ConnectorApiFormValues) => Promise<void> | void;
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

function parseAgentsArray(json: string): string[] {
  try {
    const parsed = JSON.parse(json || '[]');
    return Array.isArray(parsed) ? parsed.map(String) : [];
  } catch {
    return [];
  }
}

export default function ConnectorApiFormView({
  initialApi,
  agents,
  accessKeys,
  isSaving,
  onCancel,
  onSave,
  onTest,
  onDelete
}: ConnectorApiFormViewProps) {
  const [name, setName] = useState(initialApi.name);
  const [protocol, setProtocol] = useState(initialApi.protocol || 'REST JSON');
  const [baseUrl, setBaseUrl] = useState(initialApi.baseUrl);
  const [authType, setAuthType] = useState(initialApi.authType || 'None');
  const [accessKeyId, setAccessKeyId] = useState<number | null>(initialApi.accessKeyId ?? null);
  const [secret, setSecret] = useState('');
  const [accessMode, setAccessMode] = useState(initialApi.accessMode || 'Read-Only GET');
  const [moduleKey, setModuleKey] = useState(initialApi.moduleKey || 'finance');
  const [selectedAgents, setSelectedAgents] = useState<string[]>(parseAgentsArray(initialApi.allowedAgentsJson));
  const [timeoutSeconds, setTimeoutSeconds] = useState(initialApi.timeoutSeconds || 30);
  const [status, setStatus] = useState(initialApi.status || 'Healthy');
  const [headersJson, setHeadersJson] = useState(initialApi.headersJson || '{"Accept": "application/json"}');
  const [description, setDescription] = useState(initialApi.description);

  const [nameError, setNameError] = useState('');
  const [urlError, setUrlError] = useState('');
  const [headersError, setHeadersError] = useState('');
  const [timeoutError, setTimeoutError] = useState('');

  useEffect(() => {
    setName(initialApi.name);
    setProtocol(initialApi.protocol || 'REST JSON');
    setBaseUrl(initialApi.baseUrl);
    setAuthType(initialApi.authType || 'None');
    setAccessKeyId(initialApi.accessKeyId ?? null);
    setSecret('');
    setAccessMode(initialApi.accessMode || 'Read-Only GET');
    setModuleKey(initialApi.moduleKey || 'finance');
    setSelectedAgents(parseAgentsArray(initialApi.allowedAgentsJson));
    setTimeoutSeconds(initialApi.timeoutSeconds || 30);
    setStatus(initialApi.status || 'Healthy');
    setHeadersJson(initialApi.headersJson || '{"Accept": "application/json"}');
    setDescription(initialApi.description);
    setNameError('');
    setUrlError('');
    setHeadersError('');
    setTimeoutError('');
  }, [initialApi]);

  const isEdit = initialApi.id > 0;

  function toggleAgent(agentName: string) {
    setSelectedAgents(prev =>
      prev.includes(agentName) ? prev.filter(a => a !== agentName) : [...prev, agentName]
    );
  }

  function buildValues(): ConnectorApiFormValues {
    return {
      ...initialApi,
      name: name.trim() || initialApi.name,
      protocol,
      baseUrl: baseUrl.trim(),
      authType,
      accessKeyId: authType === 'Access Key' ? accessKeyId : null,
      secret: secret.trim(),
      accessMode,
      moduleKey,
      allowedAgentsJson: JSON.stringify(selectedAgents),
      timeoutSeconds: Number(timeoutSeconds) || 30,
      headersJson: headersJson.trim() || '{}',
      status,
      description: description.trim()
    };
  }

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    let ok = true;

    const trimmedName = name.trim();
    if (!trimmedName) {
      setNameError('Connector Name is required.');
      ok = false;
    } else if (trimmedName.length > 150) {
      setNameError('Connector Name cannot exceed 150 characters.');
      ok = false;
    } else {
      setNameError('');
    }

    const trimmedUrl = baseUrl.trim();
    if (!trimmedUrl || !/^https?:\/\/.+/i.test(trimmedUrl)) {
      setUrlError('Enter a valid http:// or https:// Base URL.');
      ok = false;
    } else {
      setUrlError('');
    }

    const numericTimeout = Number(timeoutSeconds);
    if (Number.isNaN(numericTimeout) || numericTimeout < 5 || numericTimeout > 120) {
      setTimeoutError('Timeout must be between 5 and 120 seconds.');
      ok = false;
    } else {
      setTimeoutError('');
    }

    const hdrs = headersJson.trim() || '{}';
    if (/[\r\n]/.test(hdrs)) {
      setHeadersError('Headers JSON cannot contain newline characters.');
      ok = false;
    } else {
      try {
        const parsed = JSON.parse(hdrs);
        if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
          setHeadersError('Headers JSON must be a valid JSON object.');
          ok = false;
        } else {
          setHeadersError('');
        }
      } catch {
        setHeadersError('Headers JSON must be valid JSON.');
        ok = false;
      }
    }

    if (!ok) return;
    await onSave(buildValues());
  }

  return (
    <section aria-labelledby="api-form-page-title">
      <div className="page-head">
        <h2 id="api-form-page-title">{isEdit ? `Edit External API — ${initialApi.name}` : 'Add External API'}</h2>
        <button className="btn-white" type="button" onClick={onCancel} disabled={isSaving}>
          ← Back to Connectors
        </button>
      </div>

      <form className="panel" style={{ width: '100%' }} onSubmit={handleSubmit} noValidate>
        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="af-name">
              Connector Name <span style={{ color: '#dc2626' }}>*</span>
            </label>
            <input
              id="af-name"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="e.g. Stripe Billing API"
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
            <label style={LABEL_STYLE} htmlFor="af-protocol">Protocol</label>
            <select
              id="af-protocol"
              className="chat-search"
              style={INPUT_STYLE}
              value={protocol}
              onChange={e => setProtocol(e.target.value)}
            >
              <option value="REST JSON">REST JSON</option>
              <option value="GraphQL">GraphQL</option>
              <option value="OpenAPI">OpenAPI</option>
              <option value="Webhook">Webhook</option>
            </select>
          </div>
        </div>

        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="af-url">
              Base URL (SSRF-validated) <span style={{ color: '#dc2626' }}>*</span>
            </label>
            <input
              id="af-url"
              type="url"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="https://api.example.com/v1"
              value={baseUrl}
              onChange={e => {
                setBaseUrl(e.target.value);
                if (urlError) setUrlError('');
              }}
              aria-invalid={Boolean(urlError)}
              required
            />
            {urlError && <div role="alert" style={ERROR_STYLE}>{urlError}</div>}
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: authType === 'Access Key' ? '1fr 1fr' : '1fr', gap: 12 }}>
            <div>
              <label style={LABEL_STYLE} htmlFor="af-auth-type">Auth Type</label>
              <select
                id="af-auth-type"
                className="chat-search"
                style={INPUT_STYLE}
                value={authType}
                onChange={e => setAuthType(e.target.value)}
              >
                <option value="Access Key">Saved Credential &amp; Secret</option>
                <option value="Bearer Token">Bearer Token</option>
                <option value="API Key Header">API Key Header</option>
                <option value="Basic">Basic</option>
                <option value="None">None</option>
              </select>
            </div>
            {authType === 'Access Key' && (
              <div>
                <label style={LABEL_STYLE} htmlFor="af-access-key">Credential &amp; Secret</label>
                <select
                  id="af-access-key"
                  className="chat-search"
                  style={INPUT_STYLE}
                  value={accessKeyId ?? ''}
                  onChange={e => setAccessKeyId(e.target.value ? Number(e.target.value) : null)}
                >
                  <option value="">Select Credential / Secret...</option>
                  {accessKeys.map(k => (
                    <option key={k.id} value={k.id}>
                      {k.keyName} ({k.tokenPreview})
                    </option>
                  ))}
                </select>
              </div>
            )}
          </div>
        </div>

        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="af-secret">Credential Secret (Write-Only)</label>
            <input
              id="af-secret"
              type="password"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder={initialApi.hasSecret ? 'Leave blank to keep saved credential' : 'Write-only — encrypted at rest'}
              value={secret}
              onChange={e => setSecret(e.target.value)}
              autoComplete="new-password"
            />
            <span style={HINT_STYLE}>
              {initialApi.hasSecret
                ? 'Has saved credential — leave blank to keep.'
                : 'Encrypted at rest via ASP.NET Core Data Protection.'}
            </span>
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            <div>
              <label style={LABEL_STYLE} htmlFor="af-mode">Access Mode</label>
              <select
                id="af-mode"
                className="chat-search"
                style={INPUT_STYLE}
                value={accessMode}
                onChange={e => setAccessMode(e.target.value)}
              >
                <option value="Read-Only GET">Read-Only GET</option>
                <option value="Read + Write">Read + Write</option>
              </select>
            </div>

            <div>
              <label style={LABEL_STYLE} htmlFor="af-module">Module Scope</label>
              <select
                id="af-module"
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

          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12 }}>
            <div>
              <label style={LABEL_STYLE} htmlFor="af-timeout">Timeout (sec)</label>
              <input
                id="af-timeout"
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
                {isEdit ? `Health: ${initialApi.healthStatus || 'Not verified'}` : 'Verified on Test or Save.'}
              </span>
            </div>

            <div>
              <label style={LABEL_STYLE} htmlFor="af-status">Status</label>
              <select
                id="af-status"
                className="chat-search"
                style={INPUT_STYLE}
                value={status}
                onChange={e => setStatus(e.target.value)}
              >
                <option value="Healthy">Healthy</option>
                <option value="Unreachable">Unreachable</option>
                <option value="Disabled">Disabled</option>
              </select>
            </div>
          </div>
        </div>

        <div style={{ marginBottom: 14 }}>
          <label style={LABEL_STYLE} htmlFor="af-headers">Custom Headers JSON</label>
          <textarea
            id="af-headers"
            className="chat-search"
            style={{
              ...INPUT_STYLE,
              height: 58,
              resize: 'vertical',
              fontFamily: 'ui-monospace, SFMono-Regular, Menlo, monospace'
            }}
            value={headersJson}
            onChange={e => {
              setHeadersJson(e.target.value);
              if (headersError) setHeadersError('');
            }}
            aria-invalid={Boolean(headersError)}
          />
          {headersError && <div role="alert" style={ERROR_STYLE}>{headersError}</div>}
        </div>

        <div style={{ marginBottom: 14 }}>
          <label style={LABEL_STYLE} htmlFor="af-desc">Description</label>
          <textarea
            id="af-desc"
            className="chat-search"
            style={{ ...INPUT_STYLE, height: 58, resize: 'vertical' }}
            value={description}
            onChange={e => setDescription(e.target.value)}
          />
        </div>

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
          {isEdit && onDelete && (
            <button
              type="button"
              className="btn"
              style={{ color: '#dc2626', borderColor: '#fecaca' }}
              disabled={isSaving}
              onClick={() => onDelete(buildValues())}
            >
              Delete Connector
            </button>
          )}
          <button type="submit" className="btn btn-primary" disabled={isSaving}>
            {isSaving ? 'Saving...' : 'Save API Connector'}
          </button>
        </div>
      </form>
    </section>
  );
}
