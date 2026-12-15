import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import GuessModal from '../../guesswho.client/src/components/GuessModal';

const cards = [
  { id: '1', name: 'Lion', imageUrl: 'lion.png' },
  { id: '2', name: 'Tiger', image: 'tiger.png' },
];

describe('GuessModal', () => {
  it('requires a selection before submitting the guess', async () => {
    const user = userEvent.setup();
    const onGuessSubmit = vi.fn();
    render(
      <GuessModal opponentCards={cards} targetOpponentName="Bob" onGuessSubmit={onGuessSubmit} onClose={vi.fn()} />
    );

    expect(screen.getByText("Guess Bob's Secret Card")).toBeInTheDocument();
    const confirm = screen.getByRole('button', { name: 'Confirm Guess' });
    expect(confirm).toBeDisabled();

    await user.click(screen.getByText('Tiger'));
    await user.click(confirm);
    expect(onGuessSubmit).toHaveBeenCalledWith(cards[1]);
  });

  it('uses the generic title and can be cancelled', async () => {
    const user = userEvent.setup();
    const onClose = vi.fn();
    render(<GuessModal opponentCards={cards} onGuessSubmit={vi.fn()} onClose={onClose} />);

    expect(screen.getByText('Make Your Final Guess')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(onClose).toHaveBeenCalledTimes(1);
  });
});
