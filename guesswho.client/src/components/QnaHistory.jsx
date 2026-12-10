import { useMemo } from "react";

export default function QnaHistory({
  history = [],
  players = [],
  myPlayerId,
  gameMode = "EveryoneVsEveryone",
}) {
  const isMysteryDetective = gameMode === "MysteryDetective";

  const playerMap = useMemo(() => {
    const map = new Map();
    players.forEach((p) => {
      if (p.playerId) map.set(p.playerId, p.name);
      if (p.role) map.set(p.role, p.name);
    });
    return map;
  }, [players]);

  const groupedEntries = useMemo(() => {
    if (!isMysteryDetective) {
      return history.map((item, idx) => ({
        key: `${idx}-${item.question}`,
        question: item.question,
        askedByPlayerId: item.askedByPlayerId,
        askedByRole: item.askedByRole,
        responses: [
          {
            targetPlayerId: item.targetPlayerId,
            targetPlayerName: item.targetPlayerName,
            answer: item.answer,
          },
        ],
      }));
    }

    const groups = [];
    for (let i = 0; i < history.length; i++) {
      const item = history[i];
      const prev = groups[groups.length - 1];
      const sameAsker =
        prev &&
        ((item.askedByPlayerId &&
          prev.askedByPlayerId === item.askedByPlayerId) ||
          (!item.askedByPlayerId && prev.askedByRole === item.askedByRole));

      const alreadyHasTarget =
        prev &&
        item.targetPlayerId &&
        prev.responses.some((r) => r.targetPlayerId === item.targetPlayerId);

      if (prev && sameAsker && prev.question === item.question && !alreadyHasTarget) {
        prev.responses.push({
          targetPlayerId: item.targetPlayerId,
          targetPlayerName: item.targetPlayerName,
          answer: item.answer,
        });
      } else {
        groups.push({
          key: `${i}-${item.question}`,
          question: item.question,
          askedByPlayerId: item.askedByPlayerId,
          askedByRole: item.askedByRole,
          responses: [
            {
              targetPlayerId: item.targetPlayerId,
              targetPlayerName: item.targetPlayerName,
              answer: item.answer,
            },
          ],
        });
      }
    }
    return groups;
  }, [history, isMysteryDetective]);

  if (groupedEntries.length === 0) {
    return (
      <div className="qna-history empty">
        <h3>Clue Log</h3>
        <p className="qna-empty-text">
          No questions asked yet.{" "}
          {isMysteryDetective
            ? "Each question polls all unguessed opponents at once."
            : "Ask a Yes/No question to narrow down the board."}
        </p>
      </div>
    );
  }

  return (
    <div className="qna-history">
      <div className="qna-history-header">
        <h3>Clue Log</h3>
        <span className="qna-count">{groupedEntries.length}</span>
      </div>

      <ul className="qna-list">
        {[...groupedEntries].reverse().map((entry, idx) => {
          const isMine =
            entry.askedByPlayerId === myPlayerId ||
            (!entry.askedByPlayerId &&
              players.find((p) => p.playerId === myPlayerId)?.role ===
                entry.askedByRole);

          const askerName = isMine
            ? "You"
            : playerMap.get(entry.askedByPlayerId) ||
              playerMap.get(entry.askedByRole) ||
              "Player";

          return (
            <li
              key={entry.key || idx}
              className={`qna-item ${isMine ? "mine" : "theirs"}`}
            >
              <div className="qna-item-meta">
                <span className="qna-asker">{askerName}</span>
                {isMysteryDetective && entry.responses.length > 1 && (
                  <span className="qna-poll-tag">
                    Table Poll ({entry.responses.length})
                  </span>
                )}
              </div>

              <div className="qna-question">“{entry.question}”</div>

              <div className="qna-answers-grid">
                {entry.responses.map((resp, rIdx) => {
                  const responderName =
                    resp.targetPlayerName ||
                    playerMap.get(resp.targetPlayerId) ||
                    "Opponent";
                  const isTrue =
                    String(resp.answer).toLowerCase() === "true" ||
                    String(resp.answer).toLowerCase() === "yes";

                  return (
                    <span
                      key={`${resp.targetPlayerId || rIdx}-${rIdx}`}
                      className={`qna-answer-chip ${
                        isTrue ? "yes" : "no"
                      }`}
                    >
                      {isMysteryDetective || entry.responses.length > 1 ? (
                        <>
                          <strong>{responderName}:</strong>{" "}
                          {isTrue ? "TRUE" : "FALSE"}
                        </>
                      ) : isTrue ? (
                        "TRUE"
                      ) : (
                        "FALSE"
                      )}
                    </span>
                  );
                })}
              </div>
            </li>
          );
        })}
      </ul>
    </div>
  );
}