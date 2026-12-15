import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import SecretCardSelector from '../../guesswho.client/src/components/SecretCardSelector';

const cards = [
  { id: '1', name: 'Lion', imageUrl: 'lion.png' },
  { Id: '7', Name: 'Tiger' },
  'Bear',
];

describe('SecretCardSelector', () => {
  it('selects, clears and confirms a card', async () => {
    const user = userEvent.setup();
    const onSelectCard = vi.fn();
    const onConfirmSecretCard = vi.fn();
    render(
      <SecretCardSelector
        cards={cards}
        opponentName="Bob"
        onSelectCard={onSelectCard}
        onConfirmSecretCard={onConfirmSecretCard}
      />
    );
    expect(screen.getByText('Pick who or what Bob has to guess')).toBeInTheDocument();
    expect(screen.getByText(/no card selected yet/i)).toBeInTheDocument();

    await user.click(screen.getByRole('option', { name: /tiger/i }));
    expect(screen.getByRole('option', { name: /tiger/i })).toHaveAttribute('aria-selected', 'true');
    await user.click(screen.getByRole('button', { name: 'Clear Selection' }));
    expect(onSelectCard).toHaveBeenLastCalledWith(null);

    await user.click(screen.getByRole('option', { name: /lion/i }));
    await user.click(screen.getByRole('button', { name: 'Lock In Secret Card' }));
    expect(onConfirmSecretCard).toHaveBeenCalledWith(expect.objectContaining({ id: '1', name: 'Lion' }));
  });

  it('filters cards and recovers from an empty result', async () => {
    const user = userEvent.setup();
    render(<SecretCardSelector cards={cards} isTeamMode teamLabel="Team A" opponentName="Bob" />);
    expect(screen.getByText('Team A • CHOOSE YOUR SECRET CARD')).toBeInTheDocument();
    const search = screen.getByRole('searchbox');

    await user.type(search, 'bea');
    expect(screen.getAllByRole('option')).toHaveLength(1);
    expect(screen.getByText('1 of 3')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Clear search filter' }));
    expect(screen.getAllByRole('option')).toHaveLength(3);

    await user.type(search, 'zebra');
    await user.click(screen.getByRole('button', { name: 'Show All 3 Cards' }));
    expect(screen.getAllByRole('option')).toHaveLength(3);
  });

  it('shows the locked view and allows changing the card', async () => {
    const user = userEvent.setup();
    const onChangeSecretCard = vi.fn();
    render(
      <SecretCardSelector
        cards={cards}
        selectedCardId="1"
        isLockedIn
        opponentName="Bob"
        onChangeSecretCard={onChangeSecretCard}
      />
    );
    expect(screen.getByText('Your Secret Card: Lion')).toBeInTheDocument();
    expect(screen.getByText(/waiting for bob to finish/i)).toBeInTheDocument();
    const image = screen.getByAltText('Lion');
    fireEvent.error(image);
    expect(image).not.toBeVisible();

    await user.click(screen.getByRole('button', { name: 'Change Secret Card' }));
    expect(onChangeSecretCard).toHaveBeenCalledTimes(1);
  });

  it('shows the teammate card in the locked team view', () => {
    const props = { cards, selectedCardId: '7', isLockedIn: true, isTeamMode: true, teamLabel: 'Team A' };
    const { rerender } = render(
      <SecretCardSelector {...props} teammateName="Cara" teammateCard={{ name: 'Wolf' }} />
    );
    expect(screen.getByText('Team A • SECRET CARD LOCKED IN')).toBeInTheDocument();
    expect(screen.getByText('Wolf')).toBeInTheDocument();
    expect(screen.getByText(/only cara can see this pick/i)).toBeInTheDocument();

    rerender(<SecretCardSelector {...props} teammateCard="Fox" />);
    expect(screen.getByText('Fox')).toBeInTheDocument();
    expect(screen.getByText(/only your teammate can see this pick/i)).toBeInTheDocument();
  });

  it('tolerates invalid card data', () => {
    render(<SecretCardSelector cards={null} />);
    expect(screen.getByText('0 cards')).toBeInTheDocument();
  });
});
