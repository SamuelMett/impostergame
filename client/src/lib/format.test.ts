import { describe, expect, it } from 'vitest';
import { friendlyError, joinUrl, normalizeJoinCode, ordinal, plural } from './format';

describe('normalizeJoinCode', () => {
  it('uppercases, strips symbols and caps at four characters', () => {
    expect(normalizeJoinCode(' bc-dfg ')).toBe('BCDF');
    expect(normalizeJoinCode('')).toBe('');
  });
});

describe('friendlyError', () => {
  it('keeps only the server message from a HubException', () => {
    const err = new Error(
      "An unexpected error occurred invoking 'JoinGame' on the server. HubException: No game with that code.",
    );
    expect(friendlyError(err)).toBe('No game with that code.');
  });

  it('explains connection failures in plain words', () => {
    expect(friendlyError(new Error('Failed to complete negotiation with the server'))).toMatch(/Wi-Fi/);
  });

  it('falls back to a generic message', () => {
    expect(friendlyError(new Error('boom'))).toBe('Something went wrong. Try again.');
    expect(friendlyError(undefined)).toBe('Something went wrong. Try again.');
  });
});

describe('ordinal', () => {
  it.each([
    [1, '1st'],
    [2, '2nd'],
    [3, '3rd'],
    [4, '4th'],
    [11, '11th'],
    [12, '12th'],
    [21, '21st'],
    [112, '112th'],
  ])('%i → %s', (n, expected) => expect(ordinal(n)).toBe(expected));
});

describe('joinUrl', () => {
  const local = { protocol: 'http:', hostname: 'localhost', port: '5080', origin: 'http://localhost:5080' };

  it('swaps localhost for the LAN address so students can reach it', () => {
    expect(joinUrl(local, ['192.168.1.20'])).toBe('http://192.168.1.20:5080/play');
  });

  it('uses the current origin when already on a real address', () => {
    const lan = { protocol: 'http:', hostname: '10.0.0.5', port: '5080', origin: 'http://10.0.0.5:5080' };
    expect(joinUrl(lan, ['192.168.1.20'])).toBe('http://10.0.0.5:5080/play');
  });

  it('falls back to the origin when no LAN address is known', () => {
    expect(joinUrl(local, [])).toBe('http://localhost:5080/play');
  });
});

describe('plural', () => {
  it('picks the right word', () => {
    expect(plural(1, 'player')).toBe('1 player');
    expect(plural(3, 'player')).toBe('3 players');
  });
});
