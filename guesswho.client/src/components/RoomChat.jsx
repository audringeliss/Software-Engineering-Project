import { useCallback, useEffect, useRef, useState } from 'react';

const WIDE_LAYOUT_QUERY = '(min-width: 1500px)';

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
        const rawScope = String(msg?.scope ?? msg?.Scope ?? 'all').trim().toLowerCase();

        return {
            id: msg?.id ?? msg?.Id ?? `${rawTime}-${idx}`,
            senderName: String(msg?.senderName ?? msg?.SenderName ?? 'Player'),
            senderRole: String(msg?.senderRole ?? msg?.SenderRole ?? '').toLowerCase(),
            senderId: String(msg?.senderId ?? msg?.SenderId ?? msg?.playerId ?? msg?.PlayerId ?? ''),
            scope: rawScope === 'team' ? 'team' : 'all',
            text: msg?.text ?? msg?.Text ?? '',
        };
    });
}

export default function RoomChat({
    roomCode,
    playerId,
    playerName = '',
    myRole = '',
    isTeamMode = false,
    teamLabel = '',
}) {
    const [isOpen, setIsOpen] = useState(() => window.matchMedia(WIDE_LAYOUT_QUERY).matches);
    const [chatScope, setChatScope] = useState('all');
    const [messages, setMessages] = useState([]);
    const [draft, setDraft] = useState('');
    const [error, setError] = useState('');
    const [isSending, setIsSending] = useState(false);
    const [seenCount, setSeenCount] = useState(0);
    const messagesEndRef = useRef(null);
    const hasLoadedRef = useRef(false);

    const activeScope = isTeamMode ? chatScope : 'all';

    const fetchMessages = useCallback(async () => {
        if (!roomCode || !playerId) return;
        try {
            const query = new URLSearchParams({
                playerId: String(playerId),
                ...(isTeamMode ? { scope: activeScope } : {}),
            });
            const res = await fetch(
                `/api/rooms/${encodeURIComponent(roomCode)}/chat?${query.toString()}`
            );
            if (!res.ok) {
                const detail = await res.text().catch(() => '');
                throw new Error(detail ? `HTTP ${res.status}: ${detail}` : `HTTP ${res.status}`);
            }
            const data = await res.json();
            const normalized = normalizeMessages(data);
            setMessages(normalized);
            if (!hasLoadedRef.current) {
                hasLoadedRef.current = true;
                setSeenCount(normalized.length);
            }
            setError('');
        } catch (err) {
            setError(err?.message || 'Could not load chat messages.');
            console.error('Room chat refresh failed:', err);
        }
    }, [roomCode, playerId, isTeamMode, activeScope]);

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
            messagesEndRef.current?.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
            setSeenCount(messages.length);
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
                    scope: activeScope,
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

    const visibleMessages = isTeamMode
        ? messages.filter((m) => activeScope === 'team' ? m.scope === 'team' : m.scope !== 'team')
        : messages;

    const unreadCount = isOpen
        ? 0
        : messages.slice(seenCount).filter(msg => !isOutgoingMessage(msg)).length;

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
                aria-label={unreadCount > 0 ? `Room chat, ${unreadCount} unread` : undefined}
            >
                <span className="room-chat__header-left">
                    <span className="room-chat__title">
                        {isTeamMode && teamLabel ? `${teamLabel} Chat` : 'Room Chat'}
                    </span>
                    {unreadCount > 0 && (
                        <span className="room-chat__unread" aria-hidden="true">
                            {unreadCount > 9 ? '9+' : unreadCount}
                        </span>
                    )}
                </span>
                <span className="room-chat__toggle-icon" aria-hidden="true">
                    {isOpen ? '—' : '▴'}
                </span>
            </button>

            {isOpen && (
                <div className="room-chat__body">
                    {isTeamMode && (
                        <div className="category-row-toolbar" style={{ margin: '8px 10px 0' }}>
                            <div className="category-row-switcher" role="group" aria-label="Chat channel">
                                <button
                                    type="button"
                                    onClick={() => setChatScope('all')}
                                    className={`category-row-btn ${activeScope === 'all' ? 'category-row-btn--active' : ''}`}
                                    aria-pressed={activeScope === 'all'}
                                >
                                    All Chat
                                </button>
                                <button
                                    type="button"
                                    onClick={() => setChatScope('team')}
                                    className={`category-row-btn ${activeScope === 'team' ? 'category-row-btn--active' : ''}`}
                                    aria-pressed={activeScope === 'team'}
                                >
                                    {teamLabel ? `${teamLabel} Only` : 'Team Only'}
                                </button>
                            </div>
                        </div>
                    )}

                    <div className="room-chat__messages">
                        {visibleMessages.length === 0 ? (
                            <p className="room-chat__empty">
                                {activeScope === 'team'
                                    ? 'No team messages yet. Plan your next move with your partner!'
                                    : 'No messages yet. Say hello!'}
                            </p>
                        ) : (
                            visibleMessages.map((msg, idx) => {
                                const prevMsg = idx > 0 ? visibleMessages[idx - 1] : null;
                                const nextMsg = idx < visibleMessages.length - 1 ? visibleMessages[idx + 1] : null;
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
                                                    <span className="msg-sender">
                                                        {msg.senderName}
                                                        {msg.scope === 'team' ? ' [TEAM]' : ''}
                                                    </span>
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
                            placeholder={activeScope === 'team' ? 'Message your teammate...' : 'Write a message...'}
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