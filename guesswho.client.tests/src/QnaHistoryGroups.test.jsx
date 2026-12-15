import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import QnaHistory from '../../guesswho.client/src/components/QnaHistory';

const players = [
  { playerId: 'p1', name: 'Alice', role: 'creator' },
  { playerId: 'p2', name: 'Bob', role: 'joiner' },
  { PlayerId: 'p3', Name: 'Cara', Role: 'joiner2' },
];

describe('QnaHistory grouping', () => {
  it('groups detective answers into polls and starts a new poll for repeated targets', () => {
    const ask = (targetPlayerId, answer) => ({
      question: 'Is it big?',
      askedByPlayerId: 'p1',
      targetPlayerId,
      answer,
    });
    render(
      <QnaHistory
        gameMode="MysteryDetective"
        myPlayerId="p1"
        players={players}
        qnaHistory={[ask('p2', 'yes'), ask('p3', 'false'), ask('p2', 'false')]}
      />
    );
    expect(screen.getByText(/2 questions logged/)).toBeInTheDocument();
    expect(screen.getByText('Table Poll (2)')).toBeInTheDocument();
    const items = screen.getAllByRole('listitem');
    expect(items[0]).toHaveTextContent('#2');
    expect(items[0]).toHaveTextContent('Bob: No');
    expect(items[1]).toHaveTextContent('Bob: Yes');
    expect(items[1]).toHaveTextContent('Cara: No');
  });

  it('resolves players by role and reads the history fallback prop', () => {
    render(
      <QnaHistory
        myPlayerId="p1"
        players={players}
        history={[
          { Question: 'Old one?', AskedByRole: 'creator', TargetPlayerId: 'p2', Answer: 'True' },
          { Question: 'For me?', AskedByRole: 'joiner', TargetPlayerId: 'p1', Answer: 'False' },
          { Question: 'Unknown?', Answer: 'False' },
        ]}
      />
    );
    const items = screen.getAllByRole('listitem');
    expect(items[2]).toHaveTextContent('You → Bob');
    expect(items[1]).toHaveTextContent('Bob → you');
    expect(items[0]).toHaveTextContent('Player');
    expect(items[0]).toHaveTextContent('Latest');
  });

  it('shows empty filter and detective empty messages', async () => {
    const user = userEvent.setup();
    const { rerender } = render(
      <QnaHistory
        myPlayerId="p9"
        qnaHistory={[{ question: 'Q?', askedByPlayerId: 'p1', targetPlayerId: 'p2', answer: 'true' }]}
      />
    );
    await user.click(screen.getByRole('button', { name: 'My questions' }));
    expect(screen.getByText("You haven't asked any questions yet.")).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Asked to me' }));
    expect(screen.getByText('Nobody has asked you a question yet.')).toBeInTheDocument();

    rerender(<QnaHistory gameMode="MysteryDetective" />);
    expect(screen.getByText(/polls all unguessed opponents at once/i)).toBeInTheDocument();
  });
});
