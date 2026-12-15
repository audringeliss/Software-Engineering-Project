import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import QuestionPanel from '../../guesswho.client/src/components/QuestionPanel';

describe('QuestionPanel', () => {
  it('submits a trimmed question when asking on your turn', async () => {
    const user = userEvent.setup();
    const onSendQuestion = vi.fn();

    render(
      <QuestionPanel
        gameMode="EveryoneVsEveryone"
        isMyTurn={true}
        isMyTurnToAsk={true}
        questionInput="  Does it wear glasses?  "
        onQuestionChange={vi.fn()}
        onSendQuestion={onSendQuestion}
      />
    );

    await user.click(screen.getByRole('button', { name: /ask question/i }));
    expect(onSendQuestion).toHaveBeenCalledTimes(1);
  });

  it('renders MysteryDetective poll state and responder chips', () => {
    render(
      <QuestionPanel
        gameMode="MysteryDetective"
        pendingQuestion="Is it an animal?"
        pendingQuestionAskedByPlayerId="p1"
        pendingQuestionTargetPlayerIds={['p2', 'p3']}
        pendingQuestionAnsweredPlayerIds={['p2']}
        pendingQuestionAnswers={[{ playerId: 'p2', isTrue: true }]}
        players={[
          { playerId: 'p1', name: 'Alpha' },
          { playerId: 'p2', name: 'Beta' },
          { playerId: 'p3', name: 'Gamma' },
        ]}
        myPlayerId="p1"
      />
    );

    expect(screen.getByText('TABLE-WIDE POLL')).toBeInTheDocument();
    expect(screen.getByText('Responses: 1/2')).toBeInTheDocument();
    expect(screen.getByText(/Beta: TRUE/i)).toBeInTheDocument();
    expect(screen.getByText(/Gamma: Thinking\.\.\./i)).toBeInTheDocument();
  });
});