import { useEffect, useRef } from 'react';
import { AppState } from 'react-native';
import { HttpTransportType, HubConnectionBuilder, HubConnectionState, LogLevel, type HubConnection } from '@microsoft/signalr';
import { API_ORIGIN } from '@/lib/config';
import { refreshSession } from '@/lib/api';
import { session } from '@/lib/session';

// One SignalR connection for the signed-in user (spec M81: chat live, reconnects on a flaky network).
// Hub /hubs/realtime (backend Program.cs), events: chat.message, chat.read, chat.typing, notification, support.message.
// Started lazily by the first screen that listens (useRealtimeEvent) or by startRealtime() after sign-in; stopRealtime() on sign-out.

let connection: HubConnection | null = null;
let starting: Promise<void> | null = null;
let wanted = false;
let retryTimer: ReturnType<typeof setTimeout> | null = null;
let appStateHooked = false;

/** Seconds since epoch of the JWT's exp claim; null when it cannot be read. */
function tokenExpiry(token: string): number | null {
  try {
    const part = token.split('.')[1] ?? '';
    const b64 = part.replace(/-/g, '+').replace(/_/g, '/').padEnd(Math.ceil(part.length / 4) * 4, '=');
    const decode = (globalThis as { atob?: (s: string) => string }).atob;
    if (!decode) return null;
    const claims = JSON.parse(decode(b64)) as { exp?: number };
    return typeof claims.exp === 'number' ? claims.exp : null;
  } catch {
    return null;
  }
}

/** The access token for the handshake, refreshed first when missing or about to expire (it lives 15 minutes). */
async function freshToken(): Promise<string> {
  const token = session.accessToken;
  const exp = token ? tokenExpiry(token) : null;
  if (!token || (exp !== null && exp * 1000 - Date.now() < 60_000)) await refreshSession();
  return session.accessToken ?? '';
}

function build(): HubConnection {
  const c = new HubConnectionBuilder()
    .withUrl(`${API_ORIGIN}/hubs/realtime`, {
      accessTokenFactory: freshToken,
      // WebSockets straight away: one round trip less on 3G (the gateway proxies /hubs with Upgrade)
      transport: HttpTransportType.WebSockets,
      skipNegotiation: true,
    })
    .withAutomaticReconnect([0, 2_000, 5_000, 10_000, 30_000])
    .configureLogging(LogLevel.None)
    .build();
  // The server closes the connection when the token expires (CloseOnAuthenticationExpiration) and automatic
  // reconnect gives up after its last delay: start again with a fresh token while the user is signed in
  c.onclose(() => scheduleRestart(5_000));
  return c;
}

function scheduleRestart(delay: number) {
  if (!wanted || retryTimer) return;
  retryTimer = setTimeout(() => {
    retryTimer = null;
    void startRealtime();
  }, delay);
}

function hookAppState() {
  if (appStateHooked) return;
  appStateHooked = true;
  // Back from the background: the OS may have dropped the socket
  AppState.addEventListener('change', (s) => {
    if (s === 'active' && wanted && connection?.state === HubConnectionState.Disconnected) void startRealtime();
  });
}

/** The shared connection, started if needed; null for a guest. Safe to call many times. */
export async function startRealtime(): Promise<HubConnection | null> {
  if (!session.accessToken && !(await refreshSession())) return null;
  wanted = true;
  hookAppState();
  connection ??= build();
  const c = connection;
  if (c.state === HubConnectionState.Disconnected) {
    starting ??= c.start().catch(() => scheduleRestart(10_000)).finally(() => {
      starting = null;
    });
    await starting;
  }
  return connection === c ? c : null;
}

/** Call on sign-out (and when the session expires): closes the socket and stops reconnecting. */
export async function stopRealtime(): Promise<void> {
  wanted = false;
  if (retryTimer) clearTimeout(retryTimer);
  retryTimer = null;
  const c = connection;
  connection = null;
  if (c) await c.stop().catch(() => undefined);
}

/** Calls a hub method (e.g. "Typing") when connected; ignored otherwise. */
export function invokeRealtime(method: string, ...args: unknown[]) {
  const c = connection;
  if (c?.state === HubConnectionState.Connected) void c.invoke(method, ...args).catch(() => undefined);
}

/** Listen to one event while the component is mounted; the latest handler is always called. */
export function useRealtimeEvent<T>(event: string, handler: (data: T) => void, enabled = true) {
  const latest = useRef(handler);
  latest.current = handler;
  useEffect(() => {
    if (!enabled) return undefined;
    let hub: HubConnection | null = null;
    let cancelled = false;
    const listener = (data: T) => latest.current(data);
    void startRealtime().then((c) => {
      if (cancelled || !c) return;
      hub = c;
      c.on(event, listener);
    });
    return () => {
      cancelled = true;
      hub?.off(event, listener);
    };
  }, [event, enabled]);
}
