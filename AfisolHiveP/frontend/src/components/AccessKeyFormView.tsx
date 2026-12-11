import { useEffect, useState, type CSSProperties, type FormEvent } from 'react';
import { AccessKeyStatusLabel } from '../types/enums';

export interface AccessKeyFormValues {
  id: number;
  agentId: number;
  keyName: string;
  secretKey: string;
  expiresAt: string;
  status: string;
  tokenPreview: string;
  createdAt: string;
}

export interface AccessKeyAgentOption {
  id: number;
  name: string;
}

interface AccessKeyFormViewProps {
  initialKey: AccessKeyFormValues;
  agents: AccessKeyAgentOption[];
  isSaving: boolean;
  onCancel: () => void;
  onSave: (values: AccessKeyFormValues) => Promise<void> | void;
  onRevoke?: (values: AccessKeyFormValues) => Promise<void> | void;
  onDelete?: (values: AccessKeyFormValues) => Promise<void> | void;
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
  gap: 14,
  marginBottom: 12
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

function normalizeDateForInput(raw: string): string {
  const trimmed = (raw || '').trim();
  if (!trimmed) return '';
  if (/^\d{4}-\d{2}-\d{2}$/.test(trimmed)) return trimmed;
  const slashMatch = /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(trimmed);
  if (slashMatch) {
    const mm = slashMatch[1].padStart(2, '0');
    const dd = slashMatch[2].padStart(2, '0');
    const yyyy = slashMatch[3];
    return `${yyyy}-${mm}-${dd}`;
  }
  const parsed = new Date(trimmed);
  if (!Number.isNaN(parsed.getTime())) {
    const yyyy = parsed.getFullYear();
    const mm = String(parsed.getMonth() + 1).padStart(2, '0');
    const dd = String(parsed.getDate()).padStart(2, '0');
    return `${yyyy}-${mm}-${dd}`;
  }
  return '';
}

export default function AccessKeyFormView({
  initialKey,
  agents,
  isSaving,
  onCancel,
  onSave,
  onRevoke,
  onDelete
}: AccessKeyFormViewProps) {
  const [agentId, setAgentId] = useState(initialKey.agentId || agents[0]?.id || 0);
  const [keyName, setKeyName] = useState(initialKey.keyName);
  const [secretKey, setSecretKey] = useState(initialKey.secretKey);
  const [expiresAt, setExpiresAt] = useState(normalizeDateForInput(initialKey.expiresAt));
  const [status, setStatus] = useState(initialKey.status || AccessKeyStatusLabel.Active);
  const [nameError, setNameError] = useState('');

  useEffect(() => {
    setAgentId(initialKey.agentId || agents[0]?.id || 0);
    setKeyName(initialKey.keyName);
    setSecretKey(initialKey.secretKey);
    setExpiresAt(normalizeDateForInput(initialKey.expiresAt));
    setStatus(initialKey.status || AccessKeyStatusLabel.Active);
    setNameError('');
  }, [initialKey, agents]);

  const isEdit = initialKey.id > 0;

  function buildValues(): AccessKeyFormValues {
    return {
      id: initialKey.id,
      agentId: agentId || agents[0]?.id || 0,
      keyName: keyName.trim() || initialKey.keyName,
      secretKey: secretKey.trim(),
      expiresAt: expiresAt.trim(),
      status,
      tokenPreview: initialKey.tokenPreview,
      createdAt: initialKey.createdAt
    };
  }

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const trimmedName = keyName.trim();
    if (!trimmedName) {
      setNameError('Credential Name is required.');
      return;
    }
    if (trimmedName.length > 200) {
      setNameError('Credential Name cannot exceed 200 characters.');
      return;
    }
    setNameError('');

    await onSave({
      ...buildValues(),
      keyName: trimmedName
    });
  }

  return (
    <section aria-labelledby="key-form-page-title">
      <div className="page-head">
        <h2 id="key-form-page-title">{isEdit ? 'Edit Credential & Secret' : 'Add Credential & Secret'}</h2>
        <button className="btn-white" type="button" onClick={onCancel} disabled={isSaving}>
          ← Back to Credentials &amp; Secrets
        </button>
      </div>

      <form className="panel" style={{ width: '100%' }} onSubmit={handleSubmit} noValidate>
        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="kf-agent">Agent</label>
            <select
              id="kf-agent"
              className="chat-search"
              style={INPUT_STYLE}
              value={agentId}
              onChange={e => setAgentId(Number(e.target.value))}
            >
              {agents.map(a => (
                <option key={a.id} value={a.id}>{a.name}</option>
              ))}
            </select>
          </div>
          <div>
            <label style={LABEL_STYLE} htmlFor="kf-name">Credential Name *</label>
            <input
              id="kf-name"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="Credential Name *"
              value={keyName}
              onChange={e => {
                setKeyName(e.target.value);
                if (nameError && e.target.value.trim()) setNameError('');
              }}
              aria-invalid={Boolean(nameError)}
              required
              autoFocus
            />
            {nameError && <div role="alert" style={ERROR_STYLE}>{nameError}</div>}
          </div>
        </div>

        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="kf-secret">Secret / API Key</label>
            <input
              id="kf-secret"
              type="password"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder={isEdit ? 'Leave blank to keep existing key, or paste new secret to rotate' : 'Secret / API Key (optional - paste Gemini key here)'}
              value={secretKey}
              onChange={e => setSecretKey(e.target.value)}
              autoComplete="new-password"
            />
            <span style={HINT_STYLE}>
              {isEdit
                ? 'Leave blank to keep existing key, or paste new secret to rotate.'
                : 'Optional — leave blank to auto-generate.'}
            </span>
          </div>
          <div>
            <label style={LABEL_STYLE} htmlFor="kf-expires">Expires</label>
            <input
              id="kf-expires"
              type="date"
              className="chat-search"
              style={INPUT_STYLE}
              value={expiresAt}
              onChange={e => setExpiresAt(e.target.value)}
            />
          </div>
        </div>

        {isEdit && (
          <div style={ROW_GRID_STYLE}>
            <div>
              <span style={LABEL_STYLE}>Token Preview &amp; Created</span>
              <div style={{ display: 'flex', alignItems: 'center', gap: 10, padding: '6px 0' }}>
                <span className="code-chip" style={{ marginTop: 0 }}>{initialKey.tokenPreview}</span>
                <span style={{ fontSize: 12 }}>Created: {initialKey.createdAt}</span>
              </div>
            </div>
            <div>
              <label style={LABEL_STYLE} htmlFor="kf-status">Status</label>
              <select
                id="kf-status"
                className="chat-search"
                style={INPUT_STYLE}
                value={status}
                onChange={e => setStatus(e.target.value)}
              >
                <option value={AccessKeyStatusLabel.Active}>{AccessKeyStatusLabel.Active}</option>
                <option value={AccessKeyStatusLabel.Revoked}>{AccessKeyStatusLabel.Revoked}</option>
              </select>
            </div>
          </div>
        )}

        <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, paddingTop: 10, borderTop: '1px solid var(--border)', marginTop: 4 }}>
          <button type="button" className="btn" onClick={onCancel} disabled={isSaving}>
            Cancel
          </button>
          {isEdit && onRevoke && status === AccessKeyStatusLabel.Active && (
            <button
              type="button"
              className="btn"
              disabled={isSaving}
              onClick={() => onRevoke(buildValues())}
            >
              Revoke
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
              Delete
            </button>
          )}
          <button type="submit" className="btn btn-primary" disabled={isSaving}>
            {isSaving ? 'Saving...' : (isEdit ? 'Save Credential' : 'Create Credential')}
          </button>
        </div>
      </form>
    </section>
  );
}
