import React from 'react';

function GameStatus({
    selectedCategory,
    isLoadingCards,
    hasSelectedTarget,
    bothTargetsSelected,
    myPlayerId,
    myRole,
    currentTurnPlayerId,
    currentTurnRole,
    currentTurnName,
    onSelectCategory,
}) {
    if (!selectedCategory) {
        return (
            <section className="status-message" style={{ textAlign: 'center', padding: '30px' }}>
                <div className="status-icon">✦</div>
                <h2>Choose a Game Category</h2>
                <p style={{ marginBottom: '20px', color: '#b0c4de' }}>
                    Select a deck category below to load the board for everyone:
                </p>
                <div style={{ display: 'flex', gap: '12px', justifyContent: 'center', flexWrap: 'wrap' }}>
                    <button
                        type="button"
                        onClick={() => onSelectCategory('animals')}
                        style={{ padding: '10px 20px', background: '#3b82f6', color: '#fff', border: 'none', borderRadius: '8px', cursor: 'pointer', fontWeight: '600' }}
                    >
                        Animals
                    </button>
                    <button
                        type="button"
                        onClick={() => onSelectCategory('people')}
                        style={{ padding: '10px 20px', background: '#3b82f6', color: '#fff', border: 'none', borderRadius: '8px', cursor: 'pointer', fontWeight: '600' }}
                    >
                        People
                    </button>
                </div>
            </section>
        );
    }

    if (isLoadingCards) {
        return (
            <section className="status-message status-message--loading">
                <div className="loading-spinner" aria-hidden="true" />
                <h2>Loading cards</h2>
                <p>Preparing the cards...</p>
            </section>
        );
    }

    if (!hasSelectedTarget) {
        return (
            <section className="status-message" style={{ borderColor: '#3b82f6' }}>
                <h2>Choose Your Secret Character</h2>
                <p>Click any card to pick your secret character, then click &ldquo;Confirm &amp; Start&rdquo;.</p>
            </section>
        );
    }

    if (!bothTargetsSelected) {
        return (
            <section className="status-message">
                <h2>Character Selected!</h2>
                <p>Waiting for all players in the room to lock in their secret characters...</p>
            </section>
        );
    }

    const isMyTurn = currentTurnPlayerId && myPlayerId
        ? String(currentTurnPlayerId).toLowerCase() === String(myPlayerId).toLowerCase()
        : myRole === currentTurnRole;

    return (
        <section className="status-message" style={{ borderColor: isMyTurn ? '#4ade80' : '#f59e0b' }}>
            <h2>{isMyTurn ? 'Your Turn!' : `${currentTurnName || 'Opponent'}'s Turn`}</h2>
            <p>
                {isMyTurn
                    ? 'Ask an opponent a yes/no question, flip cards on your board, or guess an opponent\'s secret character.'
                    : `Wait for ${currentTurnName || 'the active player'} to take their turn, or answer if a question is directed at you.`}
            </p>
        </section>
    );
}

export default GameStatus;