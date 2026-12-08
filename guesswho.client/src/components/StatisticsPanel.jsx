import { useEffect, useRef } from 'react';

function formatMatchDate(value) {
    const date = new Date(value);
    return Number.isNaN(date.getTime())
        ? 'Date unavailable'
        : date.toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' });
}

export default function StatisticsPanel({ matches, playerName, error, onClose }) {
    const closeButtonRef = useRef(null);
    const totalMatches = matches.length;
    const wins = matches.filter(match => match.won).length;
    const losses = totalMatches - wins;
    const questionsAsked = matches.reduce((total, match) => total + match.questionsAsked, 0);
    const winRateValue = totalMatches ? Math.round((wins / totalMatches) * 100) : 0;
    const winRate = totalMatches ? `${winRateValue}%` : '—';
    const averageQuestions = totalMatches ? (questionsAsked / totalMatches).toFixed(1) : '—';

    useEffect(() => {
        closeButtonRef.current?.focus();
        const handleKeyDown = (event) => {
            if (event.key === 'Escape') onClose();
        };
        window.addEventListener('keydown', handleKeyDown);
        return () => window.removeEventListener('keydown', handleKeyDown);
    }, [onClose]);

    return (
        <div
            className="statistics-backdrop"
            role="dialog"
            aria-modal="true"
            aria-labelledby="statistics-title"
            onMouseDown={(event) => {
                if (event.target === event.currentTarget) onClose();
            }}
        >
            <section className="statistics-panel">
                <header className="statistics-panel__header">
                    <div>
                        <span className="statistics-panel__eyebrow">
                            <span aria-hidden="true">📈</span>
                            PLAYER STATISTICS
                        </span>
                        <h2 id="statistics-title">{playerName}&apos;s performance</h2>
                        <p>Your results at a glance.</p>
                    </div>
                    <button
                        ref={closeButtonRef}
                        type="button"
                        className="statistics-panel__close"
                        onClick={onClose}
                        aria-label="Close statistics"
                    >
                        ✕
                    </button>
                </header>

                {error && <p className="statistics-panel__error" role="alert">{error}</p>}

                <dl className="statistics-grid">
                    <div className="statistics-card statistics-card--primary">
                        <div className="statistics-card__heading">
                            <span className="statistics-card__icon statistics-card__icon--matches" aria-hidden="true">🎮</span>
                            <dt>Total matches</dt>
                        </div>
                        <dd>{totalMatches}</dd>
                        <div className="statistics-card__support">
                            <span>{wins} wins <span aria-hidden="true">·</span> {losses} losses</span>
                            <div className="statistics-card__outcome-bar" aria-hidden="true">
                                <span className="statistics-card__outcome-wins" style={{ width: `${totalMatches ? winRateValue : 0}%` }} />
                                <span className="statistics-card__outcome-losses" style={{ width: `${totalMatches ? 100 - winRateValue : 0}%` }} />
                            </div>
                        </div>
                    </div>
                    <div className="statistics-card statistics-card--win-rate">
                        <div className="statistics-card__heading">
                            <span className="statistics-card__icon statistics-card__icon--wins" aria-hidden="true">🏆</span>
                            <dt>Win rate</dt>
                        </div>
                        <dd>{winRate}</dd>
                        <div className="statistics-card__support">
                            <span>{totalMatches ? `${wins} of ${totalMatches} matches won` : 'Play a match to get started'}</span>
                            <div
                                className="statistics-card__meter"
                                role="progressbar"
                                aria-label="Win rate"
                                aria-valuemin="0"
                                aria-valuemax="100"
                                aria-valuenow={winRateValue}
                            >
                                <span style={{ width: `${winRateValue}%` }} />
                            </div>
                        </div>
                    </div>
                    <div className="statistics-card statistics-card--questions">
                        <div className="statistics-card__heading">
                            <span className="statistics-card__icon statistics-card__icon--questions" aria-hidden="true">💬</span>
                            <dt>Average questions</dt>
                        </div>
                        <dd>{averageQuestions}</dd>
                        <div className="statistics-card__support">
                            <span>Questions you asked per match</span>
                        </div>
                    </div>
                </dl>

                <section className="statistics-recent" aria-labelledby="statistics-recent-title">
                    <div className="statistics-recent__heading">
                        <h3 id="statistics-recent-title">Recent matches</h3>
                        <span>Latest 5</span>
                    </div>
                    {matches.length === 0 ? (
                        <p className="statistics-recent__empty">
                            Your completed matches will appear here.
                        </p>
                    ) : (
                        <ul className="statistics-recent__list">
                            {matches.slice(0, 5).map((match) => (
                                <li className="statistics-match" key={match.matchId}>
                                    <span className={`statistics-match__result ${match.won ? 'statistics-match__result--win' : 'statistics-match__result--loss'}`}>
                                        <span aria-hidden="true">{match.won ? '✓' : '×'}</span>
                                        {match.won ? 'Won' : 'Lost'}
                                    </span>
                                    <span className="statistics-match__opponent">vs. {match.opponentName || 'Opponent'}</span>
                                    <span className="statistics-match__questions">
                                        {match.questionsAsked} {match.questionsAsked === 1 ? 'question' : 'questions'}
                                    </span>
                                    <time className="statistics-match__date" dateTime={match.completedAt}>
                                        {formatMatchDate(match.completedAt)}
                                    </time>
                                </li>
                            ))}
                        </ul>
                    )}
                </section>

                <p className="statistics-panel__note">Saved on this browser for {playerName}.</p>
            </section>
        </div>
    );
}
