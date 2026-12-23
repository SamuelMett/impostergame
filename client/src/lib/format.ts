export const JOIN_CODE_LENGTH = 4;
export const MAX_NAME_LENGTH = 16;
export const MAX_ANSWER_LENGTH = 80;

/** Uppercases and drops anything that isn't a letter or digit, capped at the code length. */
export function normalizeJoinCode(input: string): string {
  return input
    .toUpperCase()
    .replace(/[^A-Z0-9]/g, '')
    .slice(0, JOIN_CODE_LENGTH);
}

/**
 * SignalR wraps server errors like
 * "An unexpected error occurred invoking 'JoinGame' on the server. HubException: No game with that code."
 * Players should only see the part after "HubException:".
 */
export function friendlyError(error: unknown): string {
  const raw = error instanceof Error ? error.message : String(error ?? '');
  const marker = 'HubException:';
  const index = raw.lastIndexOf(marker);
  if (index >= 0) return raw.slice(index + marker.length).trim();
  if (/websocket|negotiat|failed to fetch|connection/i.test(raw)) {
    return "Can't reach the game server. Check your Wi-Fi and try again.";
  }
  return 'Something went wrong. Try again.';
}

/** "1st", "2nd", "3rd", "11th", "22nd"... */
export function ordinal(n: number): string {
  const mod100 = n % 100;
  if (mod100 >= 11 && mod100 <= 13) return `${n}th`;
  switch (n % 10) {
    case 1:
      return `${n}st`;
    case 2:
      return `${n}nd`;
    case 3:
      return `${n}rd`;
    default:
      return `${n}th`;
  }
}

/** Picks the address students should type. A teacher on localhost needs the laptop's LAN address instead. */
export function joinUrl(location: { protocol: string; hostname: string; port: string; origin: string }, lanAddresses: string[]): string {
  const isLocal = ['localhost', '127.0.0.1', '::1', '[::1]'].includes(location.hostname);
  if (!isLocal || lanAddresses.length === 0) return `${location.origin}/play`;
  const port = location.port ? `:${location.port}` : '';
  return `${location.protocol}//${lanAddresses[0]}${port}/play`;
}

export function plural(count: number, one: string, many = `${one}s`): string {
  return `${count} ${count === 1 ? one : many}`;
}
