import { act, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it, vi } from 'vitest';
import CardGrid from '../../guesswho.client/src/components/CardGrid';

const cards = Array.from({ length: 8 }, (_, i) => ({ id: i + 1, Name: `Card ${i + 1}` }));
const originalMatchMedia = window.matchMedia;

describe('CardGrid behaviour', () => {
  afterEach(() => {
    window.matchMedia = originalMatchMedia;
  });

  it('is read-only when toggling is disabled', async () => {
    const user = userEvent.setup();
    const onToggleCard = vi.fn();
    render(
      <CardGrid
        cards={cards}
        canToggleCards={false}
        showColumnSwitcher={false}
        openCardsCount={6}
        onToggleCard={onToggleCard}
      />
    );

    expect(screen.getByText('Deck Preview')).toBeInTheDocument();
    expect(screen.getByText('6 / 8 open')).toBeInTheDocument();
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
    await user.click(screen.getByRole('heading', { name: 'Card 1' }));
    expect(onToggleCard).not.toHaveBeenCalled();
  });

  it('marks eliminated cards and toggles with the space key', async () => {
    const user = userEvent.setup();
    const onToggleCard = vi.fn();
    render(<CardGrid cards={cards} eliminatedCards={[2]} onToggleCard={onToggleCard} />);

    expect(screen.getByText('7 / 8 open')).toBeInTheDocument();
    const eliminated = screen.getByRole('button', { name: /card 2/i });
    expect(eliminated).toHaveAttribute('aria-pressed', 'true');
    eliminated.focus();
    await user.keyboard(' ');
    expect(onToggleCard).toHaveBeenCalledWith('2');
    await user.keyboard('x');
    expect(onToggleCard).toHaveBeenCalledTimes(1);
  });

  it('adapts the column options when the viewport changes', () => {
    let narrow = false;
    const listeners = new Set();
    window.matchMedia = (query) => ({
      matches: query === 'all' || (narrow && query === '(max-width: 480px)'),
      addEventListener: (_, listener) => listeners.add(listener),
      removeEventListener: (_, listener) => listeners.delete(listener),
    });
    const { unmount } = render(<CardGrid cards={cards} />);
    const columns = () => Array.from(screen.getByRole('group').children, (button) => button.textContent);
    expect(columns()).toEqual(['3', '4', '5', '6']);

    narrow = true;
    act(() => listeners.forEach((listener) => listener()));
    expect(columns()).toEqual(['2', '3']);

    unmount();
    expect(listeners.size).toBe(0);
  });
});
