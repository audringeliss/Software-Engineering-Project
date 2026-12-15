import { act, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import TurnStatusBar from '../../guesswho.client/src/components/TurnStatusBar';

const start = new Date('2026-01-01T00:00:00Z').getTime();
const deadlineIn = (seconds) => new Date(start + seconds * 1000).toISOString();

describe('TurnStatusBar', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    vi.setSystemTime(start);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('shows a placeholder clock without a deadline', () => {
    render(<TurnStatusBar headline="Bob's turn" detail="Thinking" />);
    expect(screen.getByText("Bob's turn")).toBeInTheDocument();
    expect(screen.getByText('Thinking')).toBeInTheDocument();
    expect(screen.getByRole('timer')).toHaveTextContent('--:--');
  });

  it('counts down, becomes urgent, and expires', () => {
    render(<TurnStatusBar headline="Your turn" deadlineAt={deadlineIn(30)} />);
    const bar = screen.getByRole('region', { name: 'Turn status' });
    expect(screen.getByRole('timer')).toHaveTextContent('00:30');
    expect(bar).not.toHaveClass('turn-status--urgent');

    act(() => vi.advanceTimersByTime(21000));
    expect(screen.getByRole('timer')).toHaveTextContent('00:09');
    expect(bar).toHaveClass('turn-status--urgent');

    act(() => vi.advanceTimersByTime(10000));
    expect(screen.getByRole('timer')).toHaveTextContent('Switching…');
  });

  it('applies the server clock offset and caps the remaining time', () => {
    const { rerender } = render(<TurnStatusBar deadlineAt={deadlineIn(30)} clockOffsetMs={10000} />);
    expect(screen.getByRole('timer')).toHaveTextContent('00:20');

    rerender(<TurnStatusBar deadlineAt={deadlineIn(500)} totalSeconds={60} />);
    expect(screen.getByRole('timer')).toHaveTextContent('01:00');
  });
});
