import { useCallback, useState, type FormEvent } from 'react';
import { useSearchParams } from 'react-router-dom';
import type { HubConnection } from '@microsoft/signalr';
import { useGameHub } from '../api/useGameHub';
import { sessions } from '../api/storage';
import { ClientEvents, type PlayerSession, type PlayerView } from '../api/types';
import { ConnectionBanner } from '../components/ConnectionBanner';
import { Toast } from '../components/Toast';
import { AnswerGrid } from '../components/AnswerGrid';
import { RoundResult } from '../components/RoundResult';
import { Scoreboard } from '../components/Scoreboard';
import { JOIN_CODE_LENGTH, MAX_ANSWER_LENGTH, MAX_NAME_LENGTH, normalizeJoinCode, ordinal } from '../lib/format';
import { terms } from '../lib/terms';
import { Logo } from './HomePage';

/** The student's screen, on their own laptop. */
export function PlayPage() {
  const [params] = useSearchParams();
  const [view, setView] = useState<PlayerView | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [restoring, setRestoring] = useState(() => sessions.getPlayer() !== null);
  const clearError = useCallback(() => setError(null), []);

  const { status, invoke, retry } = useGameHub({
    handlers: {
      [ClientEvents.playerState]: (v: PlayerView) => setView(v),
      [ClientEvents.removed]: (message: string) => {
        sessions.clearPlayer();
        setView(null);
        setNotice(message);
      },
      [ClientEvents.sessionReplaced]: () => {
        setView(null);
        setNotice("You opened the game in another tab, so this one stopped. Reload to play here instead.");
      },
    },
    onConnected: async (connection: HubConnection) => {
      const saved = sessions.getPlayer();
      if (!saved) return;
      const back = await connection
        .invoke<PlayerSession | null>('RejoinPlayer', saved.code, saved.playerToken)
        .catch(() => null);
      if (!back) {
        sessions.clearPlayer();
        setView(null);
      }
      setRestoring(false);
    },
  });

  const join = async (code: string, name: string) => {
    try {
      const session = await invoke<PlayerSession>('JoinGame', code, name);
      sessions.setPlayer(session);
      setNotice(null);
    } catch (e) {
      setError((e as Error).message);
    }
  };

  const act = (method: string, ...args: unknown[]) => invoke(method, ...args).catch((e: Error) => setError(e.message));

  const leave = async () => {
    if (!window.confirm('Leave this game? Your score will be lost.')) return;
    await act('LeaveGame');
    sessions.clearPlayer();
    setView(null);
  };

  return (
    <main className="page play">
      <ConnectionBanner status={status} onRetry={retry} />
      <Toast message={error} onDone={clearError} />
      {view ? (
        <PlayerGame view={view} act={act} onLeave={leave} />
      ) : restoring && status !== 'disconnected' ? (
        <p className="muted center">Getting you back in…</p>
      ) : (
        <JoinForm initialCode={params.get('code') ?? ''} notice={notice} disabled={status !== 'connected'} onJoin={join} />
      )}
    </main>
  );
}

function JoinForm({
  initialCode,
  notice,
  disabled,
  onJoin,
}: {
  initialCode: string;
  notice: string | null;
  disabled: boolean;
  onJoin: (code: string, name: string) => Promise<void>;
}) {
  const [code, setCode] = useState(normalizeJoinCode(initialCode));
  const [name, setName] = useState('');
  const [busy, setBusy] = useState(false);
  const ready = code.length === JOIN_CODE_LENGTH && name.trim().length > 0;

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!ready) return;
    setBusy(true);
    await onJoin(code, name.trim());
    setBusy(false);
  };

  return (
    <form className="card join-card" onSubmit={submit}>
      <div className="brand center">
        <Logo size={40} />
        <h1>{terms.gameName}</h1>
      </div>
      {notice && <p className="notice">{notice}</p>}
      <label className="field stacked">
        <span>Join code</span>
        <input
          className="code-input"
          placeholder="CODE"
          value={code}
          autoComplete="off"
          spellCheck={false}
          autoFocus={!code}
          onChange={(e) => setCode(normalizeJoinCode(e.target.value))}
        />
      </label>
      <label className="field stacked">
        <span>Your name</span>
        <input
          value={name}
          maxLength={MAX_NAME_LENGTH}
          autoFocus={!!code}
          placeholder="First name"
          onChange={(e) => setName(e.target.value)}
        />
      </label>
      <button className="button primary big" disabled={!ready || busy || disabled}>
        {busy ? 'Joining…' : 'Join game'}
      </button>
    </form>
  );
}

interface GameProps {
  view: PlayerView;
  act: (method: string, ...args: unknown[]) => Promise<unknown>;
  onLeave: () => void;
}

function PlayerGame({ view, act, onLeave }: GameProps) {
  return (
    <div className="player-game">
      <header className="player-bar">
        <span className="player-name">{view.name}</span>
        <span className="muted">
          {view.roundNumber > 0 && view.phase !== 'finished' ? `Round ${view.roundNumber} of ${view.totalRounds} · ` : ''}
          {view.score} pts
        </span>
      </header>

      {view.phase === 'lobby' && (
        <Waiting title={`You're in, ${view.name}!`} body={`Watch the board. The game starts soon. Topic: ${view.setTitle}.`} />
      )}
      {view.phase === 'finished' && <Final view={view} />}
      {view.phase !== 'lobby' && view.phase !== 'finished' && !view.inRound && (
        <Waiting title="Hang tight" body="This round already started. You'll be in the next one." />
      )}
      {view.inRound && view.phase === 'answering' && <Answer key={view.roundNumber} view={view} act={act} />}
      {view.inRound && view.phase === 'reveal' && <Reveal view={view} />}
      {view.inRound && view.phase === 'voting' && <Vote view={view} act={act} />}
      {view.phase === 'results' && view.result && <Results view={view} />}

      {view.phase !== 'finished' && (
        <button className="button subtle leave" onClick={onLeave}>
          Leave game
        </button>
      )}
    </div>
  );
}

function Waiting({ title, body }: { title: string; body: string }) {
  return (
    <section className="card center">
      <h2>{title}</h2>
      <p className="muted">{body}</p>
    </section>
  );
}

function RoleBadge({ isSpoofer }: { isSpoofer: boolean | null }) {
  if (isSpoofer === null) return null;
  return isSpoofer ? (
    <p className="role spoofer">You're the {terms.spoofer}. Blend in!</p>
  ) : (
    <p className="role crew">You're {terms.crew}. Find the answer that doesn't fit.</p>
  );
}

function Answer({ view, act }: Pick<GameProps, 'view' | 'act'>) {
  const [draft, setDraft] = useState(view.myAnswer ?? '');
  const [busy, setBusy] = useState(false);

  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!draft.trim()) return;
    setBusy(true);
    await act('SubmitAnswer', draft.trim());
    setBusy(false);
  };

  const locked = view.myAnswer !== null && view.myAnswer === draft.trim();

  return (
    <section className="card">
      <RoleBadge isSpoofer={view.isSpoofer} />
      <span className="label">Your question</span>
      <h2 className="question">{view.question}</h2>
      <form className="answer-form" onSubmit={submit}>
        <input
          value={draft}
          maxLength={MAX_ANSWER_LENGTH}
          placeholder="Type a short answer"
          autoFocus
          onChange={(e) => setDraft(e.target.value)}
        />
        <button className="button primary" disabled={busy || !draft.trim() || locked}>
          {view.myAnswer === null ? 'Submit' : 'Update'}
        </button>
      </form>
      {view.myAnswer !== null && (
        <p className="muted">
          Locked in: <strong>{view.myAnswer}</strong>. You can change it until the teacher reveals answers.
        </p>
      )}
    </section>
  );
}

function Reveal({ view }: { view: PlayerView }) {
  return (
    <section className="card">
      <RoleBadge isSpoofer={view.isSpoofer} />
      {view.isSpoofer && (
        <p className="muted">
          Your question was different. Everyone else got the one below, so defend your answer like it fits.
        </p>
      )}
      <span className="label">The question was</span>
      <h2 className="question">{view.realQuestion}</h2>
      <AnswerGrid answers={view.answers} highlightId={view.playerId} />
      <p className="muted center">Voting opens soon.</p>
    </section>
  );
}

function Vote({ view, act }: Pick<GameProps, 'view' | 'act'>) {
  return (
    <section className="card">
      <RoleBadge isSpoofer={view.isSpoofer} />
      <h2>Who's the {terms.spoofer}?</h2>
      <p className="muted">Tap a name. You can change your vote until voting closes.</p>
      <ul className="vote-list">
        {view.voteOptions.map((o) => {
          const answer = view.answers.find((a) => a.playerId === o.playerId)?.text;
          const chosen = view.myVoteId === o.playerId;
          return (
            <li key={o.playerId}>
              <button className={chosen ? 'vote chosen' : 'vote'} aria-pressed={chosen} onClick={() => act('SubmitVote', o.playerId)}>
                <span className="vote-name">{o.name}</span>
                {answer && <span className="vote-answer">{answer}</span>}
              </button>
            </li>
          );
        })}
      </ul>
    </section>
  );
}

function Results({ view }: { view: PlayerView }) {
  const result = view.result!;
  const wasSpoofer = result.spooferId === view.playerId;
  let line: string;
  if (result.spooferLeft) line = 'No points this round.';
  else if (view.pointsThisRound > 0) line = wasSpoofer ? `You fooled them! +${view.pointsThisRound}` : `You caught them! +${view.pointsThisRound}`;
  else line = wasSpoofer ? 'They caught you. No points this round.' : 'No points this round.';

  return (
    <section className="card">
      <p className={view.pointsThisRound > 0 ? 'points good' : 'points'}>{line}</p>
      <RoundResult result={result} compact />
      <p className="muted center">
        You're {ordinal(view.rank)} with {view.score} points.
      </p>
    </section>
  );
}

function Final({ view }: { view: PlayerView }) {
  return (
    <section className="card">
      <h2 className="center">Game over</h2>
      <p className="points good center">
        You finished {ordinal(view.rank)} with {view.score} points.
      </p>
      <Scoreboard entries={view.scoreboard} highlightId={view.playerId} />
    </section>
  );
}
