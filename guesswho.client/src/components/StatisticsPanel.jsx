import { useEffect, useRef } from 'react';

export default function StatisticsPanel({ stats, playerName, error, isLoading = false, onClose }) {
    const closeButtonRef = useRef(null);
    const hasStats = Boolean(stats);
    const totalMatches = Math.max(0, Number(stats?.gamesPlayed) || 0);
    const wins = Math.max(0, Number(stats?.wins) || 0);
    const losses = Math.max(0, Number(stats?.losses) || 0);
    const winRateValue = hasStats && Number.isFinite(stats.winRate)
        ? Math.round(Math.min(1, Math.max(0, stats.winRate)) * 100)
        : 0;
    const winRate = hasStats ? `${winRateValue}%` : '—';
    const averageQuestions = Number.isFinite(stats?.averageQuestionsPerWin)
        ? stats.averageQuestionsPerWin.toFixed(1)
        : '—';
    const categories = Array.isArray(stats?.mostPlayedCategories)
        ? stats.mostPlayedCategories.slice(0, 5)
        : [];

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

                {isLoading && <p className="statistics-panel__loading" role="status">Loading your statistics…</p>}
                {error && <p className="statistics-panel__error" role="alert">{error}</p>}

                <dl className="statistics-grid" aria-busy={isLoading}>
                    <div className="statistics-card statistics-card--primary">
                        <div className="statistics-card__heading">
                            <span className="statistics-card__icon statistics-card__icon--matches" aria-hidden="true">🎮</span>
                            <dt>Total matches</dt>
                        </div>
                        <dd>{hasStats ? totalMatches : '—'}</dd>
                        <div className="statistics-card__support">
                            <span>{hasStats ? `${wins} wins · ${losses} losses` : 'Completed matches'}</span>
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
                            <span>{hasStats ? `${wins} of ${totalMatches} matches won` : 'Your results across all matches'}</span>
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
                            <dt>Questions per win</dt>
                        </div>
                        <dd>{averageQuestions}</dd>
                        <div className="statistics-card__support">
                            <span>Average questions in matches you won</span>
                        </div>
                    </div>
                </dl>

                <section className="statistics-categories" aria-labelledby="statistics-categories-title">
                    <div className="statistics-categories__heading">
                        <h3 id="statistics-categories-title">Most-played categories</h3>
                        <span>Top 5</span>
                    </div>
                    {categories.length === 0 ? (
                        <p className="statistics-categories__empty">
                            {hasStats ? 'Play a match to discover your favorite categories.' : 'Your categories will appear here.'}
                        </p>
                    ) : (
                        <ol className="statistics-category-list">
                            {categories.map((category, index) => (
                                <li className="statistics-category" key={category.category}>
                                    <span className="statistics-category__rank">{index + 1}</span>
                                    <span className="statistics-category__name">{category.category}</span>
                                    <span className="statistics-category__count">
                                        {category.gamesPlayed} {category.gamesPlayed === 1 ? 'game' : 'games'}
                                    </span>
                                </li>
                            ))}
                        </ol>
                    )}
                </section>

                <p className="statistics-panel__note">Synced from {playerName}&apos;s completed matches.</p>
            </section>
        </div>
    );
}
