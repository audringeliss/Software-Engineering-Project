import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import GameStatus from '../../guesswho.client/src/components/GameStatus';

const ready = { selectedCategory: 'animals', hasSelectedTarget: true, bothTargetsSelected: true };

describe('GameStatus', () => {
  it('lets the player choose a category', async () => {
    const user = userEvent.setup();
    const onSelectCategory = vi.fn();
    render(<GameStatus onSelectCategory={onSelectCategory} />);

    await user.click(screen.getByRole('button', { name: 'Animals' }));
    await user.click(screen.getByRole('button', { name: 'People' }));

    expect(onSelectCategory.mock.calls).toEqual([['animals'], ['people']]);
  });

  it.each([
    [{ selectedCategory: 'animals', isLoadingCards: true }, 'Loading cards'],
    [{ selectedCategory: 'animals' }, 'Choose Your Secret Character'],
    [{ selectedCategory: 'animals', hasSelectedTarget: true }, 'Character Selected!'],
    [{ ...ready, myPlayerId: 'P1', currentTurnPlayerId: 'p1' }, 'Your Turn!'],
    [{ ...ready, myPlayerId: 'p1', currentTurnPlayerId: 'p2', currentTurnName: 'Bob' }, "Bob's Turn"],
    [{ ...ready, myRole: 'creator', currentTurnRole: 'creator' }, 'Your Turn!'],
    [{ ...ready, myRole: 'creator', currentTurnRole: 'joiner' }, "Opponent's Turn"],
  ])('shows the right heading for %o', (props, heading) => {
    render(<GameStatus {...props} />);
    expect(screen.getByRole('heading', { name: heading })).toBeInTheDocument();
  });
});
