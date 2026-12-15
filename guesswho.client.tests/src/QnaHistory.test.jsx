import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import QnaHistory from '../../guesswho.client/src/components/QnaHistory';

describe('QnaHistory', () => {
  it('shows empty state when there are no questions', () => {
    render(<QnaHistory qnaHistory={[]} players={[]} myPlayerId="p1" />);
    expect(screen.getByText('Clue Log')).toBeInTheDocument();
    expect(screen.getByText(/no questions asked yet/i)).toBeInTheDocument();
  });

  it('filters questions by mine and asked to me', async () => {
    const user = userEvent.setup();
    render(
      <QnaHistory
        myPlayerId="p1"
        players={[
          { playerId: 'p1', name: 'Alice' },
          { playerId: 'p2', name: 'Bob' },
        ]}
        qnaHistory={[
          {
            question: 'Does it fly?',
            askedByPlayerId: 'p1',
            targetPlayerId: 'p2',
            targetPlayerName: 'Bob',
            answer: 'true',
          },
          {
            question: 'Is it blue?',
            askedByPlayerId: 'p2',
            targetPlayerId: 'p1',
            targetPlayerName: 'Alice',
            answer: 'false',
          },
        ]}
      />
    );

    expect(screen.getByText(/Does it fly\?/i)).toBeInTheDocument();
    expect(screen.getByText(/Is it blue\?/i)).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'My questions' }));
    expect(screen.getByText(/Does it fly\?/i)).toBeInTheDocument();
    expect(screen.queryByText(/Is it blue\?/i)).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Asked to me' }));
    expect(screen.getByText(/Is it blue\?/i)).toBeInTheDocument();
    expect(screen.queryByText(/Does it fly\?/i)).not.toBeInTheDocument();
  });
});