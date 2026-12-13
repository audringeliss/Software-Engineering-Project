import { useEffect, useMemo, useState } from 'react';

function getCardColumnOptions(totalItems, maxColumns = 6) {
    if (!totalItems || totalItems <= 1) return [1];

    const factors = [];
    for (let cols = 2; cols <= Math.min(maxColumns, totalItems); cols++) {
        if (totalItems % cols === 0) {
            factors.push(cols);
        }
    }

    if (factors.length > 0) return factors;
    return [3, 4, 5, 6].filter(c => c <= totalItems);
}

export default function CardGrid({
    cards = [],
    eliminatedCards = [],
    onToggleCard,
    canToggleCards = true,
    selectedCategory = '',
    secretCardId = null,
    initialColumns = 5,
    showColumnSwitcher = true,
    openCardsCount = null,
}) {
    const eliminatedSet = useMemo(
        () => new Set((eliminatedCards || []).map(String)),
        [eliminatedCards]
    );

    const columnOptions = useMemo(
        () => getCardColumnOptions(cards.length, 6),
        [cards.length]
    );

    const pickPreferredColumns = (options) => {
        if (options.includes(initialColumns)) return initialColumns;
        if (options.includes(4)) return 4;
        return options[options.length - 1];
    };

    const [columnsPerRow, setColumnsPerRow] = useState(() => pickPreferredColumns(columnOptions));

    useEffect(() => {
        if (!columnOptions.includes(columnsPerRow)) {
            setColumnsPerRow(pickPreferredColumns(columnOptions));
        }
    }, [columnOptions, columnsPerRow, initialColumns]);

    if (!Array.isArray(cards) || cards.length === 0) {
        return (
            <section className="card-board">
                <div className="empty-state">
                    <h2>No cards to display</h2>
                    <p>Select a category or start a round to load character cards.</p>
                </div>
            </section>
        );
    }

    const computedOpenCount = cards.filter(c => !c.isFlipped && !eliminatedSet.has(String(c.id))).length;
    const openCount = typeof openCardsCount === 'number' ? openCardsCount : computedOpenCount;

    return (
        <section className="card-board" data-cols={columnsPerRow}>
            <div className="board-heading">
                <div>
                    <h2>{canToggleCards ? 'Your Board' : 'Deck Preview'}</h2>
                    <p className="board-label">
                        {selectedCategory ? `Category: ${selectedCategory}` : 'Character Deck'}
                    </p>
                </div>

                <div className="board-controls">
                    {showColumnSwitcher && columnOptions.length > 1 && (
                        <div className="category-row-toolbar card-row-toolbar">
                            <span className="category-row-toolbar__label">Cards per row:</span>
                            <div className="category-row-switcher" role="group" aria-label="Cards per row">
                                {columnOptions.map(option => (
                                    <button
                                        key={option}
                                        type="button"
                                        onClick={() => setColumnsPerRow(option)}
                                        className={`category-row-btn ${columnsPerRow === option ? 'category-row-btn--active' : ''}`}
                                        aria-pressed={columnsPerRow === option}
                                    >
                                        {option}
                                    </button>
                                ))}
                            </div>
                        </div>
                    )}

                    <span className="card-count">
                        {openCount} / {cards.length} open
                    </span>
                </div>
            </div>

            <div
                className="card-grid"
                data-cols={columnsPerRow}
                style={{ gridTemplateColumns: `repeat(${columnsPerRow}, minmax(0, 1fr))` }}
            >
                {cards.map((card, index) => {
                    const id = String(card.id ?? card.Id ?? index);
                    const name = card.name ?? card.Name ?? 'Unknown';
                    const imageUrl = card.imageUrl ?? card.ImageUrl ?? '';
                    const isFlipped = Boolean(card.isFlipped) || eliminatedSet.has(id);
                    const isSecret = secretCardId != null && String(secretCardId) === id;

                    return (
                        <div
                            key={id}
                            role={canToggleCards ? 'button' : undefined}
                            tabIndex={canToggleCards ? 0 : undefined}
                            aria-pressed={canToggleCards ? isFlipped : undefined}
                            onClick={() => {
                                if (canToggleCards && typeof onToggleCard === 'function') {
                                    onToggleCard(id);
                                }
                            }}
                            onKeyDown={(e) => {
                                if (canToggleCards && (e.key === 'Enter' || e.key === ' ')) {
                                    e.preventDefault();
                                    if (typeof onToggleCard === 'function') {
                                        onToggleCard(id);
                                    }
                                }
                            }}
                            className={[
                                'card-container',
                                isFlipped ? 'card-container--flipped is-eliminated' : '',
                                isSecret ? 'is-secret is-selected' : '',
                            ].filter(Boolean).join(' ')}
                        >
                            <div className="guess-card">
                                <div className="guess-card__face guess-card__face--front">
                                    {isSecret && <span className="card-secret-badge">Secret Card</span>}

                                    <div className="card-image-container">
                                        {imageUrl ? (
                                            <img
                                                src={imageUrl}
                                                alt={name}
                                                className="card-photo"
                                                loading="lazy"
                                            />
                                        ) : (
                                            <span className="eliminated-icon" aria-hidden="true">?</span>
                                        )}
                                    </div>

                                    <h3 title={name}>{name}</h3>
                                </div>

                                <div className="guess-card__face guess-card__face--back">
                                    <div className="eliminated-overlay">
                                        <h3>Eliminated</h3>
                                        <span className="eliminated-icon" aria-hidden="true">✕</span>
                                        <span className="eliminated-card-name">{name}</span>
                                        <p>Flipped down</p>
                                    </div>
                                </div>
                            </div>
                        </div>
                    );
                })}
            </div>
        </section>
    );
}