import { useEffect, useMemo, useState } from "react";

function readTeamKey(player) {
  const raw = String(player?.teamKey ?? player?.TeamKey ?? "").trim().toLowerCase();
  if (raw === "teama" || raw === "a") return "teamA";
  if (raw === "teamb" || raw === "b") return "teamB";
  return "";
}

export default function QuestionPanel({
  gameMode = "EveryoneVsEveryone",
  isMyTurn = false,
  isMyTurnToAsk,
  isMyTurnToAnswer,
  questionInput,
  onQuestionChange,
  onSendQuestion,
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
  targetOpponentName = "",
  askerName = "",
  myTargetCard = null,
  onAskQuestion,
  onAnswerQuestion,
  onOpenGuessModal,
  hideInlineAnswerButtons = true,
  disabled = false,
}) {
  const [internalQuestionText, setInternalQuestionText] = useState("");
  const [selectedTargetId, setSelectedTargetId] = useState("");

  const isControlled =
    typeof questionInput === "string" && typeof onQuestionChange === "function";
  const questionText = isControlled ? questionInput : internalQuestionText;
  const setQuestionText = isControlled
    ? onQuestionChange
    : setInternalQuestionText;

  const isMysteryDetective =
    String(gameMode).toLowerCase() === "mysterydetective";
  const isTeamMode =
    String(gameMode).toLowerCase() === "teamguesswho";

  const meSeat = useMemo(
    () =>
      players.find(
        (p) =>
          String(p?.playerId ?? p?.PlayerId ?? "").toLowerCase() ===
          String(myPlayerId ?? "").toLowerCase()
      ),
    [players, myPlayerId]
  );

  const myTeamKey = readTeamKey(meSeat);

  const opponents = useMemo(
    () =>
      players.filter((p) => {
        const pid = String(p?.playerId ?? p?.PlayerId ?? "");
        if (pid.toLowerCase() === String(myPlayerId ?? "").toLowerCase()) {
          return false;
        }
        if (isTeamMode && myTeamKey) {
          const pTeam = readTeamKey(p);
          if (pTeam && pTeam === myTeamKey) return false;
        }
        return !guessedTargetPlayerIds.includes(pid);
      }),
    [players, myPlayerId, isTeamMode, myTeamKey, guessedTargetPlayerIds]
  );

  const allOpponents = useMemo(
    () =>
      players.filter((p) => {
        const pid = String(p?.playerId ?? p?.PlayerId ?? "");
        if (pid.toLowerCase() === String(myPlayerId ?? "").toLowerCase()) {
          return false;
        }
        if (isTeamMode && myTeamKey) {
          const pTeam = readTeamKey(p);
          if (pTeam && pTeam === myTeamKey) return false;
        }
        return true;
      }),
    [players, myPlayerId, isTeamMode, myTeamKey]
  );

  const eligibleOpponents = isMysteryDetective
    ? opponents
    : opponents.length > 0
    ? opponents
    : allOpponents;

  useEffect(() => {
    if (isMysteryDetective) {
      setSelectedTargetId("");
      return;
    }

    if (
      eligibleOpponents.length > 0 &&
      !eligibleOpponents.some(
        (o) => String(o?.playerId ?? o?.PlayerId) === String(selectedTargetId)
      )
    ) {
      setSelectedTargetId(
        String(
          eligibleOpponents[0]?.playerId ?? eligibleOpponents[0]?.PlayerId ?? ""
        )
      );
    }
  }, [isMysteryDetective, eligibleOpponents, selectedTargetId]);

  const effectiveTargetIds = useMemo(() => {
    if (pendingQuestionTargetPlayerIds?.length > 0) {
      return pendingQuestionTargetPlayerIds.map(String);
    }
    if (pendingQuestionTargetPlayerId) {
      return [String(pendingQuestionTargetPlayerId)];
    }
    return [];
  }, [pendingQuestionTargetPlayerIds, pendingQuestionTargetPlayerId]);

  const iAmAsker =
    (pendingQuestionAskedByPlayerId &&
      String(pendingQuestionAskedByPlayerId).toLowerCase() ===
        String(myPlayerId ?? "").toLowerCase()) ||
    (!pendingQuestionAskedByPlayerId &&
      pendingQuestionAskedByRole &&
      pendingQuestionAskedByRole === myRole);

  const iAmExpectedResponder =
    typeof isMyTurnToAnswer === "boolean"
      ? isMyTurnToAnswer
      : Boolean(pendingQuestion) &&
        !iAmAsker &&
        effectiveTargetIds.some(
          (id) => id.toLowerCase() === String(myPlayerId ?? "").toLowerCase()
        );

  const iHaveAlreadyAnswered =
    Boolean(pendingQuestion) &&
    pendingQuestionAnsweredPlayerIds.some(
      (id) =>
        String(id).toLowerCase() === String(myPlayerId ?? "").toLowerCase()
    );

  const askerPlayer = players.find(
    (p) =>
      String(p?.playerId ?? p?.PlayerId ?? "").toLowerCase() ===
        String(pendingQuestionAskedByPlayerId ?? "").toLowerCase() ||
      (p?.role ?? p?.Role) === pendingQuestionAskedByRole
  );

  const resolvedAskerName =
    askerName || askerPlayer?.name || askerPlayer?.Name || "Detective";

  const expectedResponders = players.filter((p) =>
    effectiveTargetIds.some(
      (id) =>
        id.toLowerCase() ===
        String(p?.playerId ?? p?.PlayerId ?? "").toLowerCase()
    )
  );

  const hasGuessedAllRivals =
    isMysteryDetective && allOpponents.length > 0 && opponents.length === 0;

  const baseCanAskNow =
    typeof isMyTurnToAsk === "boolean"
      ? isMyTurnToAsk
      : Boolean(isMyTurn) && !pendingQuestion;

  const canAskNow = baseCanAskNow && !hasGuessedAllRivals;

  const handleAskSubmit = (e) => {
    e.preventDefault();
    const trimmed = questionText.trim();
    if (!trimmed || disabled) return;

    if (onSendQuestion) {
      onSendQuestion();
      return;
    }

    if (onAskQuestion) {
      onAskQuestion({
        questionText: trimmed,
        targetPlayerId: isMysteryDetective ? null : selectedTargetId || null,
      });
      setQuestionText("");
    }
  };

  if (pendingQuestion) {
    const answeredCount = pendingQuestionAnsweredPlayerIds.length;
    const totalExpected = effectiveTargetIds.length || 1;
    const needsMyAnswer = iAmExpectedResponder && !iHaveAlreadyAnswered;

    return (
      <section className="panel question-panel pending-state">
        <div className="question-panel__answer">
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

          <p className="pending-question">
            <span>
              <strong>{resolvedAskerName}</strong> asks
              {isMysteryDetective ? " all unguessed rivals:" : ":"}
            </span>
            <strong>“{pendingQuestion}”</strong>
          </p>

          {isMysteryDetective && expectedResponders.length > 0 && (
            <div className="poll-responders-list">
              {expectedResponders.map((resp) => {
                const respId = String(resp?.playerId ?? resp?.PlayerId ?? "");
                const respName = resp?.name ?? resp?.Name ?? "Player";
                const submitted = pendingQuestionAnswers.find(
                  (a) =>
                    String(a?.playerId ?? a?.PlayerId ?? "").toLowerCase() ===
                    respId.toLowerCase()
                );
                const answerVal = submitted?.isTrue ?? submitted?.IsTrue;
                return (
                  <span
                    key={respId}
                    className={`poll-responder-chip ${
                      submitted
                        ? answerVal
                          ? "answered-true"
                          : "answered-false"
                        : "waiting"
                    }`}
                  >
                    {respName}:{" "}
                    {submitted
                      ? answerVal
                        ? "TRUE"
                        : "FALSE"
                      : "Thinking..."}
                  </span>
                );
              })}
            </div>
          )}

          {needsMyAnswer && !hideInlineAnswerButtons ? (
            <div className="answer-section">
              <p className="answer-prompt">
                Does this match{" "}
                <strong>
                  {myTargetCard?.name ??
                    myTargetCard?.Name ??
                    "your secret card"}
                </strong>
                ?
              </p>
              <div className="answer-buttons">
                <button
                  type="button"
                  className="answer-button answer-button--true"
                  disabled={disabled}
                  onClick={() => onAnswerQuestion && onAnswerQuestion(true)}
                >
                  True (Yes)
                </button>
                <button
                  type="button"
                  className="answer-button answer-button--false"
                  disabled={disabled}
                  onClick={() => onAnswerQuestion && onAnswerQuestion(false)}
                >
                  False (No)
                </button>
              </div>
            </div>
          ) : (
            <p className="waiting-message">
              {needsMyAnswer
                ? `Answer the pop-up prompt for ${
                    myTargetCard?.name ??
                    myTargetCard?.Name ??
                    "your secret card"
                  }...`
                : iHaveAlreadyAnswered
                ? "Your answer is locked in. Waiting for remaining players..."
                : isMysteryDetective
                ? `Waiting for ${Math.max(
                    0,
                    totalExpected - answeredCount
                  )} player(s) to respond...`
                : `Waiting for ${
                    expectedResponders[0]?.name ||
                    expectedResponders[0]?.Name ||
                    "opponent"
                  } to answer...`}
            </p>
          )}
        </div>
      </section>
    );
  }

  if (canAskNow) {
    return (
      <section className="panel question-panel active-turn">
        <div className="question-panel__ask">
          <div className="question-panel-header">
            <span className="panel-tag">YOUR TURN</span>
            {isMysteryDetective ? (
              <span className="detective-broadcast-badge">
                Polls {eligibleOpponents.length} opponent
                {eligibleOpponents.length === 1 ? "" : "s"} at once
              </span>
            ) : targetOpponentName ? (
              <span className="detective-broadcast-badge">
                Asking {targetOpponentName}
              </span>
            ) : null}
          </div>

          <form className="question-input-group" onSubmit={handleAskSubmit}>
            {!isControlled &&
              !isMysteryDetective &&
              eligibleOpponents.length > 1 && (
                <select
                  value={selectedTargetId}
                  onChange={(e) => setSelectedTargetId(e.target.value)}
                  disabled={disabled}
                >
                  {eligibleOpponents.map((opp) => {
                    const oid = String(opp?.playerId ?? opp?.PlayerId ?? "");
                    return (
                      <option key={oid} value={oid}>
                        {opp?.name ?? opp?.Name}
                      </option>
                    );
                  })}
                </select>
              )}

            <input
              type="text"
              className="question-input"
              placeholder={
                isMysteryDetective
                  ? "Ask a Yes/No question to the whole table..."
                  : targetOpponentName
                  ? `Ask ${targetOpponentName} a Yes/No question...`
                  : "Ask a Yes/No question..."
              }
              value={questionText}
              onChange={(e) => setQuestionText(e.target.value)}
              maxLength={180}
              disabled={disabled}
            />
            <button
              type="submit"
              className="primary-button"
              disabled={disabled || !questionText.trim()}
            >
              {isMysteryDetective ? "Poll Table" : "Ask Question"}
            </button>
          </form>

          {typeof onOpenGuessModal === "function" && (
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
          )}
        </div>
      </section>
    );
  }

  if (hasGuessedAllRivals) {
    return (
      <section className="panel question-panel waiting-turn">
        <div className="question-panel__ask">
          <span className="panel-tag">ALL TARGETS GUESSED</span>
          <p className="waiting-message">
            You have guessed all rivals. Waiting for other players to finish or
            the round to advance...
          </p>
        </div>
      </section>
    );
  }

  const activePlayer = players.find(
    (p) => p?.isCurrentTurn ?? p?.IsCurrentTurn
  );
  const activePlayerId = String(
    activePlayer?.playerId ?? activePlayer?.PlayerId ?? ""
  );
  const isActivePlayerMe =
    Boolean(activePlayerId) &&
    activePlayerId.toLowerCase() === String(myPlayerId ?? "").toLowerCase();

  return (
    <section className="panel question-panel waiting-turn">
      <div className="question-panel__ask">
        <span className="panel-tag">OPPONENT TURN</span>
        <p className="waiting-message">
          {isActivePlayerMe ? (
            "Waiting for your turn state to update..."
          ) : (
            <>
              Waiting for{" "}
              <strong>
                {activePlayer?.name ?? activePlayer?.Name ?? "opponent"}
              </strong>{" "}
              to ask a question or make a guess...
            </>
          )}
        </p>
      </div>
    </section>
  );
}