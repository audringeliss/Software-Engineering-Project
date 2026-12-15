import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { CategoryGridSelector } from '../../guesswho.client/src/components/CategoryGridSelector';

const renderCard = (category) => <span key={category}>{category}</span>;
const categoriesOf = (count) => Array.from({ length: count }, (_, i) => `category-${i}`);
const optionLabels = () => screen.getAllByRole('button').map((button) => button.textContent);

describe('CategoryGridSelector', () => {
  it('offers only column counts that divide the categories evenly', async () => {
    const user = userEvent.setup();
    render(<CategoryGridSelector categories={categoriesOf(12)} renderCategoryCard={renderCard} />);

    expect(optionLabels()).toEqual(['2', '3', '4', '6']);
    expect(screen.getByRole('button', { name: '4' })).toHaveAttribute('aria-pressed', 'true');

    await user.click(screen.getByRole('button', { name: '6' }));
    expect(screen.getByRole('button', { name: '6' })).toHaveAttribute('aria-pressed', 'true');
  });

  it('falls back to a valid column count when the categories change', () => {
    const { rerender } = render(
      <CategoryGridSelector categories={categoriesOf(12)} renderCategoryCard={renderCard} />
    );

    rerender(<CategoryGridSelector categories={categoriesOf(9)} renderCategoryCard={renderCard} />);
    expect(screen.getByRole('button', { name: '3' })).toHaveAttribute('aria-pressed', 'true');

    rerender(<CategoryGridSelector categories={categoriesOf(7)} renderCategoryCard={renderCard} />);
    expect(optionLabels()).toEqual(['2', '3', '4']);

    rerender(<CategoryGridSelector categories={categoriesOf(1)} renderCategoryCard={renderCard} />);
    expect(screen.getByRole('button', { name: '1' })).toHaveAttribute('aria-pressed', 'true');
  });
});
