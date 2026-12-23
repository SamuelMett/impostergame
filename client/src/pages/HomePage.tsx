import { useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { normalizeJoinCode, JOIN_CODE_LENGTH } from '../lib/format';
import { terms } from '../lib/terms';

export function HomePage() {
  const navigate = useNavigate();
  const [code, setCode] = useState('');

  const join = (e: FormEvent) => {
    e.preventDefault();
    if (code.length === JOIN_CODE_LENGTH) navigate(`/play?code=${code}`);
  };

  return (
    <main className="page home">
      <header className="hero">
        <Logo />
        <h1>{terms.gameName}</h1>
        <p className="tagline">{terms.tagline}</p>
      </header>

      <section className="home-cards">
        <form className="card" onSubmit={join}>
          <h2>Join a game</h2>
          <p className="muted">Type the code on the board.</p>
          <input
            className="code-input"
            aria-label="Join code"
            placeholder="CODE"
            value={code}
            autoFocus
            autoComplete="off"
            spellCheck={false}
            onChange={(e) => setCode(normalizeJoinCode(e.target.value))}
          />
          <button className="button primary" disabled={code.length !== JOIN_CODE_LENGTH}>
            Join
          </button>
        </form>

        <div className="card">
          <h2>Host a game</h2>
          <p className="muted">Pick a topic, put the code on the board and run the rounds.</p>
          <Link className="button" to="/host">
            I'm the teacher
          </Link>
        </div>
      </section>

      <section className="how">
        <h2>How a round works</h2>
        <ol>
          <li>Everyone answers the same review question, except one secret {terms.spoofer} who gets a different one.</li>
          <li>All answers go up on the board next to the real question.</li>
          <li>The class talks it over while the {terms.spoofer} bluffs.</li>
          <li>Everyone votes. Catch the {terms.spoofer} for points, or slip away as the {terms.spoofer} for more.</li>
        </ol>
      </section>
    </main>
  );
}

export function Logo({ size = 56 }: { size?: number }) {
  return (
    <svg className="logo" width={size} height={size} viewBox="0 0 64 64" aria-hidden="true">
      {[0, 1, 2].map((col) =>
        [0, 1].map((row) => (
          <rect
            key={`${col}-${row}`}
            x={10 + col * 16}
            y={14 + row * 24}
            width="12"
            height="12"
            rx="3"
            className={col === 1 && row === 1 ? 'logo-odd' : 'logo-cell'}
          />
        )),
      )}
    </svg>
  );
}
