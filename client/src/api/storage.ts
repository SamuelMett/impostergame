import type { HostSession, PlayerSession } from './types';

// Sessions are kept so a refresh or a dropped Wi-Fi connection puts people back in their seat.
// The host uses sessionStorage (per tab); students use localStorage so closing the tab is survivable.
const HOST_KEY = 'spoofed.host';
const PLAYER_KEY = 'spoofed.player';

function read<T>(storage: Storage, key: string): T | null {
  try {
    const raw = storage.getItem(key);
    return raw ? (JSON.parse(raw) as T) : null;
  } catch {
    return null;
  }
}

export const sessions = {
  getHost: () => read<HostSession>(sessionStorage, HOST_KEY),
  setHost: (s: HostSession) => sessionStorage.setItem(HOST_KEY, JSON.stringify(s)),
  clearHost: () => sessionStorage.removeItem(HOST_KEY),

  getPlayer: () => read<PlayerSession>(localStorage, PLAYER_KEY),
  setPlayer: (s: PlayerSession) => localStorage.setItem(PLAYER_KEY, JSON.stringify(s)),
  clearPlayer: () => localStorage.removeItem(PLAYER_KEY),
};
