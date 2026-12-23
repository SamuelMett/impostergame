import { useCallback, useEffect, useState } from 'react';
import type { HubConnection } from '@microsoft/signalr';
import { useGameHub } from '../api/useGameHub';
import { sessions } from '../api/storage';
import { ClientEvents, type CreateGameRequest, type HostSession, type HostView, type QuestionSetSummary } from '../api/types';
import { ConnectionBanner } from '../components/ConnectionBanner';
import { Toast } from '../components/Toast';
import { AnswerGrid } from '../components/AnswerGrid';
import { RoundResult } from '../components/RoundResult';
import { Scoreboard } from '../components/Scoreboard';
import { joinUrl, plural } from '../lib/format';
import { terms } from '../lib/terms';
import { Logo } from './HomePage';

/** The teacher's screen. It's meant to be projected, so it never shows who the Spoofer is until the round ends. */
export function HostPage() {
  const [view, setView] = useState<HostView | null>(null);
  const [replaced, setReplaced] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [restoring, setRestoring] = useState(() => sessions.getHost() !== null);
  const clearError = useCallback(() => setError(null), []);

  const { status, invoke, retry } = useGameHub({
    handlers: {
      [ClientEvents.hostState]: (v: HostView) => setView(v),
      [ClientEvents.sessionReplaced]: () => setReplaced(true),
    },
    onConnected: async (connection: HubConnection) => {
      const saved = sessions.getHost();
      if (!saved) return;
      const ok = await connection.invoke<boolean>('RejoinHost', saved.code, saved.hostToken).catch(() => false);
      if (!ok) {
        sessions.clearHost();
        setView(null);
      }
      setRestoring(false);
    },
  });

  const act = (method: string, ...args: unknown[]) => invoke(method, ...args).catch((e: Error) => setError(e.message));

  const create = async (request: CreateGameRequest) => {
    try {
      const session = await invoke<HostSession>('CreateGame', request);
      sessions.setHost(session);
    } catch (e) {
      setError((e as Error).message);
    }
  };

  const newGame = () => {
    sessions.clearHost();
    setView(null);
  };

  if (replaced) {
    return (
      <main className="page center">
        <div className="card">
          <h2>This game is open in another tab</h2>
          <p className="muted">Use the other tab, or reload this one to take the game back.</p>
          <button className="button" onClick={() => window.location.reload()}>
            Take it back here
          </button>
        </div>
      </main>
    );
  }

  return (
    <main className="page host">
      <ConnectionBanner status={status} onRetry={retry} />
      <Toast message={error} onDone={clearError} />
      {view ? (
        <HostGame view={view} act={act} onNewGame={newGame} />
      ) : restoring && status !== 'disconnected' ? (
        <p className="muted center">Loading your game…</p>
      ) : (
        <Setup disabled={status !== 'connected'} onCreate={create} />
      )}
    </main>
  );
}

// ───────────────────────────── Setup ─────────────────────────────

function Setup({ disabled, onCreate }: { disabled: boolean; onCreate: (r: CreateGameRequest) => Promise<void> }) {
  const [sets, setSets] = useState<QuestionSetSummary[] | null>(null);
  const [loadError, setLoadError] = useState(false);
  const [setId, setSetId] = useState('');
  const [rounds, setRounds] = useState(8);
  const [tellUpFront, setTellUpFront] = useState(false);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    fetch('/api/question-sets')
      .then((r) => (r.ok ? r.json() : Promise.reject()))
      .then((data: QuestionSetSummary[]) => {
        setSets(data);
        if (data.length > 0) setSetId(data[0].id);
      })
      .catch(() => setLoadError(true));
  }, []);

  const chosen = sets?.find((s) => s.id === setId);
  const maxRounds = chosen?.pairCount ?? 10;

  const submit = async () => {
    if (!chosen) return;
    setBusy(true);
    await onCreate({ setId: chosen.id, rounds: Math.min(rounds, maxRounds), tellSpooferUpFront: tellUpFront });
    setBusy(false);
  };

  return (
    <div className="setup">
      <header className="setup-header">
        <Logo size={40} />
        <h1>Host a {terms.gameName} game</h1>
      </header>

      <section className="card">
        <h2>1. Pick a topic</h2>
        {loadError && <p className="error-text">Couldn't load topics. Is the server running?</p>}
        {sets === null && !loadError && <p className="muted">Loading topics…</p>}
        {sets?.length === 0 && <p className="muted">No topics found. Add a JSON file to the server's QuestionSets folder.</p>}
        <div className="topic-list" role="radiogroup" aria-label="Topic">
          {sets?.map((s) => (
            <label key={s.id} className={s.id === setId ? 'topic selected' : 'topic'}>
              <input type="radio" name="topic" value={s.id} checked={s.id === setId} onChange={() => setSetId(s.id)} />
              <span className="topic-title">{s.title}</span>
              {s.unit && <span className="topic-unit">{s.unit}</span>}
              {s.description && <span className="topic-desc">{s.description}</span>}
              <span className="topic-count">{plural(s.pairCount, 'question')}</span>
            </label>
          ))}
        </div>
      </section>

      <section className="card">
        <h2>2. Game options</h2>
        <label className="field">
          <span>Rounds</span>
          <input
            type="number"
            min={1}
            max={maxRounds}
            value={Math.min(rounds, maxRounds)}
            onChange={(e) => setRounds(Math.max(1, Math.min(maxRounds, Number(e.target.value) || 1)))}
          />
          <span className="muted">up to {maxRounds} for this topic</span>
        </label>
        <label className="check">
          <input type="checkbox" checked={tellUpFront} onChange={(e) => setTellUpFront(e.target.checked)} />
          <span>
            Tell the {terms.spoofer} who they are before they answer.
            <span className="muted"> Off means they find out when answers go up, which makes bluffing harder.</span>
          </span>
        </label>
      </section>

      <button className="button primary big" disabled={disabled || busy || !chosen} onClick={submit}>
        {busy ? 'Creating…' : 'Create game'}
      </button>
    </div>
  );
}

// ───────────────────────────── Game ─────────────────────────────

interface GameProps {
  view: HostView;
  act: (method: string, ...args: unknown[]) => Promise<unknown>;
  onNewGame: () => void;
}

function HostGame({ view, act, onNewGame }: GameProps) {
  const kick = (id: string, name: string) => {
    if (window.confirm(`Remove ${name} from the game?`)) void act('KickPlayer', id);
  };

  return (
    <div className="host-game">
      <header className="host-bar">
        <div className="brand">
          <Logo size={28} />
          <span>{terms.gameName}</span>
        </div>
        <div className="host-bar-topic">{view.setTitle}</div>
        <div className="host-bar-meta">
          {view.roundNumber > 0 && view.phase !== 'finished' && (
            <span>
              Round {view.roundNumber} of {view.totalRounds}
            </span>
          )}
          <span className="code-chip" title="Join code">
            {view.code}
          </span>
        </div>
      </header>

      {view.phase === 'lobby' && <Lobby view={view} act={act} kick={kick} />}
      {view.phase === 'answering' && <Answering view={view} act={act} kick={kick} />}
      {view.phase === 'reveal' && <Reveal view={view} act={act} />}
      {view.phase === 'voting' && <Voting view={view} act={act} kick={kick} />}
      {view.phase === 'results' && <Results view={view} act={act} />}
      {view.phase === 'finished' && <Finished view={view} onNewGame={onNewGame} />}
    </div>
  );
}

type PhaseProps = Pick<GameProps, 'view' | 'act'> & { kick?: (id: string, name: string) => void };

function Lobby({ view, act, kick }: PhaseProps) {
  const [lan, setLan] = useState<string[]>([]);
  useEffect(() => {
    fetch('/api/server-info')
      .then((r) => r.json())
      .then((d: { lanAddresses: string[] }) => setLan(d.lanAddresses))
      .catch(() => setLan([]));
  }, []);

  const connected = view.players.filter((p) => p.connected).length;
  const needed = Math.max(0, view.minPlayers - connected);

  return (
    <section className="stage lobby">
      <p className="muted">Go to</p>
      <p className="join-url">{joinUrl(window.location, lan)}</p>
      <p className="muted">and enter</p>
      <p className="big-code">{view.code}</p>

      <PlayerChips view={view} kick={kick} />

      <div className="actions">
        <button className="button primary big" disabled={!view.canStartRound} onClick={() => act('StartRound')}>
          Start round 1
        </button>
        {needed > 0 && <p className="muted">Waiting for {plural(needed, 'more player')}.</p>}
      </div>
    </section>
  );
}

function Answering({ view, act, kick }: PhaseProps) {
  const waiting = view.participantCount - view.answeredCount;
  return (
    <section className="stage">
      <h2 className="stage-title">Check your screen and answer the question.</h2>
      <p className="muted">
        One of you got a different question. Nobody knows who yet{view.tellSpooferUpFront ? ', except the ' + terms.spoofer : ''}.
      </p>
      <Progress done={view.answeredCount} total={view.participantCount} label="answered" />
      <PlayerChips view={view} kick={kick} mark="answered" />
      <div className="actions">
        <button className="button primary big" onClick={() => act('RevealAnswers')}>
          {waiting > 0 ? `Reveal answers (${waiting} still typing)` : 'Reveal answers'}
        </button>
      </div>
    </section>
  );
}

function Reveal({ view, act }: PhaseProps) {
  return (
    <section className="stage">
      <span className="label">The question was</span>
      <h2 className="real-question">{view.realQuestion}</h2>
      <AnswerGrid answers={view.answers} />
      <p className="discuss">Which answer doesn't fit? Talk it over, then vote.</p>
      <div className="actions">
        <button className="button primary big" onClick={() => act('StartVoting')}>
          Start voting
        </button>
      </div>
    </section>
  );
}

function Voting({ view, act, kick }: PhaseProps) {
  return (
    <section className="stage">
      <h2 className="stage-title">Vote on your screen: who's the {terms.spoofer}?</h2>
      <span className="label">The question was</span>
      <p className="real-question small">{view.realQuestion}</p>
      <AnswerGrid answers={view.answers} />
      <Progress done={view.votedCount} total={view.participantCount} label="voted" />
      <PlayerChips view={view} kick={kick} mark="voted" />
      <div className="actions">
        <button className="button primary big" onClick={() => act('CloseVoting')}>
          Close voting
        </button>
      </div>
    </section>
  );
}

function Results({ view, act }: PhaseProps) {
  return (
    <section className="stage">
      {view.result && <RoundResult result={view.result} />}
      <h3>Scores</h3>
      <Scoreboard entries={view.scoreboard} limit={5} />
      <div className="actions">
        {view.isLastRound ? (
          <button className="button primary big" onClick={() => act('EndGame')}>
            Show final scores
          </button>
        ) : (
          <>
            <button className="button primary big" disabled={!view.canStartRound} onClick={() => act('StartRound')}>
              Start round {view.roundNumber + 1}
            </button>
            <button className="button subtle" onClick={() => window.confirm('End the game now?') && act('EndGame')}>
              End game early
            </button>
          </>
        )}
        {!view.isLastRound && !view.canStartRound && (
          <p className="muted">You need {view.minPlayers} players connected for the next round.</p>
        )}
      </div>
    </section>
  );
}

function Finished({ view, onNewGame }: Pick<GameProps, 'view' | 'onNewGame'>) {
  const winners = view.scoreboard.filter((e) => e.rank === 1);
  return (
    <section className="stage finished">
      <h2 className="stage-title">Final scores</h2>
      {winners.length > 0 && winners[0].score > 0 && (
        <p className="winner">
          {winners.map((w) => w.name).join(' and ')} {winners.length > 1 ? 'tie' : 'wins'} with {winners[0].score} points!
        </p>
      )}
      <Scoreboard entries={view.scoreboard} />
      <div className="actions">
        <button className="button primary big" onClick={onNewGame}>
          New game
        </button>
      </div>
    </section>
  );
}

function Progress({ done, total, label }: { done: number; total: number; label: string }) {
  const pct = total > 0 ? (done / total) * 100 : 0;
  return (
    <div className="progress" aria-label={`${done} of ${total} ${label}`}>
      <div className="progress-bar" style={{ width: `${pct}%` }} />
      <span>
        {done} of {total} {label}
      </span>
    </div>
  );
}

function PlayerChips({ view, kick, mark }: { view: HostView; kick?: (id: string, name: string) => void; mark?: 'answered' | 'voted' }) {
  if (view.players.length === 0) return <p className="muted">No one has joined yet.</p>;
  return (
    <ul className="chips">
      {view.players.map((p) => {
        const done = mark === 'answered' ? p.hasAnswered : mark === 'voted' ? p.hasVoted : false;
        const waitingForNextRound = mark !== undefined && !p.inRound;
        const classes = ['chip', !p.connected && 'offline', done && 'done', waitingForNextRound && 'waiting'].filter(Boolean).join(' ');
        return (
          <li key={p.id} className={classes} title={!p.connected ? 'Disconnected' : waitingForNextRound ? 'Joins next round' : undefined}>
            {done && <span aria-hidden="true">✓ </span>}
            {p.name}
            {kick && (
              <button className="chip-remove" aria-label={`Remove ${p.name}`} onClick={() => kick(p.id, p.name)}>
                ×
              </button>
            )}
          </li>
        );
      })}
    </ul>
  );
}
