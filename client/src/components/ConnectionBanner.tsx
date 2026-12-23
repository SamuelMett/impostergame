import type { ConnectionStatus } from '../api/useGameHub';

export function ConnectionBanner({ status, onRetry }: { status: ConnectionStatus; onRetry: () => void }) {
  if (status === 'connected') return null;
  if (status === 'disconnected') {
    return (
      <div className="banner banner-danger" role="alert">
        Lost connection to the game server.{' '}
        <button className="link-button" onClick={onRetry}>
          Try again
        </button>
      </div>
    );
  }
  return (
    <div className="banner banner-warning" role="status">
      {status === 'connecting' ? 'Connecting…' : 'Reconnecting…'}
    </div>
  );
}
