import { useEffect, useRef, useState } from 'react';

export interface CliChatMessage {
  id: number;
  chatId: number;
  senderId?: number;
  senderName: string;
  senderIsAgent: boolean;
  content: string;
  sequence: number;
  createdAt?: string;
  attachments?: { id: number; fileName: string }[] | null;
}

interface CliChatWindowProps {
  chatId: number;
  chatName: string;
  userName: string;
  currentUserId: number;
  messages: CliChatMessage[];
  sending: boolean;
  minimized: boolean;
  onToggleMinimize: () => void;
  onClose: () => void;
  onSend: (chatId: number, content: string) => Promise<void>;
}

interface LocalLine {
  id: string;
  kind: 'sys' | 'err';
  text: string;
  afterSeq: number;
}

export default function CliChatWindow({
  chatId,
  chatName,
  userName,
  currentUserId,
  messages,
  sending,
  minimized,
  onToggleMinimize,
  onClose,
  onSend
}: CliChatWindowProps) {
  const [input, setInput] = useState('');
  const [expanded, setExpanded] = useState(false);
  const [clearedAfterSeq, setClearedAfterSeq] = useState(0);
  const [localLines, setLocalLines] = useState<LocalLine[]>([]);
  const [history, setHistory] = useState<string[]>([]);
  const [histIndex, setHistIndex] = useState(-1);
  const bodyRef = useRef<HTMLDivElement | null>(null);
  const inputRef = useRef<HTMLInputElement | null>(null);

  useEffect(() => {
    setClearedAfterSeq(0);
    setLocalLines([]);
    setHistIndex(-1);
  }, [chatId]);

  useEffect(() => {
    if (!minimized) {
      inputRef.current?.focus();
    }
  }, [minimized, chatId]);

  const latestSeq = messages.reduce((max, m) => (m.sequence > max ? m.sequence : max), 0);
  const visibleMessages = messages.filter(m => m.sequence > clearedAfterSeq);

  useEffect(() => {
    if (!minimized && bodyRef.current) {
      bodyRef.current.scrollTop = bodyRef.current.scrollHeight;
    }
  }, [visibleMessages.length, localLines.length, minimized]);

  function formatTime(iso?: string): string {
    if (!iso) return '--:--';
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return '--:--';
    return d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit', hour12: false });
  }

  function cleanContent(m: CliChatMessage): string {
    const raw = (!m.content && m.attachments && m.attachments.length > 0) ? '(attachment)' : (m.content || '');
    if (m.senderIsAgent) {
      const prefix = `${m.senderName}:`;
      if (raw.toLowerCase().startsWith(prefix.toLowerCase())) {
        return raw.slice(prefix.length).trimStart();
      }
    }
    return raw;
  }

  function pushLocalLine(kind: 'sys' | 'err', text: string) {
    setLocalLines(prev => [...prev, { id: `${Date.now()}-${Math.random()}`, kind, text, afterSeq: latestSeq }]);
  }

  async function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    const cmd = input.trim();
    if (!cmd || sending) return;
    setInput('');
    setHistory(prev => (prev[prev.length - 1] === cmd ? prev : [...prev.slice(-49), cmd]));
    setHistIndex(-1);

    const lower = cmd.toLowerCase();
    if (lower === '/exit' || lower === '/quit') {
      onClose();
      return;
    }
    if (lower === '/clear') {
      setClearedAfterSeq(latestSeq);
      setLocalLines([]);
      return;
    }
    if (lower === '/help') {
      pushLocalLine('sys', 'Commands: /help (this help), /clear (clear terminal view), /exit (close CLI). Any other text sends to the chat.');
      return;
    }

    try {
      await onSend(chatId, cmd);
    } catch (err) {
      pushLocalLine('err', `Send failed: ${(err as Error).message}`);
    } finally {
      inputRef.current?.focus();
    }
  }

  function handleKeyDown(e: React.KeyboardEvent<HTMLInputElement>) {
    if (e.key === 'ArrowUp') {
      if (history.length === 0) return;
      e.preventDefault();
      const nextIdx = histIndex === -1 ? history.length - 1 : Math.max(0, histIndex - 1);
      setHistIndex(nextIdx);
      setInput(history[nextIdx]);
    } else if (e.key === 'ArrowDown') {
      if (histIndex === -1) return;
      e.preventDefault();
      if (histIndex >= history.length - 1) {
        setHistIndex(-1);
        setInput('');
      } else {
        const nextIdx = histIndex + 1;
        setHistIndex(nextIdx);
        setInput(history[nextIdx]);
      }
    }
  }

  const winClass = `cli-win${minimized ? ' cli-win-min' : ''}${!minimized && expanded ? ' cli-win-max' : ''}`;

  return (
    <div className={winClass} role="dialog" aria-label="AFISOL HiveP CLI">
      <div className="cli-head">
        <div className="cli-head-title" title={`AFISOL HiveP CLI — Chat #${chatId} · ${chatName}`}>
          <span className="cli-prompt-badge">&gt;_</span>
          <span>AFISOL HiveP CLI — Chat #{chatId} · {chatName}</span>
        </div>
        <div className="cli-head-actions">
          {!minimized && (
            <button
              type="button"
              className="cli-head-btn"
              title={expanded ? 'Compact' : 'Expand'}
              onClick={() => setExpanded(v => !v)}
            >
              {expanded ? '❐' : '□'}
            </button>
          )}
          <button
            type="button"
            className="cli-head-btn"
            title={minimized ? 'Restore' : 'Minimize'}
            onClick={onToggleMinimize}
          >
            {minimized ? '▴' : '▾'}
          </button>
          <button type="button" className="cli-head-btn" title="Close CLI" onClick={onClose}>
            ✕
          </button>
        </div>
      </div>

      {!minimized && (
        <>
          <div className="cli-body" ref={bodyRef} onClick={() => inputRef.current?.focus()}>
            <div className="cli-sys">── HiveP chat {chatId} · {chatName} ── signed in as {userName}</div>
            <div className="cli-muted">Messages sync live with the web chat. Type and press Enter to send. /help, /clear, /exit</div>
            {visibleMessages.map(m => {
              const isYou = (currentUserId > 0 && m.senderId === currentUserId) || m.senderName === userName;
              const senderClass = m.senderIsAgent ? 'cli-agent' : isYou ? 'cli-you' : 'cli-peer';
              const senderLabel = isYou ? 'You' : m.senderName;
              return (
                <div key={m.id} className="cli-line">
                  <span className="cli-time">[{formatTime(m.createdAt)}] </span>
                  <span className={senderClass}>{senderLabel}</span>
                  <span>: {cleanContent(m)}</span>
                </div>
              );
            })}
            {localLines.map(line => (
              <div key={line.id} className={`cli-line ${line.kind === 'err' ? 'cli-err' : 'cli-sys'}`}>
                {line.text}
              </div>
            ))}
            {sending && <div className="cli-muted">Sending...</div>}
          </div>
          <form className="cli-input-row" onSubmit={handleSubmit}>
            <span className="cli-you">&gt;</span>
            <input
              ref={inputRef}
              type="text"
              className="cli-input"
              value={input}
              disabled={sending}
              placeholder="Type a message or /help..."
              onChange={e => setInput(e.target.value)}
              onKeyDown={handleKeyDown}
            />
          </form>
        </>
      )}
    </div>
  );
}
