import { useEffect, useRef, useState } from 'react';
import Swal from 'sweetalert2';
import { apiFetch, createChatHubConnection } from './api/client';
import AccessKeyFormView, { type AccessKeyFormValues } from './components/AccessKeyFormView';
import AgentFormView, { type AgentFormValues } from './components/AgentFormView';
import CliChatWindow from './components/CliChatWindow';
import ConnectorApiFormView, { type ConnectorApiFormValues } from './components/ConnectorApiFormView';
import ConnectorDataSourceFormView, { type ConnectorDataSourceFormValues } from './components/ConnectorDataSourceFormView';
import ConnectorsView, { type ConnectorApiItem, type ConnectorDataSourceItem, type ConnectorsTab } from './components/ConnectorsView';
import McpServerFormView, { type McpServerFormValues } from './components/McpServerFormView';
import PermissionScopeView from './components/PermissionScopeView';
import ToolFormView, { type ToolFormValues } from './components/ToolFormView';
import ToolsMcpView, { type McpServerItem, type McpToolItem, type ToolsMcpTab } from './components/ToolsMcpView';
import {
  AccessKeyStatusLabel,
  AgentProviderLabel,
  AgentTypeLabel,
  ChatType,
  TASK_STATUS_LABELS,
  TaskWorkflowStatus,
  USER_ROLE_COLORS,
  USER_ROLE_LABELS,
  UserRole
} from './types/enums';

const Toast = Swal.mixin({
  toast: true,
  position: 'top-end',
  showConfirmButton: false,
  timer: 2600,
  timerProgressBar: true
});

function alertError(title: string, text: string) {
  return Swal.fire({ icon: 'error', title, text, confirmButtonColor: '#19356b' });
}

function extractErrorMessage(err: unknown): string {
  const raw = (err as Error)?.message || 'Request failed.';
  try {
    const parsed = JSON.parse(raw) as { error?: string; title?: string };
    if (parsed?.error) return parsed.error;
    if (parsed?.title) return parsed.title;
  } catch {
    // Plain-text error response
  }
  return raw;
}

interface UserItem { id: number; displayName: string; email: string; role: UserRole; isAgent: boolean; }
interface ChatItem { id: number; type: ChatType; name: string; }
interface AttachmentItem { id: number; fileName: string; contentType: string; sizeBytes: number; url: string; }
interface ReactionSummary { emoji: string; count: number; userIds: number[]; userNames: string[]; }
interface MessageItem { id: number; chatId: number; senderId?: number; senderName: string; senderIsAgent: boolean; content: string; sequence: number; createdAt?: string; replyToMessageId?: number | null; replyToText?: string | null; forwardedFrom?: string | null; isStarred?: boolean; attachments?: AttachmentItem[] | null; reactions?: ReactionSummary[] | null; }
const QUICK_REACTIONS = ['👍', '❤️', '😂', '🎉', '😮', '🙏'];
const COMPOSER_EMOJIS = ['😀', '😂', '😍', '🥳', '👍', '❤️', '🙏', '🔥', '🎉', '😮', '😢', '👏', '🤝', '✅', '🚀', '💡'];
interface TaskItem { id: number; title: string; status: TaskWorkflowStatus; priority: number; assigneeId?: number | null; startDay: number; durationDays: number; estimatedHours: number; }
interface AgentItem { id: number; name: string; agentType: string; ownerName: string; description: string; provider: string; endpointUrl: string; isEnabled: boolean; }
interface AccessKeyItem { id: number; agentId: number; agentName: string; agentDescription: string; keyName: string; tokenPreview: string; createdAt: string; expiresAt: string; status: string; }

function AuthImage({ url, alt, token, onClick }: { url: string; alt: string; token: string; onClick: () => void }) {
  const [blobUrl, setBlobUrl] = useState('');
  useEffect(() => {
    if (!token) return;
    let active = true;
    let created = '';
    fetch(url, { headers: { Authorization: `Bearer ${token}` } })
      .then(r => (r.ok ? r.blob() : null))
      .then(b => {
        if (!active || !b) return;
        created = URL.createObjectURL(b);
        setBlobUrl(created);
      })
      .catch(() => {});
    return () => {
      active = false;
      if (created) URL.revokeObjectURL(created);
    };
  }, [url, token]);
  if (!blobUrl) return <div style={{ fontSize: 11, color: 'var(--muted)' }}>Loading {alt}...</div>;
  return <img src={blobUrl} alt={alt} className="bubble-att-img" title="Click to reply to this image" onClick={onClick} />;
}

async function openAuthAttachment(url: string, fileName: string, token: string) {
  const res = await fetch(url, { headers: { Authorization: `Bearer ${token}` } });
  if (!res.ok) {
    alertError('Download Blocked', await res.text());
    return;
  }
  const blob = await res.blob();
  const objUrl = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = objUrl;
  a.download = fileName;
  a.click();
  setTimeout(() => URL.revokeObjectURL(objUrl), 1000);
}

type ViewKey = 'tasks' | 'board' | 'gantt' | 'workload' | 'summary' | 'sales' | 'chat' | 'agents' | 'agent-form' | 'keys' | 'key-form' | 'tools-mcp' | 'mcp-form' | 'tool-form' | 'connectors' | 'connector-api-form' | 'connector-ds-form' | 'permissions' | 'report';

export default function App() {
  const [token, setToken] = useState('');
  const [currentUserId, setCurrentUserId] = useState(0);
  const [userName, setUserName] = useState('Jake');
  const [unreadByChat, setUnreadByChat] = useState<Record<number, number>>({});
  const [userRole, setUserRole] = useState('DEVELOPER');
  const [userColor, setUserColor] = useState('#1882ff');
  const [view, setView] = useState<ViewKey>('chat');
  const [chats, setChats] = useState<ChatItem[]>([]);
  const [activeChatId, setActiveChatId] = useState(0);
  const [chatFilter, setChatFilter] = useState<'All' | 'Employees' | 'AI Agents'>('All');
  const [chatSearch, setChatSearch] = useState('');
  const [messages, setMessages] = useState<MessageItem[]>([]);
  const [tasks, setTasks] = useState<TaskItem[]>([]);
  const [agents, setAgents] = useState<AgentItem[]>([]);
  const [accessKeys, setAccessKeys] = useState<AccessKeyItem[]>([]);
  const [users, setUsers] = useState<UserItem[]>([]);
  const [isSavingAgent, setIsSavingAgent] = useState(false);
  const [agentForm, setAgentForm] = useState<AgentFormValues>({ id: 0, name: '', agentType: AgentTypeLabel.SystemAgent, ownerName: '', description: '', provider: AgentProviderLabel.AfisolAi, endpointUrl: '', isEnabled: true });
  const [isSavingKey, setIsSavingKey] = useState(false);
  const [keyForm, setKeyForm] = useState<AccessKeyFormValues>({ id: 0, agentId: 0, keyName: '', secretKey: '', expiresAt: '2027-01-25', status: AccessKeyStatusLabel.Active, tokenPreview: '', createdAt: '' });
  const [mcpServers, setMcpServers] = useState<McpServerItem[]>([]);
  const [mcpTools, setMcpTools] = useState<McpToolItem[]>([]);
  const [toolsMcpTab, setToolsMcpTab] = useState<ToolsMcpTab>('mcp');
  const [isSavingMcp, setIsSavingMcp] = useState(false);
  const [toolsMcpAccessDenied, setToolsMcpAccessDenied] = useState('');
  const [mcpServerForm, setMcpServerForm] = useState<McpServerFormValues>({ id: 0, name: '', transport: 'Streamable HTTP', endpointOrCommand: '', accessKeyId: null, defaultModule: 'tasks', timeoutSeconds: 30, status: 'Disconnected', healthStatus: 'Not verified', lastSyncedAt: '', description: '', allowedAgentsCsv: 'BOB' });
  const [mcpToolForm, setMcpToolForm] = useState<ToolFormValues>({ id: 0, serverId: null, toolName: '', sourceType: 'Custom Webhook Tool', sourceName: 'Custom Webhook Tool', moduleKey: 'tasks', requiredCapability: 'executeTools', approvalPolicy: 'Require User Confirmation in Chat', inputSchemaJson: '{\n  "type": "object",\n  "properties": {},\n  "required": []\n}', description: '', isSystemTool: false, enabled: true, assignedAgentsCsv: 'BOB' });
  const [connectorApis, setConnectorApis] = useState<ConnectorApiItem[]>([]);
  const [connectorDataSources, setConnectorDataSources] = useState<ConnectorDataSourceItem[]>([]);
  const [connectorsTab, setConnectorsTab] = useState<ConnectorsTab>('api');
  const [isSavingConnector, setIsSavingConnector] = useState(false);
  const [connectorsAccessDenied, setConnectorsAccessDenied] = useState('');
  const [connectorApiForm, setConnectorApiForm] = useState<ConnectorApiFormValues>({ id: 0, name: '', protocol: 'REST JSON', baseUrl: '', authType: 'None', accessKeyId: null, secret: '', hasSecret: false, accessMode: 'Read-Only GET', moduleKey: 'finance', allowedAgentsJson: '["BOB"]', timeoutSeconds: 30, headersJson: '{"Accept": "application/json"}', status: 'Healthy', healthStatus: 'Not verified', description: '' });
  const [connectorDsForm, setConnectorDsForm] = useState<ConnectorDataSourceFormValues>({ id: 0, name: '', mode: 'DB-to-DB Sync', moduleKey: 'finance', status: 'Healthy', sourceEngine: 'PostgreSQL', sourceHost: '', sourcePort: 5432, sourceDatabase: '', sourceUsername: '', sourcePassword: '', hasSourcePassword: false, sslMode: 'Require', allowedAgentsJson: '["BOB"]', targetDestination: 'AFISOL Hive DB', targetEngine: 'SQL Server', targetHost: '', targetPort: 1433, targetDatabase: '', targetUsername: '', targetPassword: '', hasTargetPassword: false, syncMode: 'Incremental Watermark', schedule: 'Every 15 min', lastSyncStatus: 'Never synced', rowsSynced: 0, mappings: [{ sourceTable: '', watermarkColumn: 'id', targetTable: '', enabled: true }], recentLogs: [] });
  const [draft, setDraft] = useState('');
  const [showEmojiPicker, setShowEmojiPicker] = useState(false);
  const [activeCtxMsgId, setActiveCtxMsgId] = useState<number | null>(null);
  const [ctxMenuPos, setCtxMenuPos] = useState<{ left: number; openUp: boolean } | null>(null);
  const [replyDraft, setReplyDraft] = useState<{ id: number; text: string } | null>(null);
  const [forwardDraft, setForwardDraft] = useState<string | null>(null);
  const [dragTaskId, setDragTaskId] = useState<number | null>(null);
  const [showLoginModal, setShowLoginModal] = useState(false);
  const [showCreateChat, setShowCreateChat] = useState(false);
  const [createChatTab, setCreateChatTab] = useState<'Employee' | 'AI Agent'>('Employee');
  const [selectedMembers, setSelectedMembers] = useState<number[]>([]);
  const [loginEmail, setLoginEmail] = useState('');
  const [loginPassword, setLoginPassword] = useState('');
  const [loginError, setLoginError] = useState('');
  const [typingByChat, setTypingByChat] = useState<Record<number, Record<number, string>>>({});
  const [cliChatId, setCliChatId] = useState<number | null>(null);
  const [cliMinimized, setCliMinimized] = useState(false);
  const [cliSending, setCliSending] = useState(false);
  const [cliStandaloneMessages, setCliStandaloneMessages] = useState<MessageItem[]>([]);
  const openedPsChatsRef = useRef<Set<number>>(new Set());
  const cliLastSeqRef = useRef(0);
  const hubRef = useRef<ReturnType<typeof createChatHubConnection> | null>(null);
  const typingExpiryRefs = useRef<Record<string, number>>({});
  const lastTypingSentRef = useRef<{ chatId: number; sentAt: number }>({ chatId: 0, sentAt: 0 });
  const stopTypingTimerRef = useRef<number | null>(null);

  async function hydrateSession(authToken: string, user: UserItem, notify = false) {
    await apiFetch('/api/auth/hub-cookie', authToken, { method: 'POST' });
    setToken(authToken);
    setCurrentUserId(user.id);
    setUserName(user.displayName);
    setUnreadByChat({});
    setMessages([]);
    setActiveChatId(0);
    setDraft('');
    setReplyDraft(null);
    setForwardDraft(null);
    setActiveCtxMsgId(null);
    setTypingByChat({});
    setCliChatId(null);
    setCliStandaloneMessages([]);
    openedPsChatsRef.current.clear();
    const roleLabel = USER_ROLE_LABELS[user.role as UserRole] || 'USER';
    const color = USER_ROLE_COLORS[user.role as UserRole] || '#1882ff';
    setUserRole(roleLabel);
    setUserColor(color);
    setShowLoginModal(false);
    setLoginError('');
    sessionStorage.setItem('hive_auth', JSON.stringify({ token: authToken, user }));

    const [cList, tList, uList, aList, kList, sList, toolList, apiList, dsList] = await Promise.all([
      apiFetch<ChatItem[]>('/api/v2/chats', authToken),
      apiFetch<TaskItem[]>('/api/v2/tasks', authToken).catch(() => []),
      apiFetch<UserItem[]>('/api/users/search?q=', authToken),
      apiFetch<AgentItem[]>('/api/v2/agents', authToken),
      user.role === UserRole.Admin
        ? apiFetch<AccessKeyItem[]>('/api/v2/access-keys', authToken).catch(() => [])
        : Promise.resolve([] as AccessKeyItem[]),
      user.role === UserRole.Admin
        ? apiFetch<McpServerItem[]>('/api/v2/tools-mcp/servers', authToken).catch(() => [])
        : Promise.resolve([] as McpServerItem[]),
      user.role === UserRole.Admin
        ? apiFetch<McpToolItem[]>('/api/v2/tools-mcp/tools', authToken).catch(() => [])
        : Promise.resolve([] as McpToolItem[]),
      user.role === UserRole.Admin
        ? apiFetch<ConnectorApiItem[]>('/api/v2/connectors/apis', authToken).catch(() => [])
        : Promise.resolve([] as ConnectorApiItem[]),
      user.role === UserRole.Admin
        ? apiFetch<ConnectorDataSourceItem[]>('/api/v2/connectors/data-sources', authToken).catch(() => [])
        : Promise.resolve([] as ConnectorDataSourceItem[])
    ]);
    setChats(cList);
    setTasks(tList);
    setUsers(uList);
    setAgents(aList);
    setAccessKeys(kList);
    setMcpServers(sList);
    setMcpTools(toolList);
    setToolsMcpAccessDenied(user.role === UserRole.Admin ? '' : 'Admin role required to access Tools & MCP.');
    setConnectorApis(apiList);
    setConnectorDataSources(dsList);
    setConnectorsAccessDenied(user.role === UserRole.Admin ? '' : 'Admin role required to access Connectors.');
    const paramChatId = Number(new URLSearchParams(window.location.search).get('chatId') || 0);
    if (paramChatId && cList.some(c => c.id === paramChatId)) setActiveChatId(paramChatId);
    else if (cList.length > 0) setActiveChatId(cList[0].id);
    else {
      setActiveChatId(0);
      setMessages([]);
    }
    if (notify) Toast.fire({ icon: 'success', title: `Signed in as ${user.displayName}` });
  }

  async function loginWithPassword(emailOrUsername: string, password: string) {
    setLoginError('');
    try {
      const res = await apiFetch<{ token: string; user: UserItem }>('/api/auth/login', '', {
        method: 'POST',
        body: JSON.stringify({ email: emailOrUsername, password })
      });
      setLoginPassword('');
      await hydrateSession(res.token, res.user, true);
    } catch {
      setLoginError('Invalid email/username or password.');
    }
  }

  useEffect(() => {
    const raw = sessionStorage.getItem('hive_auth');
    if (raw) {
      try {
        const parsed = JSON.parse(raw) as { token?: string; user?: UserItem };
        if (parsed.token && parsed.user) {
          hydrateSession(parsed.token, parsed.user, false).catch(() => {
            sessionStorage.removeItem('hive_auth');
            setShowLoginModal(true);
          });
          return;
        }
      } catch {
        sessionStorage.removeItem('hive_auth');
      }
    }
    setShowLoginModal(true);
  }, []);

  useEffect(() => {
    if (!showLoginModal || !token) return;
    apiFetch<UserItem[]>('/api/users/search?q=', token).then(setUsers).catch(() => {});
  }, [showLoginModal, token]);

  function clearTypingUser(cid: number, uid: number) {
    const key = `${cid}:${uid}`;
    if (typingExpiryRefs.current[key]) {
      window.clearTimeout(typingExpiryRefs.current[key]);
      delete typingExpiryRefs.current[key];
    }
    setTypingByChat(prev => {
      const chatMap = prev[cid];
      if (!chatMap || !(uid in chatMap)) return prev;
      const nextChatMap = { ...chatMap };
      delete nextChatMap[uid];
      return { ...prev, [cid]: nextChatMap };
    });
  }

  function stopTyping(cid: number | null) {
    if (stopTypingTimerRef.current) {
      window.clearTimeout(stopTypingTimerRef.current);
      stopTypingTimerRef.current = null;
    }
    if (cid && lastTypingSentRef.current.chatId === cid && lastTypingSentRef.current.sentAt > 0) {
      lastTypingSentRef.current = { chatId: 0, sentAt: 0 };
      hubRef.current?.invoke('SetTypingAsync', String(cid), false).catch(() => {});
    }
  }

  function handleDraftChange(nextValue: string) {
    setDraft(nextValue);
    if (!activeChatId || !hubRef.current) return;
    if (nextValue.trim().length > 0) {
      const now = Date.now();
      if (lastTypingSentRef.current.chatId !== activeChatId || now - lastTypingSentRef.current.sentAt >= 1500) {
        lastTypingSentRef.current = { chatId: activeChatId, sentAt: now };
        hubRef.current.invoke('SetTypingAsync', String(activeChatId), true).catch(() => {});
      }
      if (stopTypingTimerRef.current) window.clearTimeout(stopTypingTimerRef.current);
      const targetCid = activeChatId;
      stopTypingTimerRef.current = window.setTimeout(() => stopTyping(targetCid), 2500);
    } else {
      stopTyping(activeChatId);
    }
  }

  useEffect(() => {
    if (!token) return;
    const hub = createChatHubConnection(token);
    hubRef.current = hub;
    const onIncoming = (msg: MessageItem) => {
      if (msg.senderId) clearTypingUser(msg.chatId, msg.senderId);
      else if (msg.senderName) {
        const matched = users.find(u => u.displayName === msg.senderName);
        if (matched) clearTypingUser(msg.chatId, matched.id);
      }
      if (msg.chatId === activeChatId) {
        setMessages(prev => (prev.some(m => m.id === msg.id) ? prev : [...prev, msg]));
      } else {
        setUnreadByChat(prev => ({ ...prev, [msg.chatId]: (prev[msg.chatId] || 0) + 1 }));
      }
      setChats(prev => {
        if (prev.some(c => c.id === msg.chatId)) return prev;
        apiFetch<ChatItem[]>('/api/v2/chats', token).then(setChats).catch(() => {});
        return prev;
      });
    };
    hub.on('ReceiveMessage', onIncoming);
    hub.on('ReceiveChatMessage', onIncoming);
    hub.on('TaskUpdated', (updated: TaskItem) => {
      setTasks(prev => prev.map(t => (t.id === updated.id ? updated : t)));
    });
    hub.on('MessageReactionsUpdated', (payload: { chatId: number; messageId: number; reactions: ReactionSummary[] }) => {
      if (payload.chatId === activeChatId) {
        setMessages(prev => prev.map(m => (m.id === payload.messageId ? { ...m, reactions: payload.reactions } : m)));
      }
    });
    hub.on('UserTyping', (cidStr: string, uidStr: string, isTyping: boolean, displayName?: string) => {
      const cid = Number(cidStr);
      const uid = Number(uidStr);
      if (!cid || !uid || uid === currentUserId) return;
      if (!isTyping) {
        clearTypingUser(cid, uid);
        return;
      }
      const key = `${cid}:${uid}`;
      if (typingExpiryRefs.current[key]) window.clearTimeout(typingExpiryRefs.current[key]);
      const name = (displayName || '').trim() || users.find(u => u.id === uid)?.displayName || 'Someone';
      setTypingByChat(prev => ({
        ...prev,
        [cid]: { ...(prev[cid] || {}), [uid]: name }
      }));
      typingExpiryRefs.current[key] = window.setTimeout(() => clearTypingUser(cid, uid), 3500);
    });
    hub.start().then(() => {
      if (currentUserId) hub.invoke('JoinUserAsync', String(currentUserId)).catch(() => {});
      if (activeChatId) hub.invoke('JoinChatAsync', String(activeChatId)).catch(() => {});
    }).catch(() => {});
    return () => {
      stopTyping(activeChatId);
      if (hubRef.current === hub) hubRef.current = null;
      hub.stop().catch(() => {});
    };
  }, [token, activeChatId, currentUserId]);

  useEffect(() => {
    if (!token || !activeChatId) {
      setMessages([]);
      return;
    }
    apiFetch<MessageItem[]>(`/api/chats/${activeChatId}/messages`, token)
      .then(setMessages)
      .catch(() => setMessages([]));
  }, [token, activeChatId]);

  useEffect(() => {
    if (!token || !cliChatId || cliChatId === activeChatId) {
      setCliStandaloneMessages([]);
      cliLastSeqRef.current = 0;
      return;
    }
    let cancelled = false;
    apiFetch<MessageItem[]>(`/api/chats/${cliChatId}/messages`, token)
      .then(list => {
        if (cancelled) return;
        setCliStandaloneMessages(list);
        cliLastSeqRef.current = list.reduce((m, x) => (x.sequence > m ? x.sequence : m), 0);
      })
      .catch(() => {});

    const timer = window.setInterval(() => {
      apiFetch<MessageItem[]>(`/api/chats/${cliChatId}/messages?after=${cliLastSeqRef.current}`, token)
        .then(fresh => {
          if (cancelled || !fresh || fresh.length === 0) return;
          setCliStandaloneMessages(prev => {
            const next = [...prev];
            for (const msg of fresh) {
              if (!next.some(m => m.id === msg.id)) next.push(msg);
              if (msg.sequence > cliLastSeqRef.current) cliLastSeqRef.current = msg.sequence;
            }
            return next;
          });
        })
        .catch(() => {});
    }, 2000);

    return () => {
      cancelled = true;
      window.clearInterval(timer);
    };
  }, [token, cliChatId, activeChatId]);

  async function sendMessage() {
    if (!token) {
      alertError('Not Signed In', 'Please sign in first.');
      return;
    }
    const content = draft.trim();
    if (!content) {
      Toast.fire({ icon: 'warning', title: 'Please enter a message' });
      return;
    }

    let targetChatId = activeChatId;
    if (!targetChatId) {
      const bobUser = users.find(u => u.isAgent);
      if (!bobUser) {
        Swal.fire({ icon: 'warning', title: 'No Chat Selected', text: 'Please create or select a chat first.', confirmButtonColor: '#19356b' });
        return;
      }
      try {
        const created = await apiFetch<ChatItem>('/api/v2/chats', token, {
          method: 'POST',
          body: JSON.stringify({ type: 0, name: bobUser.displayName, memberIds: [bobUser.id] })
        });
        setChats(prev => (prev.some(c => c.id === created.id) ? prev : [created, ...prev]));
        setActiveChatId(created.id);
        targetChatId = created.id;
      } catch (err) {
        alertError('Chat Creation Failed', (err as Error).message);
        return;
      }
    }

    const currentReplyId = replyDraft?.id ?? null;
    const currentForward = forwardDraft ?? null;
    stopTyping(targetChatId);
    setDraft('');
    setReplyDraft(null);
    setForwardDraft(null);
    try {
      const res = await apiFetch<{ message: MessageItem; agentReply?: MessageItem | null; agentReplies?: MessageItem[] }>(`/api/v2/chats/${targetChatId}/messages`, token, {
        method: 'POST',
        body: JSON.stringify({ content, replyToMessageId: currentReplyId, forwardedFrom: currentForward })
      });
      setMessages(prev => {
        const next = [...prev];
        if (!next.some(m => m.id === res.message.id)) next.push(res.message);
        const replies = res.agentReplies?.length ? res.agentReplies : (res.agentReply ? [res.agentReply] : []);
        for (const reply of replies) {
          if (!next.some(m => m.id === reply.id)) next.push(reply);
        }
        return next;
      });
      const replies = res.agentReplies?.length ? res.agentReplies : (res.agentReply ? [res.agentReply] : []);
      const blockedReply = replies.find(r => r.content.includes('Security Policy:') || r.content.includes('Security Scope Policy:'));
      if (blockedReply) {
        Swal.fire({ icon: 'warning', title: 'Action Blocked', text: blockedReply.content, confirmButtonColor: '#19356b' });
      }
      const tList = await apiFetch<TaskItem[]>('/api/v2/tasks', token).catch(() => []);
      setTasks(tList);
      const targetChat = chats.find(c => c.id === targetChatId);
      const isAgentConversation = (targetChat ? isAgentChat(targetChat) : false)
        || replies.length > 0
        || (targetChat?.name || '').toLowerCase().includes('gemini')
        || content.toLowerCase().includes('@gemini');
      const askedForCli = replies.some(r => r.content.includes('hivep chat '));
      if ((isAgentConversation && !openedPsChatsRef.current.has(targetChatId)) || askedForCli) {
        openedPsChatsRef.current.add(targetChatId);
        openPowerShellChat(targetChatId, askedForCli);
      }
    } catch (err) {
      alertError('Message Failed', (err as Error).message);
    }
  }

  async function uploadFile(file: File | undefined) {
    if (!file) return;
    if (!token) {
      alertError('Not Signed In', 'Please sign in first.');
      return;
    }
    if (!activeChatId) {
      Swal.fire({ icon: 'warning', title: 'No Chat Selected', text: 'Please select or create a chat before attaching a file.', confirmButtonColor: '#19356b' });
      return;
    }
    try {
      const form = new FormData();
      form.append('file', file);
      if (draft.trim()) {
        form.append('instruction', draft.trim());
        setDraft('');
      }
      if (replyDraft?.id) {
        form.append('replyToMessageId', String(replyDraft.id));
        setReplyDraft(null);
      }
      const res = await apiFetch<{ agentReply?: MessageItem }>(`/api/chats/${activeChatId}/attachments`, token, { method: 'POST', body: form });
      const msgs = await apiFetch<MessageItem[]>(`/api/chats/${activeChatId}/messages`, token);
      setMessages(msgs);
      if (res.agentReply) setMessages(prev => (prev.some(m => m.id === res.agentReply!.id) ? prev : [...prev, res.agentReply!]));
      setTasks(await apiFetch<TaskItem[]>('/api/v2/tasks', token));
      Toast.fire({ icon: 'success', title: `Analysed "${file.name}"` });
    } catch (err) {
      alertError('Upload Failed', (err as Error).message);
    }
  }

  function formatMsgPreview(m: MessageItem) {
    const hasImg = m.attachments?.some(a => a.contentType.startsWith('image/'));
    const attText = m.attachments?.length ? `[${hasImg ? 'Image' : 'File'}: ${m.attachments.map(a => a.fileName).join(', ')}] ` : '';
    const raw = `${m.senderName}: ${attText}${m.content}`;
    return raw.length > 100 ? raw.slice(0, 100) + '...' : raw;
  }

  function startReply(m: MessageItem) {
    setReplyDraft({ id: m.id, text: formatMsgPreview(m) });
    setForwardDraft(null);
    setActiveCtxMsgId(null);
  }

  function startForward(m: MessageItem) {
    setForwardDraft(formatMsgPreview(m));
    setReplyDraft(null);
    setActiveCtxMsgId(null);
  }

  async function toggleStarMessage(id: number) {
    setActiveCtxMsgId(null);
    if (!token || !activeChatId) return;
    try {
      const res = await apiFetch<{ isStarred: boolean }>(`/api/v2/chats/${activeChatId}/messages/${id}/star`, token, { method: 'POST' });
      setMessages(prev => prev.map(m => (m.id === id ? { ...m, isStarred: res.isStarred } : m)));
    } catch (err) {
      alertError('Star Failed', (err as Error).message);
    }
  }

  async function toggleReaction(messageId: number, emoji: string) {
    setActiveCtxMsgId(null);
    if (!token || !activeChatId) return;
    try {
      const res = await apiFetch<{ messageId: number; reactions: ReactionSummary[] }>(
        `/api/v2/chats/${activeChatId}/messages/${messageId}/reactions`,
        token,
        { method: 'POST', body: JSON.stringify({ emoji }) }
      );
      setMessages(prev => prev.map(m => (m.id === messageId ? { ...m, reactions: res.reactions } : m)));
    } catch (err) {
      alertError('Reaction Failed', (err as Error).message);
    }
  }

  async function reassignTask(taskId: number, assigneeId: number) {
    if (!token) return;
    try {
      const updated = await apiFetch<TaskItem>(`/api/v2/tasks/${taskId}`, token, {
        method: 'PATCH',
        body: JSON.stringify({ assigneeId: assigneeId || null })
      });
      setTasks(prev => prev.map(t => (t.id === taskId ? updated : t)));
      Toast.fire({ icon: 'success', title: 'Task reassigned' });
    } catch (err) {
      alertError('Reassign Failed', (err as Error).message);
    }
  }

  async function sendMessageFromCli(targetChatId: number, content: string) {
    if (!token) throw new Error('Not signed in.');
    setCliSending(true);
    try {
      const res = await apiFetch<{ message: MessageItem; agentReply?: MessageItem | null; agentReplies?: MessageItem[] }>(`/api/v2/chats/${targetChatId}/messages`, token, {
        method: 'POST',
        body: JSON.stringify({ content })
      });
      const incoming = [
        res.message,
        ...(res.agentReplies?.length ? res.agentReplies : (res.agentReply ? [res.agentReply] : []))
      ].filter(Boolean) as MessageItem[];

      const mergeUnique = (prev: MessageItem[]) => {
        const next = [...prev];
        for (const msg of incoming) {
          if (!next.some(m => m.id === msg.id)) next.push(msg);
        }
        return next;
      };

      if (targetChatId === activeChatId) {
        setMessages(mergeUnique);
      } else {
        setCliStandaloneMessages(prev => {
          const merged = mergeUnique(prev);
          cliLastSeqRef.current = merged.reduce((m, x) => (x.sequence > m ? x.sequence : m), cliLastSeqRef.current);
          return merged;
        });
      }
      apiFetch<TaskItem[]>('/api/v2/tasks', token).then(setTasks).catch(() => {});
    } finally {
      setCliSending(false);
    }
  }

  async function openPowerShellChat(chatId: number, showErrors = false) {
    if (!token) return;
    const isLocalBrowser = window.location.hostname === 'localhost' || window.location.hostname === '127.0.0.1';
    if (isLocalBrowser) {
      try {
        await apiFetch(`/api/v2/chats/${chatId}/open-powershell`, token, { method: 'POST' });
        Toast.fire({ icon: 'success', title: 'Opened CLI chat window' });
        return;
      } catch {
        // Fall back to the in-browser CLI terminal if the native host window could not be opened.
      }
    }
    setCliChatId(chatId);
    setCliMinimized(false);
    if (showErrors) {
      Toast.fire({ icon: 'success', title: 'Opened CLI chat window' });
    }
  }

  async function deleteMessage(id: number) {
    setActiveCtxMsgId(null);
    if (!token || !activeChatId) return;
    const confirm = await Swal.fire({
      icon: 'warning',
      title: 'Delete message?',
      text: 'This message will be removed from the conversation.',
      showCancelButton: true,
      confirmButtonText: 'Delete',
      confirmButtonColor: '#dc2626'
    });
    if (!confirm.isConfirmed) return;
    try {
      await apiFetch(`/api/v2/chats/${activeChatId}/messages/${id}`, token, { method: 'DELETE' });
      setMessages(prev => prev.filter(m => m.id !== id));
      Toast.fire({ icon: 'success', title: 'Message deleted' });
    } catch (err) {
      alertError('Delete Failed', (err as Error).message);
    }
  }

  async function startNewChat() {
    if (!token || selectedMembers.length === 0) {
      Swal.fire({ icon: 'warning', title: 'Select Participants', text: 'Please select at least 1 participant to start a chat.', confirmButtonColor: '#19356b' });
      return;
    }
    try {
      const names = users.filter(u => selectedMembers.includes(u.id)).map(u => u.displayName).join(', ');
      const created = await apiFetch<ChatItem>('/api/v2/chats', token, {
        method: 'POST',
        body: JSON.stringify({ type: selectedMembers.length > 1 ? 1 : 0, name: names, memberIds: selectedMembers })
      });
      setChats(prev => (prev.some(c => c.id === created.id) ? prev : [created, ...prev]));
      setActiveChatId(created.id);
      setSelectedMembers([]);
      setShowCreateChat(false);
      Toast.fire({ icon: 'success', title: `Chat "${names}" started` });
    } catch (err) {
      alertError('Create Chat Failed', (err as Error).message);
    }
  }

  async function clearChatMessages(chatId: number, chatName: string) {
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Clear Chat?',
      text: `Clear all messages in "${chatName}"?`,
      showCancelButton: true,
      confirmButtonColor: '#19356b',
      confirmButtonText: 'Yes, Clear'
    });
    if (!res.isConfirmed || !token) return;
    try {
      await apiFetch(`/api/chats/${chatId}/messages`, token, { method: 'DELETE' });
      if (chatId === activeChatId) setMessages([]);
      Toast.fire({ icon: 'success', title: `Cleared "${chatName}"` });
    } catch (err) {
      alertError('Clear Failed', (err as Error).message);
    }
  }

  async function deleteChatById(chatId: number, chatName: string) {
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Delete Chat?',
      text: `Permanently delete "${chatName}"?`,
      showCancelButton: true,
      confirmButtonColor: '#dc2626',
      confirmButtonText: 'Yes, Delete'
    });
    if (!res.isConfirmed || !token) return;
    try {
      await apiFetch(`/api/chats/${chatId}`, token, { method: 'DELETE' });
      const remaining = await apiFetch<ChatItem[]>('/api/v2/chats', token);
      setChats(remaining);
      if (chatId === activeChatId) {
        setActiveChatId(remaining[0]?.id || 0);
        setMessages([]);
      }
      Toast.fire({ icon: 'success', title: `Deleted "${chatName}"` });
    } catch (err) {
      alertError('Delete Failed', (err as Error).message);
    }
  }

  async function moveTask(taskId: number, statusIndex: number) {
    if (!token) return;
    try {
      const updated = await apiFetch<TaskItem>(`/api/v2/tasks/${taskId}`, token, {
        method: 'PATCH',
        body: JSON.stringify({ status: statusIndex })
      });
      setTasks(prev => prev.map(t => (t.id === updated.id ? updated : t)));
      Toast.fire({ icon: 'success', title: `Moved "${updated.title}" → ${TASK_STATUS_LABELS[statusIndex as TaskWorkflowStatus]}` });
    } catch (err) {
      alertError('Update Failed', (err as Error).message);
    }
  }

  async function shiftTask(task: TaskItem, deltaStart: number) {
    if (!token) return;
    const nextStart = Math.max(1, Math.min(12, (task.startDay || 1) + deltaStart));
    const updated = await apiFetch<TaskItem>(`/api/v2/tasks/${task.id}`, token, {
      method: 'PATCH',
      body: JSON.stringify({ startDay: nextStart })
    });
    setTasks(prev => prev.map(t => (t.id === updated.id ? updated : t)));
    Toast.fire({ icon: 'info', title: `Shifted "${updated.title}" to Dec ${nextStart}` });
  }

  async function saveAgentForm(values: AgentFormValues) {
    if (!token || !values.name.trim()) return;
    setIsSavingAgent(true);
    try {
      const payload = {
        name: values.name.trim(),
        agentType: values.agentType,
        ownerName: values.ownerName.trim() || userName,
        description: values.description.trim(),
        provider: values.provider.trim() || AgentProviderLabel.AfisolAi,
        endpointUrl: values.endpointUrl.trim(),
        isEnabled: values.isEnabled
      };
      if (values.id) {
        await apiFetch(`/api/v2/agents/${values.id}`, token, { method: 'PATCH', body: JSON.stringify(payload) });
        Toast.fire({ icon: 'success', title: `Updated "${payload.name}"` });
      } else {
        await apiFetch('/api/v2/agents', token, { method: 'POST', body: JSON.stringify(payload) });
        Toast.fire({ icon: 'success', title: `Registered "${payload.name}"` });
      }
      setAgents(await apiFetch<AgentItem[]>('/api/v2/agents', token));
      setView('agents');
    } catch (err) {
      alertError('Save Failed', extractErrorMessage(err));
    } finally {
      setIsSavingAgent(false);
    }
  }

  function openEditAgent(a: AgentItem) {
    setAgentForm({
      id: a.id,
      name: a.name,
      agentType: a.agentType,
      ownerName: a.ownerName || userName,
      description: a.description,
      provider: a.provider,
      endpointUrl: a.endpointUrl,
      isEnabled: a.isEnabled
    });
    setView('agent-form');
  }

  async function deleteAgent(a: { id: number; name: string }) {
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Delete Agent?',
      text: `Are you sure you want to delete "${a.name}"?`,
      showCancelButton: true,
      confirmButtonColor: '#dc2626',
      confirmButtonText: 'Delete Agent'
    });
    if (!res.isConfirmed || !token) return;
    setIsSavingAgent(true);
    try {
      await apiFetch(`/api/v2/agents/${a.id}`, token, { method: 'DELETE' });
      setAgents(await apiFetch<AgentItem[]>('/api/v2/agents', token));
      setView('agents');
      Toast.fire({ icon: 'success', title: `Deleted "${a.name}"` });
    } catch (err) {
      alertError('Delete Failed', extractErrorMessage(err));
    } finally {
      setIsSavingAgent(false);
    }
  }

  function openAddAccessKey() {
    setKeyForm({
      id: 0,
      agentId: agents[0]?.id || 0,
      keyName: '',
      secretKey: '',
      expiresAt: '2027-01-25',
      status: AccessKeyStatusLabel.Active,
      tokenPreview: '',
      createdAt: ''
    });
    setView('key-form');
  }

  function openEditAccessKey(k: AccessKeyItem) {
    setKeyForm({
      id: k.id,
      agentId: k.agentId || agents[0]?.id || 0,
      keyName: k.keyName,
      secretKey: '',
      expiresAt: k.expiresAt,
      status: k.status || AccessKeyStatusLabel.Active,
      tokenPreview: k.tokenPreview,
      createdAt: k.createdAt
    });
    setView('key-form');
  }

  async function saveAccessKeyForm(values: AccessKeyFormValues) {
    if (!token || !values.keyName.trim()) return;
    const agentId = values.agentId || agents[0]?.id;
    if (!agentId) {
      alertError('Agent Required', 'Please register an AI Agent before adding a credential or secret.');
      return;
    }
    setIsSavingKey(true);
    try {
      if (values.id > 0) {
        await apiFetch(`/api/v2/access-keys/${values.id}`, token, {
          method: 'PATCH',
          body: JSON.stringify({
            agentId,
            keyName: values.keyName.trim(),
            expiresAt: values.expiresAt,
            status: values.status || AccessKeyStatusLabel.Active,
            secretKey: values.secretKey.trim() || null
          })
        });
        Toast.fire({ icon: 'success', title: `Updated "${values.keyName.trim()}"` });
      } else {
        await apiFetch('/api/v2/access-keys', token, {
          method: 'POST',
          body: JSON.stringify({
            agentId,
            keyName: values.keyName.trim(),
            secretKey: values.secretKey.trim() || null,
            expiresAt: values.expiresAt
          })
        });
        Toast.fire({ icon: 'success', title: `Generated "${values.keyName.trim()}"` });
      }
      setAccessKeys(await apiFetch<AccessKeyItem[]>('/api/v2/access-keys', token));
      setView('keys');
    } catch (err) {
      alertError('Save Failed', extractErrorMessage(err));
    } finally {
      setIsSavingKey(false);
    }
  }

  async function revokeAccessKey(k: { id: number; keyName: string }) {
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Revoke Credential?',
      text: `Revoke "${k.keyName}"?`,
      showCancelButton: true,
      confirmButtonColor: '#19356b',
      confirmButtonText: 'Revoke'
    });
    if (!res.isConfirmed || !token) return;
    setIsSavingKey(true);
    try {
      await apiFetch(`/api/v2/access-keys/${k.id}/revoke`, token, { method: 'POST' });
      setAccessKeys(await apiFetch<AccessKeyItem[]>('/api/v2/access-keys', token));
      setView('keys');
      Toast.fire({ icon: 'info', title: `Revoked "${k.keyName}"` });
    } catch (err) {
      alertError('Revoke Failed', extractErrorMessage(err));
    } finally {
      setIsSavingKey(false);
    }
  }

  async function deleteAccessKey(k: { id: number; keyName: string }) {
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Delete Credential?',
      text: `Delete "${k.keyName}"?`,
      showCancelButton: true,
      confirmButtonColor: '#dc2626',
      confirmButtonText: 'Delete'
    });
    if (!res.isConfirmed || !token) return;
    setIsSavingKey(true);
    try {
      await apiFetch(`/api/v2/access-keys/${k.id}`, token, { method: 'DELETE' });
      setAccessKeys(await apiFetch<AccessKeyItem[]>('/api/v2/access-keys', token));
      setView('keys');
      Toast.fire({ icon: 'success', title: `Deleted "${k.keyName}"` });
    } catch (err) {
      alertError('Delete Failed', extractErrorMessage(err));
    } finally {
      setIsSavingKey(false);
    }
  }

  async function loadToolsMcpData(authToken = token) {
    if (!authToken) return;
    try {
      const [sList, toolList] = await Promise.all([
        apiFetch<McpServerItem[]>('/api/v2/tools-mcp/servers', authToken),
        apiFetch<McpToolItem[]>('/api/v2/tools-mcp/tools', authToken)
      ]);
      setMcpServers(sList);
      setMcpTools(toolList);
      setToolsMcpAccessDenied('');
    } catch (err) {
      const msg = extractErrorMessage(err);
      if (msg.toLowerCase().includes('admin')) {
        setToolsMcpAccessDenied(msg);
      } else {
        alertError('Load Failed', msg);
      }
    }
  }

  function openAddMcpServer() {
    setMcpServerForm({
      id: 0,
      name: '',
      transport: 'Streamable HTTP',
      endpointOrCommand: '',
      accessKeyId: null,
      defaultModule: 'tasks',
      timeoutSeconds: 30,
      status: 'Disconnected',
      healthStatus: 'Not verified',
      lastSyncedAt: '',
      description: '',
      allowedAgentsCsv: agents[0]?.name || 'BOB'
    });
    setView('mcp-form');
  }

  function openEditMcpServer(s: McpServerItem) {
    setMcpServerForm({
      id: s.id,
      name: s.name,
      transport: s.transport,
      endpointOrCommand: s.endpointOrCommand,
      accessKeyId: s.accessKeyId ?? null,
      defaultModule: s.defaultModule,
      timeoutSeconds: s.timeoutSeconds,
      status: s.status,
      healthStatus: s.healthStatus,
      lastSyncedAt: s.lastSyncedAt,
      description: s.description,
      allowedAgentsCsv: s.allowedAgentsCsv
    });
    setView('mcp-form');
  }

  async function saveMcpServerForm(values: McpServerFormValues) {
    if (!token) return;
    setIsSavingMcp(true);
    try {
      const payload = {
        name: values.name,
        transport: values.transport,
        endpointOrCommand: values.endpointOrCommand,
        accessKeyId: values.accessKeyId,
        defaultModule: values.defaultModule,
        timeoutSeconds: values.timeoutSeconds,
        status: values.status,
        description: values.description,
        allowedAgentsCsv: values.allowedAgentsCsv
      };
      if (values.id > 0) {
        await apiFetch(`/api/v2/tools-mcp/servers/${values.id}`, token, {
          method: 'PATCH',
          body: JSON.stringify(payload)
        });
        Toast.fire({ icon: 'success', title: `Updated MCP Server "${values.name}"` });
      } else {
        await apiFetch('/api/v2/tools-mcp/servers', token, {
          method: 'POST',
          body: JSON.stringify(payload)
        });
        Toast.fire({ icon: 'success', title: `Registered MCP Server "${values.name}"` });
      }
      await loadToolsMcpData(token);
      setToolsMcpTab('mcp');
      setView('tools-mcp');
    } catch (err) {
      alertError('Save Failed', extractErrorMessage(err));
    } finally {
      setIsSavingMcp(false);
    }
  }

  async function testAndSyncMcpServer(values: McpServerFormValues) {
    if (!token || values.id <= 0) return;
    setIsSavingMcp(true);
    try {
      const res = await apiFetch<{
        serverId: number;
        status: string;
        healthStatus: string;
        lastSyncedAt: string;
        message: string;
      }>(`/api/v2/tools-mcp/servers/${values.id}/test-sync`, token, { method: 'POST' });
      setMcpServerForm(prev => ({
        ...prev,
        status: res.status,
        healthStatus: res.healthStatus,
        lastSyncedAt: res.lastSyncedAt
      }));
      await loadToolsMcpData(token);
      Toast.fire({
        icon: res.status === 'Connected' ? 'success' : 'warning',
        title: res.message || res.healthStatus
      });
    } catch (err) {
      alertError('Test & Sync Failed', extractErrorMessage(err));
    } finally {
      setIsSavingMcp(false);
    }
  }

  async function deleteMcpServer(values: McpServerFormValues) {
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Delete MCP Server?',
      text: `Delete "${values.name}" and its discovered MCP tools?`,
      showCancelButton: true,
      confirmButtonColor: '#dc2626',
      confirmButtonText: 'Delete Server'
    });
    if (!res.isConfirmed || !token || values.id <= 0) return;
    setIsSavingMcp(true);
    try {
      await apiFetch(`/api/v2/tools-mcp/servers/${values.id}`, token, { method: 'DELETE' });
      await loadToolsMcpData(token);
      setToolsMcpTab('mcp');
      setView('tools-mcp');
      Toast.fire({ icon: 'success', title: `Deleted "${values.name}"` });
    } catch (err) {
      alertError('Delete Failed', extractErrorMessage(err));
    } finally {
      setIsSavingMcp(false);
    }
  }

  async function toggleDiscoveredToolEnabled(tool: McpToolItem, enabled: boolean) {
    if (!token) return;
    setIsSavingMcp(true);
    try {
      await apiFetch(`/api/v2/tools-mcp/tools/${tool.id}`, token, {
        method: 'PATCH',
        body: JSON.stringify({
          serverId: tool.serverId ?? null,
          toolName: tool.toolName,
          sourceType: tool.sourceType,
          sourceName: tool.sourceName,
          moduleKey: tool.moduleKey,
          requiredCapability: tool.requiredCapability,
          approvalPolicy: tool.approvalPolicy,
          inputSchemaJson: tool.inputSchemaJson,
          description: tool.description,
          enabled
        })
      });
      await loadToolsMcpData(token);
      Toast.fire({ icon: 'success', title: `${tool.toolName} ${enabled ? 'enabled' : 'disabled'}` });
    } catch (err) {
      alertError('Update Failed', extractErrorMessage(err));
    } finally {
      setIsSavingMcp(false);
    }
  }

  function openAddTool() {
    setMcpToolForm({
      id: 0,
      serverId: null,
      toolName: '',
      sourceType: 'Custom Webhook Tool',
      sourceName: 'Custom Webhook Tool',
      moduleKey: 'tasks',
      requiredCapability: 'executeTools',
      approvalPolicy: 'Require User Confirmation in Chat',
      inputSchemaJson: '{\n  "type": "object",\n  "properties": {},\n  "required": []\n}',
      description: '',
      isSystemTool: false,
      enabled: true,
      assignedAgentsCsv: agents[0]?.name || 'BOB'
    });
    setView('tool-form');
  }

  function openEditTool(t: McpToolItem) {
    setMcpToolForm({
      id: t.id,
      serverId: t.serverId ?? null,
      toolName: t.toolName,
      sourceType: t.sourceType,
      sourceName: t.sourceName,
      moduleKey: t.moduleKey,
      requiredCapability: t.requiredCapability,
      approvalPolicy: t.approvalPolicy,
      inputSchemaJson: t.inputSchemaJson,
      description: t.description,
      isSystemTool: t.isSystemTool,
      enabled: t.enabled,
      assignedAgentsCsv: t.assignedAgentsCsv
    });
    setView('tool-form');
  }

  async function saveToolForm(values: ToolFormValues, agentIds: number[]) {
    if (!token) return;
    setIsSavingMcp(true);
    try {
      const payload = {
        serverId: values.serverId,
        toolName: values.toolName,
        sourceType: values.sourceType,
        sourceName: values.sourceName,
        moduleKey: values.moduleKey,
        requiredCapability: values.requiredCapability,
        approvalPolicy: values.approvalPolicy,
        inputSchemaJson: values.inputSchemaJson,
        description: values.description,
        enabled: values.enabled,
        agentIds
      };
      if (values.id > 0) {
        await apiFetch(`/api/v2/tools-mcp/tools/${values.id}`, token, {
          method: 'PATCH',
          body: JSON.stringify(payload)
        });
        Toast.fire({ icon: 'success', title: `Saved tool "${values.toolName}"` });
      } else {
        await apiFetch('/api/v2/tools-mcp/tools', token, {
          method: 'POST',
          body: JSON.stringify(payload)
        });
        Toast.fire({ icon: 'success', title: `Registered tool "${values.toolName}"` });
      }
      await loadToolsMcpData(token);
      setToolsMcpTab('tools');
      setView('tools-mcp');
    } catch (err) {
      alertError('Save Failed', extractErrorMessage(err));
    } finally {
      setIsSavingMcp(false);
    }
  }

  async function deleteTool(values: ToolFormValues) {
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Delete Tool?',
      text: `Delete custom tool "${values.toolName}"?`,
      showCancelButton: true,
      confirmButtonColor: '#dc2626',
      confirmButtonText: 'Delete Tool'
    });
    if (!res.isConfirmed || !token || values.id <= 0) return;
    setIsSavingMcp(true);
    try {
      await apiFetch(`/api/v2/tools-mcp/tools/${values.id}`, token, { method: 'DELETE' });
      await loadToolsMcpData(token);
      setToolsMcpTab('tools');
      setView('tools-mcp');
      Toast.fire({ icon: 'success', title: `Deleted "${values.toolName}"` });
    } catch (err) {
      alertError('Delete Failed', extractErrorMessage(err));
    } finally {
      setIsSavingMcp(false);
    }
  }

  async function loadConnectorsData(authToken = token) {
    if (!authToken) return;
    try {
      const [apiList, dsList] = await Promise.all([
        apiFetch<ConnectorApiItem[]>('/api/v2/connectors/apis', authToken),
        apiFetch<ConnectorDataSourceItem[]>('/api/v2/connectors/data-sources', authToken)
      ]);
      setConnectorApis(apiList);
      setConnectorDataSources(dsList);
      setConnectorsAccessDenied('');
    } catch (err) {
      const msg = extractErrorMessage(err);
      if (msg.toLowerCase().includes('admin')) {
        setConnectorsAccessDenied(msg);
      } else {
        alertError('Load Failed', msg);
      }
    }
  }

  function openAddConnectorApi() {
    setConnectorApiForm({
      id: 0,
      name: '',
      protocol: 'REST JSON',
      baseUrl: '',
      authType: 'None',
      accessKeyId: null,
      secret: '',
      hasSecret: false,
      accessMode: 'Read-Only GET',
      moduleKey: 'finance',
      allowedAgentsJson: JSON.stringify(agents[0]?.name ? [agents[0].name] : ['BOB']),
      timeoutSeconds: 30,
      headersJson: '{"Accept": "application/json"}',
      status: 'Healthy',
      healthStatus: 'Not verified',
      description: ''
    });
    setView('connector-api-form');
  }

  function openEditConnectorApi(a: ConnectorApiItem) {
    setConnectorApiForm({
      id: a.id,
      name: a.name,
      protocol: a.protocol,
      baseUrl: a.baseUrl,
      authType: a.authType,
      accessKeyId: a.accessKeyId ?? null,
      secret: '',
      hasSecret: a.hasSecret,
      accessMode: a.accessMode,
      moduleKey: a.moduleKey,
      allowedAgentsJson: a.allowedAgentsJson,
      timeoutSeconds: a.timeoutSeconds,
      headersJson: a.headersJson,
      status: a.status,
      healthStatus: a.healthStatus,
      description: a.description
    });
    setView('connector-api-form');
  }

  async function saveConnectorApiForm(values: ConnectorApiFormValues) {
    if (!token) return;
    setIsSavingConnector(true);
    try {
      const payload = {
        name: values.name,
        protocol: values.protocol,
        baseUrl: values.baseUrl,
        authType: values.authType,
        accessKeyId: values.accessKeyId,
        secret: values.secret || null,
        accessMode: values.accessMode,
        moduleKey: values.moduleKey,
        allowedAgentsJson: values.allowedAgentsJson,
        timeoutSeconds: values.timeoutSeconds,
        headersJson: values.headersJson,
        status: values.status,
        description: values.description
      };
      if (values.id > 0) {
        await apiFetch(`/api/v2/connectors/apis/${values.id}`, token, {
          method: 'PATCH',
          body: JSON.stringify(payload)
        });
        Toast.fire({ icon: 'success', title: `Updated External API "${values.name}"` });
      } else {
        await apiFetch('/api/v2/connectors/apis', token, {
          method: 'POST',
          body: JSON.stringify(payload)
        });
        Toast.fire({ icon: 'success', title: `Added External API "${values.name}"` });
      }
      await loadConnectorsData(token);
      setConnectorsTab('api');
      setView('connectors');
    } catch (err) {
      alertError('Save Failed', extractErrorMessage(err));
    } finally {
      setIsSavingConnector(false);
    }
  }

  async function testConnectorApi(values: ConnectorApiFormValues) {
    if (!token || values.id <= 0) return;
    setIsSavingConnector(true);
    try {
      const res = await apiFetch<{ connectorId: number; status: string; message: string }>(
        `/api/v2/connectors/apis/${values.id}/test`,
        token,
        { method: 'POST' }
      );
      setConnectorApiForm(prev => ({ ...prev, status: res.status, healthStatus: res.message }));
      await loadConnectorsData(token);
      Toast.fire({ icon: res.status === 'Healthy' ? 'success' : 'warning', title: res.message });
    } catch (err) {
      alertError('Connection Test Failed', extractErrorMessage(err));
    } finally {
      setIsSavingConnector(false);
    }
  }

  async function deleteConnectorApi(values: ConnectorApiFormValues) {
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Delete External API?',
      text: `Delete "${values.name}" permanently?`,
      showCancelButton: true,
      confirmButtonColor: '#dc2626',
      confirmButtonText: 'Delete Connector'
    });
    if (!res.isConfirmed || !token || values.id <= 0) return;
    setIsSavingConnector(true);
    try {
      await apiFetch(`/api/v2/connectors/apis/${values.id}`, token, { method: 'DELETE' });
      await loadConnectorsData(token);
      setConnectorsTab('api');
      setView('connectors');
      Toast.fire({ icon: 'success', title: `Deleted "${values.name}"` });
    } catch (err) {
      alertError('Delete Failed', extractErrorMessage(err));
    } finally {
      setIsSavingConnector(false);
    }
  }

  function openAddConnectorDs() {
    setConnectorDsForm({
      id: 0,
      name: '',
      mode: 'DB-to-DB Sync',
      moduleKey: 'finance',
      status: 'Healthy',
      sourceEngine: 'PostgreSQL',
      sourceHost: '',
      sourcePort: 5432,
      sourceDatabase: '',
      sourceUsername: '',
      sourcePassword: '',
      hasSourcePassword: false,
      sslMode: 'Require',
      allowedAgentsJson: JSON.stringify(agents[0]?.name ? [agents[0].name] : ['BOB']),
      targetDestination: 'AFISOL Hive DB',
      targetEngine: 'SQL Server',
      targetHost: '',
      targetPort: 1433,
      targetDatabase: '',
      targetUsername: '',
      targetPassword: '',
      hasTargetPassword: false,
      syncMode: 'Incremental Watermark',
      schedule: 'Every 15 min',
      lastSyncStatus: 'Never synced',
      rowsSynced: 0,
      mappings: [{ sourceTable: '', watermarkColumn: 'id', targetTable: '', enabled: true }],
      recentLogs: []
    });
    setView('connector-ds-form');
  }

  function openEditConnectorDs(d: ConnectorDataSourceItem) {
    setConnectorDsForm({
      id: d.id,
      name: d.name,
      mode: d.mode,
      moduleKey: d.moduleKey,
      status: d.status,
      sourceEngine: d.sourceEngine,
      sourceHost: d.sourceHost,
      sourcePort: d.sourcePort,
      sourceDatabase: d.sourceDatabase,
      sourceUsername: d.sourceUsername,
      sourcePassword: '',
      hasSourcePassword: d.hasSourcePassword,
      sslMode: d.sslMode,
      allowedAgentsJson: d.allowedAgentsJson,
      targetDestination: d.targetDestination,
      targetEngine: d.targetEngine,
      targetHost: d.targetHost,
      targetPort: d.targetPort,
      targetDatabase: d.targetDatabase,
      targetUsername: d.targetUsername,
      targetPassword: '',
      hasTargetPassword: d.hasTargetPassword,
      syncMode: d.syncMode,
      schedule: d.schedule,
      lastSyncStatus: d.lastSyncStatus,
      rowsSynced: d.rowsSynced,
      mappings: d.mappings || [],
      recentLogs: d.recentLogs || []
    });
    setView('connector-ds-form');
  }

  async function saveConnectorDsForm(values: ConnectorDataSourceFormValues) {
    if (!token) return;
    setIsSavingConnector(true);
    try {
      const payload = {
        name: values.name,
        mode: values.mode,
        moduleKey: values.moduleKey,
        status: values.status,
        sourceEngine: values.sourceEngine,
        sourceHost: values.sourceHost,
        sourcePort: values.sourcePort,
        sourceDatabase: values.sourceDatabase,
        sourceUsername: values.sourceUsername,
        sourcePassword: values.sourcePassword || null,
        sslMode: values.sslMode,
        allowedAgentsJson: values.allowedAgentsJson,
        targetDestination: values.targetDestination,
        targetEngine: values.targetEngine,
        targetHost: values.targetHost,
        targetPort: values.targetPort,
        targetDatabase: values.targetDatabase,
        targetUsername: values.targetUsername,
        targetPassword: values.targetPassword || null,
        syncMode: values.syncMode,
        schedule: values.schedule,
        mappings: values.mappings
      };
      if (values.id > 0) {
        await apiFetch(`/api/v2/connectors/data-sources/${values.id}`, token, {
          method: 'PATCH',
          body: JSON.stringify(payload)
        });
        Toast.fire({ icon: 'success', title: `Updated Data Source "${values.name}"` });
      } else {
        await apiFetch('/api/v2/connectors/data-sources', token, {
          method: 'POST',
          body: JSON.stringify(payload)
        });
        Toast.fire({ icon: 'success', title: `Registered Data Source "${values.name}"` });
      }
      await loadConnectorsData(token);
      setConnectorsTab('ds');
      setView('connectors');
    } catch (err) {
      alertError('Save Failed', extractErrorMessage(err));
    } finally {
      setIsSavingConnector(false);
    }
  }

  async function testConnectorDs(values: ConnectorDataSourceFormValues) {
    if (!token || values.id <= 0) return;
    setIsSavingConnector(true);
    try {
      const res = await apiFetch<{ connectorId: number; status: string; message: string }>(
        `/api/v2/connectors/data-sources/${values.id}/test`,
        token,
        { method: 'POST' }
      );
      Toast.fire({ icon: res.status === 'Healthy' ? 'success' : 'warning', title: res.message });
    } catch (err) {
      alertError('Connection Test Failed', extractErrorMessage(err));
    } finally {
      setIsSavingConnector(false);
    }
  }

  async function runConnectorDsSync(values: ConnectorDataSourceFormValues) {
    if (!token || values.id <= 0) return;
    setIsSavingConnector(true);
    try {
      const res = await apiFetch<{ connectorId: number; status: string; message: string }>(
        `/api/v2/connectors/data-sources/${values.id}/sync`,
        token,
        { method: 'POST' }
      );
      await loadConnectorsData(token);
      Toast.fire({ icon: res.status === 'Healthy' ? 'success' : 'warning', title: res.message });
    } catch (err) {
      alertError('Sync Failed', extractErrorMessage(err));
    } finally {
      setIsSavingConnector(false);
    }
  }

  async function deleteConnectorDs(values: ConnectorDataSourceFormValues) {
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Delete Data Source?',
      text: `Delete "${values.name}" permanently?`,
      showCancelButton: true,
      confirmButtonColor: '#dc2626',
      confirmButtonText: 'Delete Data Source'
    });
    if (!res.isConfirmed || !token || values.id <= 0) return;
    setIsSavingConnector(true);
    try {
      await apiFetch(`/api/v2/connectors/data-sources/${values.id}`, token, { method: 'DELETE' });
      await loadConnectorsData(token);
      setConnectorsTab('ds');
      setView('connectors');
      Toast.fire({ icon: 'success', title: `Deleted "${values.name}"` });
    } catch (err) {
      alertError('Delete Failed', extractErrorMessage(err));
    } finally {
      setIsSavingConnector(false);
    }
  }

  async function optimizeWorkload() {
    if (!token) return;
    const res = await apiFetch<{ summary: string }>('/api/v2/tasks/optimize-workload', token, { method: 'POST' });
    setTasks(await apiFetch<TaskItem[]>('/api/v2/tasks', token));
    Swal.fire({ icon: 'success', title: 'AI Schedule Optimized', text: res.summary, confirmButtonColor: '#19356b' });
  }

  const activeChat = chats.find(c => c.id === activeChatId);
  const isAgentChat = (c: ChatItem) => {
    const trimmed = c.name.trim();
    if (!trimmed) return false;
    if (c.type === 0 && users.some(u => !u.isAgent && u.displayName.trim().toLowerCase() === trimmed.toLowerCase())) {
      return false;
    }
    if (trimmed.includes('(AI Agent)') || /\bBOB\b/i.test(trimmed) || /\bAgent\b/i.test(trimmed)) {
      return true;
    }
    return users.some(u => {
      if (!u.isAgent || !u.displayName.trim()) return false;
      const escaped = u.displayName.trim().replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
      return new RegExp(`\\b${escaped}\\b`, 'i').test(trimmed);
    });
  };
  const chatSubtitle = (c?: ChatItem) => {
    if (!c) return 'Select an employee or AI agent';
    if (isAgentChat(c)) return 'AI Agent Conversation';
    if (c.type === 1) return 'Group Conversation';
    return 'Employee Conversation';
  };
  const filteredChats = chats.filter(c => {
    if (chatFilter === 'Employees' && isAgentChat(c)) return false;
    if (chatFilter === 'AI Agents' && !isAgentChat(c)) return false;
    return c.name.toLowerCase().includes(chatSearch.toLowerCase());
  });

  return (
    <div className="app-root">
      <header className="topbar">
        <div className="brand"><div className="brand-logo">A</div><span>AFISOL · Hive</span></div>
        <div className="search-box"><input type="text" placeholder="Type for search..." value={chatSearch} onChange={e => setChatSearch(e.target.value)} /></div>
        <div className="top-actions">
          <div className="fb-icon-btn" title="Chats" onClick={() => setView('chat')}>
            <svg className="icon" viewBox="0 0 24 24"><path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z" /></svg>
            <span className="fb-badge">{chats.length}</span>
          </div>
          <div className="fb-icon-btn" title="Messages" onClick={() => setView('chat')}>
            <svg className="icon" viewBox="0 0 24 24"><path d="M18 8A6 6 0 0 0 6 8c0 7-3 9-3 9h18s-3-2-3-9" /><path d="M13.73 21a2 2 0 0 1-3.46 0" /></svg>
            <span className="fb-badge">{messages.length}</span>
          </div>
          <div className="role-pill" onClick={() => setShowLoginModal(true)}>
            <div className="avatar" style={{ background: userColor }}>{userName[0]}</div>
            <span>{userName} ({userRole})</span>
          </div>
        </div>
      </header>

      <div className="shell">
        <nav className="rail">
          <div className="sidebar-profile">
            <div className="sidebar-avatar" style={{ background: userColor }}>{userName[0]}</div>
            <div style={{ fontSize: 13 }}>{userName}</div>
            <div style={{ fontSize: 11, color: 'var(--muted)' }}>{userRole}</div>
          </div>
          <div style={{ fontSize: 10, color: '#94a3b8', letterSpacing: '0.06em', padding: '6px 11px 4px' }}>NAVIGATION</div>
          <div className={`rail-item ${view === 'tasks' ? 'active' : ''}`} onClick={() => setView('tasks')}>
            <span className="nav-label"><svg className="icon" viewBox="0 0 24 24"><rect x="3" y="3" width="7" height="7" rx="1"/><rect x="14" y="3" width="7" height="7" rx="1"/><rect x="3" y="14" width="7" height="7" rx="1"/><rect x="14" y="14" width="7" height="7" rx="1"/></svg>Tasks</span><span>›</span>
          </div>
          <div className={`rail-item ${view === 'board' ? 'active' : ''}`} onClick={() => setView('board')}>
            <span className="nav-label"><svg className="icon" viewBox="0 0 24 24"><path d="M12 2L2 7l10 5 10-5-10-5z"/><path d="M2 17l10 5 10-5"/><path d="M2 12l10 5 10-5"/></svg>Board</span><span>›</span>
          </div>
          <div className={`rail-item ${view === 'gantt' ? 'active' : ''}`} onClick={() => setView('gantt')}>
            <span className="nav-label"><svg className="icon" viewBox="0 0 24 24"><path d="M4 21v-7"/><path d="M4 10V3"/><path d="M12 21v-9"/><path d="M12 8V3"/><path d="M20 21v-5"/><path d="M20 12V3"/><path d="M1 14h6"/><path d="M9 8h6"/><path d="M17 16h6"/></svg>Gantt Timeline</span><span>›</span>
          </div>
          <div className={`rail-item ${view === 'workload' ? 'active' : ''}`} onClick={() => setView('workload')}>
            <span className="nav-label"><svg className="icon" viewBox="0 0 24 24"><path d="M22 12h-4l-3 9L9 3l-3 9H2"/></svg>Workload</span><span>›</span>
          </div>
          <div className={`rail-item ${view === 'chat' ? 'active' : ''}`} onClick={() => setView('chat')}>
            <span className="nav-label"><svg className="icon" viewBox="0 0 24 24"><path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z"/></svg>Chat</span><span>▾</span>
          </div>
          <div className="sub-menu">
            <div className={`sub-item ${view === 'chat' ? 'active' : ''}`} onClick={() => setView('chat')}>Chat</div>
            <div className={`sub-item ${view === 'agents' || view === 'agent-form' ? 'active' : ''}`} onClick={() => setView('agents')}>AI Agent</div>
            <div className={`sub-item ${view === 'keys' || view === 'key-form' ? 'active' : ''}`} onClick={() => setView('keys')}>Credentials &amp; Secrets</div>
            <div
              className={`sub-item ${view === 'tools-mcp' || view === 'mcp-form' || view === 'tool-form' ? 'active' : ''}`}
              onClick={() => {
                setView('tools-mcp');
                if (token) void loadToolsMcpData(token);
              }}
            >
              Tools &amp; MCP
            </div>
            <div
              className={`sub-item ${view === 'connectors' || view === 'connector-api-form' || view === 'connector-ds-form' ? 'active' : ''}`}
              onClick={() => {
                setView('connectors');
                if (token) void loadConnectorsData(token);
              }}
            >
              Connectors
            </div>
            <div className={`sub-item ${view === 'permissions' ? 'active' : ''}`} onClick={() => setView('permissions')}>Permission &amp; Scope</div>
            <div className={`sub-item ${view === 'report' ? 'active' : ''}`} onClick={() => setView('report')}>Chat Report View</div>
          </div>
          <div className="rail-spacer" />
          <div className="rail-item" onClick={() => setShowLoginModal(true)}>
            <span className="nav-label"><svg className="icon" viewBox="0 0 24 24"><rect x="3" y="11" width="18" height="11" rx="2"/><path d="M7 11V7a5 5 0 0 1 10 0v4"/></svg>Switch User</span>
          </div>
        </nav>

        <main className="workspace">
          <div className={`ws-body ${view === 'chat' ? 'flush' : ''}`}>
            {view === 'chat' && (
              <div className="chat-shell">
                <div className="chat-list-col">
                  <div className="chat-list-top">
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                      <span>Messages</span>
                      <span className="status-pill pill-blue">{chats.length}</span>
                    </div>
                    <input className="chat-search" placeholder="Search messages, people, agents" value={chatSearch} onChange={e => setChatSearch(e.target.value)} />
                    <div className="chat-filter-tabs">
                      {(['All', 'Employees', 'AI Agents'] as const).map(tab => (
                        <div key={tab} className={`chat-filter-tab ${chatFilter === tab ? 'active' : ''}`} onClick={() => setChatFilter(tab)}>{tab}</div>
                      ))}
                    </div>
                  </div>
                  <div className="conv-items">
                    {filteredChats.map(c => {
                      const unread = unreadByChat[c.id] || 0;
                      return (
                      <div key={c.id} className={`conv-item ${c.id === activeChatId ? 'active' : ''}`} onClick={() => { setActiveChatId(c.id); setUnreadByChat(prev => { const next = { ...prev }; delete next[c.id]; return next; }); }}>
                        <div className="avatar" style={{ background: '#19356b' }}>{c.name.slice(0, 2).toUpperCase()}</div>
                        <div style={{ flex: 1, minWidth: 0 }}>
                          <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 6 }}>
                            <span style={{ whiteSpace: 'nowrap', overflow: 'hidden', textOverflow: 'ellipsis' }}>{c.name}</span>
                            {unread > 0 && <span className="status-pill pill-blue" style={{ fontSize: 10, padding: '1px 6px' }}>{unread}</span>}
                          </div>
                          <div style={{ fontSize: 11, color: 'var(--muted)' }}>{c.type === 1 ? 'Group Chat' : 'Direct Chat'}</div>
                        </div>
                        <div className="conv-actions" onClick={e => e.stopPropagation()}>
                          <button className="nifty-icon-btn" title="Clear Chat" onClick={() => clearChatMessages(c.id, c.name)}>
                            <svg className="icon" style={{ width: 14, height: 14 }} viewBox="0 0 24 24"><path d="M20 20H7L3 16c-.6-.6-.6-1.5 0-2.1L13.1 3.8c.6-.6 1.5-.6 2.1 0l5 5c.6.6.6 1.5 0 2.1L11 20"/><path d="M6 11l7 7"/></svg>
                          </button>
                          <button className="nifty-icon-btn danger" title="Delete Chat" onClick={() => deleteChatById(c.id, c.name)}>
                            <svg className="icon" style={{ width: 14, height: 14 }} viewBox="0 0 24 24"><path d="M3 6h18"/><path d="M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6"/><path d="M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2"/><line x1="10" y1="11" x2="10" y2="17"/><line x1="14" y1="11" x2="14" y2="17"/></svg>
                          </button>
                        </div>
                      </div>
                      );
                    })}
                  </div>
                  <button className="compose-fab" title="Create Chat" onClick={() => setShowCreateChat(true)}>✎</button>
                </div>

                <div className="chat-main-col">
                  <div className="chat-main-head">
                    <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                      <div className="avatar" style={{ background: '#19356b' }}>{activeChat?.name.slice(0, 2).toUpperCase() || 'CH'}</div>
                      <div><div>{activeChat?.name || 'Select a chat'}</div><div style={{ fontSize: 11, color: 'var(--muted)' }}>{chatSubtitle(activeChat)}</div></div>
                    </div>
                    {activeChat && (
                      <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                        <button className="nifty-icon-btn" title="Open in CLI Window" onClick={() => openPowerShellChat(activeChat.id, true)}>
                          <svg className="icon" style={{ width: 15, height: 15 }} viewBox="0 0 24 24"><polyline points="4 17 10 11 4 5"/><line x1="12" y1="19" x2="20" y2="19"/></svg>
                        </button>
                        <button className="nifty-icon-btn" title="Clear Chat" onClick={() => clearChatMessages(activeChat.id, activeChat.name)}>
                          <svg className="icon" style={{ width: 15, height: 15 }} viewBox="0 0 24 24"><path d="M20 20H7L3 16c-.6-.6-.6-1.5 0-2.1L13.1 3.8c.6-.6 1.5-.6 2.1 0l5 5c.6.6.6 1.5 0 2.1L11 20"/><path d="M6 11l7 7"/></svg>
                        </button>
                        <button className="nifty-icon-btn danger" title="Delete Chat" onClick={() => deleteChatById(activeChat.id, activeChat.name)}>
                          <svg className="icon" style={{ width: 15, height: 15 }} viewBox="0 0 24 24"><path d="M3 6h18"/><path d="M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6"/><path d="M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2"/><line x1="10" y1="11" x2="10" y2="17"/><line x1="14" y1="11" x2="14" y2="17"/></svg>
                        </button>
                      </div>
                    )}
                  </div>
                  <div className="chat-thread" onClick={() => activeCtxMsgId && setActiveCtxMsgId(null)}>
                    {messages.map(m => {
                      const isOut = m.senderName === userName;
                      const isMenuOpen = activeCtxMsgId === m.id;
                      const timeLabel = m.createdAt ? new Date(m.createdAt).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }) : '';
                      return (
                        <div key={m.id} className={`bubble-row ${isOut ? 'out' : ''} ${isMenuOpen ? 'menu-open' : ''}`}>
                          <div className="avatar" style={{ background: m.senderIsAgent ? '#19356b' : '#1882ff' }}>{m.senderName.slice(0, 2).toUpperCase()}</div>
                          <div className="bubble">
                            {m.forwardedFrom && <div className="quote-box">↪ Forwarded from {m.forwardedFrom}</div>}
                            {m.replyToText && <div className="quote-box">↩ Reply to {m.replyToText}</div>}
                            <div style={{ fontSize: 11, color: 'var(--muted)', marginBottom: 2 }}>{m.senderName}</div>
                            <div style={{ whiteSpace: 'pre-wrap' }}>{m.content}</div>
                            {m.attachments && m.attachments.length > 0 && (
                              <div style={{ marginTop: 6 }}>
                                {m.attachments.map(att =>
                                  att.contentType.startsWith('image/') ? (
                                    <div key={att.id}>
                                      <AuthImage url={att.url} alt={att.fileName} token={token} onClick={() => startReply(m)} />
                                      <div style={{ fontSize: 11, color: 'var(--navy)', marginTop: 3 }}>📎 {att.fileName}</div>
                                    </div>
                                  ) : (
                                    <button
                                      key={att.id}
                                      type="button"
                                      className="btn btn-sm"
                                      style={{ marginTop: 4 }}
                                      onClick={() => openAuthAttachment(att.url, att.fileName, token)}
                                    >
                                      📎 {att.fileName}
                                    </button>
                                  )
                                )}
                              </div>
                            )}
                            <div style={{ fontSize: 10, color: 'var(--muted)', marginTop: 4 }}>
                              {timeLabel} {m.isStarred ? '⭐' : ''}
                            </div>
                            {m.reactions && m.reactions.length > 0 && (
                              <div className="reaction-bar" onClick={e => e.stopPropagation()}>
                                {m.reactions.map(r => {
                                  const mine = r.userIds.includes(currentUserId);
                                  return (
                                    <button
                                      key={r.emoji}
                                      type="button"
                                      className={`reaction-pill ${mine ? 'active' : ''}`}
                                      title={r.userNames.join(', ')}
                                      onClick={() => toggleReaction(m.id, r.emoji)}
                                    >
                                      <span>{r.emoji}</span>
                                      <span className="reaction-count">{r.count}</span>
                                    </button>
                                  );
                                })}
                              </div>
                            )}
                            <div className="bubble-actions" onClick={e => e.stopPropagation()}>
                              <button
                                className="bubble-dots-btn"
                                title="Message options"
                                onClick={e => {
                                  if (isMenuOpen) {
                                    setActiveCtxMsgId(null);
                                    setCtxMenuPos(null);
                                    return;
                                  }
                                  const btnRect = e.currentTarget.getBoundingClientRect();
                                  const bubbleEl = e.currentTarget.closest('.bubble') as HTMLElement | null;
                                  const threadEl = e.currentTarget.closest('.chat-thread') as HTMLElement | null;
                                  if (bubbleEl && threadEl) {
                                    const bubbleRect = bubbleEl.getBoundingClientRect();
                                    const threadRect = threadEl.getBoundingClientRect();
                                    const menuWidth = 178;
                                    const margin = 8;
                                    const preferredLeft = !isOut ? Math.max(bubbleRect.left, btnRect.right - menuWidth) : btnRect.left;
                                    const clampedLeft = Math.max(threadRect.left + margin, Math.min(preferredLeft, threadRect.right - menuWidth - margin));
                                    const openUp = btnRect.bottom + 215 > threadRect.bottom && btnRect.top - threadRect.top > 215;
                                    setCtxMenuPos({ left: Math.round(clampedLeft - bubbleRect.left), openUp });
                                  } else {
                                    setCtxMenuPos(null);
                                  }
                                  setActiveCtxMsgId(m.id);
                                }}
                              >
                                ⋮
                              </button>
                            </div>
                            {isMenuOpen && (
                              <div
                                className="ctx-menu"
                                style={
                                  ctxMenuPos
                                    ? ctxMenuPos.openUp
                                      ? { left: ctxMenuPos.left, right: 'auto', top: 'auto', bottom: 'calc(100% - 2px)' }
                                      : { left: ctxMenuPos.left, right: 'auto', top: 28 }
                                    : undefined
                                }
                                onClick={e => e.stopPropagation()}
                              >
                                <div className="reaction-picker-row">
                                  {QUICK_REACTIONS.map(em => (
                                    <button key={em} type="button" className="reaction-pick-btn" title={`React ${em}`} onClick={() => toggleReaction(m.id, em)}>
                                      {em}
                                    </button>
                                  ))}
                                </div>
                                <div className="ctx-item" onClick={() => startReply(m)}>Reply</div>
                                <div className="ctx-item" onClick={() => startForward(m)}>Forward</div>
                                <div className="ctx-item" onClick={() => toggleStarMessage(m.id)}>{m.isStarred ? 'Unstar' : 'Star'}</div>
                                <div className="ctx-item danger" onClick={() => deleteMessage(m.id)}>Delete</div>
                              </div>
                            )}
                          </div>
                        </div>
                      );
                    })}
                  </div>
                  {(() => {
                    const typingNames = activeChatId ? Object.values(typingByChat[activeChatId] || {}) : [];
                    if (typingNames.length === 0) return null;
                    return (
                      <div className="typing-indicator" aria-live="polite">
                        <span className="typing-dots"><span /><span /><span /></span>
                        <span>{typingNames.join(', ')} typing...</span>
                      </div>
                    );
                  })()}
                  <div className="chat-composer">
                    {replyDraft && (
                      <div className="composer-banner">
                        <span>Replying to: {replyDraft.text}</span>
                        <span style={{ cursor: 'pointer', marginLeft: 8 }} onClick={() => setReplyDraft(null)}>✕</span>
                      </div>
                    )}
                    {forwardDraft && (
                      <div className="composer-banner">
                        <span>Forwarding: {forwardDraft}</span>
                        <span style={{ cursor: 'pointer', marginLeft: 8 }} onClick={() => setForwardDraft(null)}>✕</span>
                      </div>
                    )}
                    <textarea value={draft} placeholder="Write a message..." onChange={e => handleDraftChange(e.target.value)} onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); sendMessage(); } }} />
                    <div className="composer-bar">
                      <span>Enter to send · Shift + Enter for new line</span>
                      <div style={{ display: 'flex', alignItems: 'center', gap: 8, position: 'relative' }}>
                        {showEmojiPicker && (
                          <div className="emoji-picker-popover" onClick={e => e.stopPropagation()}>
                            {COMPOSER_EMOJIS.map(em => (
                              <button
                                key={em}
                                type="button"
                                className="emoji-grid-btn"
                                title={`Insert ${em}`}
                                onClick={() => { handleDraftChange(draft + em); setShowEmojiPicker(false); }}
                              >
                                {em}
                              </button>
                            ))}
                          </div>
                        )}
                        <button
                          type="button"
                          className="attach-btn"
                          title="Insert emoji"
                          onClick={e => { e.stopPropagation(); setShowEmojiPicker(v => !v); }}
                        >
                          😊 Emoji
                        </button>
                        <input id="chatFileInput" type="file" style={{ display: 'none' }} onChange={e => { uploadFile(e.target.files?.[0]); e.target.value = ''; }} />
                        <label htmlFor="chatFileInput" className="attach-btn" title="Attach image or document">
                          <svg className="icon" style={{ width: 14, height: 14 }} viewBox="0 0 24 24"><path d="M21.44 11.05l-9.19 9.19a6 6 0 0 1-8.49-8.49l9.19-9.19a4 4 0 0 1 5.66 5.66l-9.2 9.19a2 2 0 0 1-2.83-2.83l8.49-8.48"/></svg>
                          Attach File
                        </label>
                        <button className="btn btn-primary btn-sm" style={{ padding: '6px 14px', borderRadius: 8 }} onClick={sendMessage}>Send</button>
                      </div>
                    </div>
                  </div>
                </div>

                <div className="chat-info-col">
                  <div style={{ textAlign: 'center', paddingBottom: 14, borderBottom: '1px solid var(--border)', marginBottom: 14 }}>
                    <div className="info-avatar" style={{ background: '#19356b' }}>{activeChat?.name.slice(0, 2).toUpperCase() || 'CH'}</div>
                    <div>{activeChat?.name || 'Chat'}</div>
                    <div style={{ fontSize: 11.5, color: 'var(--muted)' }}>{chatSubtitle(activeChat)}</div>
                  </div>
                  <div style={{ fontSize: 12.5, marginBottom: 6 }}>Conversation details</div>
                  <div style={{ fontSize: 11, color: 'var(--muted)', marginBottom: 16 }}>Type: {activeChat?.type === ChatType.Group ? 'Group' : 'Direct'}</div>
                  <div style={{ fontSize: 12.5, marginBottom: 6 }}>Starred messages</div>
                  {messages.some(m => m.isStarred) ? (
                    messages.filter(m => m.isStarred).map(s => (
                      <div key={s.id} className="starred-box">⭐ {s.senderName}: {s.content}</div>
                    ))
                  ) : (
                    <div style={{ fontSize: 11.5, color: 'var(--muted)' }}>No starred messages yet.</div>
                  )}
                </div>
              </div>
            )}

            {view === 'tasks' && (
              <>
                <div className="page-head"><h2>Atlas 2.0 Tasks</h2></div>
                <table className="data-table">
                  <thead><tr><th>Task</th><th>Assignee</th><th>Status</th><th>Estimated Hours</th></tr></thead>
                  <tbody>{tasks.map(t => {
                    const assigneeName = users.find(u => u.id === t.assigneeId)?.displayName || 'Unassigned';
                    return (
                      <tr key={t.id}>
                        <td><span className="code-link">{t.title}</span></td>
                        <td>{assigneeName}</td>
                        <td>{TASK_STATUS_LABELS[t.status as TaskWorkflowStatus] || TASK_STATUS_LABELS[TaskWorkflowStatus.Open]}</td>
                        <td>{t.estimatedHours}h</td>
                      </tr>
                    );
                  })}</tbody>
                </table>
              </>
            )}

            {view === 'board' && (
              <>
                <div className="page-head">
                  <h2>Kanban Board</h2>
                  <span style={{ fontSize: 12, opacity: 0.85 }}>Drag and drop any task card to update status</span>
                </div>
                <div className="board">
                  {[
                    { st: 0, label: 'Open', dot: '#64748b', line: '#cbd5e1' },
                    { st: 1, label: 'In Progress', dot: '#2563eb', line: '#2563eb' },
                    { st: 3, label: 'Done', dot: '#16a34a', line: '#16a34a' }
                  ].map(col => {
                    const colTasks = tasks.filter(t => t.status === col.st);
                    return (
                      <div
                        key={col.st}
                        className="column"
                        onDragOver={e => { e.preventDefault(); e.currentTarget.classList.add('drag-over'); }}
                        onDragLeave={e => e.currentTarget.classList.remove('drag-over')}
                        onDrop={e => {
                          e.preventDefault();
                          e.currentTarget.classList.remove('drag-over');
                          if (dragTaskId) moveTask(dragTaskId, col.st);
                        }}
                      >
                        <div className="col-header" style={{ borderBottomColor: col.line }}>
                          <div className="col-title">
                            <span className="col-dot" style={{ background: col.dot }} />
                            <span>{col.label}</span>
                          </div>
                          <span className="col-count">{colTasks.length}</span>
                        </div>
                        {colTasks.map(t => {
                          const prioLabel = t.priority === 2 ? 'High' : t.priority === 0 ? 'Low' : 'Normal';
                          const prioCls = prioLabel === 'High' ? 'prio-high' : prioLabel === 'Low' ? 'prio-low' : 'prio-normal';
                          const assignee = users.find(u => u.id === t.assigneeId);
                          const assigneeName = assignee?.displayName || 'Jake';
                          return (
                            <div key={t.id} className="card" draggable onDragStart={() => setDragTaskId(t.id)}>
                              <div className="card-top">
                                <span className={`prio-pill ${prioCls}`}>{prioLabel}</span>
                                <span style={{ fontSize: 11, color: 'var(--muted)' }}>⏱ {t.estimatedHours}h</span>
                              </div>
                              <div style={{ fontSize: 13, lineHeight: 1.4, color: 'var(--text)' }}>{t.title}</div>
                              <div className="card-footer">
                                <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                                  <div className="avatar" style={{ width: 20, height: 20, fontSize: 9, background: '#19356b' }}>{assigneeName[0]}</div>
                                  <span>{assigneeName} · 📅 Dec {t.startDay + t.durationDays}</span>
                                </div>
                                <select
                                  className="btn btn-sm"
                                  style={{ padding: '2px 6px', fontSize: 11 }}
                                  value={t.status}
                                  onChange={e => moveTask(t.id, Number(e.target.value))}
                                >
                                  <option value={0}>Open</option>
                                  <option value={1}>In Progress</option>
                                  <option value={3}>Done</option>
                                </select>
                              </div>
                            </div>
                          );
                        })}
                      </div>
                    );
                  })}
                </div>
              </>
            )}

            {view === 'gantt' && (
              <>
                <div className="ai-banner">
                  <div>
                    <div style={{ fontSize: 14 }}>AI-Assisted Gantt &amp; Timeline</div>
                    <div style={{ fontSize: 12, opacity: 0.88 }}>Red line marks Today (Dec 4). Shift task dates or let AI rebalance overloaded sprints.</div>
                  </div>
                  <button className="btn-white" onClick={optimizeWorkload}>AI Optimize Timeline</button>
                </div>
                <div className="gantt-wrap">
                  <div className="gantt-head">
                    <div>Task &amp; Owner</div>
                    {Array.from({ length: 14 }, (_, i) => <div key={i}>Dec {i + 1}</div>)}
                  </div>
                  {tasks.map(t => {
                    const start = Math.max(1, Math.min(14, t.startDay || 1));
                    const span = Math.max(1, Math.min(15 - start, t.durationDays || 3));
                    const barColor = t.status === TaskWorkflowStatus.Done ? 'var(--navy)' : t.status === TaskWorkflowStatus.InProgress ? 'var(--blue)' : '#64748b';
                    const assignee = users.find(u => u.id === t.assigneeId);
                    return (
                      <div key={t.id} className="gantt-row">
                        <div className="gantt-task-cell">
                          <div style={{ minWidth: 0, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{t.title}</div>
                          <span className="status-pill pill-blue">{assignee?.displayName || 'Jake'}</span>
                        </div>
                        <div className="gantt-track">
                          <div className="gantt-today" />
                          <div className="gantt-bar" style={{ gridColumn: `${start} / span ${span}`, background: barColor }}>
                            <span style={{ cursor: 'pointer' }} onClick={() => shiftTask(t, -1)} title="Shift earlier">◀</span>
                            <span>{t.estimatedHours}h</span>
                            <span style={{ cursor: 'pointer' }} onClick={() => shiftTask(t, 1)} title="Shift later">▶</span>
                          </div>
                        </div>
                      </div>
                    );
                  })}
                </div>
              </>
            )}

            {view === 'workload' && (() => {
              const capacity = 40;
              const employees = users.filter(u => !u.isAgent);
              const memberRows = employees.map(u => {
                const assigned = tasks.filter(t => t.assigneeId === u.id && t.status !== TaskWorkflowStatus.Done);
                const hours = assigned.reduce((sum, t) => sum + (t.estimatedHours || 8), 0);
                const pct = Math.min(100, Math.round((hours / capacity) * 100));
                const barColor = hours > 40 ? '#ef4444' : hours >= 30 ? '#f59e0b' : '#00ba88';
                const badge = hours > 40 ? 'Overloaded' : hours >= 30 ? 'Near Capacity' : 'Balanced';
                const roleLabel = USER_ROLE_LABELS[u.role as UserRole] || 'Member';
                const color = USER_ROLE_COLORS[u.role as UserRole] || '#19356b';
                return { u, assigned, hours, pct, barColor, badge, roleLabel, color };
              });
              const unassigned = tasks.filter(t => !t.assigneeId && t.status !== TaskWorkflowStatus.Done);
              const overloadedCount = memberRows.filter(r => r.hours > 40).length;

              return (
                <>
                  <div className="page-head"><h2>Team Workload</h2></div>
                  <div className="ai-banner">
                    <div>
                      <div style={{ fontSize: 14 }}>AI-Assisted Team Workload (40h / Week Capacity)</div>
                      <div style={{ fontSize: 12, opacity: 0.88 }}>
                        {overloadedCount > 0
                          ? `${overloadedCount} team member(s) exceed 40h/week. Click AI Rebalance to redistribute open tasks.`
                          : 'All team members are balanced within 40h/week capacity.'}
                      </div>
                    </div>
                    <button className="btn" style={{ background: '#fff', color: '#19356b', border: 'none', padding: '7px 14px', borderRadius: 8 }} onClick={optimizeWorkload}>
                      AI Rebalance Workload
                    </button>
                  </div>
                  {memberRows.map(r => (
                    <div key={r.u.id} className="wl-row">
                      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                        <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                          <div className="avatar" style={{ background: r.color }}>{r.u.displayName.slice(0, 2).toUpperCase()}</div>
                          <div>
                            <div>{r.u.displayName}</div>
                            <div style={{ fontSize: 11, color: 'var(--muted)' }}>{r.roleLabel.toUpperCase()}</div>
                          </div>
                        </div>
                        <div style={{ textAlign: 'right' }}>
                          <span>{r.hours}h / {capacity}h</span>
                          <span
                            className="status-pill"
                            style={{
                              marginLeft: 8,
                              background: r.hours > 40 ? '#fee2e2' : r.hours >= 30 ? '#fef3c7' : '#e6faf4',
                              color: r.hours > 40 ? '#b91c1c' : r.hours >= 30 ? '#b45309' : '#008a64'
                            }}
                          >
                            {r.badge}
                          </span>
                        </div>
                      </div>
                      <div className="wl-bar-bg">
                        <div className="wl-bar-fill" style={{ width: `${r.pct}%`, background: r.barColor }} />
                      </div>
                      <div className="wl-chips">
                        {r.assigned.length > 0 ? r.assigned.map(t => (
                          <div key={t.id} className="wl-chip">
                            <span>{t.title} ({t.estimatedHours || 8}h)</span>
                            <select
                              className="btn btn-sm"
                              style={{ padding: '1px 4px', fontSize: 11 }}
                              value={t.assigneeId || ''}
                              onChange={e => reassignTask(t.id, Number(e.target.value))}
                            >
                              {employees.map(opt => (
                                <option key={opt.id} value={opt.id}>{opt.displayName}</option>
                              ))}
                            </select>
                          </div>
                        )) : (
                          <span style={{ fontSize: 11.5, color: 'var(--muted)' }}>No active tasks assigned</span>
                        )}
                      </div>
                    </div>
                  ))}
                  {unassigned.length > 0 && (
                    <div className="wl-row">
                      <div style={{ fontSize: 12.5, marginBottom: 6 }}>Unassigned Active Tasks ({unassigned.length})</div>
                      <div className="wl-chips">
                        {unassigned.map(t => (
                          <div key={t.id} className="wl-chip">
                            <span>{t.title} ({t.estimatedHours || 8}h)</span>
                            <select
                              className="btn btn-sm"
                              style={{ padding: '1px 4px', fontSize: 11 }}
                              value=""
                              onChange={e => reassignTask(t.id, Number(e.target.value))}
                            >
                              <option value="" disabled>Assign...</option>
                              {employees.map(opt => (
                                <option key={opt.id} value={opt.id}>{opt.displayName}</option>
                              ))}
                            </select>
                          </div>
                        ))}
                      </div>
                    </div>
                  )}
                </>
              );
            })()}

            {view === 'agents' && (
              <>
                <div className="page-head">
                  <h2>AI Agents</h2>
                  <button
                    className="btn-white"
                    type="button"
                    onClick={() => {
                      setAgentForm({
                        id: 0,
                        name: '',
                        agentType: AgentTypeLabel.SystemAgent,
                        ownerName: userName,
                        description: '',
                        provider: AgentProviderLabel.AfisolAi,
                        endpointUrl: '',
                        isEnabled: true
                      });
                      setView('agent-form');
                    }}
                  >
                    + Add Agent
                  </button>
                </div>
                <table className="data-table">
                  <thead><tr><th>Name</th><th>Type</th><th>Owner</th><th>Description</th><th>Provider</th><th>Endpoint URL</th><th>Status</th></tr></thead>
                  <tbody>
                    {agents.map(a => (
                      <tr
                        key={a.id}
                        className="clickable-row"
                        tabIndex={0}
                        onClick={() => openEditAgent(a)}
                        onKeyDown={e => {
                          if (e.key === 'Enter' || e.key === ' ') {
                            e.preventDefault();
                            openEditAgent(a);
                          }
                        }}
                      >
                        <td><span className="code-link">{a.name}</span></td>
                        <td>{a.agentType}</td>
                        <td>{a.ownerName}</td>
                        <td>{a.description}</td>
                        <td>{a.provider}</td>
                        <td style={{ color: 'var(--muted)' }}>{a.endpointUrl}</td>
                        <td><span style={{ color: a.isEnabled ? '#16a34a' : '#64748b' }}>{a.isEnabled ? 'Active' : 'Inactive'}</span></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </>
            )}

            {view === 'agent-form' && (
              <AgentFormView
                initialAgent={agentForm}
                ownerName={userName}
                isSaving={isSavingAgent}
                onCancel={() => setView('agents')}
                onSave={saveAgentForm}
                onDelete={async values => {
                  if (values.id > 0) await deleteAgent(values);
                }}
              />
            )}

            {view === 'keys' && (
              <>
                <div className="page-head">
                  <h2>Credentials &amp; Secrets</h2>
                  <button className="btn-white" type="button" onClick={openAddAccessKey}>+ Add Credential &amp; Secret</button>
                </div>
                <table className="data-table">
                  <thead><tr><th>Credential Name</th><th>Agent</th><th>Created</th><th>Expires</th><th>Status</th></tr></thead>
                  <tbody>
                    {accessKeys.map(k => (
                      <tr
                        key={k.id}
                        className="clickable-row"
                        tabIndex={0}
                        onClick={() => openEditAccessKey(k)}
                        onKeyDown={e => {
                          if (e.key === 'Enter' || e.key === ' ') {
                            e.preventDefault();
                            openEditAccessKey(k);
                          }
                        }}
                      >
                        <td>
                          <div className="code-link">{k.keyName}</div>
                          <div className="code-chip">{k.tokenPreview}</div>
                        </td>
                        <td>
                          <div>{k.agentName}</div>
                          <div style={{ fontSize: 11, color: 'var(--muted)' }}>{k.agentDescription}</div>
                        </td>
                        <td>{k.createdAt}</td>
                        <td>{k.expiresAt}</td>
                        <td><span style={{ color: k.status === AccessKeyStatusLabel.Active ? '#16a34a' : '#64748b' }}>{k.status}</span></td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </>
            )}

            {view === 'key-form' && (
              <AccessKeyFormView
                initialKey={keyForm}
                agents={agents.map(a => ({ id: a.id, name: a.name }))}
                isSaving={isSavingKey}
                onCancel={() => setView('keys')}
                onSave={saveAccessKeyForm}
                onRevoke={async values => {
                  if (values.id > 0) await revokeAccessKey(values);
                }}
                onDelete={async values => {
                  if (values.id > 0) await deleteAccessKey(values);
                }}
              />
            )}

            {view === 'tools-mcp' && (
              <ToolsMcpView
                servers={mcpServers}
                tools={mcpTools}
                activeTab={toolsMcpTab}
                onTabChange={setToolsMcpTab}
                onAddServer={openAddMcpServer}
                onEditServer={openEditMcpServer}
                onAddTool={openAddTool}
                onEditTool={openEditTool}
                accessDeniedMessage={toolsMcpAccessDenied}
              />
            )}

            {view === 'mcp-form' && (
              <McpServerFormView
                initialServer={mcpServerForm}
                agents={agents.map(a => ({ id: a.id, name: a.name }))}
                accessKeys={accessKeys.map(k => ({ id: k.id, keyName: k.keyName, tokenPreview: k.tokenPreview, status: k.status }))}
                discoveredTools={mcpTools.filter(t => t.serverId === mcpServerForm.id)}
                isSaving={isSavingMcp}
                onCancel={() => setView('tools-mcp')}
                onSave={saveMcpServerForm}
                onTestSync={testAndSyncMcpServer}
                onDelete={deleteMcpServer}
                onToggleToolEnabled={toggleDiscoveredToolEnabled}
              />
            )}

            {view === 'tool-form' && (
              <ToolFormView
                initialTool={mcpToolForm}
                agents={agents.map(a => ({ id: a.id, name: a.name }))}
                servers={mcpServers}
                isSaving={isSavingMcp}
                onCancel={() => setView('tools-mcp')}
                onSave={saveToolForm}
                onDelete={deleteTool}
              />
            )}

            {view === 'connectors' && (
              <ConnectorsView
                apis={connectorApis}
                dataSources={connectorDataSources}
                activeTab={connectorsTab}
                onTabChange={setConnectorsTab}
                onAddApi={openAddConnectorApi}
                onEditApi={openEditConnectorApi}
                onAddDataSource={openAddConnectorDs}
                onEditDataSource={openEditConnectorDs}
                accessDeniedMessage={connectorsAccessDenied}
              />
            )}

            {view === 'connector-api-form' && (
              <ConnectorApiFormView
                initialApi={connectorApiForm}
                agents={agents.map(a => ({ id: a.id, name: a.name }))}
                accessKeys={accessKeys.map(k => ({ id: k.id, keyName: k.keyName, tokenPreview: k.tokenPreview, status: k.status }))}
                isSaving={isSavingConnector}
                onCancel={() => setView('connectors')}
                onSave={saveConnectorApiForm}
                onTest={testConnectorApi}
                onDelete={deleteConnectorApi}
              />
            )}

            {view === 'connector-ds-form' && (
              <ConnectorDataSourceFormView
                initialDataSource={connectorDsForm}
                agents={agents.map(a => ({ id: a.id, name: a.name }))}
                isSaving={isSavingConnector}
                onCancel={() => setView('connectors')}
                onSave={saveConnectorDsForm}
                onTest={testConnectorDs}
                onRunSync={runConnectorDsSync}
                onDelete={deleteConnectorDs}
              />
            )}

            {view === 'permissions' && (
              <PermissionScopeView
                token={token}
                currentUserId={currentUserId}
                onRequireSwitchUser={() => setShowLoginModal(true)}
              />
            )}

            {view === 'report' && (
              <>
                <div className="page-head"><h2>Chat Report</h2></div>
                <div className="panel">Connected to .NET Core BLL &amp; DAL (`StoredProcRepository` → PostgreSQL).</div>
              </>
            )}
          </div>
        </main>
      </div>

      {showLoginModal && (
        <div className="modal-backdrop" onClick={() => { if (token) setShowLoginModal(false); }}>
          <div className="modal" onClick={e => e.stopPropagation()}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 10 }}>
              <span style={{ fontSize: 16, color: 'var(--navy)' }}>{token ? 'Switch User' : 'Sign In to AFISOL · Hive'}</span>
              {token && <button className="btn btn-sm" onClick={() => setShowLoginModal(false)}>✕</button>}
            </div>
            <form
              onSubmit={e => { e.preventDefault(); loginWithPassword(loginEmail, loginPassword); }}
              style={{ display: 'flex', flexDirection: 'column', gap: 10 }}
            >
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--muted)', marginBottom: 4 }}>Email or Username</div>
                <input
                  value={loginEmail}
                  onChange={e => setLoginEmail(e.target.value)}
                  placeholder="Enter email or username"
                  required
                  style={{ width: '100%', padding: '8px 10px', borderRadius: 7, border: '1px solid var(--border)', fontSize: 12.5 }}
                />
              </div>
              <div>
                <div style={{ fontSize: 11.5, color: 'var(--muted)', marginBottom: 4 }}>Password</div>
                <input
                  type="password"
                  value={loginPassword}
                  onChange={e => setLoginPassword(e.target.value)}
                  placeholder="Enter your password"
                  required
                  style={{ width: '100%', padding: '8px 10px', borderRadius: 7, border: '1px solid var(--border)', fontSize: 12.5 }}
                />
              </div>
              {loginError && <div style={{ color: '#dc2626', fontSize: 12 }}>{loginError}</div>}
              <button type="submit" className="btn btn-primary" style={{ padding: '9px 14px' }}>Sign In</button>
            </form>
            {users.filter(u => !u.isAgent).length > 0 && (
              <div style={{ marginTop: 12, paddingTop: 10, borderTop: '1px solid var(--border)' }}>
                <div style={{ fontSize: 11, color: 'var(--muted)', marginBottom: 6 }}>Quick-fill account (password required):</div>
                <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6 }}>
                  {users.filter(u => !u.isAgent).map(u => (
                    <button
                      key={u.id}
                      type="button"
                      className="btn btn-sm"
                      onClick={() => setLoginEmail(u.email || u.displayName)}
                    >
                      {u.displayName} ({USER_ROLE_LABELS[u.role] || 'USER'})
                    </button>
                  ))}
                </div>
              </div>
            )}
          </div>
        </div>
      )}

      {showCreateChat && (
        <div className="modal-backdrop" onClick={() => setShowCreateChat(false)}>
          <div className="modal" onClick={e => e.stopPropagation()}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
              <span style={{ fontSize: 16 }}>Create chat</span>
              <button className="btn btn-sm" onClick={() => setShowCreateChat(false)}>✕</button>
            </div>
            <div className="chat-filter-tabs" style={{ gridTemplateColumns: '1fr 1fr', marginBottom: 10 }}>
              <div className={`chat-filter-tab ${createChatTab === 'Employee' ? 'active' : ''}`} onClick={() => setCreateChatTab('Employee')}>Employee</div>
              <div className={`chat-filter-tab ${createChatTab === 'AI Agent' ? 'active' : ''}`} onClick={() => setCreateChatTab('AI Agent')}>AI Agent</div>
            </div>
            {selectedMembers.length > 0 && (
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6, marginBottom: 8 }}>
                {selectedMembers.map(id => {
                  const u = users.find(x => x.id === id);
                  return u ? (
                    <span key={id} className="status-pill pill-blue" style={{ cursor: 'pointer' }} onClick={() => setSelectedMembers(prev => prev.filter(x => x !== id))}>
                      {u.displayName} ✕
                    </span>
                  ) : null;
                })}
              </div>
            )}
            <div style={{ maxHeight: 220, overflowY: 'auto', border: '1px solid var(--border)', borderRadius: 8, marginBottom: 12 }}>
              {users
                .filter(u => createChatTab === 'AI Agent' ? u.isAgent : (!u.isAgent && u.displayName !== userName))
                .map(u => {
                  const picked = selectedMembers.includes(u.id);
                  const roleText = u.isAgent ? 'AI Agent' : (['admin', 'ba', 'developer', 'sales'][u.role] || 'employee');
                  return (
                    <div key={u.id} className="conv-item" onClick={() => setSelectedMembers(prev => picked ? prev.filter(x => x !== u.id) : [...prev, u.id])}>
                      <div className="avatar" style={{ background: u.isAgent ? '#19356b' : '#1882ff' }}>{u.displayName.slice(0, 2).toUpperCase()}</div>
                      <div style={{ flex: 1 }}>
                        <div>{u.displayName}</div>
                        <div style={{ fontSize: 11, color: 'var(--muted)' }}>{roleText}</div>
                      </div>
                      <span>{picked ? '✓' : ''}</span>
                    </div>
                  );
                })}
            </div>
            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
              <button className="btn" onClick={() => setShowCreateChat(false)}>Cancel</button>
              <button className="btn btn-primary" onClick={startNewChat}>Start chat</button>
            </div>
          </div>
        </div>
      )}

      {token && cliChatId !== null && (
        <CliChatWindow
          chatId={cliChatId}
          chatName={chats.find(c => c.id === cliChatId)?.name || `Chat #${cliChatId}`}
          userName={userName}
          currentUserId={currentUserId}
          messages={cliChatId === activeChatId ? messages : cliStandaloneMessages}
          sending={cliSending}
          minimized={cliMinimized}
          onToggleMinimize={() => setCliMinimized(m => !m)}
          onClose={() => setCliChatId(null)}
          onSend={sendMessageFromCli}
        />
      )}
    </div>
  );
}
