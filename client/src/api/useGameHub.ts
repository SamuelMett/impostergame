import { useCallback, useEffect, useRef, useState } from 'react';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { friendlyError } from '../lib/format';

export type ConnectionStatus = 'connecting' | 'connected' | 'reconnecting' | 'disconnected';

interface Options {
  /** Server push handlers, keyed by event name. */
  handlers: Record<string, (...args: never[]) => void>;
  /** Runs after the first connect and after every automatic reconnect, e.g. to rejoin the game. */
  onConnected?: (connection: HubConnection) => Promise<void> | void;
}

/**
 * One SignalR connection for the lifetime of a page. Handlers and onConnected are read
 * through refs so callers can pass inline functions without reconnecting.
 */
export function useGameHub({ handlers, onConnected }: Options) {
  const [status, setStatus] = useState<ConnectionStatus>('connecting');
  const connectionRef = useRef<HubConnection | null>(null);
  const handlersRef = useRef(handlers);
  const onConnectedRef = useRef(onConnected);
  handlersRef.current = handlers;
  onConnectedRef.current = onConnected;

  useEffect(() => {
    const connection = new HubConnectionBuilder()
      .withUrl('/hubs/game')
      .withAutomaticReconnect([0, 1000, 2000, 5000, 10000, 10000, 30000])
      .configureLogging(import.meta.env.DEV ? LogLevel.Information : LogLevel.Warning)
      .build();
    connectionRef.current = connection;

    for (const event of Object.keys(handlersRef.current)) {
      // Wrapped in braces so a handler's return value is never sent back to the server as a client result.
      connection.on(event, (...args: unknown[]) => {
        (handlersRef.current[event] as ((...a: unknown[]) => void) | undefined)?.(...args);
      });
    }

    connection.onreconnecting(() => setStatus('reconnecting'));
    connection.onreconnected(async () => {
      setStatus('connected');
      await onConnectedRef.current?.(connection);
    });
    connection.onclose(() => setStatus('disconnected'));

    let cancelled = false;
    const start = async () => {
      try {
        await connection.start();
        if (cancelled) return;
        setStatus('connected');
        await onConnectedRef.current?.(connection);
      } catch {
        if (!cancelled) setStatus('disconnected');
      }
    };
    void start();

    return () => {
      cancelled = true;
      void connection.stop();
    };
  }, []);

  /** Calls a hub method. Throws an Error whose message is safe to show. */
  const invoke = useCallback(async <T = void,>(method: string, ...args: unknown[]): Promise<T> => {
    const connection = connectionRef.current;
    if (!connection || connection.state !== HubConnectionState.Connected) {
      throw new Error("You're offline. Reconnecting…");
    }
    try {
      return await connection.invoke<T>(method, ...args);
    } catch (error) {
      throw new Error(friendlyError(error));
    }
  }, []);

  const retry = useCallback(() => {
    const connection = connectionRef.current;
    if (!connection || connection.state !== HubConnectionState.Disconnected) return;
    setStatus('connecting');
    connection
      .start()
      .then(async () => {
        setStatus('connected');
        await onConnectedRef.current?.(connection);
      })
      .catch(() => setStatus('disconnected'));
  }, []);

  return { status, invoke, retry };
}
