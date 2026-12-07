import { useCallback, useEffect, useRef, useState } from 'react';

function getInitials(name) {
    const clean = String(name || '').trim();
    if (!clean) return '?';
    const parts = clean.split(/\s+/);
    return parts.length > 1
        ? `${parts[0][0]}${parts[1][0]}`.toUpperCase()
        : clean.slice(0, 2).toUpperCase();
}

function normalizeMessages(payload) {
    const list = Array.isArray(payload)
        ? payload
        : Array.isArray(payload?.messages)
            ? payload.messages
            : [];

    return list.map((msg, idx) => {
        const rawTime = msg?.createdAt ?? msg?.CreatedAt ?? '';

        return {
            id: msg?.id ?? msg?.Id ?? `${rawTime}-${idx}`,
            senderName: String(msg?.senderName ?? msg?.SenderName ?? 'Player'),
            senderRole: String(msg?.senderRole ?? msg?.SenderRole ?? '').toLowerCase(),
            senderId: String(msg?.senderId ?? msg?.SenderId ?? msg?.playerId ?? msg?.PlayerId ?? ''),
            text: msg?.text ?? msg?.Text ?? '',
        };
    });
}

export default function RoomChat({ roomCode, playerId, playerName = '', myRole = '' }) {
    const [isOpen, setIsOpen] = useState(true);
    const [messages, setMessages] = useState([]);
    const [draft, setDraft] = useState('');
    const [error, setError] = useState('');
    const [isSending, setIsSending] = useState(false);
    const messagesEndRef = useRef(null);

    const fetchMessages = useCallback(async () => {
        if (!roomCode || !playerId) return;
        try {
            const res = await fetch(
                `/api/rooms/${encodeURIComponent(roomCode)}/chat?playerId=${encodeURIComponent(playerId)}`
            );
            if (!res.ok) {
                const detail = await res.text().catch(() => '');
                throw new Error(detail ? `HTTP ${res.status}: ${detail}` : `HTTP ${res.status}`);
            }
            const data = await res.json();
            setMessages(normalizeMessages(data));
            setError('');
        } catch (err) {
            setError(err?.message || 'Could not load chat messages.');
            console.error('Room chat refresh failed:', err);
        }
    }, [roomCode, playerId]);

    useEffect(() => {
        if (!roomCode || !playerId) return undefined;
        let isActive = true;
        let timeoutId;

        const poll = async () => {
            await fetchMessages();
            if (isActive) {
                timeoutId = window.setTimeout(poll, 1500);
            }
        };

        poll();
        return () => {
            isActive = false;
            window.clearTimeout(timeoutId);
        };
    }, [roomCode, playerId, fetchMessages]);

    useEffect(() => {
        if (isOpen) {
            messagesEndRef.current?.scrollIntoView({ behavior: 'smooth' });
        }
    }, [messages, isOpen]);

    const handleSubmit = async (e) => {
        e.preventDefault();
        const trimmed = draft.trim();
        if (!trimmed || !roomCode || !playerId || isSending) return;

        setIsSending(true);
        try {
            const res = await fetch(`/api/rooms/${encodeURIComponent(roomCode)}/chat`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    playerId,
                    text: trimmed,
                }),
            });
            if (!res.ok) {
                const bodyText = await res.text().catch(() => '');
                throw new Error(bodyText || `HTTP ${res.status}`);
            }
            setDraft('');
            setError('');
            await fetchMessages();
        } catch (err) {
            setError(err?.message || 'Could not send message.');
        } finally {
            setIsSending(false);
        }
    };

    const resolvedMyName = (() => {
        if (String(playerName || '').trim()) return String(playerName).trim();
        try {
            const saved = JSON.parse(localStorage.getItem('guesswhoRoomSession') || 'null');
            return String(saved?.playerName || '').trim();
        } catch {
            return '';
        }
    })();

    const resolvedMyRole = String(myRole || (() => {
        try {
            const saved = JSON.parse(localStorage.getItem('guesswhoRoomSession') || 'null');
            return saved?.role || '';
        } catch {
            return '';
        }
    })()).toLowerCase();

    const isOutgoingMessage = (msg) => {
        if (!msg) return false;
        if (playerId && msg.senderId && msg.senderId === String(playerId)) {
            return true;
        }
        if (resolvedMyName && msg.senderName.trim().toLowerCase() === resolvedMyName.toLowerCase()) {
            return true;
        }
        if (resolvedMyRole && msg.senderRole && msg.senderRole === resolvedMyRole) {
            return true;
        }
        return false;
    };

    return (
        <aside
            className={`room-chat room-chat--messenger ${isOpen ? 'room-chat--open' : 'room-chat--collapsed'}`}
            aria-label="Room chat"
        >
            <button
                type="button"
                className="room-chat__header"
                onClick={() => setIsOpen(prev => !prev)}
                aria-expanded={isOpen}
            >
                <span className="room-chat__header-left">
                    <span className="room-chat__title">Room Chat</span>
                </span>
                <span className="room-chat__toggle-icon" aria-hidden="true">
                    {isOpen ? '—' : '▴'}
                </span>
            </button>

            {isOpen && (
                <div className="room-chat__body">
                    <div className="room-chat__messages">
                        {messages.length === 0 ? (
                            <p className="room-chat__empty">No messages yet. Say hello!</p>
                        ) : (
                            messages.map((msg, idx) => {
                                const prevMsg = idx > 0 ? messages[idx - 1] : null;
                                const nextMsg = idx < messages.length - 1 ? messages[idx + 1] : null;
                                const isMe = isOutgoingMessage(msg);
                                const prevIsMe = prevMsg ? isOutgoingMessage(prevMsg) : false;
                                const nextIsMe = nextMsg ? isOutgoingMessage(nextMsg) : false;

                                const sameSenderAsPrev = Boolean(
                                    prevMsg &&
                                    ((isMe && prevIsMe) ||
                                        (!isMe && !prevIsMe && prevMsg.senderName.toLowerCase() === msg.senderName.toLowerCase()))
                                );
                                const sameSenderAsNext = Boolean(
                                    nextMsg &&
                                    ((isMe && nextIsMe) ||
                                        (!isMe && !nextIsMe && nextMsg.senderName.toLowerCase() === msg.senderName.toLowerCase()))
                                );

                                const showIncomingAvatar = !isMe && !sameSenderAsNext;

                                return (
                                    <div
                                        key={msg.id}
                                        className={`msg-thread-item ${sameSenderAsPrev ? 'msg-thread-item--grouped' : 'msg-thread-item--spaced'}`}
                                    >
                                        <div
                                            className={`msg-row ${isMe ? 'msg-row--outgoing' : 'msg-row--incoming'} ${sameSenderAsPrev ? 'msg-row--grouped-top' : ''} ${sameSenderAsNext ? 'msg-row--grouped-bottom' : ''}`}
                                        >
                                            {!isMe && (
                                                <div className="msg-avatar-slot" aria-hidden="true">
                                                    {showIncomingAvatar ? (
                                                        <span className="msg-avatar" title={msg.senderName}>
                                                            {getInitials(msg.senderName)}
                                                        </span>
                                                    ) : null}
                                                </div>
                                            )}

                                            <div className="msg-bubble-column">
                                                {!isMe && !sameSenderAsPrev && (
                                                    <span className="msg-sender">{msg.senderName}</span>
                                                )}
                                                <div className="msg-bubble">
                                                    <p>{msg.text}</p>
                                                </div>
                                            </div>
                                        </div>
                                    </div>
                                );
                            })
                        )}
                        <div ref={messagesEndRef} />
                    </div>

                    {error && <p className="room-chat__error">{error}</p>}

                    <form className="room-chat__form" onSubmit={handleSubmit}>
                        <input
                            type="text"
                            value={draft}
                            onChange={e => setDraft(e.target.value)}
                            placeholder="Write a message..."
                            autoFocus
                        />
                        <button type="submit" disabled={!draft.trim() || isSending}>
                            Send
                        </button>
                    </form>
                </div>
            )}
        </aside>
    );
}