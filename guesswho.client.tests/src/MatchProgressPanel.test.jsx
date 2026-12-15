import { act, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import MatchProgressPanel from '../../guesswho.client/src/components/MatchProgressPanel';

const entry = (overrides) => ({
  id: 'p1',
  name: 'Alice',
  score: 0,
  bonus: 0,
  openCount: 5,
  questionsAsked: 0,
  connectionStatus: 'online',
  ...overrides,
});

describe('MatchProgressPanel', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(new Date('2026-01-01T00:00:00Z'));
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('shows scores, badges, team names and connection states', () => {
    render(
      <MatchProgressPanel
        showScores
        totalCards={10}
        questionsAskedCount={3}
        roundNumber={2}
        entries={[
          entry({ isMe: true, isActive: true, score: 1.5, bonus: 1, questionsAsked: 1, teamName: 'Team A' }),
          entry({ id: 'p2', name: 'Bob', isAnswering: true, connectionStatus: 'unstable', score: 'bad' }),
          entry({
            id: 'p3',
            name: 'Cara',
            isGuessedByMe: true,
            isActive: true,
            isWaitingOnAnswer: true,
            connectionStatus: 'mystery',
          }),
        ]}
      />
    );

    expect(screen.getByText('(You)')).toBeInTheDocument();
    expect(screen.getByText('Asking')).toBeInTheDocument();
    expect(screen.getByText('Waiting')).toBeInTheDocument();
    expect(screen.getByText('Answering')).toBeInTheDocument();
    expect(screen.getByText('Guessed ✓')).toBeInTheDocument();
    expect(screen.getByText('Team A')).toBeInTheDocument();
    expect(screen.getByText('1.5')).toBeInTheDocument();
    expect(screen.getByText('+1')).toBeInTheDocument();
    expect(screen.getByText('Reconnecting')).toBeInTheDocument();
    expect(screen.getByText('Offline')).toBeInTheDocument();
    expect(screen.getByText('0/2')).toBeInTheDocument();
    expect(screen.getByRole('meter', { name: 'Bob open cards' })).toHaveAttribute('aria-valuenow', '5');
  });

  it('updates how long ago the room was synced', () => {
    render(<MatchProgressPanel lastSyncAt={Date.now()} />);
    expect(screen.getByRole('status')).toHaveTextContent('Connected · synced just now');

    act(() => vi.advanceTimersByTime(5000));
    expect(screen.getByRole('status')).toHaveTextContent('Connected · synced 5s ago');
  });

  it.each([
    ['online', 'Connected · not synced yet'],
    ['reconnecting', 'Reconnecting…'],
    ['offline', 'Connection lost'],
  ])('describes the %s connection', (myConnection, text) => {
    render(<MatchProgressPanel myConnection={myConnection} />);
    expect(screen.getByRole('status')).toHaveTextContent(text);
  });
});
