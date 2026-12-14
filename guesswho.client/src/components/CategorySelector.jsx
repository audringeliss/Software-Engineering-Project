import { useEffect, useMemo, useState } from 'react';

const SAMPLING_THRESHOLD = 25;
const DEFAULT_BOARD_SIZE = 25;

function formatCategoryLabel(raw) {
    const str = String(raw || '').trim();
    if (!str) return '';
    return str
        .split(/([-_\s]+)/)
        .map(part => (/^[-_\s]+$/.test(part) ? part : part.charAt(0).toUpperCase() + part.slice(1)))
        .join('');
}

function getColumnOptions(totalItems, maxColumns = 6) {
    if (!totalItems || totalItems <= 1) return [1];

    const factors = [];
    for (let cols = 2; cols <= Math.min(maxColumns, totalItems); cols++) {
        if (totalItems % cols === 0) {
            factors.push(cols);
        }
    }

    if (factors.length > 0) return factors;
    return [2, 3, 4].filter(c => c <= totalItems);
}

function getBoardSizeOptions(totalCards) {
    if (!totalCards || totalCards <= SAMPLING_THRESHOLD) return [];

    const options = [];
    for (let size = 20; size <= totalCards; size += 5) {
        options.push(size);
    }

    if (!options.includes(totalCards)) {
        options.push(totalCards);
    }

    return options;
}

function readPlayerId(player) {
    if (!player || typeof player !== 'object') return '';
    return String(player.playerId ?? player.PlayerId ?? player.id ?? player.Id ?? '').trim();
}

function readPlayerName(player, fallback = 'Player') {
    if (!player || typeof player !== 'object') return fallback;
    return String(player.name ?? player.Name ?? fallback).trim() || fallback;
}

function readPlayerRole(player) {
    if (!player || typeof player !== 'object') return '';
    return String(player.role ?? player.Role ?? '').trim();
}

function CategorySelector({
    categories = [],
    proposedCategory,
    proposedBoardSize,
    proposedCategoryByRole,
    proposedCategoryByPlayerId = null,
    ProposedCategoryByPlayerId = null,
    categoryAcceptedPlayerIds = [],
    CategoryAcceptedPlayerIds = [],
    hasAcceptedProposedCategory = false,
    HasAcceptedProposedCategory = false,
    players = [],
    Players = [],
    playersCount = null,
    PlayersCount = null,
    targetPlayerCount = null,
    TargetPlayerCount = null,
    playerId = null,
    PlayerId = null,
    myRole,
    creatorName = 'Room Creator',
    joinerName = 'Opponent',
    disabled = false,
    onProposeCategory,
    onRespondCategory,
    onCancelProposal
}) {
    const [previewCategory, setPreviewCategory] = useState('');
    const [previewResult, setPreviewResult] = useState(null);
    const [isModalOpen, setIsModalOpen] = useState(false);
    const [selectedBoardSize, setSelectedBoardSize] = useState(DEFAULT_BOARD_SIZE);
    const [isSubmittingResponse, setIsSubmittingResponse] = useState(false);
    const [localAcceptedProposalKey, setLocalAcceptedProposalKey] = useState('');

    const effectivePlayers = Array.isArray(players) && players.length > 0
        ? players
        : (Array.isArray(Players) ? Players : []);

    const effectivePlayerId = String(playerId ?? PlayerId ?? '').trim();
    const effectiveProposedByPlayerId = String(
        proposedCategoryByPlayerId ?? ProposedCategoryByPlayerId ?? ''
    ).trim();

    const rawAcceptedList = Array.isArray(categoryAcceptedPlayerIds) && categoryAcceptedPlayerIds.length > 0
        ? categoryAcceptedPlayerIds
        : (Array.isArray(CategoryAcceptedPlayerIds) ? CategoryAcceptedPlayerIds : []);

    const effectiveHasAccepted = Boolean(
        hasAcceptedProposedCategory || HasAcceptedProposedCategory
    );

    const activeProposalKey = proposedCategory
        ? `${String(proposedCategory).toLowerCase()}::${effectiveProposedByPlayerId.toLowerCase()}::${String(proposedCategoryByRole || '').toLowerCase()}`
        : '';

    const acceptedLocallyForCurrentProposal = Boolean(
        activeProposalKey && localAcceptedProposalKey === activeProposalKey
    );

    const categoryOptions = categories.map((category, index) => {
        const isObj = typeof category === 'object' && category !== null;
        const value = isObj
            ? (category.id ?? category.Id ?? category.name ?? category.Name ?? '')
            : String(category);
        const rawLabel = isObj
            ? (category.name ?? category.Name ?? value)
            : String(category);
        const label = formatCategoryLabel(rawLabel);
        const rawCount = isObj
            ? (category.cardCount ?? category.CardCount ?? category.count ?? category.Count)
            : undefined;
        const cardCount = typeof rawCount === 'number' ? rawCount : null;
        const thumbnailUrl = isObj
            ? (category.previewImageUrl ?? category.PreviewImageUrl ?? category.imageUrl ?? category.ImageUrl ?? '')
            : '';

        return { value, label, cardCount, thumbnailUrl, key: value || index };
    });

    const columnOptions = useMemo(
        () => getColumnOptions(categoryOptions.length, 6),
        [categoryOptions.length]
    );

    const [columnsPerRow, setColumnsPerRow] = useState(() =>
        columnOptions.includes(3) ? 3 : columnOptions[columnOptions.length - 1]
    );

    useEffect(() => {
        if (!columnOptions.includes(columnsPerRow)) {
            setColumnsPerRow(
                columnOptions.includes(3) ? 3 : columnOptions[columnOptions.length - 1]
            );
        }
    }, [columnOptions, columnsPerRow]);

    const activePreviewCategory = proposedCategory || previewCategory;

    useEffect(() => {
        if (!activePreviewCategory) return undefined;

        let isActive = true;

        fetch(`/api/cards?category=${encodeURIComponent(activePreviewCategory)}`)
            .then(res => {
                if (!res.ok) throw new Error(`HTTP ${res.status}`);
                return res.json();
            })
            .then(cards => {
                if (!isActive) return;
                if (!Array.isArray(cards)) throw new Error('Invalid card data');
                setPreviewResult({ category: activePreviewCategory, cards, status: 'loaded' });
            })
            .catch(() => {
                if (!isActive) return;
                setPreviewResult({
                    category: activePreviewCategory,
                    cards: [],
                    status: 'error',
                    error: 'Could not load the cards for this category.'
                });
            });

        return () => {
            isActive = false;
        };
    }, [activePreviewCategory]);

    useEffect(() => {
        if (!isModalOpen) return undefined;

        const previousOverflow = document.body.style.overflow;
        document.body.style.overflow = 'hidden';

        const handleKeyDown = (event) => {
            if (event.key === 'Escape') {
                setIsModalOpen(false);
            }
        };

        window.addEventListener('keydown', handleKeyDown);
        return () => {
            document.body.style.overflow = previousOverflow;
            window.removeEventListener('keydown', handleKeyDown);
        };
    }, [isModalOpen]);

    useEffect(() => {
        if (disabled) {
            setIsModalOpen(false);
        }
    }, [disabled]);

    useEffect(() => {
        setIsSubmittingResponse(false);
    }, [proposedCategory, rawAcceptedList.length]);

    useEffect(() => {
        if (!proposedCategory) {
            setLocalAcceptedProposalKey('');
        }
    }, [proposedCategory]);

    const handleOpenPreviewModal = (value) => {
        if (disabled) return;
        setPreviewCategory(value);
        setIsModalOpen(true);
    };

    const handleClosePreviewModal = () => {
        setIsModalOpen(false);
    };

    const isCurrentPreview = previewResult?.category === activePreviewCategory;
    const previewCards = isCurrentPreview ? previewResult.cards : [];
    const previewStatus = activePreviewCategory
        ? (isCurrentPreview ? previewResult.status : 'loading')
        : 'idle';

    const getCategoryMeta = (catName) => {
        const name = String(catName).toLowerCase();
        if (name.includes('animal')) return { icon: '🦁', desc: 'Creatures & beasts' };
        if (name.includes('comic')) return { icon: '💥', desc: 'Heroes & villains' };
        if (name.includes('cn')) return { icon: '📺', desc: 'Cartoon Network characters' };
        if (name.includes('disney')) return { icon: '🏰', desc: 'Magical characters' };
        if (name.includes('people')) return { icon: '👥', desc: 'Simple characters' };
        if (name.includes('pokémon') || name.includes('pokemon')) return { icon: '⚡', desc: 'Monsters & creatures' };
        if (name.includes('food')) return { icon: '🍔', desc: 'Delicious dishes' };
        if (name.includes('hobbies')) return { icon: '🎨', desc: 'Fun activities' };
        if (name.includes('countries')) return { icon: '🌍', desc: 'Countries around the world' };
        if (name.includes('spooky')) return { icon: '👻', desc: 'Spooky Pokémon' };
        if (name.includes('cute')) return { icon: '💕', desc: 'Cute Pokémon' };
        if (name.includes('apps')) return { icon: '📱', desc: 'Popular apps' };
        if (name.includes('celebrities')) return { icon: '💃', desc: 'Famous people' };
        if (name.includes('fiction')) return { icon: '🎭', desc: 'Fictional characters' };
        if (name.includes('memes')) return { icon: '😂', desc: 'Popular memes' };
        if (name.includes('nostalgia')) return { icon: '🎥', desc: 'Old animation characters' };
        if (name.includes('girly-pop')) return { icon: '🎀', desc: 'Girly animated characters' };
        if (name.includes('aesthetics')) return { icon: '🖼️', desc: 'Different random aesthetics' };
        if (name.includes('colors')) return { icon: '🎨', desc: 'Random & niche colors' };
        if (name.includes('electronics')) return { icon: '💻', desc: 'Electronic devices' };
        if (name.includes('minecraft')) return { icon: '🕹️', desc: 'Minecraft characters & mobs' };
        if (name.includes('myths')) return { icon: '🐉', desc: 'Mythical creatures' };
        if (name.includes('nature')) return { icon: '🌿', desc: 'Various plants' };
        if (name.includes('universe')) return { icon: '🌌', desc: 'Cosmic themed objects' };
        return { icon: '✨', desc: 'Custom card deck' };
    };

    const proposerSeat = effectivePlayers.find(p => {
        const pid = readPlayerId(p).toLowerCase();
        const role = readPlayerRole(p).toLowerCase();
        return (effectiveProposedByPlayerId && pid === effectiveProposedByPlayerId.toLowerCase()) ||
            (proposedCategoryByRole && role === String(proposedCategoryByRole).toLowerCase());
    });

    const proposerIdLower = (
        readPlayerId(proposerSeat) || effectiveProposedByPlayerId
    ).toLowerCase();

    const isMyProposal = Boolean(
        effectivePlayerId && effectiveProposedByPlayerId
            ? effectivePlayerId.toLowerCase() === effectiveProposedByPlayerId.toLowerCase()
            : (proposedCategoryByRole && myRole
                ? String(proposedCategoryByRole).toLowerCase() === String(myRole).toLowerCase()
                : false)
    );

    const otherPlayers = effectivePlayers.filter(p => {
        const pid = readPlayerId(p).toLowerCase();
        const role = readPlayerRole(p).toLowerCase();
        if (proposerIdLower && pid) {
            return pid !== proposerIdLower;
        }
        if (proposedCategoryByRole && role) {
            return role !== String(proposedCategoryByRole).toLowerCase();
        }
        return true;
    });

    const responderAcceptedSet = new Set(
        rawAcceptedList
            .map(id => String(id || '').trim().toLowerCase())
            .filter(id => Boolean(id) && id !== proposerIdLower)
    );

    if (!isMyProposal && (effectiveHasAccepted || acceptedLocallyForCurrentProposal) && effectivePlayerId) {
        responderAcceptedSet.add(effectivePlayerId.toLowerCase());
    }

    const explicitPlayersCount = Number(playersCount ?? PlayersCount ?? 0);
    const explicitTargetCount = Number(targetPlayerCount ?? TargetPlayerCount ?? 0);
    const totalRoomPlayers = Math.max(
        2,
        effectivePlayers.length,
        explicitPlayersCount,
        explicitTargetCount
    );

    const requiredAcceptances = Math.max(
        1,
        otherPlayers.length,
        totalRoomPlayers - 1
    );

    const acceptedRespondersCount = Math.min(
        requiredAcceptances,
        otherPlayers.length > 0
            ? otherPlayers.filter(p => responderAcceptedSet.has(readPlayerId(p).toLowerCase())).length
            : Math.max(
                responderAcceptedSet.size,
                (!isMyProposal && (effectiveHasAccepted || acceptedLocallyForCurrentProposal)) ? 1 : 0
            )
    );

    const hasResponderAccepted = Boolean(
        !isMyProposal && (
            effectiveHasAccepted ||
            acceptedLocallyForCurrentProposal ||
            (effectivePlayerId && responderAcceptedSet.has(effectivePlayerId.toLowerCase()))
        )
    );

    const proposerName = proposerSeat
        ? readPlayerName(proposerSeat)
        : (proposedCategoryByRole === 'creator'
            ? (creatorName || 'Room Creator')
            : (joinerName || 'Opponent'));

    const acceptedOtherPlayers = otherPlayers.filter(p =>
        responderAcceptedSet.has(readPlayerId(p).toLowerCase())
    );
    const pendingOtherPlayers = otherPlayers.filter(p =>
        !responderAcceptedSet.has(readPlayerId(p).toLowerCase())
    );

    const acceptedNames = acceptedOtherPlayers.map(p => readPlayerName(p));
    const pendingNames = pendingOtherPlayers.map(p => readPlayerName(p));
    const pendingSummary = pendingNames.length > 0
        ? pendingNames.join(', ')
        : (proposedCategoryByRole === 'creator'
            ? (joinerName || 'other players')
            : (creatorName || 'other players'));

    const canRespond = !disabled && previewStatus === 'loaded' && previewCards.length > 0 && !isSubmittingResponse;
    const matchedOption = categoryOptions.find(option => option.value === activePreviewCategory);
    const previewLabel = matchedOption?.label || formatCategoryLabel(activePreviewCategory);
    const previewCount = previewStatus === 'loaded'
        ? previewCards.length
        : matchedOption?.cardCount;

    const boardSizeOptions = useMemo(
        () => getBoardSizeOptions(previewCount),
        [previewCount]
    );

    useEffect(() => {
        if (boardSizeOptions.length === 0) return;
        if (!boardSizeOptions.includes(selectedBoardSize)) {
            setSelectedBoardSize(
                boardSizeOptions.includes(DEFAULT_BOARD_SIZE)
                    ? DEFAULT_BOARD_SIZE
                    : boardSizeOptions[boardSizeOptions.length - 1]
            );
        }
    }, [boardSizeOptions, selectedBoardSize]);

    const handleSuggestClick = () => {
        if (disabled || !activePreviewCategory || previewStatus !== 'loaded' || previewCards.length === 0) return;
        const boardSizeToSend = boardSizeOptions.length > 0 ? selectedBoardSize : null;
        setIsModalOpen(false);
        onProposeCategory?.(activePreviewCategory, boardSizeToSend);
    };

    const handleRespondClick = async (accept) => {
        if (disabled) return;
        if (accept && activeProposalKey) {
            setLocalAcceptedProposalKey(activeProposalKey);
        } else if (!accept) {
            setLocalAcceptedProposalKey('');
        }

        if (typeof onRespondCategory !== 'function') {
            console.warn('CategorySelector: onRespondCategory prop is missing.');
            return;
        }

        setIsSubmittingResponse(true);
        try {
            await onRespondCategory(accept);
        } catch (err) {
            if (accept) {
                setLocalAcceptedProposalKey('');
            }
            console.error('CategorySelector: failed to respond to category proposal:', err);
        } finally {
            setIsSubmittingResponse(false);
        }
    };

    const handleWithdrawProposal = () => {
        if (disabled) return;
        setLocalAcceptedProposalKey('');
        setPreviewCategory(proposedCategory);
        if (typeof onCancelProposal === 'function') {
            onCancelProposal();
        } else if (typeof onRespondCategory === 'function') {
            onRespondCategory(false);
        }
    };

    const renderCardsGrid = () => (
        <>
            {previewStatus === 'loading' && <p className="category-preview__message">Loading cards...</p>}
            {previewStatus === 'error' && <p className="category-preview__message" role="alert">{previewResult.error}</p>}
            {previewStatus === 'loaded' && previewCards.length === 0 && (
                <p className="category-preview__message">This category has no cards to preview.</p>
            )}
            {previewCards.length > 0 && (
                <div className="category-preview__grid">
                    {previewCards.map((card, index) => {
                        const id = card.id ?? card.Id ?? index;
                        const name = card.name ?? card.Name ?? 'Unknown';
                        const imageUrl = card.imageUrl ?? card.ImageUrl ?? '';

                        return (
                            <article className="category-preview__card" key={id} title={name}>
                                {imageUrl ? (
                                    <img src={imageUrl} alt={name} loading="lazy" />
                                ) : (
                                    <div className="category-preview__placeholder" aria-hidden="true">?</div>
                                )}
                                <span title={name}>{name}</span>
                            </article>
                        );
                    })}
                </div>
            )}
        </>
    );

    if (proposedCategory) {
        const isWaitingView = isMyProposal || hasResponderAccepted;

        return (
            <>
                <section
                    className={`panel category-proposal ${isWaitingView ? 'category-proposal--waiting' : 'category-proposal--action-required'}`}
                    aria-live="polite"
                >
                    <div
                        className="category-proposal__top-row"
                        style={{ display: 'flex', alignItems: 'center', justifyContent: 'center', gap: '0.6rem', flexWrap: 'wrap', marginBottom: '0.5rem' }}
                    >
                        <span className="category-proposal__badge">
                            {isMyProposal
                                ? 'WAITING FOR OTHER PLAYERS'
                                : hasResponderAccepted
                                    ? 'ACCEPTED • WAITING FOR OTHER PLAYERS'
                                    : 'ACTION REQUIRED • REVIEW DECK'}
                        </span>
                        <span
                            className="category-proposal__counter category-preview__count-pill"
                            data-testid="category-acceptance-counter"
                            aria-label={`${acceptedRespondersCount} of ${requiredAcceptances} players accepted`}
                        >
                            {acceptedRespondersCount} / {requiredAcceptances} accepted
                        </span>
                    </div>

                    <p className="category-proposal__message">
                        <strong>{isMyProposal ? 'You' : proposerName}</strong> suggested{' '}
                        <span>{previewLabel}</span>
                        {typeof proposedBoardSize === 'number' ? (
                            <span className="category-proposal__count"> ({proposedBoardSize} cards on board)</span>
                        ) : typeof previewCount === 'number' ? (
                            <span className="category-proposal__count"> ({previewCount} cards)</span>
                        ) : null}
                    </p>

                    <p className="category-proposal__waiting">
                        {isMyProposal
                            ? `Waiting for ${pendingSummary} to either accept or decline (${acceptedRespondersCount} / ${requiredAcceptances} accepted).`
                            : hasResponderAccepted
                                ? `Waiting for ${pendingSummary} to either accept or decline (${acceptedRespondersCount} / ${requiredAcceptances} accepted).`
                                : `Accept to start picking secret cards, or decline to pick another category (${acceptedRespondersCount} / ${requiredAcceptances} accepted).`}
                    </p>

                    {otherPlayers.length > 0 && (
                        <div className="category-proposal__voters">
                            <span className="category-proposal__voter-group">
                                Accepted ({acceptedRespondersCount}/{requiredAcceptances}):{' '}
                                <strong>{acceptedNames.length > 0 ? acceptedNames.join(', ') : 'None yet'}.</strong>{' '}
                            </span>
                            <span className="category-proposal__voter-group">
                                Waiting on ({Math.max(0, requiredAcceptances - acceptedRespondersCount)}/{requiredAcceptances}):{' '}
                                <strong>{pendingNames.length > 0 ? pendingNames.join(', ') : 'None'}.</strong>
                            </span>
                        </div>
                    )}

                    <div className="category-preview__actions">
                        {isMyProposal ? (
                            <button
                                type="button"
                                className="reset-board-btn"
                                onClick={handleWithdrawProposal}
                                disabled={disabled}
                            >
                                Withdraw &amp; Change Category
                            </button>
                        ) : !hasResponderAccepted ? (
                            <>
                                <button
                                    type="button"
                                    className="category-preview__respond category-preview__respond--accept"
                                    onClick={() => handleRespondClick(true)}
                                    disabled={!canRespond}
                                >
                                    {isSubmittingResponse ? 'Accepting...' : 'Accept Category'}
                                </button>
                                <button
                                    type="button"
                                    className="category-preview__respond category-preview__respond--decline"
                                    onClick={() => handleRespondClick(false)}
                                    disabled={!canRespond}
                                >
                                    Decline
                                </button>
                            </>
                        ) : null}
                    </div>
                </section>

                <section className="panel category-preview" aria-live="polite">
                    <div className="category-preview__header">
                        <div className="category-preview__title-row">
                            <h2>Proposed Deck: {previewLabel}</h2>
                            {typeof previewCount === 'number' && (
                                <span className="category-preview__count-pill">
                                    {previewCount} {previewCount === 1 ? 'card' : 'cards'}
                                </span>
                            )}
                            {typeof proposedBoardSize === 'number' && (
                                <span className="category-preview__count-pill">
                                    Board: {proposedBoardSize} cards
                                </span>
                            )}
                        </div>
                        <p>
                            {isMyProposal
                                ? `You proposed this deck to ${pendingSummary}.`
                                : `Inspect the cards below and decide whether to play with ${previewLabel}.`}
                        </p>
                    </div>

                    {renderCardsGrid()}
                </section>
            </>
        );
    }

    return (
        <>
            <section
                className="category-selector panel"
                data-cols={columnsPerRow}
            >
                <div className="panel-heading">
                    <div>
                        <h2>Choose &amp; suggest a category</h2>
                        <p>Click any category to open a preview pop-up before proposing to {joinerName || 'everyone in the room'}.</p>
                    </div>
                </div>

                {columnOptions.length > 1 && (
                    <div className="category-row-toolbar">
                        <span className="category-row-toolbar__label">Categories per row:</span>
                        <div className="category-row-switcher" role="group" aria-label="Categories per row">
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

                <div
                    className="category-tiles-grid"
                    data-cols={columnsPerRow}
                    style={{ gridTemplateColumns: `repeat(${columnsPerRow}, minmax(0, 1fr))` }}
                >
                    {categoryOptions.map(({ value, label, cardCount, thumbnailUrl, key }) => {
                        const isSelected = previewCategory === value && isModalOpen;
                        const meta = getCategoryMeta(label);

                        return (
                            <button
                                key={key}
                                type="button"
                                className={`category-tile ${isSelected ? 'category-tile--selected' : ''}`}
                                aria-pressed={isSelected}
                                disabled={disabled}
                                onClick={() => handleOpenPreviewModal(value)}
                            >
                                {thumbnailUrl ? (
                                    <img
                                        src={thumbnailUrl}
                                        alt=""
                                        className="category-tile-thumb"
                                        loading="lazy"
                                    />
                                ) : (
                                    <span className="category-tile-icon" aria-hidden="true">{meta.icon}</span>
                                )}
                                <span className="category-tile-name">{String(label).toUpperCase()}</span>
                                <span className="category-tile-desc">{meta.desc}</span>
                                {typeof cardCount === 'number' && (
                                    <span className="category-tile-count">{cardCount} cards</span>
                                )}
                                <span className="category-tile-preview-action">
                                    Preview deck
                                </span>
                            </button>
                        );
                    })}
                </div>
            </section>

            {isModalOpen && !disabled && activePreviewCategory && (
                <div
                    className="category-preview-backdrop"
                    role="dialog"
                    aria-modal="true"
                    aria-label={`${previewLabel} category preview`}
                    onClick={handleClosePreviewModal}
                >
                    <div
                        className="category-preview-modal"
                        onClick={event => event.stopPropagation()}
                    >
                        <div className="category-preview-modal__header">
                            <div>
                                <span className="category-preview-modal__badge">DECK PREVIEW</span>
                                <div className="category-preview__title-row">
                                    <h2>{previewLabel}</h2>
                                    {typeof previewCount === 'number' && (
                                        <span className="category-preview__count-pill">
                                            {previewCount} {previewCount === 1 ? 'card' : 'cards'}
                                        </span>
                                    )}
                                </div>
                                <p>Inspect the cards below, then suggest this category to {joinerName || 'everyone in the room'}.</p>
                            </div>
                            <button
                                type="button"
                                className="deck-peek-close"
                                onClick={handleClosePreviewModal}
                                aria-label="Close category preview"
                            >
                                ✕
                            </button>
                        </div>

                        <div className="category-preview-modal__body">
                            {renderCardsGrid()}
                        </div>

                        <div className="category-preview-modal__footer">
                            {boardSizeOptions.length > 0 && (
                                <div className="category-row-toolbar" style={{ margin: '0 auto 0 0' }}>
                                    <span className="category-row-toolbar__label">Board size:</span>
                                    <div className="category-row-switcher" role="group" aria-label="Board size">
                                        {boardSizeOptions.map(size => (
                                            <button
                                                key={size}
                                                type="button"
                                                onClick={() => setSelectedBoardSize(size)}
                                                className={`category-row-btn ${selectedBoardSize === size ? 'category-row-btn--active' : ''}`}
                                                aria-pressed={selectedBoardSize === size}
                                            >
                                                {size}
                                            </button>
                                        ))}
                                    </div>
                                </div>
                            )}

                            <button
                                type="button"
                                className="reset-board-btn"
                                onClick={handleClosePreviewModal}
                            >
                                Back to Categories
                            </button>
                            <button
                                type="button"
                                className="primary-button"
                                onClick={handleSuggestClick}
                                disabled={disabled || previewStatus !== 'loaded' || previewCards.length === 0}
                            >
                                Suggest {previewLabel}
                                {boardSizeOptions.length > 0
                                    ? ` (${selectedBoardSize} cards)`
                                    : typeof previewCount === 'number'
                                        ? ` (${previewCount} cards)`
                                        : ''}
                            </button>
                        </div>
                    </div>
                </div>
            )}
        </>
    );
}

export default CategorySelector;