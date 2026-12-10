import { useEffect, useState } from 'react';

const PLAYER_OPTIONS = [
    { count: 2, subtitle: 'Classic 1v1 duel' },
    { count: 3, subtitle: 'Three-way mind games' },
    { count: 4, subtitle: 'Chaos free-for-all' },
];

const MODE_OPTIONS = [
    {
        id: 'EveryoneVsEveryone',
        title: 'Everyone vs. Everyone',
        badge: '',
        available: true,
        description:
            'Pick a secret card, ask targeted yes/no questions, earn +1 per hit, and sweep the table.',
    },
    {
        id: 'MysteryDetective',
        title: 'Mystery Detective',
        badge: 'LIVE',
        available: true,
        description:
            'Interrogate the whole table at once and grab bonus points for fast deductions.',
    },
    {
        id: 'TeamGuessWho',
        title: 'Team Guess Who',
        badge: 'SOON',
        available: false,
        description:
            'Pair up with a teammate, share elimination strategy, and out-bluff the rival duo.',
    },
];

export default function RoomSetup({
    hostName = 'Player 1',
    initialPlayersCount = 2,
    initialGameMode = 'EveryoneVsEveryone',
    onConfirmSetup,
    onBack,
    isSubmitting = false,
}) {
    const [playersCount, setPlayersCount] = useState(
        [2, 3, 4].includes(Number(initialPlayersCount)) ? Number(initialPlayersCount) : 2
    );
    const [gameMode, setGameMode] = useState(
        initialGameMode === 'MysteryDetective' ? 'MysteryDetective' : 'EveryoneVsEveryone'
    );
    const [flashedModeId, setFlashedModeId] = useState('');

    useEffect(() => {
        if (!flashedModeId) return;
        const timer = window.setTimeout(() => setFlashedModeId(''), 420);
        return () => window.clearTimeout(timer);
    }, [flashedModeId]);

    const handleRandomMode = () => {
        const liveModes = MODE_OPTIONS.filter((m) => m.available);
        const candidates = liveModes.length > 1 ? liveModes.filter((m) => m.id !== gameMode) : liveModes;
        const picked = candidates[Math.floor(Math.random() * candidates.length)] || liveModes[0];
        setGameMode(picked.id);
        setFlashedModeId(picked.id);
    };

    const handleOpenRoom = () => {
        if (isSubmitting || typeof onConfirmSetup !== 'function') return;
        onConfirmSetup({
            playersCount,
            gameMode,
        });
    };

    const activeMode =
        MODE_OPTIONS.find((m) => m.id === gameMode) || MODE_OPTIONS[0];
    const modeLabelForButton =
        gameMode === 'MysteryDetective' ? 'Mystery Detective' : 'Everyone vs. Everyone';

    const seats = Array.from({ length: playersCount }, (_, index) => ({
        seatCode: `P${index + 1}`,
        name: index === 0 ? (hostName || 'Player 1') : `Open Seat ${index + 1}`,
        isHost: index === 0,
    }));

    return (
        <section className="panel room-setup room-setup--centered" aria-label="Configure Your Room">
            <div className="room-setup__top">
                <button
                    type="button"
                    className="room-setup__back-btn"
                    onClick={onBack}
                    disabled={isSubmitting}
                >
                    ← Back
                </button>
                <span className="room-setup__badge">ROOM SETTINGS</span>
                <button
                    type="button"
                    className="room-setup__cycle-btn"
                    onClick={handleRandomMode}
                    disabled={isSubmitting}
                >
                    🎲 Random Mode
                </button>
            </div>

            <div className="room-setup__heading">
                <h2>Configure Your Room</h2>
                <p>Dial in your table size and mode before opening the lobby.</p>
            </div>

            <div className="room-setup__section">
                <h3 className="room-setup__section-title">1. Number of Players</h3>
                <div className="room-setup__pills">
                    {PLAYER_OPTIONS.map((opt) => {
                        const isSelected = playersCount === opt.count;
                        return (
                            <button
                                key={opt.count}
                                type="button"
                                className={`room-setup__pill ${isSelected ? 'room-setup__pill--active' : ''}`}
                                onClick={() => setPlayersCount(opt.count)}
                                disabled={isSubmitting}
                            >
                                <span className="room-setup__pill-count">{opt.count}</span>
                                <strong>{opt.count} Players</strong>
                                <small>{opt.subtitle}</small>
                            </button>
                        );
                    })}
                </div>

                <div className="room-setup__preview-card">
                    <div className="room-setup__preview-top">
                        <span>LIVE TABLE PREVIEW</span>
                        <strong>
                            {gameMode === 'MysteryDetective'
                                ? `Poll all rivals • ${playersCount - 1} target${playersCount - 1 === 1 ? '' : 's'} each`
                                : `Guess ${playersCount - 1} secret card${playersCount - 1 === 1 ? '' : 's'} to win`}
                        </strong>
                    </div>

                    <div className={`room-setup__seats room-setup__seats--count-${playersCount}`}>
                        {seats.map((seat) => (
                            <div
                                key={seat.seatCode}
                                className={`room-setup__seat ${seat.isHost ? 'room-setup__seat--host' : ''}`}
                            >
                                <span className="room-setup__seat-num">{seat.seatCode}</span>
                                <span className="room-setup__seat-name">{seat.name}</span>
                            </div>
                        ))}
                    </div>
                </div>
            </div>

            <div className="room-setup__section">
                <h3 className="room-setup__section-title">2. Game Mode</h3>
                <div className="room-setup__modes">
                    {MODE_OPTIONS.map((mode) => {
                        const isSelected = gameMode === mode.id && mode.available;
                        const isFlashing = flashedModeId === mode.id;
                        return (
                            <button
                                key={mode.id}
                                type="button"
                                disabled={!mode.available || isSubmitting}
                                onClick={() => {
                                    if (!mode.available) return;
                                    setGameMode(mode.id);
                                    setFlashedModeId(mode.id);
                                }}
                                className={`room-setup__mode-card ${
                                    isSelected ? 'room-setup__mode-card--active' : ''
                                } ${isFlashing ? 'room-setup__mode-card--flash' : ''} ${
                                    !mode.available ? 'room-setup__mode-card--disabled' : ''
                                }`}
                            >
                                <div className="room-setup__mode-header">
                                    <strong>{mode.title}</strong>
                                    {mode.badge && (
                                        <span
                                            className={`room-setup__tag ${
                                                mode.available
                                                    ? 'room-setup__tag--live'
                                                    : 'room-setup__tag--soon'
                                            }`}
                                        >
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
                    onClick={handleOpenRoom}
                    disabled={isSubmitting || !activeMode.available}
                >
                    {isSubmitting
                        ? 'Opening Room...'
                        : `Open ${playersCount}-Player ${modeLabelForButton} Room`}
                </button>
            </div>
        </section>
    );
}