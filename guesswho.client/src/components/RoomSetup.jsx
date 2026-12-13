import { useEffect, useState } from 'react';

const PLAYER_OPTIONS = [
    { count: 2, subtitle: 'Classic 1v1 duel' },
    { count: 3, subtitle: 'Three-way mind games' },
    { count: 4, subtitle: 'Chaos free-for-all / 2v2' },
];

const MODE_OPTIONS = [
    {
        id: 'EveryoneVsEveryone',
        title: 'Everyone vs. Everyone',
        badge: '',
        available: true,
        requiresFourPlayers: false,
        description:
            'Pick a secret card, ask targeted yes/no questions, earn +1 per hit, and sweep the table.',
    },
    {
        id: 'MysteryDetective',
        title: 'Mystery Detective',
        badge: 'LIVE',
        available: true,
        requiresFourPlayers: false,
        description:
            'Interrogate the whole table at once and grab bonus points for fast deductions.',
    },
    {
        id: 'TeamGuessWho',
        title: 'Team Guess Who',
        badge: '2V2 LIVE',
        available: true,
        requiresFourPlayers: true,
        description:
            'Pair up with a teammate in a 2v2 showdown, coordinate over team chat, and guess rival secret cards.',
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
    const initialMode = ['MysteryDetective', 'TeamGuessWho'].includes(initialGameMode)
        ? initialGameMode
        : 'EveryoneVsEveryone';

    const [gameMode, setGameMode] = useState(initialMode);
    const [playersCount, setPlayersCount] = useState(() => {
        if (initialMode === 'TeamGuessWho') return 4;
        return [2, 3, 4].includes(Number(initialPlayersCount)) ? Number(initialPlayersCount) : 2;
    });
    const [flashedModeId, setFlashedModeId] = useState('');

    const isTeamMode = gameMode === 'TeamGuessWho';

    useEffect(() => {
        if (isTeamMode && playersCount !== 4) {
            setPlayersCount(4);
        }
    }, [isTeamMode, playersCount]);

    useEffect(() => {
        if (!flashedModeId) return;
        const timer = window.setTimeout(() => setFlashedModeId(''), 420);
        return () => window.clearTimeout(timer);
    }, [flashedModeId]);

    const handleSelectMode = (mode) => {
        if (!mode.available || isSubmitting) return;
        setGameMode(mode.id);
        setFlashedModeId(mode.id);
        if (mode.requiresFourPlayers) {
            setPlayersCount(4);
        }
    };

    const handleRandomMode = () => {
        const liveModes = MODE_OPTIONS.filter((m) => m.available);
        const candidates = liveModes.length > 1 ? liveModes.filter((m) => m.id !== gameMode) : liveModes;
        const picked = candidates[Math.floor(Math.random() * candidates.length)] || liveModes[0];
        handleSelectMode(picked);
    };

    const handleOpenRoom = () => {
        if (isSubmitting || typeof onConfirmSetup !== 'function') return;
        const effectiveCount = isTeamMode ? 4 : playersCount;
        onConfirmSetup({
            playersCount: effectiveCount,
            gameMode,
        });
    };

    const activeMode =
        MODE_OPTIONS.find((m) => m.id === gameMode) || MODE_OPTIONS[0];
    const modeLabelForButton =
        gameMode === 'MysteryDetective'
            ? 'Mystery Detective'
            : gameMode === 'TeamGuessWho'
                ? 'Team Guess Who'
                : 'Everyone vs. Everyone';

    const effectiveSeatsCount = isTeamMode ? 4 : playersCount;
    const seats = Array.from({ length: effectiveSeatsCount }, (_, index) => {
        const teamTag = isTeamMode ? (index % 2 === 0 ? ' • Team A' : ' • Team B') : '';
        return {
            seatCode: `P${index + 1}`,
            name: `${index === 0 ? (hostName || 'Player 1') : `Open Seat ${index + 1}`}${teamTag}`,
            isHost: index === 0,
        };
    });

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
                        const isSelected = effectiveSeatsCount === opt.count;
                        const disabledByTeam = isTeamMode && opt.count !== 4;
                        return (
                            <button
                                key={opt.count}
                                type="button"
                                className={`room-setup__pill ${isSelected ? 'room-setup__pill--active' : ''}`}
                                onClick={() => setPlayersCount(opt.count)}
                                disabled={isSubmitting || disabledByTeam}
                            >
                                <span className="room-setup__pill-count">{opt.count}</span>
                                <strong>{opt.count} Players</strong>
                                <small>{opt.count === 4 && isTeamMode ? '2v2 Team Match (Team A vs Team B)' : opt.subtitle}</small>
                            </button>
                        );
                    })}
                </div>

                <div className="room-setup__preview-card">
                    <div className="room-setup__preview-top">
                        <span>LIVE TABLE PREVIEW</span>
                        <strong>
                            {isTeamMode
                                ? '2v2 Teams (Team A vs. Team B) • Shared team board & teammate card visibility'
                                : gameMode === 'MysteryDetective'
                                    ? `Poll all rivals • ${effectiveSeatsCount - 1} target${effectiveSeatsCount - 1 === 1 ? '' : 's'} each`
                                    : `Guess ${effectiveSeatsCount - 1} secret card${effectiveSeatsCount - 1 === 1 ? '' : 's'} to win`}
                        </strong>
                    </div>

                    <div className={`room-setup__seats room-setup__seats--count-${effectiveSeatsCount}`}>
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
                                onClick={() => handleSelectMode(mode)}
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
                        : `Open ${effectiveSeatsCount}-Player ${modeLabelForButton} Room`}
                </button>
            </div>
        </section>
    );
}