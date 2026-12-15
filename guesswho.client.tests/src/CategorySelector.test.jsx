import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import CategorySelector from '../../guesswho.client/src/components/CategorySelector';

const players = [
  { playerId: 'p1', name: 'Alice', role: 'creator' },
  { playerId: 'p2', name: 'Bob', role: 'joiner' },
  { PlayerId: 'p3', Name: 'Cara', Role: 'joiner2' },
];
const deck = (count) => Array.from({ length: count }, (_, i) => ({
  id: `${i}`,
  name: `Card ${i}`,
  imageUrl: i ? `${i}.png` : '',
}));
const respondWith = (cards, ok = true) => fetch.mockResolvedValue({
  ok,
  status: ok ? 200 : 500,
  json: async () => cards,
});

describe('CategorySelector', () => {
  beforeEach(() => {
    vi.stubGlobal('fetch', vi.fn());
    respondWith(deck(3));
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('previews a small deck and suggests it without a board size', async () => {
    const user = userEvent.setup();
    const onProposeCategory = vi.fn();
    render(
      <CategorySelector categories={['animals', 'girly-pop']} joinerName="Bob" onProposeCategory={onProposeCategory} />
    );
    expect(screen.getByText('GIRLY-POP')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /animals/i }));
    await user.click(await screen.findByRole('button', { name: 'Suggest Animals (3 cards)' }));

    expect(fetch).toHaveBeenCalledWith('/api/cards?category=animals');
    expect(onProposeCategory).toHaveBeenCalledWith('animals', null);
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('lets the player pick a board size for large decks', async () => {
    const user = userEvent.setup();
    const onProposeCategory = vi.fn();
    respondWith(deck(32));
    render(
      <CategorySelector
        categories={[{ id: 'food', name: 'food', cardCount: 32 }]}
        onProposeCategory={onProposeCategory}
      />
    );

    await user.click(screen.getByRole('button', { name: /food/i }));
    const sizes = await screen.findByRole('group', { name: 'Board size' });
    expect(Array.from(sizes.children, (button) => button.textContent)).toEqual(['20', '25', '30', '32']);
    await screen.findByText('Card 1');
    await user.click(screen.getByRole('button', { name: '30' }));
    await user.click(screen.getByRole('button', { name: 'Suggest Food (30 cards)' }));
    expect(onProposeCategory).toHaveBeenCalledWith('food', 30);
  });

  it('closes the preview with Escape, the close button and the backdrop', async () => {
    const user = userEvent.setup();
    render(<CategorySelector categories={['animals']} />);
    const open = () => user.click(screen.getByRole('button', { name: /animals/i }));

    await open();
    expect(document.body.style.overflow).toBe('hidden');
    await user.keyboard('{Escape}');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(document.body.style.overflow).toBe('');

    await open();
    await user.click(screen.getByRole('button', { name: 'Close category preview' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();

    await open();
    await user.click(screen.getByRole('dialog'));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it.each([
    [{ bad: true }, true, 'Could not load the cards for this category.'],
    [[], false, 'Could not load the cards for this category.'],
    [[], true, 'This category has no cards to preview.'],
  ])('handles unusable deck response %o (ok: %s)', async (body, ok, text) => {
    const user = userEvent.setup();
    respondWith(body, ok);
    render(<CategorySelector categories={['animals']} />);
    await user.click(screen.getByRole('button', { name: /animals/i }));
    expect(await screen.findByText(text)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /suggest animals/i })).toBeDisabled();
  });

  it('changes the number of categories per row', async () => {
    const user = userEvent.setup();
    const { rerender } = render(<CategorySelector categories={['a', 'b', 'c', 'd', 'e', 'f']} />);
    expect(screen.getByRole('button', { name: '3' })).toHaveAttribute('aria-pressed', 'true');
    await user.click(screen.getByRole('button', { name: '6' }));
    expect(screen.getByRole('button', { name: '6' })).toHaveAttribute('aria-pressed', 'true');

    rerender(<CategorySelector categories={['a', 'b', 'c', 'd', 'e', 'f', 'g']} />);
    expect(screen.getByRole('button', { name: '3' })).toHaveAttribute('aria-pressed', 'true');
  });

  it.each([
    ['comics', 'Heroes & villains'],
    ['disney', 'Magical characters'],
    ['pokémon', 'Monsters & creatures'],
    ['countries', 'Countries around the world'],
    ['universe', 'Cosmic themed objects'],
    ['something else', 'Custom card deck'],
  ])('describes the %s category', (category, description) => {
    render(<CategorySelector categories={[category]} />);
    expect(screen.getByText(description)).toBeInTheDocument();
  });

  it('accepts a proposal and waits for the remaining players', async () => {
    const user = userEvent.setup();
    const onRespondCategory = vi.fn().mockResolvedValue();
    render(
      <CategorySelector
        categories={['animals']}
        proposedCategory="animals"
        proposedBoardSize={25}
        proposedCategoryByPlayerId="p1"
        players={players}
        playerId="p2"
        onRespondCategory={onRespondCategory}
      />
    );
    expect(screen.getByText('ACTION REQUIRED • REVIEW DECK')).toBeInTheDocument();
    expect(screen.getByTestId('category-acceptance-counter')).toHaveTextContent('0 / 2 accepted');

    const accept = screen.getByRole('button', { name: 'Accept Category' });
    await waitFor(() => expect(accept).toBeEnabled());
    await user.click(accept);

    expect(onRespondCategory).toHaveBeenCalledWith(true);
    expect(screen.getByText('ACCEPTED • WAITING FOR OTHER PLAYERS')).toBeInTheDocument();
    expect(screen.getByTestId('category-acceptance-counter')).toHaveTextContent('1 / 2 accepted');
  });

  it('declines a proposal and reverts a failed acceptance', async () => {
    const user = userEvent.setup();
    vi.spyOn(console, 'error').mockImplementation(() => {});
    const onRespondCategory = vi.fn().mockRejectedValueOnce(new Error('offline')).mockResolvedValue();
    render(
      <CategorySelector
        proposedCategory="animals"
        proposedCategoryByRole="creator"
        creatorName="Alice"
        myRole="joiner"
        playerId="p2"
        onRespondCategory={onRespondCategory}
      />
    );
    expect(screen.getByText('Alice')).toBeInTheDocument();
    const accept = screen.getByRole('button', { name: 'Accept Category' });
    await waitFor(() => expect(accept).toBeEnabled());

    await user.click(accept);
    expect(await screen.findByText('ACTION REQUIRED • REVIEW DECK')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Decline' }));
    expect(onRespondCategory).toHaveBeenLastCalledWith(false);
  });

  it('lets the proposer withdraw and lists who accepted', async () => {
    const user = userEvent.setup();
    const onCancelProposal = vi.fn();
    const onRespondCategory = vi.fn();
    const props = {
      proposedCategory: 'animals',
      proposedCategoryByPlayerId: 'p1',
      categoryAcceptedPlayerIds: ['p1', 'p2'],
      players,
      playerId: 'p1',
      onRespondCategory,
    };
    const { rerender } = render(<CategorySelector {...props} onCancelProposal={onCancelProposal} />);
    expect(screen.getByText('WAITING FOR OTHER PLAYERS')).toBeInTheDocument();
    expect(screen.getByText('Bob.')).toBeInTheDocument();
    expect(screen.getByText('Cara.')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /withdraw/i }));
    expect(onCancelProposal).toHaveBeenCalledTimes(1);

    rerender(<CategorySelector {...props} />);
    await user.click(screen.getByRole('button', { name: /withdraw/i }));
    expect(onRespondCategory).toHaveBeenCalledWith(false);
  });
});
