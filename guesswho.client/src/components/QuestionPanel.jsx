import { useEffect, useMemo, useState } from "react";

export default function QuestionPanel({
  gameMode = "EveryoneVsEveryone",
  isMyTurn,
  pendingQuestion,
  pendingQuestionAskedByPlayerId,
  pendingQuestionAskedByRole,
  pendingQuestionTargetPlayerId,
  pendingQuestionTargetPlayerIds = [],
  pendingQuestionAnsweredPlayerIds = [],
  pendingQuestionAnswers = [],
  players = [],
  myPlayerId,
  myRole,
  guessedTargetPlayerIds = [],
  onAskQuestion,
  onAnswerQuestion,
  onOpenGuessModal,
  disabled = false,
}) {
  const [questionText, setQuestionText] = useState("");
  const [selectedTargetId, setSelectedTargetId] = useState("");

  const isMysteryDetective = gameMode === "MysteryDetective";

  const opponents = useMemo(
    () =>
      players.filter(
        (p) =>
          p.playerId !== myPlayerId &&
          !guessedTargetPlayerIds.includes(p.playerId)
      ),
    [players, myPlayerId, guessedTargetPlayerIds]
  );

  const allOpponents = useMemo(
    () => players.filter((p) => p.playerId !== myPlayerId),
    [players, myPlayerId]
  );

  const eligibleOpponents = opponents.length > 0 ? opponents : allOpponents;

  useEffect(() => {
    if (isMysteryDetective) {
      setSelectedTargetId("");
      return;
    }

    if (
      eligibleOpponents.length > 0 &&
      !eligibleOpponents.some((o) => o.playerId === selectedTargetId)
    ) {
      setSelectedTargetId(eligibleOpponents[0].playerId);
    }
  }, [isMysteryDetective, eligibleOpponents, selectedTargetId]);

  const effectiveTargetIds = useMemo(() => {
    if (pendingQuestionTargetPlayerIds?.length > 0) {
      return pendingQuestionTargetPlayerIds;
    }
    if (pendingQuestionTargetPlayerId) {
      return [pendingQuestionTargetPlayerId];
    }
    return [];
  }, [pendingQuestionTargetPlayerIds, pendingQuestionTargetPlayerId]);

  const iAmAsker =
    (pendingQuestionAskedByPlayerId &&
      pendingQuestionAskedByPlayerId === myPlayerId) ||
    (!pendingQuestionAskedByPlayerId &&
      pendingQuestionAskedByRole &&
      pendingQuestionAskedByRole === myRole);

  const iAmExpectedResponder =
    Boolean(pendingQuestion) &&
    !iAmAsker &&
    effectiveTargetIds.includes(myPlayerId);

  const iHaveAlreadyAnswered =
    Boolean(pendingQuestion) &&
    pendingQuestionAnsweredPlayerIds.includes(myPlayerId);

  const askerPlayer = players.find(
    (p) =>
      p.playerId === pendingQuestionAskedByPlayerId ||
      p.role === pendingQuestionAskedByRole
  );

  const expectedResponders = players.filter((p) =>
    effectiveTargetIds.includes(p.playerId)
  );

  const handleAskSubmit = (e) => {
    e.preventDefault();
    const trimmed = questionText.trim();
    if (!trimmed || disabled) return;

    onAskQuestion({
      questionText: trimmed,
      targetPlayerId: isMysteryDetective ? null : selectedTargetId || null,
    });
    setQuestionText("");
  };

  // 1. Active pending question state (either waiting for answers or answering)
  if (pendingQuestion) {
    const answeredCount = pendingQuestionAnsweredPlayerIds.length;
    const totalExpected = effectiveTargetIds.length || 1;

    return (
      <div className="question-panel pending-state">
        <div className="question-panel-header">
          <span className="panel-tag">
            {isMysteryDetective ? "TABLE-WIDE POLL" : "ACTIVE QUESTION"}
          </span>
          {isMysteryDetective && (
            <span className="poll-progress-pill">
              Responses: {answeredCount}/{totalExpected}
            </span>
          )}
        </div>

        <p className="pending-question-asker">
          <strong>{askerPlayer?.name || "Detective"}</strong> asks
          {isMysteryDetective ? " all unguessed rivals:" : ":"}
        </p>
        <blockquote className="pending-question-quote">
          “{pendingQuestion}”
        </blockquote>

        {/* Live responder status pills in Mystery Detective */}
        {isMysteryDetective && expectedResponders.length > 0 && (
          <div className="poll-responders-list">
            {expectedResponders.map((resp) => {
              const submitted = pendingQuestionAnswers.find(
                (a) => a.playerId === resp.playerId
              );
              return (
                <span
                  key={resp.playerId}
                  className={`poll-responder-chip ${
                    submitted
                      ? submitted.isTrue
                        ? "answered-true"
                        : "answered-false"
                      : "waiting"
                  }`}
                >
                  {resp.name}:{" "}
                  {submitted
                    ? submitted.isTrue
                      ? "TRUE"
                      : "FALSE"
                    : "Thinking..."}
                </span>
              );
            })}
          </div>
        )}

        {iAmExpectedResponder && !iHaveAlreadyAnswered ? (
          <div className="answer-actions">
            <span className="answer-prompt">
              Does this match <strong>your secret card</strong>?
            </span>
            <div className="answer-btn-row">
              <button
                type="button"
                className="answer-btn yes"
                disabled={disabled}
                onClick={() => onAnswerQuestion(true)}
              >
                True (Yes)
              </button>
              <button
                type="button"
                className="answer-btn no"
                disabled={disabled}
                onClick={() => onAnswerQuestion(false)}
              >
                False (No)
              </button>
            </div>
          </div>
        ) : (
          <div className="waiting-answer-note">
            {iHaveAlreadyAnswered
              ? "Your answer is locked in. Waiting for remaining players..."
              : isMysteryDetective
              ? `Waiting for ${Math.max(
                  0,
                  totalExpected - answeredCount
                )} player(s) to respond...`
              : `Waiting for ${
                  expectedResponders[0]?.name || "opponent"
                } to answer...`}
          </div>
        )}
      </div>
    );
  }

  // 2. Active turn: Ask question or make final guess
  if (isMyTurn) {
    return (
      <div className="question-panel active-turn">
        <div className="question-panel-header">
          <span className="panel-tag">YOUR TURN</span>
          {isMysteryDetective && (
            <span className="detective-broadcast-badge">
              Polls {eligibleOpponents.length} opponent
              {eligibleOpponents.length === 1 ? "" : "s"} at once
            </span>
          )}
        </div>

        <form className="ask-form" onSubmit={handleAskSubmit}>
          {!isMysteryDetective && eligibleOpponents.length > 1 && (
            <label className="target-select-row">
              <span>Ask:</span>
              <select
                value={selectedTargetId}
                onChange={(e) => setSelectedTargetId(e.target.value)}
                disabled={disabled}
              >
                {eligibleOpponents.map((opp) => (
                  <option key={opp.playerId} value={opp.playerId}>
                    {opp.name}
                  </option>
                ))}
              </select>
            </label>
          )}

          <div className="ask-input-row">
            <input
              type="text"
              placeholder={
                isMysteryDetective
                  ? "Ask a Yes/No question to the whole table..."
                  : "Ask a Yes/No question..."
              }
              value={questionText}
              onChange={(e) => setQuestionText(e.target.value)}
              maxLength={180}
              disabled={disabled}
            />
            <button
              type="submit"
              className="ask-submit-btn"
              disabled={disabled || !questionText.trim()}
            >
              {isMysteryDetective ? "Poll Table" : "Ask"}
            </button>
          </div>
        </form>

        <div className="guess-cta-row">
          <button
            type="button"
            className="make-guess-btn"
            disabled={disabled || opponents.length === 0}
            onClick={onOpenGuessModal}
          >
            Make Final Guess
            {isMysteryDetective ? " (+1 Bonus ≤ 4 Qs)" : ""}
          </button>
        </div>
      </div>
    );
  }

  // 3. Waiting for another player's turn
  const activePlayer = players.find((p) => p.isCurrentTurn);
  return (
    <div className="question-panel waiting-turn">
      <span className="panel-tag">OPPONENT TURN</span>
      <p>
        Waiting for <strong>{activePlayer?.name || "opponent"}</strong> to ask a
        question or make a guess...
      </p>
    </div>
  );
}