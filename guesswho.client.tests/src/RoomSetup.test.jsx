import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import RoomSetup from '../../guesswho.client/src/components/RoomSetup';

describe('RoomSetup', () => {
  it('confirms the chosen player count and mode', async () => {
    const user = userEvent.setup();
    const onConfirmSetup = vi.fn();
    render(<RoomSetup hostName="alice" onConfirmSetup={onConfirmSetup} />);
    expect(screen.getByText('Guess 1 secret card to win')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /3 players/i }));
    expect(screen.getByText('Guess 2 secret cards to win')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: /interrogate the whole table/i }));
    expect(screen.getByText('Poll all rivals • 2 targets each')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Open 3-Player Mystery Detective Room' }));
    expect(onConfirmSetup).toHaveBeenCalledWith({ playersCount: 3, gameMode: 'MysteryDetective' });
  });

  it('forces four players in team mode', async () => {
    const user = userEvent.setup();
    const onConfirmSetup = vi.fn();
    render(<RoomSetup hostName="alice" onConfirmSetup={onConfirmSetup} />);

    await user.click(screen.getByRole('button', { name: /pair up with a teammate/i }));
    expect(screen.getByRole('button', { name: /2 players/i })).toBeDisabled();
    expect(screen.getByText('alice • Team A')).toBeInTheDocument();
    expect(screen.getByText('Open Seat 2 • Team B')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Open 4-Player Team Guess Who Room' }));
    expect(onConfirmSetup).toHaveBeenCalledWith({ playersCount: 4, gameMode: 'TeamGuessWho' });
  });

  it('picks a different mode at random and goes back', async () => {
    const user = userEvent.setup();
    const onBack = vi.fn();
    vi.spyOn(Math, 'random').mockReturnValue(0);
    render(<RoomSetup onBack={onBack} />);

    await user.click(screen.getByRole('button', { name: /random mode/i }));
    expect(screen.getByRole('button', { name: 'Open 2-Player Mystery Detective Room' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: /← back/i }));
    expect(onBack).toHaveBeenCalledTimes(1);
  });

  it('normalizes invalid initial values and locks while submitting', () => {
    const { unmount } = render(<RoomSetup initialPlayersCount={9} initialGameMode="Unknown" />);
    expect(screen.getByRole('button', { name: 'Open 2-Player Everyone vs. Everyone Room' })).toBeEnabled();
    unmount();

    render(<RoomSetup initialGameMode="TeamGuessWho" isSubmitting />);
    expect(screen.getByRole('button', { name: 'Opening Room...' })).toBeInTheDocument();
    screen.getAllByRole('button').forEach((button) => expect(button).toBeDisabled());
  });
});
