import * as signalR from '@microsoft/signalr';

export const API_BASE = import.meta.env.VITE_API_URL || '';

export async function apiFetch<T>(path: string, token: string, opts: RequestInit = {}): Promise<T> {
  const headers: Record<string, string> = {
    ...(opts.body instanceof FormData ? {} : { 'Content-Type': 'application/json' }),
    ...(token ? { Authorization: `Bearer ${token}` } : {}),
    ...((opts.headers as Record<string, string>) || {})
  };
  const res = await fetch(`${API_BASE}${path}`, { credentials: 'same-origin', ...opts, headers });
  if (!res.ok) {
    const text = await res.text();
    throw new Error(text || `HTTP ${res.status}`);
  }
  return res.json();
}

export function createChatHubConnection(_token?: string) {
  return new signalR.HubConnectionBuilder()
    .withUrl(`${API_BASE}/hubs/chat`, { withCredentials: true })
    .configureLogging(signalR.LogLevel.Error)
    .withAutomaticReconnect()
    .build();
}
