import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import StatisticsPanel from '../../guesswho.client/src/components/StatisticsPanel';

describe('StatisticsPanel', () => {
  it('renders the statistics and only the top five categories', () => {
    render(
      <StatisticsPanel
        playerName="alice"
        onClose={vi.fn()}
        stats={{
          gamesPlayed: 4,
          wins: 3,
          losses: 1,
          winRate: 0.75,
          averageQuestionsPerWin: 2.25,
          score: 4.5,
          mostPlayedCategories: ['a', 'b', 'c', 'd', 'e', 'f'].map((category, i) => ({
            category,
            gamesPlayed: i + 1,
          })),
        }}
      />
    );

    expect(screen.getByText('3 wins · 1 losses')).toBeInTheDocument();
    expect(screen.getByText('75%')).toBeInTheDocument();
    expect(screen.getByRole('progressbar', { name: 'Win rate' })).toHaveAttribute('aria-valuenow', '75');
    expect(screen.getByText('4.5')).toBeInTheDocument();
    expect(screen.getByText('1 game')).toBeInTheDocument();
    expect(screen.getAllByRole('listitem')).toHaveLength(5);
  });

  it('shows empty, loading and error states', () => {
    const { rerender } = render(<StatisticsPanel playerName="alice" isLoading onClose={vi.fn()} />);
    expect(screen.getByRole('status')).toHaveTextContent('Loading your statistics');
    expect(screen.getByText('Your categories will appear here.')).toBeInTheDocument();

    rerender(<StatisticsPanel playerName="alice" error="Boom" stats={{}} onClose={vi.fn()} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Boom');
    expect(screen.getByText('0%')).toBeInTheDocument();
    expect(screen.getByText(/play a match to discover/i)).toBeInTheDocument();
  });

  it('closes with the button, Escape and the backdrop but not the panel', async () => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    render(<StatisticsPanel playerName="alice" onClose={onClose} />);
    const close = screen.getByRole('button', { name: 'Close statistics' });
    expect(close).toHaveFocus();

    await user.click(close);
    expect(onClose).toHaveBeenCalledTimes(1);
    await user.keyboard('a{Escape}');
    expect(onClose).toHaveBeenCalledTimes(2);
    fireEvent.mouseDown(screen.getByText('Your results at a glance.'));
    expect(onClose).toHaveBeenCalledTimes(2);
    fireEvent.mouseDown(screen.getByRole('dialog'));
    expect(onClose).toHaveBeenCalledTimes(3);
  });
});
