import { useMemo, useState } from "react";

const FILTERS = [
  { key: "all", label: "All" },
  { key: "mine", label: "My questions" },
  { key: "toMe", label: "Asked to me" },
];

function isTrueAnswer(answer) {
  const normalized = String(answer).toLowerCase();
  return normalized === "true" || normalized === "yes";
}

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

  const [filter, setFilter] = useState("all");

  const myRoleValue = useMemo(() => {
    const me = players.find(
      (p) =>
        String(p?.playerId ?? p?.PlayerId ?? "").toLowerCase() ===
        String(myPlayerId ?? "").toLowerCase()
    );
    return me?.role ?? me?.Role ?? "";
  }, [players, myPlayerId]);

  const decoratedEntries = useMemo(
    () =>
      groupedEntries.map((entry, index) => {
        const isMine =
          (entry.askedByPlayerId &&
            myPlayerId &&
            String(entry.askedByPlayerId).toLowerCase() ===
              String(myPlayerId).toLowerCase()) ||
          (!entry.askedByPlayerId &&
            Boolean(myRoleValue) &&
            myRoleValue === entry.askedByRole);
        const isToMe = entry.responses.some(
          (r) =>
            myPlayerId &&
            String(r.targetPlayerId).toLowerCase() ===
              String(myPlayerId).toLowerCase()
        );
        return { ...entry, number: index + 1, isMine, isToMe };
      }),
    [groupedEntries, myPlayerId, myRoleValue]
  );

  const visibleEntries = useMemo(() => {
    const filtered = decoratedEntries.filter((entry) =>
      filter === "mine" ? entry.isMine : filter === "toMe" ? entry.isToMe : true
    );
    return [...filtered].reverse();
  }, [decoratedEntries, filter]);

  const latestNumber = decoratedEntries.length;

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
      <div className="panel-heading qna-history__heading">
        <div>
          <h2>Clue Log</h2>
          <p>
            {groupedEntries.length} question
            {groupedEntries.length === 1 ? "" : "s"} logged · newest first
          </p>
        </div>
        <div className="qna-filter" role="group" aria-label="Filter clue log">
          {FILTERS.map((option) => (
            <button
              key={option.key}
              type="button"
              className={`qna-filter__btn ${
                filter === option.key ? "qna-filter__btn--active" : ""
              }`}
              aria-pressed={filter === option.key}
              onClick={() => setFilter(option.key)}
            >
              {option.label}
            </button>
          ))}
        </div>
      </div>

      {visibleEntries.length === 0 ? (
        <p className="qna-history__empty-filter">
          {filter === "mine"
            ? "You haven't asked any questions yet."
            : "Nobody has asked you a question yet."}
        </p>
      ) : (
        <ol className="history-list">
          {visibleEntries.map((entry) => {
            const askerName = entry.isMine
              ? "You"
              : playerMap.get(String(entry.askedByPlayerId).toLowerCase()) ||
                playerMap.get(entry.askedByRole) ||
                "Player";
            const isPoll = isMysteryDetective || entry.responses.length > 1;
            const singleResponse = entry.responses[0];
            const singleTargetName = singleResponse
              ? singleResponse.targetPlayerId &&
                myPlayerId &&
                String(singleResponse.targetPlayerId).toLowerCase() ===
                  String(myPlayerId).toLowerCase()
                ? "you"
                : singleResponse.targetPlayerName ||
                  playerMap.get(
                    String(singleResponse.targetPlayerId).toLowerCase()
                  ) ||
                  ""
              : "";
            const isLatest = entry.number === latestNumber;

            return (
              <li
                key={entry.key}
                className={[
                  "history-item",
                  entry.isMine ? "mine" : "theirs",
                  isLatest ? "history-item--latest" : "",
                ]
                  .filter(Boolean)
                  .join(" ")}
              >
                <div className="qna-item-meta">
                  <span className="qna-number">#{entry.number}</span>
                  <span className="qna-asker">
                    {askerName}
                    {!isPoll && singleTargetName && (
                      <span className="qna-target"> → {singleTargetName}</span>
                    )}
                  </span>
                  {isLatest && <span className="qna-latest-tag">Latest</span>}
                  {isPoll && entry.responses.length > 1 && (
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
                    const isTrue = isTrueAnswer(resp.answer);

                    return (
                      <span
                        key={`${resp.targetPlayerId || rIdx}-${rIdx}`}
                        className={`qna-answer-chip ${isTrue ? "yes" : "no"}`}
                      >
                        <span aria-hidden="true">{isTrue ? "✓" : "✕"}</span>
                        {isPoll ? (
                          <>
                            <strong>{responderName}:</strong>{" "}
                            {isTrue ? "Yes" : "No"}
                          </>
                        ) : isTrue ? (
                          "Yes"
                        ) : (
                          "No"
                        )}
                      </span>
                    );
                  })}
                </div>
              </li>
            );
          })}
        </ol>
      )}
    </section>
  );
}