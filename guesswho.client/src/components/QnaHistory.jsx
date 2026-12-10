import { useMemo } from "react";

export default function QnaHistory({
  qnaHistory,
  history,
  players = [],
  myPlayerId,
  gameMode = "EveryoneVsEveryone",
}) {
  const entries = useMemo(() => {
    if (Array.isArray(qnaHistory)) return qnaHistory;
    if (Array.isArray(history)) return history;
    return [];
  }, [qnaHistory, history]);

  const isMysteryDetective =
    String(gameMode).toLowerCase() === "mysterydetective";

  const playerMap = useMemo(() => {
    const map = new Map();
    players.forEach((p) => {
      const pid = p?.playerId ?? p?.PlayerId;
      const role = p?.role ?? p?.Role;
      const name = p?.name ?? p?.Name;
      if (pid && name) map.set(String(pid).toLowerCase(), name);
      if (role && name) map.set(String(role), name);
    });
    return map;
  }, [players]);

  const groupedEntries = useMemo(() => {
    const normalized = entries.map((item) => ({
      question: item?.question ?? item?.Question ?? "",
      askedByPlayerId: item?.askedByPlayerId ?? item?.AskedByPlayerId ?? "",
      askedByRole: item?.askedByRole ?? item?.AskedByRole ?? "",
      targetPlayerId: item?.targetPlayerId ?? item?.TargetPlayerId ?? "",
      targetPlayerName: item?.targetPlayerName ?? item?.TargetPlayerName ?? "",
      answer: item?.answer ?? item?.Answer ?? "",
    }));

    if (!isMysteryDetective) {
      return normalized.map((item, idx) => ({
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
    for (let i = 0; i < normalized.length; i++) {
      const item = normalized[i];
      const prev = groups[groups.length - 1];
      const sameAsker =
        prev &&
        ((item.askedByPlayerId &&
          String(prev.askedByPlayerId).toLowerCase() ===
            String(item.askedByPlayerId).toLowerCase()) ||
          (!item.askedByPlayerId && prev.askedByRole === item.askedByRole));

      const alreadyHasTarget =
        prev &&
        item.targetPlayerId &&
        prev.responses.some(
          (r) =>
            String(r.targetPlayerId).toLowerCase() ===
            String(item.targetPlayerId).toLowerCase()
        );

      if (
        prev &&
        sameAsker &&
        prev.question === item.question &&
        !alreadyHasTarget
      ) {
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
  }, [entries, isMysteryDetective]);

  if (groupedEntries.length === 0) {
    return (
      <section className="panel qna-history empty">
        <div className="panel-heading">
          <div>
            <h2>Clue Log</h2>
            <p>
              No questions asked yet.{" "}
              {isMysteryDetective
                ? "Each question polls all unguessed opponents at once."
                : "Ask a Yes/No question to narrow down the board."}
            </p>
          </div>
        </div>
      </section>
    );
  }

  return (
    <section className="panel qna-history">
      <div className="panel-heading">
        <div>
          <h2>Clue Log</h2>
          <p>
            {groupedEntries.length} question
            {groupedEntries.length === 1 ? "" : "s"} logged
          </p>
        </div>
      </div>

      <ul className="history-list">
        {[...groupedEntries].reverse().map((entry, idx) => {
          const isMine =
            (entry.askedByPlayerId &&
              myPlayerId &&
              String(entry.askedByPlayerId).toLowerCase() ===
                String(myPlayerId).toLowerCase()) ||
            (!entry.askedByPlayerId &&
              players.find(
                (p) =>
                  String(p?.playerId ?? p?.PlayerId ?? "").toLowerCase() ===
                  String(myPlayerId ?? "").toLowerCase()
              )?.role === entry.askedByRole);

          const askerName = isMine
            ? "You"
            : playerMap.get(String(entry.askedByPlayerId).toLowerCase()) ||
              playerMap.get(entry.askedByRole) ||
              "Player";

          return (
            <li
              key={entry.key || idx}
              className={`history-item ${isMine ? "mine" : "theirs"}`}
            >
              <div className="qna-item-meta">
                <span className="qna-asker">{askerName}</span>
                {isMysteryDetective && entry.responses.length > 1 && (
                  <span className="qna-poll-tag">
                    Table Poll ({entry.responses.length})
                  </span>
                )}
              </div>

              <div className="history-question">“{entry.question}”</div>

              <div className="qna-answers-grid">
                {entry.responses.map((resp, rIdx) => {
                  const responderName =
                    resp.targetPlayerName ||
                    playerMap.get(String(resp.targetPlayerId).toLowerCase()) ||
                    "Opponent";
                  const normalizedAns = String(resp.answer).toLowerCase();
                  const isTrue =
                    normalizedAns === "true" || normalizedAns === "yes";

                  return (
                    <span
                      key={`${resp.targetPlayerId || rIdx}-${rIdx}`}
                      className={`qna-answer-chip ${isTrue ? "yes" : "no"}`}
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
    </section>
  );
}