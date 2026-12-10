import { useState } from 'react';

function RoomLobby({ playerName = '', onRoomReady, disabled = false }) {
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
            const response = await fetch(`/api/rooms/${encodeURIComponent(cleanedCode)}/join`, {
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
        <section className="panel room-lobby room-lobby--centered" aria-label="Play with friends">
            <div className="room-lobby__header">
                <h2>Play with friends</h2>
                <p>Create a new room or enter a room code to join an existing match.</p>
            </div>

            {localError && (
                <p className="game-error" role="alert">
                    {localError}
                </p>
            )}

            <div className="room-lobby__options">
                <div className="room-lobby__option">
                    <h3>Create a room</h3>
                    <p>Set up player count and game rules, then invite friends with your room code.</p>
                    <button
                        type="button"
                        className="primary-button"
                        onClick={handleStartCreateFlow}
                        disabled={busy}
                    >
                        Create a Room
                    </button>
                </div>

                <form className="room-lobby__option" onSubmit={handleJoinSubmit}>
                    <h3>Join a room</h3>
                    <p>Enter the six-character code shared by the room host.</p>
                    <div className="room-lobby__join">
                        <input
                            type="text"
                            maxLength={8}
                            value={roomCodeInput}
                            onChange={(event) => setRoomCodeInput(event.target.value.toUpperCase())}
                            placeholder="ROOM CODE"
                            aria-label="Room code"
                            disabled={busy}
                        />
                        <button
                            type="submit"
                            className="primary-button"
                            disabled={busy || !roomCodeInput.trim()}
                        >
                            {isSubmitting ? 'Joining...' : 'Join'}
                        </button>
                    </div>
                </form>
            </div>
        </section>
    );
}

export default RoomLobby;