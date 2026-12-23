import type { RoundResultView } from '../api/types';
import { terms } from '../lib/terms';

/** The end-of-round reveal: who it was, both questions, and the lesson. */
export function RoundResult({ result, compact = false }: { result: RoundResultView; compact?: boolean }) {
  const headline = result.spooferLeft
    ? `${result.spooferName} left, so this round doesn't count.`
    : result.spooferCaught
      ? `Caught! ${result.spooferName} was the ${terms.spoofer}.`
      : `${result.spooferName} got away as the ${terms.spoofer}.`;

  const maxVotes = Math.max(1, ...result.tally.map((t) => t.votes));

  return (
    <div className={compact ? 'result compact' : 'result'}>
      <h2 className={result.spooferCaught ? 'headline good' : 'headline warn'}>{headline}</h2>

      <div className="question-compare">
        <div>
          <span className="label">Everyone got</span>
          <p>{result.realQuestion}</p>
        </div>
        <div className="spoofed">
          <span className="label">{result.spooferName} got</span>
          <p>{result.spooferQuestion}</p>
        </div>
      </div>

      {(result.answer || result.explanation) && (
        <div className="lesson">
          {result.answer && (
            <p>
              <span className="label">Answer</span> <strong>{result.answer}</strong>
            </p>
          )}
          {result.explanation && <p>{result.explanation}</p>}
        </div>
      )}

      {!compact && !result.spooferLeft && (
        <ul className="tally">
          {result.tally.map((t) => (
            <li key={t.playerId} className={t.playerId === result.spooferId ? 'is-spoofer' : undefined}>
              <span className="name">{t.name}</span>
              <span className="bar" style={{ width: `${(t.votes / maxVotes) * 100}%` }} />
              <span className="votes">{t.votes}</span>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
