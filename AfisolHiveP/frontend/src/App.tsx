import { useEffect, useRef, useState } from 'react';
import Swal from 'sweetalert2';
import { apiFetch, createChatHubConnection } from './api/client';
import PermissionScopeView from './components/PermissionScopeView';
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

interface UserItem { id: number; displayName: string; email: string; role: UserRole; isAgent: boolean; }
interface ChatItem { id: number; type: ChatType; name: string; }
interface AttachmentItem { id: number; fileName: string; contentType: string; sizeBytes: number; url: string; }
interface ReactionSummary { emoji: string; count: number; userIds: number[]; userNames: string[]; }
interface MessageItem { id: number; chatId: number; senderName: string; senderIsAgent: boolean; content: string; sequence: number; createdAt?: string; replyToMessageId?: number | null; replyToText?: string | null; forwardedFrom?: string | null; isStarred?: boolean; attachments?: AttachmentItem[] | null; reactions?: ReactionSummary[] | null; }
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

type ViewKey = 'tasks' | 'board' | 'gantt' | 'workload' | 'summary' | 'sales' | 'chat' | 'agents' | 'keys' | 'permissions' | 'report';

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
  const [showAgentModal, setShowAgentModal] = useState(false);
  const [agentForm, setAgentForm] = useState({ id: 0, name: '', agentType: AgentTypeLabel.SystemAgent as string, description: '', provider: AgentProviderLabel.AfisolAi as string, endpointUrl: '', isEnabled: true });
  const [showKeyModal, setShowKeyModal] = useState(false);
  const [keyForm, setKeyForm] = useState({ agentId: 0, keyName: '', secretKey: '', expiresAt: '2027-01-25' });
  const [draft, setDraft] = useState('');
  const [showEmojiPicker, setShowEmojiPicker] = useState(false);
  const [activeCtxMsgId, setActiveCtxMsgId] = useState<number | null>(null);
  const [replyDraft, setReplyDraft] = useState<{ id: number; text: string } | null>(null);
  const [forwardDraft, setForwardDraft] = useState<string | null>(null);
  const [dragTaskId, setDragTaskId] = useState<number | null>(null);
  const [showLoginModal, setShowLoginModal] = useState(false);
  const [showCreateChat, setShowCreateChat] = useState(false);
  const [createChatTab, setCreateChatTab] = useState<'Employee' | 'AI Agent'>('Employee');
  const [selectedMembers, setSelectedMembers] = useState<number[]>([]);
  const [loginEmail, setLoginEmail] = useState('Lasitha@hiveo.com');
  const [loginPassword, setLoginPassword] = useState('');
  const [loginError, setLoginError] = useState('');
  const openedPsChatsRef = useRef<Set<number>>(new Set());

  async function hydrateSession(authToken: string, user: UserItem, notify = false) {
    setToken(authToken);
    setCurrentUserId(user.id);
    setUserName(user.displayName);
    setUnreadByChat({});
    const roleLabel = USER_ROLE_LABELS[user.role as UserRole] || 'USER';
    const color = USER_ROLE_COLORS[user.role as UserRole] || '#1882ff';
    setUserRole(roleLabel);
    setUserColor(color);
    setShowLoginModal(false);
    setLoginError('');
    sessionStorage.setItem('hive_auth', JSON.stringify({ token: authToken, user }));

    const [cList, tList, uList, aList, kList] = await Promise.all([
      apiFetch<ChatItem[]>('/api/v2/chats', authToken),
      apiFetch<TaskItem[]>('/api/v2/tasks', authToken).catch(() => []),
      apiFetch<UserItem[]>('/api/users/search?q=', authToken),
      apiFetch<AgentItem[]>('/api/v2/agents', authToken),
      user.role === UserRole.Admin
        ? apiFetch<AccessKeyItem[]>('/api/v2/access-keys', authToken).catch(() => [])
        : Promise.resolve([] as AccessKeyItem[])
    ]);
    setChats(cList);
    setTasks(tList);
    setUsers(uList);
    setAgents(aList);
    setAccessKeys(kList);
    const paramChatId = Number(new URLSearchParams(window.location.search).get('chatId') || 0);
    if (paramChatId && cList.some(c => c.id === paramChatId)) setActiveChatId(paramChatId);
    else if (cList.length > 0) setActiveChatId(cList[0].id);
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

  useEffect(() => {
    if (!token) return;
    const hub = createChatHubConnection(token);
    const onIncoming = (msg: MessageItem) => {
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
    hub.start().then(() => {
      if (currentUserId) hub.invoke('JoinUserAsync', String(currentUserId)).catch(() => {});
      if (activeChatId) hub.invoke('JoinChatAsync', String(activeChatId)).catch(() => {});
    }).catch(() => {});
    return () => { hub.stop().catch(() => {}); };
  }, [token, activeChatId, currentUserId]);

  useEffect(() => {
    if (!token || !activeChatId) return;
    apiFetch<MessageItem[]>(`/api/chats/${activeChatId}/messages`, token).then(setMessages).catch(() => {});
  }, [token, activeChatId]);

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
      const isGemini = (targetChat?.name || '').toLowerCase().includes('gemini') || content.toLowerCase().includes('@gemini');
      if (isGemini && userRole === 'ADMIN' && !openedPsChatsRef.current.has(targetChatId)) {
        openedPsChatsRef.current.add(targetChatId);
        openPowerShellChat(targetChatId);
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

  async function openPowerShellChat(chatId: number) {
    if (!token) return;
    try {
      await apiFetch(`/api/v2/chats/${chatId}/open-powershell`, token, { method: 'POST' });
      Toast.fire({ icon: 'success', title: 'Opened PowerShell chat window' });
    } catch (err) {
      alertError('Launch Failed', (err as Error).message);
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

  async function saveAgentForm() {
    if (!token || !agentForm.name.trim()) return;
    try {
      const payload = { ...agentForm, ownerName: userName };
      if (agentForm.id) {
        await apiFetch(`/api/v2/agents/${agentForm.id}`, token, { method: 'PATCH', body: JSON.stringify(payload) });
        Toast.fire({ icon: 'success', title: `Updated "${agentForm.name}"` });
      } else {
        await apiFetch('/api/v2/agents', token, { method: 'POST', body: JSON.stringify(payload) });
        Toast.fire({ icon: 'success', title: `Registered "${agentForm.name}"` });
      }
      setShowAgentModal(false);
      setAgents(await apiFetch<AgentItem[]>('/api/v2/agents', token));
    } catch (err) {
      alertError('Save Failed', (err as Error).message);
    }
  }

  async function deleteAgent(a: AgentItem) {
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Delete Agent?',
      text: `Are you sure you want to delete "${a.name}"?`,
      showCancelButton: true,
      confirmButtonColor: '#dc2626',
      confirmButtonText: 'Delete Agent'
    });
    if (!res.isConfirmed || !token) return;
    await apiFetch(`/api/v2/agents/${a.id}`, token, { method: 'DELETE' });
    setAgents(await apiFetch<AgentItem[]>('/api/v2/agents', token));
    Toast.fire({ icon: 'success', title: `Deleted "${a.name}"` });
  }

  async function generateAccessKey() {
    if (!token || !keyForm.keyName.trim()) {
      Swal.fire({ icon: 'warning', title: 'Key Name Required', text: 'Please enter a Key Name.', confirmButtonColor: '#19356b' });
      return;
    }
    const agentId = keyForm.agentId || agents[0]?.id;
    if (!agentId) return;
    await apiFetch('/api/v2/access-keys', token, {
      method: 'POST',
      body: JSON.stringify({ agentId, keyName: keyForm.keyName, secretKey: keyForm.secretKey || null, expiresAt: keyForm.expiresAt })
    });
    setShowKeyModal(false);
    setKeyForm({ agentId: 0, keyName: '', secretKey: '', expiresAt: '2027-01-25' });
    setAccessKeys(await apiFetch<AccessKeyItem[]>('/api/v2/access-keys', token));
    Toast.fire({ icon: 'success', title: `Generated "${keyForm.keyName}"` });
  }

  async function revokeAccessKey(k: AccessKeyItem) {
    if (!token) return;
    await apiFetch(`/api/v2/access-keys/${k.id}/revoke`, token, { method: 'POST' });
    setAccessKeys(await apiFetch<AccessKeyItem[]>('/api/v2/access-keys', token));
    Toast.fire({ icon: 'info', title: `Revoked "${k.keyName}"` });
  }

  async function deleteAccessKey(k: AccessKeyItem) {
    const res = await Swal.fire({
      icon: 'warning',
      title: 'Delete Access Key?',
      text: `Delete "${k.keyName}"?`,
      showCancelButton: true,
      confirmButtonColor: '#dc2626',
      confirmButtonText: 'Delete'
    });
    if (!res.isConfirmed || !token) return;
    await apiFetch(`/api/v2/access-keys/${k.id}`, token, { method: 'DELETE' });
    setAccessKeys(await apiFetch<AccessKeyItem[]>('/api/v2/access-keys', token));
    Toast.fire({ icon: 'success', title: `Deleted "${k.keyName}"` });
  }

  async function optimizeWorkload() {
    if (!token) return;
    const res = await apiFetch<{ summary: string }>('/api/v2/tasks/optimize-workload', token, { method: 'POST' });
    setTasks(await apiFetch<TaskItem[]>('/api/v2/tasks', token));
    Swal.fire({ icon: 'success', title: 'AI Schedule Optimized', text: res.summary, confirmButtonColor: '#19356b' });
  }

  const activeChat = chats.find(c => c.id === activeChatId);
  const isAgentChat = (c: ChatItem) =>
    c.name.includes('BOB') ||
    c.name.includes('Agent') ||
    users.some(u => u.isAgent && c.name.toLowerCase().includes(u.displayName.toLowerCase()));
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
            <div className={`sub-item ${view === 'agents' ? 'active' : ''}`} onClick={() => setView('agents')}>AI Agent</div>
            <div className={`sub-item ${view === 'keys' ? 'active' : ''}`} onClick={() => setView('keys')}>Access Keys</div>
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
                              <button className="bubble-dots-btn" title="Message options" onClick={() => setActiveCtxMsgId(isMenuOpen ? null : m.id)}>⋮</button>
                            </div>
                            {isMenuOpen && (
                              <div className="ctx-menu" onClick={e => e.stopPropagation()}>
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
                    <textarea value={draft} placeholder="Write a message..." onChange={e => setDraft(e.target.value)} onKeyDown={e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); sendMessage(); } }} />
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
                                onClick={() => { setDraft(prev => prev + em); setShowEmojiPicker(false); }}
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
                  <button className="btn-white" onClick={() => { setAgentForm({ id: 0, name: '', agentType: AgentTypeLabel.SystemAgent, description: '', provider: AgentProviderLabel.AfisolAi, endpointUrl: '', isEnabled: true }); setShowAgentModal(true); }}>+ Add Agent</button>
                </div>
                <table className="data-table">
                  <thead><tr><th>Name</th><th>Type</th><th>Owner</th><th>Description</th><th>Provider</th><th>Endpoint URL</th><th>Status</th><th>Actions</th></tr></thead>
                  <tbody>
                    {agents.map(a => (
                      <tr key={a.id}>
                        <td><span className="code-link">{a.name}</span></td>
                        <td>{a.agentType}</td>
                        <td>{a.ownerName}</td>
                        <td>{a.description}</td>
                        <td>{a.provider}</td>
                        <td style={{ color: 'var(--muted)' }}>{a.endpointUrl}</td>
                        <td><span style={{ color: a.isEnabled ? '#16a34a' : '#64748b' }}>{a.isEnabled ? 'Active' : 'Inactive'}</span></td>
                        <td style={{ whiteSpace: 'nowrap' }}>
                          <button className="btn btn-sm" onClick={() => { setAgentForm({ id: a.id, name: a.name, agentType: a.agentType, description: a.description, provider: a.provider, endpointUrl: a.endpointUrl, isEnabled: a.isEnabled }); setShowAgentModal(true); }}>Edit</button>{' '}
                          <button className="btn btn-sm" style={{ color: '#dc2626' }} onClick={() => deleteAgent(a)}>Delete</button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </>
            )}

            {view === 'keys' && (
              <>
                <div className="page-head">
                  <h2>Agent Access Keys</h2>
                  <button className="btn-white" onClick={() => { setKeyForm({ agentId: agents[0]?.id || 0, keyName: '', secretKey: '', expiresAt: '2027-01-25' }); setShowKeyModal(true); }}>+ Add Access Key</button>
                </div>
                <table className="data-table">
                  <thead><tr><th>Key Name</th><th>Agent</th><th>Created</th><th>Expires</th><th>Status</th><th>Actions</th></tr></thead>
                  <tbody>
                    {accessKeys.map(k => (
                      <tr key={k.id}>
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
                        <td style={{ whiteSpace: 'nowrap' }}>
                          <button className="btn btn-sm" onClick={() => revokeAccessKey(k)}>Revoke</button>{' '}
                          <button className="btn btn-sm" style={{ color: '#dc2626' }} onClick={() => deleteAccessKey(k)}>Delete</button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </>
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
                  placeholder="Lasitha@hiveo.com or Sameera"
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
      {showAgentModal && (
        <div className="modal-backdrop" onClick={() => setShowAgentModal(false)}>
          <div className="modal" onClick={e => e.stopPropagation()}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 14 }}>
              <span style={{ fontSize: 16 }}>{agentForm.id ? 'Edit Agent' : 'Add Agent'}</span>
              <button className="btn btn-sm" onClick={() => setShowAgentModal(false)}>✕</button>
            </div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 10, marginBottom: 14 }}>
              <input className="chat-search" style={{ margin: 0 }} placeholder="Name" value={agentForm.name} onChange={e => setAgentForm({ ...agentForm, name: e.target.value })} />
              <select className="chat-search" style={{ margin: 0 }} value={agentForm.agentType} onChange={e => setAgentForm({ ...agentForm, agentType: e.target.value })}>
                <option>System Agent</option><option>Individual</option><option>Employee Delegate</option>
              </select>
              <input className="chat-search" style={{ margin: 0 }} placeholder="Description" value={agentForm.description} onChange={e => setAgentForm({ ...agentForm, description: e.target.value })} />
              <input className="chat-search" style={{ margin: 0 }} placeholder="Provider" value={agentForm.provider} onChange={e => setAgentForm({ ...agentForm, provider: e.target.value })} />
              <input className="chat-search" style={{ margin: 0 }} placeholder="Endpoint URL" value={agentForm.endpointUrl} onChange={e => setAgentForm({ ...agentForm, endpointUrl: e.target.value })} />
              <select className="chat-search" style={{ margin: 0 }} value={agentForm.isEnabled ? '1' : '0'} onChange={e => setAgentForm({ ...agentForm, isEnabled: e.target.value === '1' })}>
                <option value="1">Active</option><option value="0">Inactive</option>
              </select>
            </div>
            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
              <button className="btn" onClick={() => setShowAgentModal(false)}>Cancel</button>
              <button className="btn btn-primary" onClick={saveAgentForm}>Save Agent</button>
            </div>
          </div>
        </div>
      )}

      {showKeyModal && (
        <div className="modal-backdrop" onClick={() => setShowKeyModal(false)}>
          <div className="modal" onClick={e => e.stopPropagation()}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 14 }}>
              <span style={{ fontSize: 16 }}>Create Agent Access Key</span>
              <button className="btn btn-sm" onClick={() => setShowKeyModal(false)}>✕</button>
            </div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 10, marginBottom: 14 }}>
              <select className="chat-search" style={{ margin: 0 }} value={keyForm.agentId} onChange={e => setKeyForm({ ...keyForm, agentId: Number(e.target.value) })}>
                {agents.map(a => <option key={a.id} value={a.id}>{a.name}</option>)}
              </select>
              <input className="chat-search" style={{ margin: 0 }} placeholder="Key Name *" value={keyForm.keyName} onChange={e => setKeyForm({ ...keyForm, keyName: e.target.value })} />
              <input className="chat-search" style={{ margin: 0 }} placeholder="API Key / Secret (optional - paste Gemini key here)" value={keyForm.secretKey} onChange={e => setKeyForm({ ...keyForm, secretKey: e.target.value })} />
              <input className="chat-search" style={{ margin: 0 }} type="date" value={keyForm.expiresAt} onChange={e => setKeyForm({ ...keyForm, expiresAt: e.target.value })} />
            </div>
            <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
              <button className="btn" onClick={() => setShowKeyModal(false)}>Cancel</button>
              <button className="btn btn-primary" onClick={generateAccessKey}>Generate Key</button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
