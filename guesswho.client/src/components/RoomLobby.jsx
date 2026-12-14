import { useState } from 'react';
import { authFetch } from '../services/authService';

function RoomLobby({
    playerName = '',
    activeSession = null,
    onRoomReady,
    onResumeSession,
    onForgetSession,
    onOpenStatistics,
    isLoadingStatistics = false,
    disabled = false,
}) {
    const [roomCodeInput, setRoomCodeInput] = useState('');
    const [isSubmitting, setIsSubmitting] = useState(false);
    const [localError, setLocalError] = useState('');

    const handleStartCreateFlow = () => {
        if (disabled || isSubmitting || typeof onRoomReady !== 'function') return;
        setLocalError('');
        onRoomReady({
            roomCode: '',
            playerId: '',
            role: 'creator',
            isNewRoom: true,
            needsSetup: true,
        });
    };

    const handleJoinSubmit = async (event) => {
        event.preventDefault();
        const cleanedCode = roomCodeInput.trim().toUpperCase();
        const cleanedName = String(playerName || '').trim();
        if (!cleanedCode || disabled || isSubmitting) return;

        setLocalError('');
        setIsSubmitting(true);
        try {
            const response = await authFetch(`/api/rooms/${encodeURIComponent(cleanedCode)}/join`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    playerName: cleanedName,
                    name: cleanedName,
                }),
            });

            const rawText = await response.text();
            let data = {};
            try {
                data = rawText ? JSON.parse(rawText) : {};
            } catch {
                data = { message: rawText };
            }

            if (!response.ok) {
                throw new Error(data.message || data.error || data.title || rawText || 'Could not join room.');
            }

            const roomCode =
                data.roomCode ??
                data.RoomCode ??
                data.room?.roomCode ??
                data.room?.RoomCode ??
                cleanedCode;
            const playerId = data.playerId ?? data.PlayerId ?? '';
            const role = data.role ?? data.Role ?? 'joiner';
            const room = data.room ?? data.Room ?? data;

            if (typeof onRoomReady === 'function') {
                onRoomReady({
                    roomCode,
                    playerId,
                    role,
                    room,
                    isNewRoom: false,
                    needsSetup: false,
                });
            }
        } catch (err) {
            setLocalError(err.message || 'Failed to join room.');
        } finally {
            setIsSubmitting(false);
        }
    };

    const busy = disabled || isSubmitting;

    return (
        <main className="panel room-lobby room-lobby--centered" aria-labelledby="room-lobby-title">
            <div className="room-lobby__header">
                <span className="room-lobby__eyebrow">YOUR GAME SPACE</span>
                <h2 id="room-lobby-title">Welcome back, {playerName}</h2>
                <p>Pick up where you left off or set up your next match.</p>
            </div>

            {localError && (
                <p className="game-error" role="alert">
                    {localError}
                </p>
            )}

            <div className="room-lobby__options">
                <article className="room-lobby__option room-lobby__option--create">
                    <span className="room-lobby__option-icon" aria-hidden="true">✦</span>
                    <span className="room-lobby__option-kicker">START A MATCH</span>
                    <h3>Create a room</h3>
                    <p>Choose your game mode, invite friends, and take the first turn.</p>
                    <button
                        type="button"
                        className="room-lobby__action room-lobby__action--primary"
                        onClick={handleStartCreateFlow}
                        disabled={busy}
                    >
                        <span>Create a room</span>
                        <span aria-hidden="true">→</span>
                    </button>
                </article>

                <form className="room-lobby__option" onSubmit={handleJoinSubmit}>
                    <span className="room-lobby__option-icon room-lobby__option-icon--join" aria-hidden="true">↗</span>
                    <span className="room-lobby__option-kicker">JOIN FRIENDS</span>
                    <h3>Join a room</h3>
                    <p>Enter the room code shared by your host.</p>
                    <div className="room-lobby__join">
                        <label className="room-lobby__visually-hidden" htmlFor="room-code-input">Room code</label>
                        <input
                            id="room-code-input"
                            type="text"
                            maxLength={6}
                            autoComplete="off"
                            spellCheck="false"
                            value={roomCodeInput}
                            onChange={(event) => setRoomCodeInput(event.target.value.toUpperCase())}
                            placeholder="ROOM CODE"
                            disabled={busy}
                        />
                        <button
                            type="submit"
                            className="room-lobby__action"
                            disabled={busy || !roomCodeInput.trim()}
                        >
                            {isSubmitting ? 'Joining…' : 'Join room'}
                        </button>
                    </div>
                </form>

                <article className={`room-lobby__option ${activeSession ? 'room-lobby__option--resume' : 'room-lobby__option--empty'}`}>
                    <span className="room-lobby__option-icon room-lobby__option-icon--resume" aria-hidden="true">↻</span>
                    <span className="room-lobby__option-kicker">BACK TO YOUR GAME</span>
                    <h3>{activeSession ? 'Resume your room' : 'No saved room'}</h3>
                    {activeSession ? (
                        <>
                            <p>Return to your saved seat and continue the match.</p>
                            <div className="room-lobby__session-code">
                                <span>ROOM CODE</span>
                                <strong>{activeSession.roomCode}</strong>
                            </div>
                            <button
                                type="button"
                                className="room-lobby__action"
                                onClick={onResumeSession}
                                disabled={busy}
                            >
                                Resume session
                            </button>
                            <button
                                type="button"
                                className="room-lobby__text-action"
                                onClick={onForgetSession}
                                disabled={busy}
                            >
                                Forget saved session
                            </button>
                        </>
                    ) : (
                        <>
                            <p>Your room will appear here so you can reconnect later.</p>
                            <span className="room-lobby__empty-state">No active session</span>
                        </>
                    )}
                </article>

                <article className="room-lobby__option room-lobby__option--stats">
                    <span className="room-lobby__option-icon room-lobby__option-icon--stats" aria-hidden="true">↗</span>
                    <span className="room-lobby__option-kicker">YOUR PROGRESS</span>
                    <h3>Player statistics</h3>
                    <p>Review your wins, win rate, questions per win, and favorite categories.</p>
                    <button
                        type="button"
                        className="room-lobby__action"
                        onClick={onOpenStatistics}
                        disabled={busy || isLoadingStatistics}
                    >
                        {isLoadingStatistics ? 'Loading statistics…' : 'View statistics'}
                    </button>
                </article>
            </div>
        </main>
    );
}

export default RoomLobby;