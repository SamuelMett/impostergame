import type { AnswerView } from '../api/types';

export function AnswerGrid({ answers, highlightId }: { answers: AnswerView[]; highlightId?: string }) {
  return (
    <ul className="answer-grid">
      {answers.map((a) => (
        <li key={a.playerId} className={a.playerId === highlightId ? 'answer me' : 'answer'}>
          <span className="answer-name">{a.name}</span>
          <span className="answer-text">{a.text}</span>
        </li>
      ))}
    </ul>
  );
}
