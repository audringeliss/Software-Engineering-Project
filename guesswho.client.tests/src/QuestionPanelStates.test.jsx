import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import QuestionPanel from '../../guesswho.client/src/components/QuestionPanel';

const players = [
  { playerId: 'p1', name: 'Alice', role: 'creator', teamKey: 'teamA' },
  { playerId: 'p2', name: 'Bob', role: 'joiner', teamKey: 'teamB' },
  { PlayerId: 'p3', Name: 'Cara', Role: 'joiner2', TeamKey: 'a' },
  { playerId: 'p4', name: 'Dan', role: 'joiner3', teamKey: 'b' },
];
const noneGuessed = [];

describe('QuestionPanel states', () => {
  it('asks the selected opponent when uncontrolled', async () => {
    const user = userEvent.setup();
    const onAskQuestion = vi.fn();
    const onOpenGuessModal = vi.fn();
    render(
      <QuestionPanel
        isMyTurn
        players={players}
        myPlayerId="p1"
        guessedTargetPlayerIds={noneGuessed}
        onAskQuestion={onAskQuestion}
        onOpenGuessModal={onOpenGuessModal}
      />
    );

    await user.selectOptions(screen.getByRole('combobox'), 'p3');
    await user.type(screen.getByRole('textbox'), ' Is it big? ');
    await user.click(screen.getByRole('button', { name: 'Ask Question' }));
    expect(onAskQuestion).toHaveBeenCalledWith({ questionText: 'Is it big?', targetPlayerId: 'p3' });
    expect(screen.getByRole('textbox')).toHaveValue('');

    await user.click(screen.getByRole('button', { name: 'Make Final Guess' }));
    expect(onOpenGuessModal).toHaveBeenCalledTimes(1);
  });

  it('excludes teammates from the question targets', () => {
    render(<QuestionPanel gameMode="TeamGuessWho" isMyTurn players={players} myPlayerId="p1" />);
    expect(screen.getAllByRole('option').map((option) => option.textContent)).toEqual(['Bob', 'Dan']);
  });

  it('polls only unguessed rivals in detective mode', async () => {
    const user = userEvent.setup();
    const onAskQuestion = vi.fn();
    render(
      <QuestionPanel
        gameMode="MysteryDetective"
        isMyTurn
        players={players}
        myPlayerId="p1"
        guessedTargetPlayerIds={['p2', 'p3']}
        onAskQuestion={onAskQuestion}
        onOpenGuessModal={vi.fn()}
      />
    );
    expect(screen.getByText('Polls 1 opponent at once')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /\+1 bonus/i })).toBeInTheDocument();
    await user.type(screen.getByRole('textbox'), 'Is it red?{Enter}');
    expect(onAskQuestion).toHaveBeenCalledWith({ questionText: 'Is it red?', targetPlayerId: null });
  });

  it('shows the targeted opponent name', () => {
    render(<QuestionPanel isMyTurnToAsk targetOpponentName="Bob" />);
    expect(screen.getByText('Asking Bob')).toBeInTheDocument();
    expect(screen.getByPlaceholderText('Ask Bob a Yes/No question...')).toBeInTheDocument();
  });

  it('reports when every rival has been guessed', () => {
    render(
      <QuestionPanel
        gameMode="MysteryDetective"
        isMyTurn
        players={players}
        myPlayerId="p1"
        guessedTargetPlayerIds={['p2', 'p3', 'p4']}
      />
    );
    expect(screen.getByText('ALL TARGETS GUESSED')).toBeInTheDocument();
  });

  it('lets the targeted player answer inline', async () => {
    const user = userEvent.setup();
    const onAnswerQuestion = vi.fn();
    render(
      <QuestionPanel
        pendingQuestion="Is it big?"
        pendingQuestionAskedByPlayerId="p1"
        pendingQuestionTargetPlayerId="p2"
        players={players}
        myPlayerId="P2"
        myTargetCard={{ Name: 'Lion' }}
        hideInlineAnswerButtons={false}
        onAnswerQuestion={onAnswerQuestion}
      />
    );
    expect(screen.getByText('Alice')).toBeInTheDocument();
    expect(screen.getByText('Lion')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'True (Yes)' }));
    await user.click(screen.getByRole('button', { name: 'False (No)' }));
    expect(onAnswerQuestion.mock.calls).toEqual([[true], [false]]);
  });

  it.each([
    [{ myPlayerId: 'p2', myRole: 'joiner' }, 'Answer the pop-up prompt for your secret card...'],
    [
      { myPlayerId: 'p2', myRole: 'joiner', pendingQuestionAnsweredPlayerIds: ['p2'] },
      'Your answer is locked in. Waiting for remaining players...',
    ],
    [{ myPlayerId: 'p1', myRole: 'creator' }, 'Waiting for Bob to answer...'],
    [
      { myPlayerId: 'p1', myRole: 'creator', gameMode: 'MysteryDetective' },
      'Waiting for 1 player(s) to respond...',
    ],
  ])('describes the pending question for %o', (props, text) => {
    render(
      <QuestionPanel
        pendingQuestion="Is it big?"
        pendingQuestionAskedByRole="creator"
        pendingQuestionTargetPlayerId="p2"
        players={players}
        {...props}
      />
    );
    expect(screen.getByText(text)).toBeInTheDocument();
  });

  it('describes whose turn it is while waiting', () => {
    const withTurn = (id) => players.map((p) => ({ ...p, isCurrentTurn: (p.playerId ?? p.PlayerId) === id }));
    const { rerender } = render(<QuestionPanel players={withTurn('p2')} myPlayerId="p1" />);
    expect(screen.getByText('Bob')).toBeInTheDocument();
    rerender(<QuestionPanel players={withTurn('p1')} myPlayerId="p1" />);
    expect(screen.getByText('Waiting for your turn state to update...')).toBeInTheDocument();
  });
});
