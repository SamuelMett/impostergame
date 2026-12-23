// Mirrors server/Spoofed.Server/Game/Views.cs and Hubs/GameHub.cs.

export type GamePhase = 'lobby' | 'answering' | 'reveal' | 'voting' | 'results' | 'finished';

export interface QuestionSetSummary {
  id: string;
  title: string;
  unit: string | null;
  description: string | null;
  pairCount: number;
}

export interface PlayerSummary {
  id: string;
  name: string;
  connected: boolean;
  score: number;
  inRound: boolean;
  hasAnswered: boolean;
  hasVoted: boolean;
}

export interface AnswerView {
  playerId: string;
  name: string;
  text: string;
}

export interface VoteTallyView {
  playerId: string;
  name: string;
  votes: number;
}

export interface VoteOption {
  playerId: string;
  name: string;
}

export interface ScoreEntry {
  rank: number;
  playerId: string;
  name: string;
  score: number;
}

export interface RoundResultView {
  roundNumber: number;
  realQuestion: string;
  spooferQuestion: string;
  answer: string | null;
  explanation: string | null;
  spooferId: string;
  spooferName: string;
  spooferCaught: boolean;
  spooferLeft: boolean;
  tally: VoteTallyView[];
}

export interface HostView {
  code: string;
  setId: string;
  setTitle: string;
  phase: GamePhase;
  roundNumber: number;
  totalRounds: number;
  tellSpooferUpFront: boolean;
  minPlayers: number;
  players: PlayerSummary[];
  participantCount: number;
  answeredCount: number;
  votedCount: number;
  realQuestion: string | null;
  answers: AnswerView[];
  result: RoundResultView | null;
  scoreboard: ScoreEntry[];
  canStartRound: boolean;
  isLastRound: boolean;
}

export interface PlayerView {
  code: string;
  playerId: string;
  name: string;
  setTitle: string;
  phase: GamePhase;
  roundNumber: number;
  totalRounds: number;
  inRound: boolean;
  question: string | null;
  isSpoofer: boolean | null;
  realQuestion: string | null;
  myAnswer: string | null;
  answers: AnswerView[];
  voteOptions: VoteOption[];
  myVoteId: string | null;
  result: RoundResultView | null;
  pointsThisRound: number;
  score: number;
  rank: number;
  scoreboard: ScoreEntry[];
}

export interface HostSession {
  code: string;
  hostToken: string;
}

export interface PlayerSession {
  code: string;
  playerId: string;
  playerToken: string;
}

export interface CreateGameRequest {
  setId: string;
  rounds: number;
  tellSpooferUpFront: boolean;
}

export const ClientEvents = {
  hostState: 'hostState',
  playerState: 'playerState',
  removed: 'removed',
  sessionReplaced: 'sessionReplaced',
} as const;
