import { useState } from "react";

const GAME_MODES = [
  {
    id: "EveryoneVsEveryone",
    title: "Everyone vs Everyone",
    badge: "CLASSIC",
    available: true,
    minPlayers: 2,
    maxPlayers: 4,
    description:
      "2–4 players. Ask any opponent, deduce every rival's secret card, and sweep the table to win.",
  },
  {
    id: "MysteryDetective",
    title: "Mystery Detective",
    badge: "NEW",
    available: true,
    minPlayers: 2,
    maxPlayers: 4,
    description:
      "Poll all unguessed opponents at once! Solve a rival within 4 questions for +1 bonus point. Ends when everyone solves the table.",
  },
];

export default function RoomLobby({
  onCreateRoom,
  onJoinRoom,
  loading,
  error,
}) {
  const [tab, setTab] = useState("create");
  const [playerName, setPlayerName] = useState("");
  const [roomCode, setRoomCode] = useState("");
  const [selectedMode, setSelectedMode] = useState("EveryoneVsEveryone");
  const [maxPlayers, setMaxPlayers] = useState(2);

  const activeModeConfig =
    GAME_MODES.find((m) => m.id === selectedMode) || GAME_MODES[0];

  const handleSelectMode = (mode) => {
    if (!mode.available) return;
    setSelectedMode(mode.id);
    if (maxPlayers < mode.minPlayers || maxPlayers > mode.maxPlayers) {
      setMaxPlayers(mode.minPlayers);
    }
  };

  const handleSubmit = (e) => {
    e.preventDefault();
    const trimmedName = playerName.trim();
    if (!trimmedName) return;

    if (tab === "create") {
      onCreateRoom({
        playerName: trimmedName,
        maxPlayers,
        gameMode: selectedMode,
      });
    } else {
      const trimmedCode = roomCode.trim().toUpperCase();
      if (!trimmedCode) return;
      onJoinRoom({
        playerName: trimmedName,
        roomCode: trimmedCode,
      });
    }
  };

  return (
    <div className="lobby-shell">
      <div className="lobby-card">
        <div className="lobby-header">
          <span className="lobby-eyebrow">MULTIPLAYER DEDUCTION</span>
          <h1>Guess Who?</h1>
          <p>Create a private room or join with a 6-character invite code.</p>
        </div>

        <div className="lobby-tabs" role="tablist">
          <button
            type="button"
            role="tab"
            aria-selected={tab === "create"}
            className={`lobby-tab ${tab === "create" ? "active" : ""}`}
            onClick={() => setTab("create")}
          >
            Create Room
          </button>
          <button
            type="button"
            role="tab"
            aria-selected={tab === "join"}
            className={`lobby-tab ${tab === "join" ? "active" : ""}`}
            onClick={() => setTab("join")}
          >
            Join Room
          </button>
        </div>

        <form className="lobby-form" onSubmit={handleSubmit}>
          <label className="lobby-field">
            <span>Your Display Name</span>
            <input
              type="text"
              maxLength={24}
              placeholder="e.g. Detective Alex"
              value={playerName}
              onChange={(e) => setPlayerName(e.target.value)}
              required
            />
          </label>

          {tab === "create" ? (
            <>
              <div className="lobby-field">
                <span>Game Mode</span>
                <div className="mode-grid">
                  {GAME_MODES.map((mode) => {
                    const isSelected = selectedMode === mode.id;
                    return (
                      <button
                        key={mode.id}
                        type="button"
                        disabled={!mode.available}
                        className={`mode-card ${isSelected ? "selected" : ""} ${
                          !mode.available ? "disabled" : ""
                        }`}
                        onClick={() => handleSelectMode(mode)}
                      >
                        <div className="mode-card-top">
                          <strong>{mode.title}</strong>
                          <span
                            className={`mode-badge ${
                              mode.id === "MysteryDetective"
                                ? "mode-badge-detective"
                                : ""
                            }`}
                          >
                            {mode.badge}
                          </span>
                        </div>
                        <p>{mode.description}</p>
                      </button>
                    );
                  })}
                </div>
              </div>

              <div className="lobby-field">
                <span>Table Size (Players)</span>
                <div className="seat-picker">
                  {[2, 3, 4].map((count) => {
                    const allowed =
                      count >= activeModeConfig.minPlayers &&
                      count <= activeModeConfig.maxPlayers;
                    return (
                      <button
                        key={count}
                        type="button"
                        disabled={!allowed}
                        className={`seat-btn ${
                          maxPlayers === count ? "active" : ""
                        }`}
                        onClick={() => setMaxPlayers(count)}
                      >
                        {count} Players
                      </button>
                    );
                  })}
                </div>
              </div>
            </>
          ) : (
            <label className="lobby-field">
              <span>Room Code</span>
              <input
                type="text"
                maxLength={6}
                placeholder="ABC123"
                value={roomCode}
                onChange={(e) => setRoomCode(e.target.value.toUpperCase())}
                required
              />
            </label>
          )}

          {error && <div className="lobby-error">{error}</div>}

          <button
            type="submit"
            className="lobby-submit-btn"
            disabled={loading || !playerName.trim()}
          >
            {loading
              ? "Connecting..."
              : tab === "create"
              ? `Create ${
                  selectedMode === "MysteryDetective"
                    ? "Mystery Detective"
                    : "Classic"
                } Room`
              : "Join Room"}
          </button>
        </form>
      </div>
    </div>
  );
}