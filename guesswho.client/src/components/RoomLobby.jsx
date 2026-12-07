import { useState } from 'react';

const PLAYER_COUNT_OPTIONS = [
    {
        count: 2,
        label: '2 Players',
        hint: 'Classic 1v1 duel',
        winRule: 'Guess 1 secret card to win',
    },
    {
        count: 3,
        label: '3 Players',
        hint: 'Three-way mind games',
        winRule: 'Guess all 2 opponents to win',
    },
    {
        count: 4,
        label: '4 Players',
        hint: 'Chaos free-for-all',
        winRule: 'Guess all 3 opponents to win',
    },
];

const GAME_MODE_OPTIONS = [
    {
        id: 'EveryoneVsEveryone',
        title: 'Everyone vs. Everyone',
        badge: null,
        description: 'Pick a secret card, ask targeted yes/no questions, earn +1 per hit, and sweep the table.',
        available: true,
    },
    {
        id: 'MysteryDetective',
        title: 'Mystery Detective',
        badge: 'SOON',
        description: 'Interrogate the whole table at once and grab bonus points for fast deductions.',
        available: false,
    },
    {
        id: 'TeamMode',
        title: 'Team Guess Who',
        badge: 'SOON',
        description: 'Pair up with a teammate, share elimination strategy, and out-bluff the rival duo.',
        available: false,
    },
];

function RoomLobby({ playerName, onRoomReady }) {
    const [step, setStep] = useState('choice'); // 'choice' | 'configure'
    const [roomCode, setRoomCode] = useState('');
    const [maxPlayers, setMaxPlayers] = useState(2);
    const [gameMode, setGameMode] = useState('EveryoneVsEveryone');
    const [randomModeFlash, setRandomModeFlash] = useState(false);
    const [error, setError] = useState('');
    const [isSubmitting, setIsSubmitting] = useState(false);

    const activePlayerOption =
        PLAYER_COUNT_OPTIONS.find((item) => item.count === maxPlayers) || PLAYER_COUNT_OPTIONS[0];
    const activeModeOption =
        GAME_MODE_OPTIONS.find((item) => item.id === gameMode) || GAME_MODE_OPTIONS[0];

    const submit = async (url, body) => {
        setError('');
        setIsSubmitting(true);
        try {
            const response = await fetch(url, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(body),
            });
            const responseText = await response.text();
            let data;
            try {
                data = responseText ? JSON.parse(responseText) : {};
            } catch {
                data = responseText;
            }
            if (!response.ok) {
                throw new Error(typeof data === 'string' ? data : 'Could not enter the room.');
            }
            onRoomReady(data);
        } catch (requestError) {
            console.error('Room request failed:', requestError);
            setError(requestError.message || 'Could not enter the room. Please try again.');
        } finally {
            setIsSubmitting(false);
        }
    };

    const handleRandomMode = () => {
        const playableModes = GAME_MODE_OPTIONS.filter((mode) => mode.available);
        if (playableModes.length === 0) return;

        // Avoid repeating the current mode once 2+ modes are playable
        const candidates = playableModes.length > 1
            ? playableModes.filter((mode) => mode.id !== gameMode)
            : playableModes;

        const picked = candidates[Math.floor(Math.random() * candidates.length)];
        setGameMode(picked.id);

        // Brief visual pulse so clicking Random Mode always feels responsive
        setRandomModeFlash(false);
        window.requestAnimationFrame(() => setRandomModeFlash(true));
    };

    if (step === 'configure') {
        const seats = Array.from({ length: maxPlayers }, (_, index) => ({
            seatNumber: index + 1,
            isHost: index === 0,
            label: index === 0 ? (playerName || 'Host') : `Open Seat ${index + 1}`,
        }));

        return (
            <section className="panel room-lobby room-setup room-setup--centered">
                <div className="room-setup__top">
                    <button
                        type="button"
                        className="reset-board-btn"
                        disabled={isSubmitting}
                        onClick={() => {
                            setError('');
                            setStep('choice');
                        }}
                    >
                        ← Back
                    </button>
                    <span className="room-setup__badge">ROOM SETTINGS</span>
                    <button
                        type="button"
                        className="room-setup__cycle-btn"
                        disabled={isSubmitting}
                        onClick={handleRandomMode}
                        title="Pick a random available game mode"
                    >
                        🎲 Random Mode
                    </button>
                </div>

                <div className="panel-heading room-setup__heading">
                    <div>
                        <h2>Configure Your Room</h2>
                        <p>Dial in your table size and mode before opening the lobby.</p>
                    </div>
                </div>

                {error && <p className="game-error" role="alert">{error}</p>}

                <div className="room-setup__section">
                    <h3>1. Number of Players</h3>
                    <div className="room-setup__pills" role="radiogroup" aria-label="Number of players">
                        {PLAYER_COUNT_OPTIONS.map((option) => {
                            const selected = maxPlayers === option.count;
                            return (
                                <button
                                    key={option.count}
                                    type="button"
                                    role="radio"
                                    aria-checked={selected}
                                    disabled={isSubmitting}
                                    className={`room-setup__pill ${selected ? 'room-setup__pill--active' : ''}`}
                                    onClick={() => setMaxPlayers(option.count)}
                                >
                                    <span className="room-setup__pill-count">{option.count}</span>
                                    <strong>{option.label}</strong>
                                    <small>{option.hint}</small>
                                </button>
                            );
                        })}
                    </div>
                </div>

                <div className="room-setup__preview-card" aria-live="polite">
                    <div className="room-setup__preview-top">
                        <span>LIVE TABLE PREVIEW</span>
                        <strong>{activePlayerOption.winRule}</strong>
                    </div>
                    <div className="room-setup__seats">
                        {seats.map((seat) => (
                            <div
                                key={seat.seatNumber}
                                className={`room-setup__seat ${seat.isHost ? 'room-setup__seat--host' : 'room-setup__seat--open'}`}
                            >
                                <span className="room-setup__seat-num">P{seat.seatNumber}</span>
                                <span className="room-setup__seat-name">{seat.label}</span>
                            </div>
                        ))}
                    </div>
                </div>

                <div className="room-setup__section">
                    <h3>2. Game Mode</h3>
                    <div className="room-setup__modes" role="radiogroup" aria-label="Game mode">
                        {GAME_MODE_OPTIONS.map((mode) => {
                            const selected = gameMode === mode.id;
                            return (
                                <button
                                    key={mode.id}
                                    type="button"
                                    role="radio"
                                    aria-checked={selected}
                                    disabled={isSubmitting || !mode.available}
                                    onAnimationEnd={() => setRandomModeFlash(false)}
                                    className={`room-setup__mode-card ${selected ? 'room-setup__mode-card--active' : ''} ${selected && randomModeFlash ? 'room-setup__mode-card--flash' : ''} ${!mode.available ? 'room-setup__mode-card--disabled' : ''}`}
                                    onClick={() => mode.available && setGameMode(mode.id)}
                                >
                                    <div className="room-setup__mode-header">
                                        <strong>{mode.title}</strong>
                                        {mode.badge && (
                                            <span className="room-setup__tag room-setup__tag--soon">
                                                {mode.badge}
                                            </span>
                                        )}
                                    </div>
                                    <p>{mode.description}</p>
                                </button>
                            );
                        })}
                    </div>
                </div>

                <div className="room-setup__footer">
                    <button
                        type="button"
                        className="primary-button room-setup__launch-btn"
                        disabled={isSubmitting}
                        onClick={() => submit('/api/rooms', { playerName, maxPlayers, gameMode: activeModeOption.id })}
                    >
                        {isSubmitting
                            ? 'Opening Room...'
                            : `Open ${maxPlayers}-Player ${activeModeOption.title} Room`}
                    </button>
                </div>
            </section>
        );
    }

    return (
        <section className="panel room-lobby room-lobby--centered">
            <div className="panel-heading room-setup__heading">
                <div>
                    <h2>Play with friends</h2>
                    <p>Create a new room or enter a room code to join an existing match.</p>
                </div>
            </div>

            {error && <p className="game-error" role="alert">{error}</p>}

            <div className="room-lobby__options">
                <div className="room-lobby__option">
                    <h3>Create a room</h3>
                    <p>Set up player count and game rules, then invite friends with your room code.</p>
                    <button
                        type="button"
                        className="primary-button"
                        disabled={isSubmitting}
                        onClick={() => {
                            setError('');
                            setStep('configure');
                        }}
                    >
                        Create a Room
                    </button>
                </div>

                <form
                    className="room-lobby__option"
                    onSubmit={(event) => {
                        event.preventDefault();
                        const code = roomCode.trim().toUpperCase();
                        if (code) {
                            submit(`/api/rooms/${encodeURIComponent(code)}/join`, { playerName });
                        }
                    }}
                >
                    <h3>Join a room</h3>
                    <p>Enter the six-character code shared by the room host.</p>
                    <div className="room-lobby__join">
                        <input
                            type="text"
                            value={roomCode}
                            onChange={(event) => setRoomCode(event.target.value.toUpperCase().slice(0, 6))}
                            placeholder="ROOM CODE"
                            aria-label="Room code"
                            maxLength={6}
                            required
                        />
                        <button type="submit" className="primary-button" disabled={isSubmitting || roomCode.trim().length !== 6}>
                            Join
                        </button>
                    </div>
                </form>
            </div>
        </section>
    );
}

export default RoomLobby;