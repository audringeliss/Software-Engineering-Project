import { useEffect, useState } from 'react';

const CONNECTION_LABELS = {
    online: 'Online',
    unstable: 'Reconnecting',
    reconnecting: 'Reconnecting',
    offline: 'Offline',
};

function formatScore(value) {
    const num = Number(value);
    if (!Number.isFinite(num)) return '0';
    return Number.isInteger(num) ? String(num) : num.toFixed(1);
}

function formatSyncAge(lastSyncAt, now) {
    if (!lastSyncAt) return 'not synced yet';
    const seconds = Math.max(0, Math.round((now - lastSyncAt) / 1000));
    return seconds <= 1 ? 'synced just now' : `synced ${seconds}s ago`;
}

export default function MatchProgressPanel({
    entries = [],
    totalCards = 0,
    questionsAskedCount = 0,
    roundNumber = 1,
    showScores = false,
    myConnection = 'online',
    lastSyncAt = null,
}) {
    const [now, setNow] = useState(() => Date.now());

    useEffect(() => {
        const timer = window.setInterval(() => setNow(Date.now()), 1000);
        return () => window.clearInterval(timer);
    }, []);

    const opponentsOnline = entries.filter(entry => !entry.isMe && entry.connectionStatus === 'online').length;
    const opponentCount = entries.filter(entry => !entry.isMe).length;

    return (
        <section className="match-progress" aria-label="Match progress">
            <div className="match-progress__summary">
                <div className="match-progress__stats">
                    <span className="match-progress__stat">
                        <span className="match-progress__stat-label">Round</span>
                        <strong>{roundNumber}</strong>
                    </span>
                    <span className="match-progress__stat">
                        <span className="match-progress__stat-label">Questions</span>
                        <strong>{questionsAskedCount}</strong>
                    </span>
                    <span className="match-progress__stat">
                        <span className="match-progress__stat-label">Opponents online</span>
                        <strong>{opponentsOnline}/{opponentCount}</strong>
                    </span>
                </div>
                <span
                    className={`match-progress__connection match-progress__connection--${myConnection}`}
                    role="status"
                >
                    <span className="presence-dot" aria-hidden="true" />
                    {myConnection === 'online'
                        ? `Connected · ${formatSyncAge(lastSyncAt, now)}`
                        : myConnection === 'reconnecting'
                            ? 'Reconnecting…'
                            : 'Connection lost'}
                </span>
            </div>

            <ul className={`match-progress__players match-progress__players--${Math.min(entries.length, 4)}`}>
                {entries.map(entry => {
                    const openRatio = totalCards > 0 ? Math.min(1, entry.openCount / totalCards) : 0;
                    const connectionLabel = CONNECTION_LABELS[entry.connectionStatus] ?? 'Offline';

                    return (
                        <li
                            key={entry.id}
                            className={[
                                'progress-player',
                                entry.isMe ? 'progress-player--me' : '',
                                entry.isActive ? 'progress-player--active' : '',
                                entry.isAnswering ? 'progress-player--answering' : '',
                                entry.isGuessedByMe ? 'progress-player--solved' : '',
                                entry.connectionStatus !== 'online' ? 'progress-player--away' : '',
                            ].filter(Boolean).join(' ')}
                        >
                            <div className="progress-player__top">
                                <span
                                    className={`presence-dot presence-dot--${entry.connectionStatus}`}
                                    title={connectionLabel}
                                    aria-label={connectionLabel}
                                    role="img"
                                />
                                <span className="progress-player__name">
                                    {entry.name}
                                    {entry.isMe && <span className="progress-player__you"> (You)</span>}
                                </span>
                                {entry.isActive && (
                                    <span className="progress-badge progress-badge--turn">
                                        {entry.isWaitingOnAnswer ? 'Waiting' : 'Asking'}
                                    </span>
                                )}
                                {entry.isAnswering && (
                                    <span className="progress-badge progress-badge--answering">Answering</span>
                                )}
                                {entry.isGuessedByMe && (
                                    <span className="progress-badge progress-badge--solved" title="Already guessed">Guessed ✓</span>
                                )}
                            </div>

                            <div
                                className="progress-player__meter"
                                role="meter"
                                aria-label={`${entry.name} open cards`}
                                aria-valuemin={0}
                                aria-valuemax={totalCards}
                                aria-valuenow={entry.openCount}
                            >
                                <span style={{ transform: `scaleX(${openRatio})` }} />
                            </div>

                            <div className="progress-player__meta">
                                <span>
                                    <strong>{entry.openCount}</strong>/{totalCards} open
                                </span>
                                <span>
                                    <strong>{entry.questionsAsked}</strong> {entry.questionsAsked === 1 ? 'question' : 'questions'}
                                </span>
                                {entry.teamName && <span>{entry.teamName}</span>}
                                {showScores && (
                                    <span>
                                        <strong>{formatScore(entry.score)}</strong> pts
                                        {entry.bonus > 0 && (
                                            <span className="bonus-points-badge">+{formatScore(entry.bonus)}</span>
                                        )}
                                    </span>
                                )}
                                {entry.connectionStatus !== 'online' && (
                                    <span className="progress-player__away-label">{connectionLabel}</span>
                                )}
                            </div>
                        </li>
                    );
                })}
            </ul>
        </section>
    );
}
