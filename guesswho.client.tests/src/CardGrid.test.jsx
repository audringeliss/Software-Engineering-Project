import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import CardGrid from '../../guesswho.client/src/components/CardGrid';

const sampleCards = [
  { id: '1', name: 'Alex', imageUrl: 'https://example.com/alex.png', isFlipped: false },
  { id: '2', name: 'Sam', imageUrl: 'https://example.com/sam.png', isFlipped: false },
  { id: '3', name: 'Jordan', imageUrl: '', isFlipped: true },
  { id: '4', name: 'Taylor', imageUrl: 'https://example.com/taylor.png', isFlipped: false },
];

describe('CardGrid', () => {
  it('renders empty state when cards array is empty', () => {
    render(<CardGrid cards={[]} />);
    expect(screen.getByText('No cards to display')).toBeInTheDocument();
  });

  it('displays open count, highlights secret card, and toggles on click or Enter', async () => {
    const user = userEvent.setup();
    const onToggleCard = vi.fn();

    render(
      <CardGrid
        cards={sampleCards}
        selectedCategory="people"
        secretCardId="2"
        onToggleCard={onToggleCard}
      />
    );

    expect(screen.getByText('Category: people')).toBeInTheDocument();
    expect(screen.getByText('3 / 4 open')).toBeInTheDocument();
    expect(screen.getByText('Secret Card')).toBeInTheDocument();

    const alexCard = screen.getByRole('button', { name: /alex/i });
    await user.click(alexCard);
    expect(onToggleCard).toHaveBeenCalledWith('1');

    alexCard.focus();
    await user.keyboard('{Enter}');
    expect(onToggleCard).toHaveBeenCalledTimes(2);
  });

  it('updates active column button state when clicked', async () => {
    const user = userEvent.setup();
    render(<CardGrid cards={sampleCards} initialColumns={4} />);

    const colsBtn = screen.getByRole('button', { name: '3' });
    await user.click(colsBtn);
    expect(colsBtn).toHaveAttribute('aria-pressed', 'true');
  });
});