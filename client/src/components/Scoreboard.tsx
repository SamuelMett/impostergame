import type { ScoreEntry } from '../api/types';

export function Scoreboard({ entries, limit, highlightId }: { entries: ScoreEntry[]; limit?: number; highlightId?: string }) {
  const shown = limit ? entries.slice(0, limit) : entries;
  if (shown.length === 0) return null;
  return (
    <ol className="scoreboard">
      {shown.map((e) => (
        <li key={e.playerId} className={e.playerId === highlightId ? 'me' : undefined}>
          <span className="rank">{e.rank}</span>
          <span className="name">{e.name}</span>
          <span className="score">{e.score}</span>
        </li>
      ))}
    </ol>
  );
}
