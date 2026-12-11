import { useEffect, useState, type CSSProperties, type FormEvent } from 'react';
import { AgentProviderLabel, AgentTypeLabel } from '../types/enums';

export interface AgentFormValues {
  id: number;
  name: string;
  agentType: string;
  ownerName: string;
  description: string;
  provider: string;
  endpointUrl: string;
  isEnabled: boolean;
}

interface AgentFormViewProps {
  initialAgent: AgentFormValues;
  ownerName: string;
  isSaving: boolean;
  onCancel: () => void;
  onSave: (values: AgentFormValues) => Promise<void> | void;
  onDelete?: (agent: AgentFormValues) => Promise<void> | void;
}

const AGENT_TYPES: string[] = [
  AgentTypeLabel.SystemAgent,
  AgentTypeLabel.ExternalAiAgent,
  AgentTypeLabel.EmployeeDelegate,
  AgentTypeLabel.Individual
];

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

const ERROR_STYLE: CSSProperties = {
  color: '#dc2626',
  fontSize: 11.5,
  marginTop: 4
};

function isValidHttpUrl(value: string): boolean {
  try {
    const parsed = new URL(value);
    return parsed.protocol === 'http:' || parsed.protocol === 'https:';
  } catch {
    return false;
  }
}

export default function AgentFormView({
  initialAgent,
  ownerName,
  isSaving,
  onCancel,
  onSave,
  onDelete
}: AgentFormViewProps) {
  const [name, setName] = useState(initialAgent.name);
  const [agentType, setAgentType] = useState(initialAgent.agentType || AgentTypeLabel.SystemAgent);
  const [owner, setOwner] = useState(initialAgent.ownerName || ownerName || 'Kasun');
  const [provider, setProvider] = useState(initialAgent.provider || AgentProviderLabel.AfisolAi);
  const [endpointUrl, setEndpointUrl] = useState(initialAgent.endpointUrl);
  const [isEnabled, setIsEnabled] = useState(initialAgent.isEnabled);
  const [description, setDescription] = useState(initialAgent.description);
  const [nameError, setNameError] = useState('');
  const [endpointError, setEndpointError] = useState('');

  useEffect(() => {
    setName(initialAgent.name);
    setAgentType(initialAgent.agentType || AgentTypeLabel.SystemAgent);
    setOwner(initialAgent.ownerName || ownerName || 'Kasun');
    setProvider(initialAgent.provider || AgentProviderLabel.AfisolAi);
    setEndpointUrl(initialAgent.endpointUrl);
    setIsEnabled(initialAgent.isEnabled);
    setDescription(initialAgent.description);
    setNameError('');
    setEndpointError('');
  }, [initialAgent, ownerName]);

  const isEdit = initialAgent.id > 0;
  const typeOptions = AGENT_TYPES.includes(agentType) ? AGENT_TYPES : [agentType, ...AGENT_TYPES];

  async function handleSubmit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const trimmedName = name.trim();
    const trimmedEndpoint = endpointUrl.trim();
    let valid = true;

    if (!trimmedName) {
      setNameError('Agent Name is required.');
      valid = false;
    } else {
      setNameError('');
    }

    if (trimmedEndpoint && !isValidHttpUrl(trimmedEndpoint)) {
      setEndpointError('Enter a valid http:// or https:// URL.');
      valid = false;
    } else {
      setEndpointError('');
    }

    if (!valid) return;

    await onSave({
      id: initialAgent.id,
      name: trimmedName,
      agentType,
      ownerName: owner.trim() || ownerName || 'Kasun',
      description: description.trim(),
      provider: provider.trim() || AgentProviderLabel.AfisolAi,
      endpointUrl: trimmedEndpoint,
      isEnabled
    });
  }

  return (
    <section aria-labelledby="agent-form-page-title">
      <div className="page-head">
        <h2 id="agent-form-page-title">{isEdit ? 'Edit Agent' : 'Add Agent'}</h2>
        <button className="btn-white" type="button" onClick={onCancel} disabled={isSaving}>
          ← Back to AI Agents
        </button>
      </div>

      <form className="panel" style={{ width: '100%' }} onSubmit={handleSubmit} noValidate>
        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="f-name">Name</label>
            <input
              id="f-name"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="Name"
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
            <label style={LABEL_STYLE} htmlFor="f-type">Agent Type</label>
            <select
              id="f-type"
              className="chat-search"
              style={INPUT_STYLE}
              value={agentType}
              onChange={e => setAgentType(e.target.value)}
            >
              {typeOptions.map(opt => (
                <option key={opt} value={opt}>{opt}</option>
              ))}
            </select>
          </div>
        </div>

        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="f-owner">Owner</label>
            <input
              id="f-owner"
              className="chat-search"
              style={INPUT_STYLE}
              value={owner}
              onChange={e => setOwner(e.target.value)}
            />
          </div>
          <div>
            <label style={LABEL_STYLE} htmlFor="f-provider">Provider</label>
            <input
              id="f-provider"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="Provider"
              value={provider}
              onChange={e => setProvider(e.target.value)}
            />
          </div>
        </div>

        <div style={ROW_GRID_STYLE}>
          <div>
            <label style={LABEL_STYLE} htmlFor="f-endpoint">Endpoint URL</label>
            <input
              id="f-endpoint"
              className="chat-search"
              style={INPUT_STYLE}
              placeholder="Endpoint URL"
              value={endpointUrl}
              onChange={e => {
                setEndpointUrl(e.target.value);
                if (endpointError) setEndpointError('');
              }}
              aria-invalid={Boolean(endpointError)}
            />
            {endpointError && <div role="alert" style={ERROR_STYLE}>{endpointError}</div>}
          </div>
          <div>
            <label style={LABEL_STYLE} htmlFor="f-status">Status</label>
            <select
              id="f-status"
              className="chat-search"
              style={INPUT_STYLE}
              value={isEnabled ? 'true' : 'false'}
              onChange={e => setIsEnabled(e.target.value === 'true')}
            >
              <option value="true">Active</option>
              <option value="false">Inactive</option>
            </select>
          </div>
        </div>

        <div style={{ marginBottom: 14 }}>
          <label style={LABEL_STYLE} htmlFor="f-desc">Description</label>
          <textarea
            id="f-desc"
            className="chat-search"
            style={{ ...INPUT_STYLE, height: 76, resize: 'vertical' }}
            placeholder="Description"
            value={description}
            onChange={e => setDescription(e.target.value)}
          />
        </div>

        <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, paddingTop: 10, borderTop: '1px solid var(--border)' }}>
          <button type="button" className="btn" onClick={onCancel} disabled={isSaving}>
            Cancel
          </button>
          {isEdit && onDelete && (
            <button
              type="button"
              className="btn"
              style={{ color: '#dc2626', borderColor: '#fecaca' }}
              disabled={isSaving}
              onClick={() => onDelete({
                id: initialAgent.id,
                name: name.trim() || initialAgent.name,
                agentType,
                ownerName: owner.trim() || ownerName,
                description: description.trim(),
                provider: provider.trim() || AgentProviderLabel.AfisolAi,
                endpointUrl: endpointUrl.trim(),
                isEnabled
              })}
            >
              Delete Agent
            </button>
          )}
          <button type="submit" className="btn btn-primary" disabled={isSaving}>
            {isSaving ? 'Saving...' : 'Save Agent'}
          </button>
        </div>
      </form>
    </section>
  );
}
