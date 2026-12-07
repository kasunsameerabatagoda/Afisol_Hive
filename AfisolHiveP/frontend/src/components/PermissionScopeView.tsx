import { useEffect, useState } from 'react';
import Swal from 'sweetalert2';
import { apiFetch } from '../api/client';

export type TargetType = 'Agent' | 'User';
export type ModuleKey = 'hr' | 'finance' | 'it' | 'marketing' | 'tasks' | 'chat_files';
export type CapKey = 'read' | 'create' | 'update' | 'executeTools' | 'accessFiles' | 'crossDepartment';

export interface CapabilitySetDto {
  read: boolean;
  create: boolean;
  update: boolean;
  executeTools: boolean;
  accessFiles: boolean;
  crossDepartment: boolean;
}

export interface ModuleCapabilitiesDto {
  hr: CapabilitySetDto;
  finance: CapabilitySetDto;
  it: CapabilitySetDto;
  marketing: CapabilitySetDto;
  tasks: CapabilitySetDto;
  chat_files: CapabilitySetDto;
}

export interface PermissionScopeDto {
  targetId: number;
  targetType: TargetType;
  displayName: string;
  subtitle: string;
  isActive: boolean;
  isConfigured: boolean;
  presetName: string;
  allowedDepartments: string[];
  strictScopeEnforcement: boolean;
  blockedResponseTemplate: string;
  moduleCapabilities: ModuleCapabilitiesDto;
  updatedAt: string;
}

interface ScopeKpiDto {
  scopedAgents: number;
  strictAgents: number;
  flexibleAgents: number;
  scopedUsers: number;
  strictEntities: number;
  blockedRecent: number;
}

interface ScopeAuditLogDto {
  id: number;
  targetType: string;
  targetId: number;
  targetName: string;
  actorUserId?: number | null;
  actorName: string;
  attemptedAction: string;
  requiredDepartment?: string | null;
  outcome: string;
  reason: string;
  createdAt: string;
}

interface ScopeTestResponseDto {
  isAllowed: boolean;
  blockedResponse: string;
  userTrace: string;
  agentTrace: string;
  effectiveReason: string;
  detectedDepartment: string;
  detectedModule: string;
  detectedCapability: string;
}

const DEPARTMENTS = ['HR Department', 'Finance Department', 'IT Department', 'Marketing Department'] as const;

const MODULES: { key: ModuleKey; label: string; dept: string | null; desc: string }[] = [
  { key: 'hr', label: 'HR Module', dept: 'HR Department', desc: 'Leave, onboarding, employee records' },
  { key: 'finance', label: 'Finance Module', dept: 'Finance Department', desc: 'Invoices, budgets, payroll, expenses' },
  { key: 'it', label: 'IT Module', dept: 'IT Department', desc: 'Servers, access keys, deployments' },
  { key: 'marketing', label: 'Marketing Module', dept: 'Marketing Department', desc: 'Campaigns, leads, brand assets' },
  { key: 'tasks', label: 'Tasks & Workload', dept: null, desc: 'Create, update, reassign tasks within scope' },
  { key: 'chat_files', label: 'Chat & Attachments', dept: null, desc: 'Analyze uploaded files & send replies' }
];

const CAPS: { key: CapKey; short: string; label: string }[] = [
  { key: 'read', short: 'R', label: 'Read' },
  { key: 'create', short: 'C', label: 'Create' },
  { key: 'update', short: 'U', label: 'Update' },
  { key: 'executeTools', short: 'T', label: 'Tools' },
  { key: 'accessFiles', short: 'F', label: 'Files' },
  { key: 'crossDepartment', short: 'X', label: 'Cross-Dept' }
];

function makeCaps(enabled: ModuleKey[], write: boolean, tools: boolean, cross: boolean): ModuleCapabilitiesDto {
  const build = (m: ModuleKey): CapabilitySetDto => {
    const on = enabled.includes(m);
    return { read: on, create: on && write, update: on && write, executeTools: on && tools, accessFiles: on, crossDepartment: on && cross };
  };
  return {
    hr: build('hr'),
    finance: build('finance'),
    it: build('it'),
    marketing: build('marketing'),
    tasks: build('tasks'),
    chat_files: build('chat_files')
  };
}

const PRESETS: Record<string, { depts: string[]; strict: boolean; blocked: string; caps: ModuleCapabilitiesDto }> = {
  'HR Agent Only': {
    depts: ['HR Department'],
    strict: true,
    blocked: 'Security Scope Policy: I am restricted strictly to HR Department functions and cannot process Finance, IT, or Marketing requests.',
    caps: makeCaps(['hr', 'tasks', 'chat_files'], true, true, false)
  },
  'Finance Agent Only': {
    depts: ['Finance Department'],
    strict: true,
    blocked: 'Security Scope Policy: I am restricted strictly to Finance Department functions and cannot access HR, IT, or Marketing data.',
    caps: makeCaps(['finance', 'tasks', 'chat_files'], true, true, false)
  },
  'IT Support Only': {
    depts: ['IT Department'],
    strict: true,
    blocked: 'Security Scope Policy: I am restricted strictly to IT Department operations.',
    caps: makeCaps(['it', 'tasks', 'chat_files'], true, true, false)
  },
  'Marketing Only': {
    depts: ['Marketing Department'],
    strict: true,
    blocked: 'Security Scope Policy: I am restricted strictly to Marketing Department operations.',
    caps: makeCaps(['marketing', 'tasks', 'chat_files'], true, true, false)
  },
  'Read-Only Auditor': {
    depts: [...DEPARTMENTS],
    strict: true,
    blocked: 'Security Scope Policy: Read-Only Auditor profile cannot create, modify, or execute mutating tools.',
    caps: makeCaps(['hr', 'finance', 'it', 'marketing', 'tasks', 'chat_files'], false, false, false)
  },
  'Full Admin': {
    depts: [...DEPARTMENTS],
    strict: false,
    blocked: 'Action blocked by Permission & Scope policy.',
    caps: makeCaps(['hr', 'finance', 'it', 'marketing', 'tasks', 'chat_files'], true, true, true)
  }
};

function deptPillClass(dept: string): string {
  if (dept.startsWith('HR')) return 'perm-pill-hr';
  if (dept.startsWith('Finance')) return 'perm-pill-finance';
  if (dept.startsWith('IT')) return 'perm-pill-it';
  return 'perm-pill-marketing';
}

interface Props {
  token: string;
  currentUserId: number;
  onRequireSwitchUser: () => void;
}

export default function PermissionScopeView({ token, currentUserId, onRequireSwitchUser }: Props) {
  const [activeTab, setActiveTab] = useState<TargetType>('Agent');
  const [agentRows, setAgentRows] = useState<PermissionScopeDto[]>([]);
  const [userRows, setUserRows] = useState<PermissionScopeDto[]>([]);
  const [kpis, setKpis] = useState<ScopeKpiDto>({ scopedAgents: 0, strictAgents: 0, flexibleAgents: 0, scopedUsers: 0, strictEntities: 0, blockedRecent: 0 });
  const [searchQuery, setSearchQuery] = useState('');
  const [deptFilter, setDeptFilter] = useState('All');
  const [modeFilter, setModeFilter] = useState<'all' | 'strict' | 'flexible'>('all');
  const [selectedId, setSelectedId] = useState<number>(0);
  const [draft, setDraft] = useState<PermissionScopeDto | null>(null);
  const [isDirty, setIsDirty] = useState(false);
  const [isSaving, setIsSaving] = useState(false);
  const [accessError, setAccessError] = useState<string | null>(null);

  const [showTestModal, setShowTestModal] = useState(false);
  const [simUserId, setSimUserId] = useState<number>(0);
  const [simAgentId, setSimAgentId] = useState<number>(0);
  const [simPrompt, setSimPrompt] = useState('Approve Q3 Finance supplier invoice #INV-402 and update budget');
  const [simDept, setSimDept] = useState('Finance Department');
  const [simCap, setSimCap] = useState('update');
  const [simResult, setSimResult] = useState<ScopeTestResponseDto | null>(null);

  const [showAuditModal, setShowAuditModal] = useState(false);
  const [auditLogs, setAuditLogs] = useState<ScopeAuditLogDto[]>([]);

  async function loadAll(preferredTab: TargetType = activeTab, keepSelectedId?: number) {
    if (!token) return;
    try {
      setAccessError(null);
      const [agents, users, kpiData] = await Promise.all([
        apiFetch<PermissionScopeDto[]>('/api/v2/permissions/scopes?targetType=Agent', token),
        apiFetch<PermissionScopeDto[]>('/api/v2/permissions/scopes?targetType=User', token),
        apiFetch<ScopeKpiDto>('/api/v2/permissions/kpis', token)
      ]);
      setAgentRows(agents);
      setUserRows(users);
      setKpis(kpiData);

      const list = preferredTab === 'Agent' ? agents : users;
      const target = (keepSelectedId ? list.find(x => x.targetId === keepSelectedId) : null) || list[0] || null;
      if (target) {
        setSelectedId(target.targetId);
        setDraft(structuredClone(target));
        setIsDirty(false);
      } else {
        setSelectedId(0);
        setDraft(null);
      }
    } catch (err) {
      const msg = (err as Error).message || 'Unable to load Permission & Scope data.';
      setAccessError(msg);
    }
  }

  useEffect(() => {
    loadAll('Agent');
  }, [token]);

  const currentList = activeTab === 'Agent' ? agentRows : userRows;
  const filteredRows = currentList.filter(r => {
    if (deptFilter !== 'All' && !r.allowedDepartments.includes(deptFilter)) return false;
    if (modeFilter === 'strict' && !r.strictScopeEnforcement) return false;
    if (modeFilter === 'flexible' && r.strictScopeEnforcement) return false;
    if (searchQuery.trim()) {
      const q = searchQuery.toLowerCase();
      if (!r.displayName.toLowerCase().includes(q) && !r.subtitle.toLowerCase().includes(q)) return false;
    }
    return true;
  });

  async function confirmSwitchIfDirty(): Promise<boolean> {
    if (!isDirty) return true;
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Unsaved Changes',
      text: 'You have unsaved permission edits. Discard them?',
      showCancelButton: true,
      confirmButtonText: 'Discard',
      confirmButtonColor: '#19356b'
    });
    return res.isConfirmed;
  }

  async function handleTabChange(nextTab: TargetType) {
    if (nextTab === activeTab) return;
    if (!(await confirmSwitchIfDirty())) return;
    setActiveTab(nextTab);
    const list = nextTab === 'Agent' ? agentRows : userRows;
    const first = list[0] || null;
    setSelectedId(first?.targetId ?? 0);
    setDraft(first ? structuredClone(first) : null);
    setIsDirty(false);
  }

  async function handleSelectRow(row: PermissionScopeDto) {
    if (row.targetId === selectedId) return;
    if (!(await confirmSwitchIfDirty())) return;
    setSelectedId(row.targetId);
    setDraft(structuredClone(row));
    setIsDirty(false);
  }

  function applyPreset(presetName: string) {
    if (!draft) return;
    const p = PRESETS[presetName];
    if (!p) {
      setDraft({ ...draft, presetName: 'Custom' });
      setIsDirty(true);
      return;
    }
    setDraft({
      ...draft,
      presetName,
      allowedDepartments: [...p.depts],
      strictScopeEnforcement: p.strict,
      blockedResponseTemplate: p.blocked,
      moduleCapabilities: structuredClone(p.caps)
    });
    setIsDirty(true);
  }

  function toggleDept(dept: string, checked: boolean) {
    if (!draft) return;
    const nextDepts = checked
      ? Array.from(new Set([...draft.allowedDepartments, dept]))
      : draft.allowedDepartments.filter(d => d !== dept);

    const nextCaps = structuredClone(draft.moduleCapabilities);
    const mod = MODULES.find(m => m.dept === dept);
    if (mod) {
      nextCaps[mod.key] = {
        read: checked,
        create: checked,
        update: checked,
        executeTools: checked,
        accessFiles: checked,
        crossDepartment: checked && !draft.strictScopeEnforcement ? nextCaps[mod.key].crossDepartment : false
      };
    }

    setDraft({ ...draft, presetName: 'Custom', allowedDepartments: nextDepts, moduleCapabilities: nextCaps });
    setIsDirty(true);
  }

  function toggleStrict(strict: boolean) {
    if (!draft) return;
    const nextCaps = structuredClone(draft.moduleCapabilities);
    if (strict) {
      MODULES.forEach(m => {
        nextCaps[m.key].crossDepartment = false;
        if (m.dept && !draft.allowedDepartments.includes(m.dept)) {
          nextCaps[m.key] = { read: false, create: false, update: false, executeTools: false, accessFiles: false, crossDepartment: false };
        }
      });
    }
    setDraft({ ...draft, presetName: 'Custom', strictScopeEnforcement: strict, moduleCapabilities: nextCaps });
    setIsDirty(true);
  }

  function toggleCap(modKey: ModuleKey, capKey: CapKey, checked: boolean) {
    if (!draft) return;
    const nextCaps = structuredClone(draft.moduleCapabilities);
    nextCaps[modKey][capKey] = checked;
    setDraft({ ...draft, presetName: 'Custom', moduleCapabilities: nextCaps });
    setIsDirty(true);
  }

  async function saveDraft() {
    if (!draft) return;
    if (draft.strictScopeEnforcement && draft.allowedDepartments.length === 0) {
      await Swal.fire({ icon: 'error', title: 'Validation Error', text: 'Strict enforcement requires at least 1 allowed department.', confirmButtonColor: '#19356b' });
      return;
    }
    setIsSaving(true);
    try {
      const saved = await apiFetch<PermissionScopeDto>(
        `/api/v2/permissions/scopes/${draft.targetType}/${draft.targetId}`,
        token,
        {
          method: 'PUT',
          body: JSON.stringify({
            presetName: draft.presetName,
            allowedDepartments: draft.allowedDepartments,
            strictScopeEnforcement: draft.strictScopeEnforcement,
            blockedResponseTemplate: draft.blockedResponseTemplate,
            moduleCapabilities: draft.moduleCapabilities,
            isActive: draft.isActive
          })
        }
      );
      setIsDirty(false);
      await loadAll(activeTab, saved.targetId);
      Swal.fire({ toast: true, position: 'top-end', icon: 'success', title: `Saved scope for ${saved.displayName}`, showConfirmButton: false, timer: 2000 });
    } catch (err) {
      await Swal.fire({ icon: 'error', title: 'Save Failed', text: (err as Error).message, confirmButtonColor: '#19356b' });
    } finally {
      setIsSaving(false);
    }
  }

  async function openAuditLogs() {
    try {
      const logs = await apiFetch<ScopeAuditLogDto[]>('/api/v2/permissions/audit-logs?limit=50', token);
      setAuditLogs(logs);
      setShowAuditModal(true);
    } catch (err) {
      await Swal.fire({ icon: 'error', title: 'Audit Log Error', text: (err as Error).message, confirmButtonColor: '#19356b' });
    }
  }

  function openTestSimulator() {
    setSimUserId(userRows.find(u => u.targetId === currentUserId)?.targetId || userRows[0]?.targetId || 0);
    setSimAgentId(activeTab === 'Agent' && selectedId ? selectedId : (agentRows[0]?.targetId || 0));
    setSimResult(null);
    setShowTestModal(true);
  }

  async function runSimulator() {
    try {
      const res = await apiFetch<ScopeTestResponseDto>('/api/v2/permissions/test', token, {
        method: 'POST',
        body: JSON.stringify({
          userId: simUserId,
          agentId: simAgentId,
          prompt: simPrompt,
          requiredDepartment: simDept,
          capability: simCap
        })
      });
      setSimResult(res);
    } catch (err) {
      await Swal.fire({ icon: 'error', title: 'Simulation Error', text: (err as Error).message, confirmButtonColor: '#19356b' });
    }
  }

  if (accessError) {
    return (
      <>
        <div className="page-head">
          <h2>Permission &amp; Scope</h2>
        </div>
        <div className="panel" style={{ maxWidth: 620 }}>
          <div style={{ fontSize: 15, color: 'var(--navy)', marginBottom: 8 }}>🔒 Admin Privileges Required</div>
          <p style={{ color: 'var(--muted)', marginBottom: 14, lineHeight: 1.5 }}>
            Permission &amp; Scope configuration is restricted strictly to <strong>ADMIN</strong> accounts ({accessError}).
            Sign in as an Administrator (e.g., <strong>Lasitha</strong>) to configure User-wise and AI Agent-wise scopes.
          </p>
          <button className="btn btn-primary" onClick={onRequireSwitchUser}>Switch to Admin User</button>
        </div>
      </>
    );
  }

  const invalidStrict = !!draft && draft.strictScopeEnforcement && draft.allowedDepartments.length === 0;

  return (
    <>
      <div className="page-head">
        <div>
          <h2>Permission &amp; Scope</h2>
          <div style={{ fontSize: 11.5, opacity: 0.8, marginTop: 2 }}>
            Assign department boundaries, module capabilities &amp; strict domain rules for AI Agents and Users
          </div>
        </div>
        <div style={{ display: 'flex', gap: 8 }}>
          <button className="btn" style={{ background: 'rgba(255,255,255,0.14)', color: '#fff', borderColor: 'rgba(255,255,255,0.28)' }} onClick={openAuditLogs}>
            Audit Log ({kpis.blockedRecent} Blocked)
          </button>
          <button className="btn-white" onClick={openTestSimulator}>
            Test Scope Simulator
          </button>
        </div>
      </div>

      {/* KPI Row */}
      <div className="perm-kpi-grid">
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">Scoped AI Agents</div>
          <div className="perm-kpi-value">{kpis.scopedAgents} Active</div>
          <div className="perm-kpi-sub">{kpis.strictAgents} Dept-Locked · {kpis.flexibleAgents} Flexible</div>
        </div>
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">Scoped Users</div>
          <div className="perm-kpi-value">{kpis.scopedUsers} Configured</div>
          <div className="perm-kpi-sub">User ∩ Agent least privilege</div>
        </div>
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">Strict Enforcement</div>
          <div className="perm-kpi-value">{kpis.strictEntities} Locked</div>
          <div className="perm-kpi-sub">Zero cross-department leakage</div>
        </div>
        <div className="perm-kpi-card">
          <div className="perm-kpi-label">Blocked Out-of-Scope (24h)</div>
          <div className="perm-kpi-value" style={{ color: '#dc2626' }}>{kpis.blockedRecent} Requests</div>
          <div className="perm-kpi-sub">Logged in scope_audit_logs</div>
        </div>
      </div>

      {/* Filter & Tab Toolbar */}
      <div className="panel">
        <div className="perm-toolbar" style={{ paddingBottom: 10, borderBottom: '1px solid #f1f5f9', marginBottom: 10 }}>
          <div className="chat-filter-tabs" style={{ gridTemplateColumns: '1fr 1fr', width: 260 }}>
            <div className={`chat-filter-tab ${activeTab === 'Agent' ? 'active' : ''}`} onClick={() => handleTabChange('Agent')}>
              AI Agents ({agentRows.length})
            </div>
            <div className={`chat-filter-tab ${activeTab === 'User' ? 'active' : ''}`} onClick={() => handleTabChange('User')}>
              Users ({userRows.length})
            </div>
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <span style={{ fontSize: 12, color: 'var(--muted)' }}>Enforcement:</span>
            <select
              value={modeFilter}
              onChange={e => setModeFilter(e.target.value as 'all' | 'strict' | 'flexible')}
              style={{ border: '1px solid var(--border)', borderRadius: 6, padding: '5px 8px', fontSize: 12, background: '#fff' }}
            >
              <option value="all">All Modes</option>
              <option value="strict">Strict Only</option>
              <option value="flexible">Flexible / Cross-Dept</option>
            </select>
          </div>
        </div>

        <div className="perm-toolbar">
          <input
            className="chat-search"
            style={{ width: 250, margin: 0 }}
            placeholder="Search agent, user, or role..."
            value={searchQuery}
            onChange={e => setSearchQuery(e.target.value)}
          />
          <div className="perm-dept-pills">
            {(['All', ...DEPARTMENTS] as const).map(d => (
              <button
                key={d}
                type="button"
                className={`perm-dept-btn ${deptFilter === d ? 'active' : ''}`}
                onClick={() => setDeptFilter(d)}
              >
                {d === 'All' ? 'All Depts' : d.replace(' Department', '')}
              </button>
            ))}
          </div>
        </div>
      </div>

      {/* 7/5 Split Grid */}
      <div className="perm-split-grid">
        {/* Left: Matrix Table */}
        <div className="panel" style={{ padding: 0, overflow: 'hidden' }}>
          <div style={{ padding: '11px 14px', borderBottom: '1px solid var(--border)', display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
            <span style={{ color: 'var(--navy)' }}>{activeTab === 'Agent' ? 'AI Agents Permission Matrix' : 'Users Permission Matrix'}</span>
            <span style={{ fontSize: 11, color: 'var(--muted)' }}>Click a row to edit scope</span>
          </div>
          <table className="data-table" style={{ border: 'none', borderRadius: 0 }}>
            <thead>
              <tr>
                <th>Entity</th>
                <th>Allowed Dept Scope</th>
                <th>Capabilities</th>
                <th>Mode</th>
              </tr>
            </thead>
            <tbody>
              {filteredRows.map(row => {
                const agg: Record<CapKey, boolean> = { read: false, create: false, update: false, executeTools: false, accessFiles: false, crossDepartment: false };
                MODULES.forEach(m => {
                  const mc = row.moduleCapabilities[m.key];
                  if (!mc) return;
                  CAPS.forEach(c => { if (mc[c.key]) agg[c.key] = true; });
                });

                return (
                  <tr
                    key={`${row.targetType}-${row.targetId}`}
                    className={row.targetId === selectedId ? 'perm-row-selected' : ''}
                    style={{ cursor: 'pointer' }}
                    onClick={() => handleSelectRow(row)}
                  >
                    <td>
                      <div className="code-link">{row.displayName}</div>
                      <div style={{ fontSize: 11, color: 'var(--muted)' }}>
                        {row.subtitle} {!row.isConfigured ? '· Default' : ''}
                      </div>
                    </td>
                    <td>
                      {row.allowedDepartments.length === 4 ? (
                        <span className="status-pill pill-blue">All Departments</span>
                      ) : row.allowedDepartments.length > 0 ? (
                        row.allowedDepartments.map(d => (
                          <span key={d} className={`status-pill ${deptPillClass(d)}`} style={{ marginRight: 4, marginBottom: 2 }}>
                            {d.replace(' Department', '')}
                          </span>
                        ))
                      ) : (
                        <span style={{ color: '#dc2626', fontSize: 11.5 }}>None (Default-Deny)</span>
                      )}
                    </td>
                    <td style={{ whiteSpace: 'nowrap' }}>
                      {CAPS.map(c => (
                        <span key={c.key} title={c.label} className={`perm-cap-chip ${agg[c.key] ? 'on' : ''}`}>
                          {c.short}
                        </span>
                      ))}
                    </td>
                    <td>
                      <span className={`status-pill ${row.strictScopeEnforcement ? 'perm-pill-strict' : 'perm-pill-flex'}`}>
                        {row.strictScopeEnforcement ? 'Strict' : 'Flexible'}
                      </span>
                    </td>
                  </tr>
                );
              })}
              {filteredRows.length === 0 && (
                <tr>
                  <td colSpan={4} style={{ textAlign: 'center', color: 'var(--muted)', padding: 24 }}>
                    No matching entities found.
                  </td>
                </tr>
              )}
            </tbody>
          </table>
          <div style={{ padding: '9px 14px', borderTop: '1px solid var(--border)', fontSize: 11, color: 'var(--muted)', display: 'flex', gap: 12, flexWrap: 'wrap' }}>
            <span>R = Read</span>
            <span>C = Create</span>
            <span>U = Update</span>
            <span>T = Execute Tools</span>
            <span>F = Access Files</span>
            <span>X = Cross-Dept</span>
          </div>
        </div>

        {/* Right: Scope Editor Panel */}
        <div className="panel">
          {!draft ? (
            <div style={{ color: 'var(--muted)', padding: 20, textAlign: 'center' }}>Select an agent or user to edit permissions.</div>
          ) : (
            <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', paddingBottom: 10, borderBottom: '1px solid var(--border)' }}>
                <div>
                  <div style={{ fontSize: 15, color: 'var(--navy)' }}>
                    {draft.displayName} {isDirty && <span className="code-chip" style={{ color: '#b45309', background: '#fffbeb', borderColor: '#fde68a' }}>Unsaved</span>}
                  </div>
                  <div style={{ fontSize: 11.5, color: 'var(--muted)', marginTop: 2 }}>{draft.subtitle}</div>
                </div>
                <label style={{ display: 'flex', alignItems: 'center', gap: 6, fontSize: 12, cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={draft.isActive}
                    onChange={e => { setDraft({ ...draft, isActive: e.target.checked }); setIsDirty(true); }}
                  />
                  Active
                </label>
              </div>

              <div>
                <label style={{ display: 'block', fontSize: 12, color: 'var(--text)', marginBottom: 4 }}>Quick Scope Preset</label>
                <select
                  value={draft.presetName}
                  onChange={e => applyPreset(e.target.value)}
                  style={{ width: '100%', padding: '7px 10px', borderRadius: 7, border: '1px solid var(--border)', fontSize: 12.5, background: '#fff' }}
                >
                  {Object.keys(PRESETS).map(p => <option key={p} value={p}>{p}</option>)}
                  <option value="Custom">Custom</option>
                  {!PRESETS[draft.presetName] && draft.presetName !== 'Custom' && (
                    <option value={draft.presetName}>{draft.presetName}</option>
                  )}
                </select>
              </div>

              <div>
                <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 12 }}>
                  <span>Allowed Departments (Domain Scope)</span>
                  <span style={{ color: 'var(--muted)', fontSize: 11 }}>public.departments</span>
                </div>
                <div className="perm-dept-grid">
                  {DEPARTMENTS.map(d => {
                    const checked = draft.allowedDepartments.includes(d);
                    return (
                      <label key={d} className={`perm-dept-check ${checked ? 'checked' : ''}`}>
                        <input type="checkbox" checked={checked} onChange={e => toggleDept(d, e.target.checked)} />
                        <span>{d}</span>
                      </label>
                    );
                  })}
                </div>
                {invalidStrict && (
                  <div style={{ color: '#dc2626', fontSize: 11.5, marginTop: 5 }}>
                    Strict enforcement requires at least 1 allowed department.
                  </div>
                )}
              </div>

              <div style={{ background: '#f8fafc', border: '1px solid var(--border)', borderRadius: 8, padding: 10 }}>
                <label style={{ display: 'flex', alignItems: 'flex-start', gap: 8, cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={draft.strictScopeEnforcement}
                    onChange={e => toggleStrict(e.target.checked)}
                    style={{ marginTop: 2 }}
                  />
                  <div>
                    <div style={{ fontSize: 12.5, color: 'var(--navy)' }}>Restrict strictly to assigned scope</div>
                    <div style={{ fontSize: 11, color: 'var(--muted)' }}>
                      Blocks out-of-scope prompts, tools, files &amp; cross-agent delegation in .NET + PostgreSQL
                    </div>
                  </div>
                </label>

                <div style={{ marginTop: 8 }}>
                  <div style={{ fontSize: 11.5, color: 'var(--muted)', marginBottom: 4 }}>Blocked-Action Refusal Message</div>
                  <textarea
                    rows={2}
                    maxLength={500}
                    value={draft.blockedResponseTemplate}
                    onChange={e => { setDraft({ ...draft, blockedResponseTemplate: e.target.value }); setIsDirty(true); }}
                    style={{ width: '100%', padding: 7, borderRadius: 6, border: '1px solid var(--border)', fontSize: 12, resize: 'none' }}
                  />
                </div>

                <div className="perm-preview-box">
                  <div style={{ fontSize: 11, marginBottom: 2 }}>Live Chat Refusal Preview:</div>
                  <div>{draft.displayName}: &quot;{draft.blockedResponseTemplate || 'Action blocked by policy.'}&quot;</div>
                </div>
              </div>

              <div>
                <div style={{ fontSize: 12, marginBottom: 6 }}>Module Capabilities</div>
                {MODULES.map(m => {
                  const locked = draft.strictScopeEnforcement && m.dept !== null && !draft.allowedDepartments.includes(m.dept);
                  const mc = draft.moduleCapabilities[m.key];
                  return (
                    <div key={m.key} className={`perm-mod-card ${locked ? 'locked' : ''}`}>
                      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                        <span style={{ fontSize: 12, color: 'var(--navy)' }}>{m.label}</span>
                        <span style={{ fontSize: 10.5, color: locked ? '#dc2626' : 'var(--muted)' }}>
                          {locked ? 'Locked by Dept Scope' : m.desc}
                        </span>
                      </div>
                      <div className="perm-mod-caps">
                        {CAPS.map(c => {
                          const forceOff = locked || (draft.strictScopeEnforcement && c.key === 'crossDepartment');
                          return (
                            <label key={c.key} style={{ display: 'flex', alignItems: 'center', gap: 5, cursor: forceOff ? 'not-allowed' : 'pointer' }}>
                              <input
                                type="checkbox"
                                disabled={forceOff}
                                checked={!forceOff && !!mc?.[c.key]}
                                onChange={e => toggleCap(m.key, c.key, e.target.checked)}
                              />
                              <span>{c.label}</span>
                            </label>
                          );
                        })}
                      </div>
                    </div>
                  );
                })}
              </div>

              <div style={{ display: 'flex', justifyContent: 'space-between', paddingTop: 8, borderTop: '1px solid var(--border)' }}>
                <button className="btn" onClick={() => {
                  const orig = currentList.find(x => x.targetId === selectedId);
                  if (orig) { setDraft(structuredClone(orig)); setIsDirty(false); }
                }}>
                  Discard
                </button>
                <button
                  className="btn btn-primary"
                  disabled={isSaving || invalidStrict}
                  onClick={saveDraft}
                >
                  {isSaving ? 'Saving...' : 'Save Scope'}
                </button>
              </div>
            </div>
          )}
        </div>
      </div>

      {/* Test Scope Simulator Modal */}
      {showTestModal && (
        <div className="modal-backdrop" onClick={() => setShowTestModal(false)}>
          <div className="modal" style={{ width: 520 }} onClick={e => e.stopPropagation()}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
              <span style={{ fontSize: 15, color: 'var(--navy)' }}>Test Scope Simulator (Dry-Run)</span>
              <button className="btn btn-sm" onClick={() => setShowTestModal(false)}>✕</button>
            </div>
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 10, marginBottom: 10 }}>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--muted)', marginBottom: 3 }}>Requesting User</div>
                <select value={simUserId} onChange={e => setSimUserId(Number(e.target.value))} style={{ width: '100%', padding: 6, borderRadius: 6, border: '1px solid var(--border)', fontSize: 12 }}>
                  {userRows.map(u => <option key={u.targetId} value={u.targetId}>{u.displayName}</option>)}
                </select>
              </div>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--muted)', marginBottom: 3 }}>Target AI Agent</div>
                <select value={simAgentId} onChange={e => setSimAgentId(Number(e.target.value))} style={{ width: '100%', padding: 6, borderRadius: 6, border: '1px solid var(--border)', fontSize: 12 }}>
                  {agentRows.map(a => <option key={a.targetId} value={a.targetId}>{a.displayName}</option>)}
                </select>
              </div>
            </div>
            <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', marginBottom: 8 }}>
              <button className="btn btn-sm" onClick={() => { setSimPrompt('Show employee annual leave balances'); setSimDept('HR Department'); setSimCap('read'); }}>HR Leave</button>
              <button className="btn btn-sm" onClick={() => { setSimPrompt('Approve Q3 Finance supplier invoice #INV-402'); setSimDept('Finance Department'); setSimCap('update'); }}>Finance Invoice</button>
              <button className="btn btn-sm" onClick={() => { setSimPrompt('Rotate IT server deployment key'); setSimDept('IT Department'); setSimCap('executeTools'); }}>IT Deploy</button>
            </div>
            <textarea rows={2} value={simPrompt} onChange={e => setSimPrompt(e.target.value)} style={{ width: '100%', padding: 8, borderRadius: 6, border: '1px solid var(--border)', fontSize: 12, marginBottom: 8 }} />
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 10, marginBottom: 12 }}>
              <select value={simDept} onChange={e => setSimDept(e.target.value)} style={{ padding: 6, borderRadius: 6, border: '1px solid var(--border)', fontSize: 12 }}>
                {DEPARTMENTS.map(d => <option key={d} value={d}>{d}</option>)}
              </select>
              <select value={simCap} onChange={e => setSimCap(e.target.value)} style={{ padding: 6, borderRadius: 6, border: '1px solid var(--border)', fontSize: 12 }}>
                <option value="read">Read (R)</option>
                <option value="create">Create (C)</option>
                <option value="update">Update (U)</option>
                <option value="executeTools">Execute Tools (T)</option>
                <option value="accessFiles">Access Files (F)</option>
              </select>
            </div>

            {simResult && (
              <div className={simResult.isAllowed ? 'perm-sim-allow' : 'perm-sim-block'} style={{ marginBottom: 12 }}>
                <div style={{ marginBottom: 4 }}>{simResult.isAllowed ? 'ALLOWED' : 'BLOCKED'} — {simResult.effectiveReason}</div>
                <div style={{ fontSize: 11 }}>{simResult.userTrace}</div>
                <div style={{ fontSize: 11 }}>{simResult.agentTrace}</div>
                {!simResult.isAllowed && simResult.blockedResponse && (
                  <div style={{ fontSize: 11.5, marginTop: 6 }}>Chat Refusal: &quot;{simResult.blockedResponse}&quot;</div>
                )}
              </div>
            )}

            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
              <button className="btn" onClick={() => setShowTestModal(false)}>Close</button>
              <button className="btn btn-primary" onClick={runSimulator}>Run Scope Check</button>
            </div>
          </div>
        </div>
      )}

      {/* Audit Log Modal */}
      {showAuditModal && (
        <div className="modal-backdrop" onClick={() => setShowAuditModal(false)}>
          <div className="modal" style={{ width: 680 }} onClick={e => e.stopPropagation()}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
              <span style={{ fontSize: 15, color: 'var(--navy)' }}>Scope Enforcement Audit Log</span>
              <button className="btn btn-sm" onClick={() => setShowAuditModal(false)}>✕</button>
            </div>
            <div style={{ maxHeight: 340, overflowY: 'auto' }}>
              <table className="data-table">
                <thead>
                  <tr><th>Actor</th><th>Target</th><th>Department</th><th>Outcome</th><th>Reason</th></tr>
                </thead>
                <tbody>
                  {auditLogs.map(l => (
                    <tr key={l.id}>
                      <td>{l.actorName}</td>
                      <td>{l.targetName} ({l.targetType})</td>
                      <td>{l.requiredDepartment || 'General'}</td>
                      <td>
                        <span className={`status-pill ${l.outcome === 'Blocked' ? 'perm-pill-strict' : 'perm-pill-finance'}`}>
                          {l.outcome}
                        </span>
                      </td>
                      <td style={{ fontSize: 11.5, color: 'var(--muted)' }}>{l.reason}</td>
                    </tr>
                  ))}
                  {auditLogs.length === 0 && (
                    <tr><td colSpan={5} style={{ textAlign: 'center', color: 'var(--muted)' }}>No audit entries yet.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>
      )}
    </>
  );
}
